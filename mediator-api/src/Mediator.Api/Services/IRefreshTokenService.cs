using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IRefreshTokenService
{
    Task<string> CreateAsync(Guid userId);
    Task<(User? user, string newToken)> ValidateAndRotateAsync(string rawToken);
    Task InvalidateAsync(string rawToken);
}
