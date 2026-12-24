using TeamDesk.Api.Models;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Services;

internal static class RequestWorkflow
{
    // Detail views and commands share the same transition and authorization rules.
    private static readonly Dictionary<string, string[]> From = new()
    {
        ["Claim"] = ["Pending"],
        ["TakeOver"] = ["InReview"],
        ["Approve"] = ["InReview"],
        ["Reject"] = ["InReview"],
        ["Fulfill"] = ["Approved"],
        ["Cancel"] = ["Pending", "InReview"],
        ["Comment"] = ["Pending", "InReview", "Approved"]
    };

    public static bool Known(string? action) => action != null && From.ContainsKey(action);

    public static bool Available(string action, WorkRequest request) =>
        From[action].Contains(request.Status);

    public static bool Permitted(string action, WorkRequest request, Person actor)
    {
        if (action == "Comment") return true; // Already scoped to visible requests.
        if (action == "Cancel") return request.RequesterId == actor.Id;
        if (request.RequesterId == actor.Id || actor.Role is not ("Reviewer" or "Manager")) return false;

        bool manager = actor.Role == "Manager";
        bool owner = request.OwnerId == actor.Id;
        return action switch
        {
            "Claim" => true,
            "TakeOver" => manager && !owner,
            "Approve" => owner && (manager || request.EstimatedCost < DeskRules.ManagerThreshold),
            "Reject" => owner,
            "Fulfill" => owner || manager,
            _ => false
        };
    }

    public static string[] Allowed(WorkRequest request, Person actor) =>
        From.Keys.Where(action => Available(action, request) && Permitted(action, request, actor)).ToArray();

    public static void Apply(WorkRequest request, RequestAction input, int actorId, DateTime now)
    {
        switch (input.Action)
        {
            case "Claim":
            case "TakeOver":
                request.Status = "InReview";
                request.OwnerId = actorId;
                break;
            case "Approve":
            case "Reject":
                request.Status = input.Action == "Approve" ? "Approved" : "Rejected";
                request.DecidedAtUtc = now;
                if (request.CreatedAtUtc is DateTime start)
                    request.DecisionSeconds = (long)(now - start).TotalSeconds;
                if (input.Action == "Reject") request.ClosedAtUtc = now;
                break;
            case "Fulfill":
            case "Cancel":
                request.Status = input.Action == "Fulfill" ? "Fulfilled" : "Cancelled";
                request.ClosedAtUtc = now;
                break;
            case "Comment":
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(input));
        }

        request.Version++;
        Record(request, actorId, input.Action, now, input.Note);
    }

    public static void Record(WorkRequest request, int actorId, string action, DateTime now, string? note = null)
    {
        request.Events.Add(new RequestEvent
        {
            ActorId = actorId, Action = action, AtUtc = now, Status = request.Status,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        });
    }
}
