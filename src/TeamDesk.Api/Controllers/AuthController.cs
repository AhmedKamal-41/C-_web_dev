using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Data;
using TeamDesk.Api.Models;
using TeamDesk.Contracts;

namespace TeamDesk.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(AppDbContext db, IPasswordHasher<DeskUser> hasher,
    IConfiguration config, IWebHostEnvironment environment) : ControllerBase
{
    private bool Demo => environment.IsDevelopment() && config.GetValue<bool>("Demo:Enabled");
    public record DemoInput(string Email);

    [HttpGet("demo"), AllowAnonymous]
    public DemoAccount[] DemoAccounts() => Demo ? DemoData.Accounts : [];

    [HttpPost("demo"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> TryDemo(DemoInput input, CancellationToken token)
    {
        if (!Demo) return NotFound();
        if (!DemoData.Accounts.Any(a => a.Email == input.Email)) return Unauthorized();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(
            u => u.Email == input.Email && u.PasswordHash == null, token);
        return user is null ? Unauthorized() : IssueToken(user);
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input, CancellationToken token)
    {
        if (Demo || input.Email.Length > 254 || input.Password.Length > 256) return Unauthorized();
        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, token);
        if (user?.PasswordHash is null)
        {
            // Keep unknown-user attempts on the same password hashing path.
            hasher.HashPassword(null!, input.Password);
            return Unauthorized();
        }
        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, input.Password);
        if (result == PasswordVerificationResult.Failed) return Unauthorized();
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, input.Password);
            await db.SaveChangesAsync(token);
        }
        return IssueToken(user);
    }

    [HttpGet("me")]
    public SessionInfo Me() => new(new Person(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
        User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Role)!), Demo);

    private IActionResult IssueToken(DeskUser user)
    {
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, user.Role)
        ], BearerTokenDefaults.AuthenticationScheme);
        return SignIn(new ClaimsPrincipal(identity), BearerTokenDefaults.AuthenticationScheme);
    }
}
