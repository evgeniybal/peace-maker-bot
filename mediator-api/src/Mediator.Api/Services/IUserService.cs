using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IUserService
{
    Task<User> FindOrCreateAsync(string email);
    Task<User?> FindByIdAsync(Guid id);
}
