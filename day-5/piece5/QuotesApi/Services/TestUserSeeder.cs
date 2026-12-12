using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Services;

public static class TestUserSeeder
{
    public static async Task SeedAsync(
        QuotesDbContext db,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        if (!environment.IsDevelopment() ||
            configuration["TestUser:Password"] is not { Length: > 0 } password)
        {
            return;
        }

        const string email = "test@quotes.local";

        if (await db.Users.AnyAsync(user => user.Email == email))
        {
            return;
        }

        db.Users.Add(new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
        });

        await db.SaveChangesAsync();
    }
}