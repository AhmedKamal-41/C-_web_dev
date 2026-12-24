namespace TeamDesk.Contracts;

public record LoginInput(string Email, string Password);
public record Person(int Id, string Name, string Role);
public record SessionInfo(Person User, bool Demo);
public record DemoAccount(string Email, string Name, string Role);
public record CreateRequest(string Title, string Description, string Category, decimal EstimatedCost, string Priority = "Normal");
public record RequestAction(string Action, int Version, string? Note = null);
public record RequestRow(int Id, string Title, string Category, decimal EstimatedCost, string Priority,
    string Status, Person? Requester, Person? Owner, DateTime? CreatedAtUtc, DateTime? DueAtUtc,
    DateTime? DecidedAtUtc, DateTime? ClosedAtUtc, int Version, bool Overdue);
public record HistoryEntry(string Action, string Status, string? Note, Person Actor, DateTime AtUtc);
public record RequestDetail(RequestRow Request, string Description, string[] AllowedActions, HistoryEntry[] History);
public record RequestPage(RequestRow[] Items, int Total, int Page, int PageSize);
public record Breakdown(string Label, int Count);
public record DailyVolume(DateTime DateUtc, int Submitted, int Decided);
public record Dashboard(int Total, int Pending, int InReview, int Approved, int Rejected, int Fulfilled, int Cancelled,
    int Overdue, int Decisions, int OnTime, double? AverageDecisionHours, decimal ApprovedSpend,
    Breakdown[] ByCategory, Breakdown[] ByPriority, DailyVolume[] Trend, DateTime AsOfUtc);

public static class DeskRules
{
    public const decimal ManagerThreshold = 1000m;
    public static readonly string[] Categories = ["Equipment", "Software", "Access", "Facilities", "Purchase", "Other"];
    public static readonly string[] Priorities = ["Low", "Normal", "High", "Urgent"];
    public static readonly string[] Statuses = ["Pending", "InReview", "Approved", "Rejected", "Fulfilled", "Cancelled"];
    public static int DecisionHours(string priority) => priority switch
    {
        "Urgent" => 4, "High" => 12, "Normal" => 48, "Low" => 96,
        _ => throw new ArgumentOutOfRangeException(nameof(priority))
    };
}
