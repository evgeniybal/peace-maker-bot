using Mediator.Api.Services;

namespace Mediator.Api.Tests;

public class JwtServiceTests
{
    private static JwtService MakeSut() =>
        new("super-secret-key-at-least-32-chars!!", "mediator-api", "mediator-web", 60);

    [Fact]
    public void Issue_ReturnsNonEmptyToken()
    {
        var token = MakeSut().IssueAccessToken(Guid.NewGuid());
        Assert.NotEmpty(token);
    }

    [Fact]
    public void Validate_ValidToken_ReturnsUserId()
    {
        var sut = MakeSut();
        var userId = Guid.NewGuid();
        var token = sut.IssueAccessToken(userId);
        var result = sut.ValidateAccessToken(token);
        Assert.Equal(userId, result);
    }

    [Fact]
    public void Validate_InvalidToken_ReturnsNull()
    {
        var sut = MakeSut();
        Assert.Null(sut.ValidateAccessToken("not-a-token"));
    }

    [Fact]
    public void Issue_WithIsAdmin_ContainsAdminRoleClaim()
    {
        var sut = MakeSut();
        var token = sut.IssueAccessToken(Guid.NewGuid(), isAdmin: true);
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var parsed = handler.ReadJwtToken(token);
        Assert.Contains(parsed.Claims, c => c.Type == "role" && c.Value == "admin");
    }

    [Fact]
    public void Issue_WithoutIsAdmin_DoesNotContainRoleClaim()
    {
        var sut = MakeSut();
        var token = sut.IssueAccessToken(Guid.NewGuid(), isAdmin: false);
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var parsed = handler.ReadJwtToken(token);
        Assert.DoesNotContain(parsed.Claims, c => c.Type == "role" && c.Value == "admin");
    }
}
