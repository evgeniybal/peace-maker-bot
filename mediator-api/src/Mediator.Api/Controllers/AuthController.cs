using System.ComponentModel.DataAnnotations;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IMagicLinkService _magicLinks;
    private readonly IJwtService _jwt;
    private readonly IRefreshTokenService _refreshTokens;

    public AuthController(IMagicLinkService magicLinks, IJwtService jwt,
        IRefreshTokenService refreshTokens)
    {
        _magicLinks = magicLinks; _jwt = jwt; _refreshTokens = refreshTokens;
    }

    [HttpPost("magic-link")]
    public async Task<IActionResult> RequestMagicLink([FromBody] MagicLinkRequest req)
    {
        try
        {
            await _magicLinks.CreateAndSendAsync(req.Email, req.Redirect);
            return Ok(new { message = "Check your email for a sign-in link." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = "Failed to send email. Please try again later.", detail = ex.Message });
        }
    }

    [HttpGet("magic")]
    public async Task<IActionResult> VerifyMagicLink([FromQuery] Guid token)
    {
        var (user, _) = await _magicLinks.VerifyAsync(token);
        if (user is null) return BadRequest(new { error = "Invalid or expired link." });
        var accessToken = _jwt.IssueAccessToken(user.Id);
        var refreshRaw = await _refreshTokens.CreateAsync(user.Id);
        SetRefreshCookie(refreshRaw);
        return Ok(new { accessToken });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var cookie = Request.Cookies["refresh_token"];
        if (string.IsNullOrEmpty(cookie)) return Unauthorized();
        var (user, newRaw) = await _refreshTokens.ValidateAndRotateAsync(cookie);
        if (user is null) return Unauthorized();
        SetRefreshCookie(newRaw);
        return Ok(new { accessToken = _jwt.IssueAccessToken(user.Id) });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var cookie = Request.Cookies["refresh_token"];
        if (!string.IsNullOrEmpty(cookie))
            await _refreshTokens.InvalidateAsync(cookie);
        Response.Cookies.Delete("refresh_token");
        return NoContent();
    }

    private void SetRefreshCookie(string raw) =>
        Response.Cookies.Append("refresh_token", raw, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
        });
}

public record MagicLinkRequest([Required, EmailAddress] string Email, string? Redirect = null);
