using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IRelationshipService
{
    Task<Relationship> CreateInviteAsync(Guid initiatorId);
    Task<Relationship?> AcceptInviteAsync(Guid inviteToken, Guid partnerId);
    Task ArchiveAsync(Guid userId);
    Task<Relationship?> GetActiveAsync(Guid userId);
}
