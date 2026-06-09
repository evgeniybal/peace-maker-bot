using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/admin"), Authorize(Roles = "admin")]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    public AdminController(AppDbContext db) => _db = db;

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        var now = DateTime.UtcNow;
        var cutoff7 = now.AddDays(-7);
        var cutoff30 = now.AddDays(-30).Date;

        var totalUsers = await _db.Users.CountAsync();
        var totalSessions = await _db.Sessions.CountAsync();
        var activeSessions = await _db.Sessions.CountAsync(s =>
            s.Status == SessionStatus.Active && s.CreatedAt >= cutoff7);
        var resolvedSessions = await _db.Sessions.CountAsync(s =>
            s.Status == SessionStatus.Resolved);
        var totalRounds = await _db.Rounds.CountAsync();

        var regRaw = await _db.Users
            .Where(u => u.CreatedAt >= cutoff30)
            .GroupBy(u => u.CreatedAt.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToListAsync();

        var sessRaw = await _db.Sessions
            .Where(s => s.CreatedAt >= cutoff30)
            .GroupBy(s => s.CreatedAt.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToListAsync();

        var days = Enumerable.Range(0, 31)
            .Select(i => cutoff30.AddDays(i))
            .ToList();

        var regDict = regRaw.ToDictionary(x => x.Date, x => x.Count);
        var sessDict = sessRaw.ToDictionary(x => x.Date, x => x.Count);

        return Ok(new
        {
            totalUsers,
            totalSessions,
            activeSessions,
            resolvedSessions,
            totalRounds,
            registrationsByDay = days.Select(d => new
            {
                date = d.ToString("yyyy-MM-dd"),
                count = regDict.GetValueOrDefault(d, 0),
            }),
            sessionsByDay = days.Select(d => new
            {
                date = d.ToString("yyyy-MM-dd"),
                count = sessDict.GetValueOrDefault(d, 0),
            }),
        });
    }

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _db.Users
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new { u.Id, u.Name, u.CreatedAt })
            .ToListAsync();

        var sessionCounts = await _db.Sessions
            .GroupBy(s => s.CreatedById)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync();

        var lastActivities = await _db.Rounds
            .Join(_db.Sessions,
                r => r.SessionId,
                s => s.Id,
                (r, s) => new { s.CreatedById, r.CreatedAt })
            .GroupBy(x => x.CreatedById)
            .Select(g => new { UserId = g.Key, LastAt = g.Max(x => x.CreatedAt) })
            .ToListAsync();

        var countDict = sessionCounts.ToDictionary(x => x.UserId, x => x.Count);
        var activityDict = lastActivities.ToDictionary(x => x.UserId, x => (DateTime?)x.LastAt);

        return Ok(users.Select(u => new
        {
            id = u.Id,
            name = u.Name,
            createdAt = u.CreatedAt,
            sessionCount = countDict.GetValueOrDefault(u.Id, 0),
            lastActivityAt = activityDict.GetValueOrDefault(u.Id),
        }));
    }
}
