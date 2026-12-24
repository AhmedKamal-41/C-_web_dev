using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TeamDesk.Contracts;
using TeamDesk.Web.Models;

namespace TeamDesk.Web.Services;

public sealed class RequestApiService(HttpClient http)
{
    // This typed client belongs to one interactive page. Never put credentials on a pooled handler.
    public string? Token { get; set; }

    public Task<DemoAccount[]> DemoAccounts() => Get<DemoAccount[]>("api/auth/demo");
    public Task<SessionInfo> CurrentUser() => Get<SessionInfo>("api/auth/me");
    public Task<RequestPage> Queue(QueueFilters filters) => Get<RequestPage>(filters.Url());
    public Task<Dashboard> Metrics() => Get<Dashboard>("api/requests/metrics");
    public Task<RequestDetail> Detail(int id) => Get<RequestDetail>($"api/requests/{id}");
    public Task<RequestDetail> Create(CreateRequest input) => Post<RequestDetail>("api/requests", input);
    public Task<RequestDetail> Act(int id, RequestAction action) => Post<RequestDetail>($"api/requests/{id}/actions", action);

    public async Task SignIn(string email, string? password)
    {
        var result = password == null
            ? await Post<TokenResponse>("api/auth/demo", new { email })
            : await Post<TokenResponse>("api/auth/login", new LoginInput(email, password));
        Token = result.AccessToken;
    }

    public async Task<byte[]> Export(QueueFilters filters)
    {
        using var response = await Send(filters.Url(export: true));
        return await response.Content.ReadAsByteArrayAsync();
    }

    private record TokenResponse(string AccessToken);
    private Task<T> Get<T>(string url) => Read<T>(url, null);
    private Task<T> Post<T>(string url, object data) => Read<T>(url, data);

    private async Task<T> Read<T>(string url, object? data)
    {
        using var response = await Send(url, data);
        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new JsonException("Missing response.");
    }

    private async Task<HttpResponseMessage> Send(string url, object? data = null)
    {
        using var request = new HttpRequestMessage(data is null ? HttpMethod.Get : HttpMethod.Post, url);
        if (data != null) request.Content = JsonContent.Create(data);
        if (Token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Check your email and password.",
                HttpStatusCode.Forbidden => "Your role cannot perform this action.",
                HttpStatusCode.NotFound => "This item is unavailable. Please refresh the queue.",
                HttpStatusCode.Conflict => "The request changed. Reload it before trying again.",
                HttpStatusCode.TooManyRequests => "Too many attempts. Please wait a minute and try again.",
                _ => "TeamDesk could not complete your request. Please try again."
            };
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var text = await response.Content.ReadAsStringAsync();
                if (response.Content.Headers.ContentType?.MediaType?.Contains("json") == true)
                {
                    using var json = JsonDocument.Parse(text);
                    text = json.RootElement.ValueKind == JsonValueKind.String ? json.RootElement.GetString() ?? ""
                        : json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("detail", out var detail)
                            ? detail.GetString() ?? "" : "";
                }
                if (text.Length is > 0 and < 500) message = text;
            }
            throw new HttpRequestException(message, null, response.StatusCode);
        }
    }
}
