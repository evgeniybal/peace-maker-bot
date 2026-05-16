namespace Mediator.Api.Models;

public class Agreement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string AgreementType { get; set; } = "agreed";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Session Session { get; set; } = null!;
}
