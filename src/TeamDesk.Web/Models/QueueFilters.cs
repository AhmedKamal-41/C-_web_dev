using Microsoft.AspNetCore.WebUtilities;

namespace TeamDesk.Web.Models;

public class QueueFilters
{
    public string Search { get; set; } = "";
    public string Status { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Category { get; set; } = "";
    public string Sort { get; set; } = "newest";
    public string Scope { get; set; } = "all";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public bool IsFiltered => Search.Length + Status.Length + Priority.Length + Category.Length > 0 || Scope != "all";

    public string Url(bool export = false)
    {
        var args = new Dictionary<string, string?> { ["sort"] = Sort };
        if (!string.IsNullOrWhiteSpace(Search)) args["q"] = Search.Trim();
        if (Priority != "") args["priority"] = Priority;
        if (Category != "") args["category"] = Category;
        if (Status != "") args["status"] = Status;
        if (Scope is "mine" or "overdue" or "assigned") args[Scope] = "true";
        if (export) return QueryHelpers.AddQueryString("api/requests/export", args);
        args["page"] = Page.ToString();
        args["pageSize"] = PageSize.ToString();
        return QueryHelpers.AddQueryString("api/requests", args);
    }
}
