using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<Session> CreateSessionAsync();
    Task<Session> CreateSessionForRelationshipAsync(Guid relationshipId, Guid userAId, Guid userBId, int roundNumber);
    Task<Participant?> GetParticipantByTokenAsync(Guid token);
    Task<bool> SetDisplayNameAsync(Guid token, string name);
    Task SaveCoachingDialogAsync(Guid token, string encryptedDialog, bool coachingComplete = false);
    Task<bool> SetReadyAsync(Guid token);
    Task<Session> GetSessionWithParticipantsAsync(Guid sessionId);
    Task SaveReportsAsync(Guid sessionId, Guid tokenA, string encReportA, Guid tokenB, string encReportB,
        string encShared, string commonThemesJson);
    Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId);
    Task MarkFailedAsync(Guid sessionId);
    Task<bool> ResetForRetryAsync(Guid sessionId);

    // Joint session
    Task<bool> EnterJointSessionAsync(Guid token);
    Task<JointMessage> SaveJointMessageAsync(Guid sessionId, Guid? senderToken, string content);
    Task<List<JointMessage>> GetJointMessagesAsync(Guid sessionId);
    Task SaveAgreementAsync(Guid sessionId, string text, string type);
    Task<Agreement?> GetAgreementAsync(Guid sessionId);
}
