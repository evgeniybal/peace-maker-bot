using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class MagicLinkService : IMagicLinkService
{
    private readonly AppDbContext _db;
    private readonly IUserService _users;
    private readonly IEmailService _email;
    private readonly string _appBaseUrl;

    public MagicLinkService(AppDbContext db, IUserService users, IEmailService email,
        string appBaseUrl)
    {
        _db = db; _users = users; _email = email; _appBaseUrl = appBaseUrl;
    }

    public async Task CreateAndSendAsync(string email, string? redirect = null)
    {
        await _users.FindOrCreateAsync(email);
        var magicToken = new MagicLinkToken
        {
            UserEmail = email.Trim(),
            ExpiresAt = DateTime.UtcNow.AddMinutes(15),
        };
        _db.MagicLinkTokens.Add(magicToken);
        await _db.SaveChangesAsync();
        var url = $"{_appBaseUrl}/auth/magic?token={magicToken.Token}";
        if (!string.IsNullOrEmpty(redirect))
            url += $"&redirect={Uri.EscapeDataString(redirect)}";
        await _email.SendMagicLinkAsync(email.Trim(), url);
    }

    public async Task<(User? User, string? Email)> VerifyAsync(Guid token)
    {
        var record = await _db.MagicLinkTokens
            .FirstOrDefaultAsync(t => t.Token == token && !t.Used && t.ExpiresAt > DateTime.UtcNow);
        if (record is null) return (null, null);
        var email = record.UserEmail;
        var user = await _users.FindOrCreateAsync(email);
        record.Used = true;
        record.UserEmail = string.Empty;
        await _db.SaveChangesAsync();
        return (user, email);
    }
}
