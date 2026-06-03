using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class RefreshTokenService : IRefreshTokenService
{
    private readonly AppDbContext _db;
    private readonly IJwtService _jwt;

    public RefreshTokenService(AppDbContext db, IJwtService jwt) { _db = db; _jwt = jwt; }

    public async Task<string> CreateAsync(Guid userId)
    {
        var raw = _jwt.IssueRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = _jwt.HashToken(raw),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        });
        await _db.SaveChangesAsync();
        return raw;
    }

    public async Task<(User? user, string newToken)> ValidateAndRotateAsync(string rawToken)
    {
        var hash = _jwt.HashToken(rawToken);
        var record = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash && rt.ExpiresAt > DateTime.UtcNow);
        if (record is null) return (null, string.Empty);
        var user = record.User;
        _db.RefreshTokens.Remove(record);
        var newRaw = _jwt.IssueRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _jwt.HashToken(newRaw),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        });
        await _db.SaveChangesAsync();
        return (user, newRaw);
    }

    public async Task InvalidateAsync(string rawToken)
    {
        var hash = _jwt.HashToken(rawToken);
        await _db.RefreshTokens.Where(rt => rt.TokenHash == hash).ExecuteDeleteAsync();
    }
}
