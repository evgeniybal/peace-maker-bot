namespace Mediator.Api.Models;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EmailHash { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Gender { get; set; } // "male" | "female" | null
    public byte[]? AvatarBytes { get; set; }
    public string? AvatarContentType { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
