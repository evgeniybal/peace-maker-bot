using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<(Session Session, Round Round)> CreateSessionAsync(Guid contactId, Guid userId, string topic);
    Task<Round> CreateNextRoundAsync(Guid sessionId, Guid userId);
    Task ResolveAsync(Guid sessionId, Guid userId);
    Task<Session?> GetSessionForUserAsync(Guid sessionId, Guid userId);
}
