using System.Security.Cryptography;
using System.Text;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class UserService : IUserService
{
    private readonly AppDbContext _db;
    public UserService(AppDbContext db) => _db = db;

    public async Task<User> FindOrCreateAsync(string email)
    {
        var hash = HashEmail(email);
        var existing = await _db.Users.FirstOrDefaultAsync(u => u.EmailHash == hash);
        if (existing is not null) return existing;
        var user = new User { EmailHash = hash };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    public Task<User?> FindByIdAsync(Guid id) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id);

    internal static string HashEmail(string email) =>
        Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
}
