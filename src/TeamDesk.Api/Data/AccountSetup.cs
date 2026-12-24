using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TeamDesk.Api.Models;

namespace TeamDesk.Api.Data;

// Local administrator command. No public sign-up or client-supplied roles.
internal static class AccountSetup
{
    public static async Task<int> AddAsync(AppDbContext db, IPasswordHasher<DeskUser> hasher, string[] args)
    {
        if (args.Length != 4 || args[2] is not ("Requester" or "Reviewer" or "Manager") ||
            args[1].Length > 254 || !new EmailAddressAttribute().IsValid(args[1].Trim()) ||
            args[3].Trim().Length is < 1 or > 100)
        {
            Console.Error.WriteLine("Usage: add-user EMAIL Requester|Reviewer|Manager \"Display name\"");
            return 2;
        }
        var email = args[1].Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email || u.PasswordHash == null))
        {
            Console.Error.WriteLine("Email already exists or this database contains demo accounts.");
            return 2;
        }
        Console.Error.Write("Password (12 to 256 characters): ");
        var password = ReadPassword();
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 12 or > 256)
        {
            Console.Error.WriteLine("Invalid password length.");
            return 2;
        }
        var user = new DeskUser { Name = args[3].Trim(), Email = email, Role = args[2] };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        Console.WriteLine("Account created.");
        return 0;
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return text.ToString(); }
            if (key.Key == ConsoleKey.Backspace && text.Length > 0) text.Length--;
            else if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
        }
    }
}
