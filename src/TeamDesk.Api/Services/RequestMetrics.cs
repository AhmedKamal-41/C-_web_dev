using Microsoft.EntityFrameworkCore;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Services;

public sealed partial class RequestService
{
    public async Task<Dashboard> MetricsAsync(Person actor, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var start = now.Date.AddDays(-13);
        var rows = Visible(actor).AsNoTracking();

        // Aggregate in the database. Imported requests without timestamps do not
        // contribute to either side of the on-time rate or the duration average.
        var totals = await rows.GroupBy(r => 1).Select(g => new
        {
            Total = g.Count(),
            Pending = g.Count(r => r.Status == "Pending"),
            InReview = g.Count(r => r.Status == "InReview"),
            Approved = g.Count(r => r.Status == "Approved"),
            Rejected = g.Count(r => r.Status == "Rejected"),
            Fulfilled = g.Count(r => r.Status == "Fulfilled"),
            Cancelled = g.Count(r => r.Status == "Cancelled"),
            Overdue = g.Count(r => (r.Status == "Pending" || r.Status == "InReview") && r.DueAtUtc < now),
            Decisions = g.Count(r => r.DecisionSeconds != null),
            OnTime = g.Count(r => r.DecisionSeconds != null && r.DecidedAtUtc <= r.DueAtUtc),
            AverageSeconds = g.Average(r => (double?)r.DecisionSeconds),
            Spend = g.Sum(r => r.Status == "Approved" || r.Status == "Fulfilled" ? r.EstimatedCost : 0m)
        }).SingleOrDefaultAsync(ct);

        var categories = await rows.GroupBy(r => DeskRules.Categories.Contains(r.Category) ? r.Category : "Other")
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => new Breakdown(g.Key, g.Count())).ToArrayAsync(ct);
        var priorities = await rows.GroupBy(r => r.Priority)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => new Breakdown(g.Key, g.Count())).ToArrayAsync(ct);

        var submitted = await rows.Where(r => r.CreatedAtUtc >= start && r.CreatedAtUtc <= now)
            .GroupBy(r => r.CreatedAtUtc!.Value.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Day, x => x.Count, ct);
        var decided = await rows.Where(r => r.DecidedAtUtc >= start && r.DecidedAtUtc <= now)
            .GroupBy(r => r.DecidedAtUtc!.Value.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Day, x => x.Count, ct);
        var trend = Enumerable.Range(0, 14).Select(i => start.AddDays(i))
            .Select(day => new DailyVolume(day, submitted.GetValueOrDefault(day), decided.GetValueOrDefault(day)))
            .ToArray();

        return new Dashboard(totals?.Total ?? 0, totals?.Pending ?? 0, totals?.InReview ?? 0,
            totals?.Approved ?? 0, totals?.Rejected ?? 0, totals?.Fulfilled ?? 0, totals?.Cancelled ?? 0,
            totals?.Overdue ?? 0, totals?.Decisions ?? 0, totals?.OnTime ?? 0,
            totals?.AverageSeconds / 3600d, totals?.Spend ?? 0m, categories, priorities, trend, now);
    }
}
