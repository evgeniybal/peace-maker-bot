namespace Mediator.Api.Models;

public class Agreement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RoundId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string AgreementType { get; set; } = "agreed";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Round Round { get; set; } = null!;
}
