namespace Mediator.Api.Models;

public enum RelationshipStatus { Pending, Active, Archived }

public class Relationship
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InitiatorId { get; set; }
    public User Initiator { get; set; } = null!;
    public Guid? PartnerId { get; set; }
    public User? Partner { get; set; }
    public Guid InviteToken { get; set; } = Guid.NewGuid();
    public DateTime InviteExpiresAt { get; set; }
    public RelationshipStatus Status { get; set; } = RelationshipStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Session> Sessions { get; set; } = new List<Session>();
}
