using System.Text.Json.Serialization;

namespace TeamDesk.Api.Models;

public class DeskUser
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string Name { get; set; }
    public required string Role { get; set; }

    [JsonIgnore]
    public string? PasswordHash { get; set; }
}
