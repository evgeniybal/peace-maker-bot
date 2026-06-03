using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Data;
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
}

public record UpdateProfileRequest(
    [MaxLength(100)] string? Name,
    string? Gender
);
