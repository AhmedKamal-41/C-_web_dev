using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Models;
using TeamDesk.Api.Services;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Data;

internal static class DemoData
{
    public static readonly DemoAccount[] Accounts =
    [
        new("jordan@example.test", "Jordan Lee", "Reviewer"),
        new("alex@example.test", "Alex Morgan", "Requester"),
        new("priya@example.test", "Priya Shah", "Manager"),
        new("sam@example.test", "Sam Rivera", "Requester")
    ];

    private static readonly (string Category, string Title, decimal Cost, string Description)[] Examples =
    [
        ("Equipment", "Replace barcode scanner", 184.50m, "The trigger on the receiving desk scanner keeps sticking. Two shifts share this device."),
        ("Software", "Design software renewal", 540, "Renew the design team's workspace before the next billing cycle."),
        ("Access", "Inventory dashboard access", 0, "Give the incoming shift lead read access to daily stock levels and the variance report."),
        ("Facilities", "Repair loading dock lights", 860, "Replace two failed fixtures above the staging lanes before the next evening shift."),
        ("Purchase", "Pallet scales for receiving", 1850, "Replace the portable scale with two fixed weighing stations. The estimate includes calibration."),
        ("Other", "Arrange first aid training", 320, "Book four places for new shift supervisors in next month's training session."),
        ("Equipment", "USB-C docking station", 149, "Connect two monitors and a wired network at the shared workstation."),
        ("Software", "Dispatch scheduling licenses", 1260, "Add six seats for the dispatch group as we extend weekend coverage."),
        ("Access", "Visitor badge for contractor", 0, "The maintenance contractor needs a temporary badge for the service entrance."),
        ("Facilities", "Rekey supply cabinet", 95, "The supply cabinet lock jams. Please replace it and issue keys to the two leads."),
        ("Equipment", "Headsets for the support desk", 375, "Replace five worn headsets used for customer calls."),
        ("Purchase", "Thermal label rolls", 229.80m, "Order a four-week supply for the packing stations. Our remaining stock will last five days."),
        ("Software", "Reporting workspace upgrade", 690, "Enable scheduled delivery of the weekly operations report."),
        ("Equipment", "Laptop for a new coordinator", 1375, "Prepare a laptop with the standard image and include a travel charger."),
        ("Facilities", "Service meeting room display", 250, "Check the intermittent HDMI connection and replace the wall cable if needed.")
    ];

    public static async Task SeedAsync(AppDbContext db, int count)
    {
        if (count is < 0 or > 50_000) throw new InvalidOperationException("Demo:Count must be between 0 and 50000.");
        var existing = await db.Users.AsNoTracking().ToListAsync();
        if (existing.Count > 0)
        {
            if (existing.Count == Accounts.Length && Accounts.All(a => existing.Any(u =>
                u.Email == a.Email && u.PasswordHash == null && u.Role == a.Role))) return;
            throw new InvalidOperationException("Use a separate empty database for the demo.");
        }
        if (await db.WorkRequests.AnyAsync()) throw new InvalidOperationException("Cannot seed a database with existing requests.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var users = Accounts.Select(a => new DeskUser { Email = a.Email, Role = a.Role, Name = a.Name }).ToArray();
        db.Users.AddRange(users);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Repeatable fixtures relative to startup. Keep only one batch in EF's change tracker.
        var random = new Random(421);
        var now = DateTime.UtcNow;
        for (int i = 0; i < count; i++)
        {
            var sample = Examples[random.Next(Examples.Length)];
            var requester = users[random.Next(2) == 0 ? 1 : 3].Id;
            var owner = users[sample.Cost >= DeskRules.ManagerThreshold || random.Next(4) == 0 ? 2 : 0].Id;
            var priority = random.Next(10) switch { 0 => "Urgent", < 4 => "High", < 9 => "Normal", _ => "Low" };
            int target = DeskRules.DecisionHours(priority);
            int age = random.Next(5, 21 * 1440);
            if (i < 5) age = 18 + i * 42;
            var created = now.AddMinutes(-age);
            var request = new WorkRequest
            {
                Title = sample.Title, Description = sample.Description, Category = sample.Category,
                EstimatedCost = sample.Cost, Priority = priority, Status = "Pending", RequesterId = requester,
                CreatedAtUtc = created, DueAtUtc = created.AddHours(target)
            };
            RequestWorkflow.Record(request, requester, "Create", created);
            void Apply(string action, int actor, int minutes, string? note = null) =>
                RequestWorkflow.Apply(request, new RequestAction(action, request.Version, note),
                    actor, created.AddMinutes(minutes));

            int decision = random.Next(60, Math.Min(72, target * 2) * 60);
            if (age > 45 && random.Next(20) == 0) Apply("Cancel", requester, 45, "A spare was available on site.");
            else if (age > 30 && (age > 3 * 1440 || random.Next(3) != 0))
            {
                Apply("Claim", owner, 30);
                if (age > decision && (age > 3 * 1440 || random.Next(4) != 0))
                {
                    if (random.Next(6) == 0) Apply("Reject", owner, decision, "Duplicate of an existing request for this team.");
                    else
                    {
                        Apply("Approve", owner, decision);
                        if (age > decision + 1440) Apply("Fulfill", owner, decision + 1440, "Confirmed with the requester.");
                    }
                }
            }
            db.WorkRequests.Add(request);
            if ((i + 1) % 250 == 0 || i == count - 1)
            {
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
        }
        await transaction.CommitAsync();
    }
}
