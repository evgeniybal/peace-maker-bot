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
}
