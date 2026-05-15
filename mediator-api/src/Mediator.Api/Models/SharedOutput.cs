namespace Mediator.Api.Models;

public class SharedOutput
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public string SharedReportEncrypted { get; set; } = string.Empty;
    public string CommonThemesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Session Session { get; set; } = null!;
}
