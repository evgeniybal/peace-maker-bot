namespace Mediator.Api.Services;

public interface IJwtService
{
    string IssueAccessToken(Guid userId, bool isAdmin = false);
    Guid? ValidateAccessToken(string token);
    string IssueRefreshToken();
    string HashToken(string token);
}
