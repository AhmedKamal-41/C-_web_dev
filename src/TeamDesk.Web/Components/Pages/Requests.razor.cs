using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.JSInterop;
using TeamDesk.Contracts;
using TeamDesk.Web.Models;
using TeamDesk.Web.Services;

namespace TeamDesk.Web.Components.Pages;

public partial class Requests
{
    [Inject] private RequestApiService Api { get; set; } = null!;
    [Inject] private ProtectedSessionStorage Storage { get; set; } = null!;
    [Inject] private IJSRuntime JS { get; set; } = null!;
    private const string TokenKey = "teamdesk.session";
    private SessionInfo? session;
    private DemoAccount[] accounts = [];
    private Dashboard? metrics;
    private RequestPage? queue;
    private RequestDetail? detail;
    private QueueFilters filters = new();
    private bool ready, busy, insights, creating, stale;
    private string? error;
    private bool IsRequester => session?.User.Role == "Requester";
    private string Heading => insights ? "Insights" : IsRequester ? "My requests" : "Request queue";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        await Run(async () =>
        {
            accounts = await Api.DemoAccounts();
            try
            {
                var saved = await Storage.GetAsync<string>(TokenKey);
                if (saved.Success && saved.Value != null)
                {
                    Api.Token = saved.Value;
                    session = await Api.CurrentUser();
                    await Refresh();
                }
            }
            catch (CryptographicException) { await Storage.DeleteAsync(TokenKey); }
        });
        ready = true;
        StateHasChanged();
    }

    private async Task Run(Func<Task> operation)
    {
        if (busy) return;
        busy = true;
        error = null;
        try { await operation(); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized && Api.Token != null)
        {
            await ClearSession();
            error = "Your session expired. Sign in again.";
        }
        catch (HttpRequestException ex) when (ex.StatusCode.HasValue)
        {
            stale = ex.StatusCode == HttpStatusCode.Conflict;
            error = ex.Message;
        }
        catch (JSException) { error = "Browser storage or downloads are unavailable in this tab."; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or IOException)
        {
            error = "Could not reach TeamDesk. Check your connection and try again.";
        }
        finally { busy = false; }
    }

    private Task Connect() => Run(async () => accounts = await Api.DemoAccounts());

    private Task LoginAs(string email, string? password = null) => Run(async () =>
    {
        await Api.SignIn(email, password);
        session = await Api.CurrentUser();
        await Storage.SetAsync(TokenKey, Api.Token!);
        await Refresh();
    });

    private async Task ClearSession()
    {
        Api.Token = null;
        session = null;
        queue = null;
        metrics = null;
        filters = new();
        insights = false;
        Close();
        await Storage.DeleteAsync(TokenKey);
    }

    private async Task Refresh()
    {
        metrics = null;
        queue = null;
        metrics = await Api.Metrics();
        if (!insights) await LoadQueue();
    }

    private async Task LoadQueue()
    {
        queue = null;
        var page = await Api.Queue(filters);
        if (page.Items.Length == 0 && filters.Page > 1)
        {
            filters.Page = Math.Max(1, (page.Total + filters.PageSize - 1) / filters.PageSize);
            page = await Api.Queue(filters);
        }
        queue = page;
    }

    private Task ShowInsights(bool show) => Run(async () =>
    {
        insights = show;
        await Refresh();
    });

    private Task Scope(string scope) => Run(async () =>
    {
        filters = new QueueFilters { Scope = scope, PageSize = filters.PageSize, Sort = scope == "overdue" ? "due" : "newest" };
        insights = false;
        if (metrics is null) await Refresh();
        else await LoadQueue();
    });

    private Task Filter() => Page(1);
    private Task Page(int page) => Run(async () =>
    {
        filters.Page = page;
        await LoadQueue();
    });

    private Task Export() => Run(async () =>
    {
        var csv = await Api.Export(filters);
        using var reference = new DotNetStreamReference(new MemoryStream(csv));
        await JS.InvokeVoidAsync("teamDesk.saveCsv", $"teamdesk-{DateTime.UtcNow:yyyy-MM-dd}.csv", reference);
    });

    private Task Inspect(int id) => Run(async () =>
    {
        detail = await Api.Detail(id);
        stale = false;
    });

    private void Close()
    {
        detail = null;
        creating = stale = false;
        error = null;
    }

    private Task Submit(CreateRequest input) => Run(async () =>
    {
        detail = await Api.Create(input);
        creating = false;
        await Refresh();
    });

    private Task Apply(RequestAction action) => Run(async () =>
    {
        if (detail == null || stale) return;
        detail = await Api.Act(detail.Request.Id, action);
        await Refresh();
    });
}
