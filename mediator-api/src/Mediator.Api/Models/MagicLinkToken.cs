namespace Mediator.Api.Models;

public class MagicLinkToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserEmail { get; set; } = string.Empty;
    public Guid Token { get; set; } = Guid.NewGuid();
    public DateTime ExpiresAt { get; set; }
    public bool Used { get; set; } = false;
}
