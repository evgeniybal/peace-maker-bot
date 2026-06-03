namespace Mediator.Api.Models;

public class Participant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public Guid Token { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = string.Empty;
    public string? CoachingDialogEncrypted { get; set; }
    public string? PersonalReportEncrypted { get; set; }
    public bool IsReady { get; set; } = false;
    public bool CoachingComplete { get; set; } = false;
    public bool IsInJointSession { get; set; } = false;
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public Session Session { get; set; } = null!;
}
