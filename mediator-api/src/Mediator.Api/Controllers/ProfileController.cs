using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Data;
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

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        return Ok(new { user.Name, user.Gender });
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateProfileRequest req)
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        user.Name = req.Name?.Trim();
        user.Gender = req.Gender;
        await _db.SaveChangesAsync();
        return Ok(new { user.Name, user.Gender });
    }

    [HttpPost("avatar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile file)
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        try
        {
            await using var stream = file.OpenReadStream();
            user.AvatarBytes = await AvatarProcessor.ProcessAsync(
                stream, file.ContentType, file.Length);
            user.AvatarContentType = "image/webp";
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        await _db.SaveChangesAsync();
        return Ok(new { uploaded = true });
    }

    [HttpDelete("avatar")]
    public async Task<IActionResult> DeleteAvatar()
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        user.AvatarBytes = null;
        user.AvatarContentType = null;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // Avatars are private to the pair: only the owner and their contacts may
    // load one. Missing access and missing avatar are both 404 — existence
    // is not revealed.
    [HttpGet("/api/users/{id:guid}/avatar")]
    public async Task<IActionResult> GetAvatar(Guid id)
    {
        var allowed = id == UserId || await _db.Contacts.AnyAsync(c =>
            (c.UserAId == UserId && c.UserBId == id) ||
            (c.UserAId == id && c.UserBId == UserId));
        if (!allowed) return NotFound();

        var user = await _db.Users.FindAsync(id);
        if (user?.AvatarBytes is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(user.AvatarBytes, user.AvatarContentType ?? "image/webp");
    }
}

public record UpdateProfileRequest(
    [MaxLength(100)] string? Name,
    string? Gender
);
