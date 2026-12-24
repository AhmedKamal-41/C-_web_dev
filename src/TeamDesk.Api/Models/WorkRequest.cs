using Microsoft.EntityFrameworkCore;

namespace TeamDesk.Api.Models;

public class WorkRequest
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    [Precision(18, 2)]
    public decimal EstimatedCost { get; set; }

    public string Status { get; set; } = string.Empty;
    public string Priority { get; set; } = "Normal";
    public int Version { get; set; } = 1;
    public int? RequesterId { get; set; }
    public DeskUser? Requester { get; set; }
    public int? OwnerId { get; set; }
    public DeskUser? Owner { get; set; }

    // Historical rows from the first schema have no recorded submitter or clock.
    public DateTime? CreatedAtUtc { get; set; }
    public DateTime? DueAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public long? DecisionSeconds { get; set; }
    public List<RequestEvent> Events { get; set; } = [];
}
