namespace Mediator.Api.Models;

public enum SessionStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed }

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public SessionStatus Status { get; set; } = SessionStatus.Waiting;
    public int RoundNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? RelationshipId { get; set; }
    public Relationship? Relationship { get; set; }
    public ICollection<Participant> Participants { get; set; } = new List<Participant>();
    public SharedOutput? SharedOutput { get; set; }
}
