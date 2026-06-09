using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IMagicLinkService
{
    Task CreateAndSendAsync(string email, string? redirect = null);
    Task<(User? User, string? Email)> VerifyAsync(Guid token);
}
