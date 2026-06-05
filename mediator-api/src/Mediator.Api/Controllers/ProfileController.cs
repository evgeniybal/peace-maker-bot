using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/profile"), Authorize]
public class ProfileController : ControllerBase
{
    private readonly AppDbContext _db;

    public ProfileController(AppDbContext db) => _db = db;

    private Guid UserId => Guid.Parse(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    // Projections everywhere in this controller: User now carries the avatar
    // blob, and FindAsync would drag it across the wire on every profile read.
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var user = await _db.Users
            .Where(u => u.Id == UserId)
            .Select(u => new { u.Name, u.Gender })
            .FirstOrDefaultAsync();
        if (user is null) return NotFound();
        return Ok(user);
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateProfileRequest req)
    {
        var name = req.Name?.Trim();
        var updated = await _db.Users
            .Where(u => u.Id == UserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Name, name)
                .SetProperty(u => u.Gender, req.Gender));
        if (updated == 0) return NotFound();
        return Ok(new { Name = name, Gender = req.Gender });
    }

    [HttpPost("avatar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile file)
    {
        byte[] bytes;
        try
        {
            await using var stream = file.OpenReadStream();
            bytes = await AvatarProcessor.ProcessAsync(
                stream, file.ContentType, file.Length);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }

        var updated = await _db.Users
            .Where(u => u.Id == UserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.AvatarBytes, bytes)
                .SetProperty(u => u.AvatarContentType, "image/webp"));
        if (updated == 0) return NotFound();
        return Ok(new { uploaded = true });
    }

    [HttpDelete("avatar")]
    public async Task<IActionResult> DeleteAvatar()
    {
        var updated = await _db.Users
            .Where(u => u.Id == UserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.AvatarBytes, (byte[]?)null)
                .SetProperty(u => u.AvatarContentType, (string?)null));
        if (updated == 0) return NotFound();
        return NoContent();
    }

    // Avatars are private to the pair: only the owner and their ACTIVE
    // contacts may load one. Missing access and missing avatar are both
    // 404 — existence is not revealed. Single round-trip: the ACL is part
    // of the projection query.
    [HttpGet("/api/users/{id:guid}/avatar")]
    public async Task<IActionResult> GetAvatar(Guid id)
    {
        var avatar = await _db.Users
            .Where(u => u.Id == id &&
                (id == UserId || _db.Contacts.Any(c =>
                    c.Status == ContactStatus.Active &&
                    ((c.UserAId == UserId && c.UserBId == id) ||
                     (c.UserAId == id && c.UserBId == UserId)))))
            .Select(u => new { u.AvatarBytes, u.AvatarContentType })
            .FirstOrDefaultAsync();

        if (avatar?.AvatarBytes is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(avatar.AvatarBytes, avatar.AvatarContentType ?? "image/webp");
    }
}

public record UpdateProfileRequest(
    [MaxLength(100)] string? Name,
    string? Gender
);
