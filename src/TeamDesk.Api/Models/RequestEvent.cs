namespace TeamDesk.Api.Models;

public class RequestEvent
{
    public int Id { get; set; }
    public int WorkRequestId { get; set; }
    public WorkRequest WorkRequest { get; set; } = null!;
    public int ActorId { get; set; }
    public DeskUser Actor { get; set; } = null!;
    public string Action { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Note { get; set; }
    public DateTime AtUtc { get; set; }
}
