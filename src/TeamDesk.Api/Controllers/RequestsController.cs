using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamDesk.Api.Services;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Authorize(Roles = "Requester,Reviewer,Manager")]
[Route("api/requests")]
public sealed class RequestsController(RequestService requests) : ControllerBase
{
    private Person Actor => new(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
        User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Role)!);

    [HttpGet]
    public async Task<ActionResult<RequestPage>> List([FromQuery] RequestFilters filters,
        CancellationToken ct, int page = 1, int pageSize = 20)
    {
        if (filters.Validate() is string error) return BadRequest(error);
        if (pageSize is < 1 or > 100 || page < 1 || (long)(page - 1) * pageSize > int.MaxValue)
            return BadRequest("Use a positive page number and a page size from 1 to 100.");
        return await requests.ListAsync(Actor, filters, page, pageSize, ct);
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] RequestFilters filters, CancellationToken ct)
    {
        if (filters.Validate() is string error) return BadRequest(error);
        var csv = await requests.ExportAsync(Actor, filters, ct);
        if (csv == null)
            return BadRequest($"Export limited to {RequestService.ExportLimit} requests. Narrow your filters and try again.");
        return File(csv, "text/csv; charset=utf-8", "teamdesk-requests.csv");
    }

    [HttpGet("metrics")]
    public async Task<ActionResult<Dashboard>> Metrics(CancellationToken ct) =>
        await requests.MetricsAsync(Actor, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RequestDetail>> GetById(int id, CancellationToken ct)
    {
        var detail = await requests.DetailAsync(Actor, id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpPost]
    public async Task<ActionResult<RequestDetail>> Create(CreateRequest input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Trim().Length > 120)
            return BadRequest("Enter a title between 1 and 120 characters.");
        if (string.IsNullOrWhiteSpace(input.Description) || input.Description.Trim().Length > 2000)
            return BadRequest("Enter a description between 1 and 2000 characters.");
        if (!DeskRules.Categories.Contains(input.Category)) return BadRequest("Unknown category.");
        if (!DeskRules.Priorities.Contains(input.Priority)) return BadRequest("Unknown priority.");
        if (input.EstimatedCost is < 0 or > 1_000_000 || decimal.Round(input.EstimatedCost, 2) != input.EstimatedCost)
            return BadRequest("Enter a cost from 0 to 1000000 with at most two decimal places.");

        int id = await requests.CreateAsync(Actor, input, ct);
        return CreatedAtAction(nameof(GetById), new { id }, await requests.DetailAsync(Actor, id, ct));
    }

    [HttpPost("{id:int}/actions")]
    public async Task<ActionResult<RequestDetail>> Act(int id, RequestAction input, CancellationToken ct)
    {
        if (!RequestWorkflow.Known(input.Action)) return BadRequest("Unknown request action.");
        if (input.Version < 1) return BadRequest("Provide the current request version.");
        if (input.Note?.Length > 1000) return BadRequest("A note cannot exceed 1000 characters.");
        if (input.Action is "Reject" or "Comment" && string.IsNullOrWhiteSpace(input.Note))
            return BadRequest("This action requires a note.");

        return await requests.ActAsync(Actor, id, input, ct) switch
        {
            ActionOutcome.Missing => NotFound(),
            ActionOutcome.Stale => Conflict("This request changed. Refresh it before trying again."),
            ActionOutcome.InvalidState => Conflict("This action is unavailable in the current status."),
            ActionOutcome.Forbidden => StatusCode(403, "You cannot perform this action on this request."),
            ActionOutcome.Success => Ok(await requests.DetailAsync(Actor, id, ct)),
            _ => throw new InvalidOperationException()
        };
    }
}
