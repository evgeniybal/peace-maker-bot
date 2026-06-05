namespace Mediator.Api.Models;

public enum SessionStatus { Active, Resolved }

// A discussion topic between two contacts ("уборка", "отпуск").
// Contains 1..N rounds; several sessions per contact may be Active in parallel.
public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ContactId { get; set; }
    public Contact Contact { get; set; } = null!;
    public string Topic { get; set; } = string.Empty;
    // safe_filename(topic) stem, computed ONCE at creation (stable wiki key);
    // unique per contact — collisions get -2, -3 suffixes.
    public string TopicSlug { get; set; } = string.Empty;
    public SessionStatus Status { get; set; } = SessionStatus.Active;
    public string? ResolutionSummaryEncrypted { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Round> Rounds { get; set; } = new List<Round>();
}
