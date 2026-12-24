using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Data;
using TeamDesk.Api.Models;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Services;

public enum ActionOutcome { Success, Missing, Stale, InvalidState, Forbidden }

public sealed partial class RequestService(AppDbContext db)
{
    // Every read, including dashboard, export and the lookup before a mutation,
    // starts from this scope. Never accept an actor or role from a request body.
    private IQueryable<WorkRequest> Visible(Person actor) =>
        actor.Role is "Reviewer" or "Manager"
            ? db.WorkRequests
            : db.WorkRequests.Where(r => r.RequesterId == actor.Id);

    public async Task<RequestDetail?> DetailAsync(Person actor, int id, CancellationToken ct)
    {
        // Read the event boundary with the row so a concurrent action cannot
        // leak into the history of an older version. A filtered Include with
        // Take would require SQL APPLY on SQLite.
        var snapshot = await Visible(actor).AsNoTracking()
            .Include(r => r.Requester).Include(r => r.Owner)
            .Where(r => r.Id == id)
            .Select(r => new { Request = r, LastEvent = r.Events.Max(e => (int?)e.Id) })
            .SingleOrDefaultAsync(ct);
        if (snapshot is null) return null;

        var request = snapshot.Request;
        var history = await db.RequestEvents.AsNoTracking()
            .Where(e => e.WorkRequestId == id && e.Id <= snapshot.LastEvent)
            .OrderByDescending(e => e.Id).Take(100)
            .Select(e => new HistoryEntry(e.Action, e.Status, e.Note,
                new Person(e.Actor.Id, e.Actor.Name, e.Actor.Role), e.AtUtc))
            .ToArrayAsync(ct);
        Array.Reverse(history);

        return new RequestDetail(ToRow(request, DateTime.UtcNow), request.Description,
            RequestWorkflow.Allowed(request, actor), history);
    }

    public async Task<int> CreateAsync(Person actor, CreateRequest input, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var request = new WorkRequest
        {
            RequesterId = actor.Id,
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            Category = input.Category,
            EstimatedCost = input.EstimatedCost,
            Priority = input.Priority,
            Status = "Pending",
            Version = 1,
            CreatedAtUtc = now,
            DueAtUtc = now.AddHours(DeskRules.DecisionHours(input.Priority))
        };
        RequestWorkflow.Record(request, actor.Id, "Create", now);
        db.WorkRequests.Add(request);
        await db.SaveChangesAsync(ct);
        return request.Id;
    }

    public async Task<ActionOutcome> ActAsync(Person actor, int id, RequestAction input, CancellationToken ct)
    {
        var request = await Visible(actor).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (request is null) return ActionOutcome.Missing;
        if (request.Version != input.Version) return ActionOutcome.Stale;
        if (!RequestWorkflow.Available(input.Action, request)) return ActionOutcome.InvalidState;
        if (!RequestWorkflow.Permitted(input.Action, request, actor)) return ActionOutcome.Forbidden;

        RequestWorkflow.Apply(request, input, actor.Id, DateTime.UtcNow);
        try
        {
            // EF checks the original Version and commits the event and update together.
            await db.SaveChangesAsync(ct);
            return ActionOutcome.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ActionOutcome.Stale;
        }
    }

    private static Person? ToPerson(DeskUser? user) =>
        user == null ? null : new Person(user.Id, user.Name, user.Role);

    private static RequestRow ToRow(WorkRequest r, DateTime now) =>
        new(r.Id, r.Title, r.Category, r.EstimatedCost, r.Priority, r.Status,
            ToPerson(r.Requester), ToPerson(r.Owner), r.CreatedAtUtc, r.DueAtUtc,
            r.DecidedAtUtc, r.ClosedAtUtc, r.Version,
            r.Status is "Pending" or "InReview" && r.DueAtUtc < now);
}
