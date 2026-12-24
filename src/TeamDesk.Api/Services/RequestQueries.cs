using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Models;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Services;

public sealed class RequestFilters
{
    public string? Q { get; init; }
    public string? Status { get; init; }
    public string? Priority { get; init; }
    public string? Category { get; init; }
    public bool Mine { get; init; }
    public bool Assigned { get; init; }
    public bool Overdue { get; init; }
    public string? Sort { get; init; }

    public string? Validate()
    {
        if (Q?.Length > 120) return "Search must be at most 120 characters.";
        if (Status != null && !DeskRules.Statuses.Contains(Status)) return "Unknown status.";
        if (Priority != null && !DeskRules.Priorities.Contains(Priority)) return "Unknown priority.";
        if (Category != null && !DeskRules.Categories.Contains(Category)) return "Unknown category.";
        if (Sort is not (null or "newest" or "oldest" or "due" or "cost")) return "Unknown sort order.";
        return null;
    }
}

public sealed partial class RequestService
{
    public const int ExportLimit = 10_000;

    private IQueryable<WorkRequest> Filter(Person actor, RequestFilters filters, DateTime now)
    {
        var rows = Visible(actor).AsNoTracking();
        if (filters.Mine) rows = rows.Where(r => r.RequesterId == actor.Id);
        if (filters.Assigned) rows = rows.Where(r => r.OwnerId == actor.Id);
        if (filters.Status != null) rows = rows.Where(r => r.Status == filters.Status);
        if (filters.Priority != null) rows = rows.Where(r => r.Priority == filters.Priority);
        if (filters.Category != null) rows = rows.Where(r => r.Category == filters.Category);
        if (filters.Overdue)
            rows = rows.Where(r => (r.Status == "Pending" || r.Status == "InReview") && r.DueAtUtc < now);

        if (!string.IsNullOrWhiteSpace(filters.Q))
        {
            var query = filters.Q.Trim().ToLowerInvariant();
            int.TryParse(query.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out int id);
            rows = rows.Where(r => (id > 0 && r.Id == id) || r.Title.ToLower().Contains(query));
        }
        return rows;
    }

    private IQueryable<RequestRow> OrderedRows(IQueryable<WorkRequest> query, string? sort, DateTime now)
    {
        query = sort switch
        {
            "oldest" => query.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            "due" => query.OrderBy(r => r.DueAtUtc == null).ThenBy(r => r.DueAtUtc).ThenBy(r => r.Id),
            // SQLite cannot ORDER BY decimals. Only the ordering key changes, never the stored amount.
            "cost" when db.Database.IsSqlite() => query.OrderByDescending(r => (double)r.EstimatedCost).ThenBy(r => r.Id),
            "cost" => query.OrderByDescending(r => r.EstimatedCost).ThenBy(r => r.Id),
            _ => query.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
        };

        // Project only the fields in the queue. Descriptions, history and credentials stay out of these queries.
        return query.Select(r => new RequestRow(
            r.Id, r.Title, r.Category, r.EstimatedCost, r.Priority, r.Status,
            r.Requester == null ? null : new Person(r.Requester.Id, r.Requester.Name, r.Requester.Role),
            r.Owner == null ? null : new Person(r.Owner.Id, r.Owner.Name, r.Owner.Role),
            r.CreatedAtUtc, r.DueAtUtc, r.DecidedAtUtc, r.ClosedAtUtc, r.Version,
            (r.Status == "Pending" || r.Status == "InReview") && r.DueAtUtc < now));
    }

    public async Task<RequestPage> ListAsync(Person actor, RequestFilters filters, int page, int pageSize, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var query = Filter(actor, filters, now);
        int total = await query.CountAsync(ct);
        int offset = (page - 1) * pageSize;
        RequestRow[] rows = offset >= total ? [] : await OrderedRows(query, filters.Sort, now)
            .Skip(offset).Take(pageSize).ToArrayAsync(ct);
        return new RequestPage(rows, total, page, pageSize);
    }

    public async Task<byte[]?> ExportAsync(Person actor, RequestFilters filters, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var query = Filter(actor, filters, now);
        var rows = OrderedRows(query, filters.Sort, now).Take(ExportLimit + 1);
        var csv = new StringBuilder("Id,Title,Category,Priority,Status,Requester,Owner,EstimatedCost,CreatedAtUtc,DueAtUtc,DecidedAtUtc,ClosedAtUtc,Overdue\r\n");
        int count = 0;
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (++count > ExportLimit) return null;
            csv.AppendJoin(',', row.Id.ToString(CultureInfo.InvariantCulture), Cell(row.Title), Cell(row.Category),
                Cell(row.Priority), Cell(row.Status), Cell(row.Requester?.Name), Cell(row.Owner?.Name),
                row.EstimatedCost.ToString("F2", CultureInfo.InvariantCulture),
                row.CreatedAtUtc?.ToString("O"), row.DueAtUtc?.ToString("O"), row.DecidedAtUtc?.ToString("O"),
                row.ClosedAtUtc?.ToString("O"), row.Overdue ? "true" : "false").Append("\r\n");
        }
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        // Quoting escapes delimiters but does not prevent spreadsheet formulas.
        var trimmed = value.TrimStart();
        if (value[0] is '\t' or '\r' or '\n' || (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
