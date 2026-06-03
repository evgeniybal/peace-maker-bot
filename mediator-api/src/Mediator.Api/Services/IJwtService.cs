namespace Mediator.Api.Services;

public interface IJwtService
{
    string IssueAccessToken(Guid userId);
    Guid? ValidateAccessToken(string token);
    string IssueRefreshToken();
    string HashToken(string token);
}
