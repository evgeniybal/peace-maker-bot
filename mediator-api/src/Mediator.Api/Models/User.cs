namespace Mediator.Api.Models;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EmailHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
