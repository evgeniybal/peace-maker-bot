namespace Mediator.Api.Models;

public enum ContactStatus { Pending, Active }

// Permanent pair link between two users (like a banking-app contact).
// Never archived: re-inviting refreshes the pending row's token instead of
// creating litter, and an Active contact survives forever.
public class Contact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserAId { get; set; }          // initiator
    public User UserA { get; set; } = null!;
    public Guid? UserBId { get; set; }         // null until the invite is accepted
    public User? UserB { get; set; }
    public Guid InviteToken { get; set; } = Guid.NewGuid();
    public DateTime InviteExpiresAt { get; set; }
    public ContactStatus Status { get; set; } = ContactStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Session> Sessions { get; set; } = new List<Session>();
}
