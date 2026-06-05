namespace Mediator.Api.Models;

public class SharedOutput
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoundId { get; set; }
    public string SharedReportEncrypted { get; set; } = string.Empty;
    public string CommonThemesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Round Round { get; set; } = null!;
}
