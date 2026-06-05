using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IContactService
{
    Task<Contact> CreateOrRefreshInviteAsync(Guid userId);
    Task<string?> GetInviteInfoAsync(Guid inviteToken);   // inviter name; throws invite_expired
    Task<Contact> AcceptInviteAsync(Guid inviteToken, Guid userId);
    Task<List<Contact>> ListContactsAsync(Guid userId);
    Task<Contact?> GetContactForUserAsync(Guid contactId, Guid userId);
}
