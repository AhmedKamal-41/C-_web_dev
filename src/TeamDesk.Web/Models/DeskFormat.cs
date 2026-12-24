using System.Globalization;
using TeamDesk.Contracts;

namespace TeamDesk.Web.Models;

public static class DeskFormat
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    public static string Money(decimal amount) => amount.ToString(amount % 1 == 0 ? "C0" : "C2", Us);
    public static string Count(int value) => value.ToString("N0", Us);
    public static string TimeText(DateTime? date) => date?.ToString("MMM d, yyyy · HH:mm 'UTC'", Us) ?? "Not recorded";
    public static string ShortDate(DateTime? date) => date?.ToString("MMM d, HH:mm", Us) ?? "—";
    public static string Initials(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s => s[0]));
    public static string Label(string value) => value switch
    {
        "InReview" => "In review", "TakeOver" => "Take over", "Fulfill" => "Mark fulfilled",
        "Comment" => "Add comment", "Claim" => "Claim request", "Cancel" => "Cancel request",
        _ => value
    };
    public static string CategoryIcon(string category) => category switch
    {
        "Equipment" => "laptop", "Software" => "software", "Access" => "key",
        "Facilities" => "box", "Purchase" => "cost", _ => "document"
    };
    public static string DecisionRate(Dashboard metrics) => metrics.Decisions == 0
        ? "—" : (metrics.OnTime / (double)metrics.Decisions).ToString("0.#%", Us);
}
