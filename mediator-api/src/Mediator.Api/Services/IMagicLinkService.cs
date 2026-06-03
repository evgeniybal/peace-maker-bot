using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IMagicLinkService
{
    Task CreateAndSendAsync(string email);
    Task<User?> VerifyAsync(Guid token);
}
