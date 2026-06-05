using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IRoundService
{
    Task<Round> CreateAnonymousRoundAsync();
    Task<Participant?> GetParticipantByTokenAsync(Guid token);
    Task<bool> SetDisplayNameAsync(Guid token, string name);
    Task SaveCoachingDialogAsync(Guid token, string encryptedDialog, bool coachingComplete = false);
    Task<bool> SetReadyAsync(Guid token);
    Task<Round> GetRoundWithParticipantsAsync(Guid roundId);
    Task SaveReportsAsync(Guid roundId, Guid tokenA, string encReportA, Guid tokenB, string encReportB,
        string encShared, string commonThemesJson);
    Task<SharedOutput?> GetSharedOutputAsync(Guid roundId);
    Task MarkFailedAsync(Guid roundId);
    Task<bool> ResetForRetryAsync(Guid roundId);

    Task<bool> DeclineAsync(Guid token);

    // Joint session
    Task<bool> EnterJointSessionAsync(Guid token);
    Task<JointMessage> SaveJointMessageAsync(Guid roundId, Guid? senderToken, string content);
    Task<List<JointMessage>> GetJointMessagesAsync(Guid roundId);
    Task SaveAgreementAsync(Guid roundId, string text, string type);
    Task<Agreement?> GetAgreementAsync(Guid roundId);
}
