using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<Session> CreateSessionAsync();
    Task<Participant?> GetParticipantByTokenAsync(Guid token);
    Task SetDisplayNameAsync(Guid token, string name);
    Task SaveCoachingDialogAsync(Guid token, string encryptedDialog);
    Task<bool> SetReadyAsync(Guid token);
    Task<Session> GetSessionWithParticipantsAsync(Guid sessionId);
    Task SaveReportsAsync(Guid sessionId, string encReportA, string encReportB,
        string encShared, string commonThemesJson);
    Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId);
}
