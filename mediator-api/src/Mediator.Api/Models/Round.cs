namespace Mediator.Api.Models;

public enum RoundStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed, Declined }

public class Round
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public RoundStatus Status { get; set; } = RoundStatus.Waiting;
    // Per-session numbering, starts at 1. Anonymous one-off rounds keep 1.
    public int RoundNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Nullable: anonymous one-off rounds have no Session/Contact.
    public Guid? SessionId { get; set; }
    public Session? Session { get; set; }
    public ICollection<Participant> Participants { get; set; } = new List<Participant>();
    public SharedOutput? SharedOutput { get; set; }
}
