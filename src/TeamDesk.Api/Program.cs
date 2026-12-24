using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Data;
using TeamDesk.Api.Models;
using TeamDesk.Api.Services;

var addingUser = args.FirstOrDefault() == "add-user";
var builder = WebApplication.CreateBuilder(addingUser ? [] : args);
var config = builder.Configuration;
var demo = config.GetValue<bool>("Demo:Enabled");
var provider = config["Database:Provider"] ?? "SqlServer";
var sqlite = provider == "Sqlite";
if (provider is not ("Sqlite" or "SqlServer"))
    throw new InvalidOperationException("Set Database:Provider to SqlServer or Sqlite.");
if ((demo || sqlite) && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("The demo and SQLite test database require the Development environment.");
if (demo && addingUser)
    throw new InvalidOperationException("Use a separate database for real accounts.");

var connection = config.GetConnectionString("TeamDesk");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Set ConnectionStrings:TeamDesk.");
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (sqlite) options.UseSqlite(connection);
    else options.UseSqlServer(connection);
});

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<RequestService>();
builder.Services.AddScoped<IPasswordHasher<DeskUser>, PasswordHasher<DeskUser>>();
builder.Services.AddDataProtection().SetApplicationName(demo ? "TeamDesk.Demo" : "TeamDesk.Api");
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme)
    .AddBearerToken(options => options.BearerTokenExpiration = TimeSpan.FromHours(8));
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = demo ? 100 : 20,
            Window = TimeSpan.FromMinutes(1)
        }));
});

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (sqlite) await db.Database.EnsureCreatedAsync();
    else if (config.GetValue<bool>("Database:Migrate")) await db.Database.MigrateAsync();
    if (demo) await DemoData.SeedAsync(db, config.GetValue("Demo:Count", 160));
    if (addingUser)
    {
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<DeskUser>>();
        Environment.ExitCode = await AccountSetup.AddAsync(db, hasher, args);
        return;
    }
}

app.UseExceptionHandler();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", async (AppDbContext db, CancellationToken token) =>
    await db.Database.CanConnectAsync(token) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503))
    .AllowAnonymous();
await app.RunAsync();
