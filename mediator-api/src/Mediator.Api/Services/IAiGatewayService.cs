using System.Text.Json.Serialization;

namespace Mediator.Api.Services;

public record CoachResponse(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("is_complete")] bool IsComplete,
    [property: JsonPropertyName("nvc_json")] string? NvcJson = null,
    [property: JsonPropertyName("reasoning_content")] string? ReasoningContent = null);

public record SynthesisResult(
    [property: JsonPropertyName("report_a")] string ReportA,
    [property: JsonPropertyName("report_b")] string ReportB,
    [property: JsonPropertyName("shared_report")] string SharedReport,
    [property: JsonPropertyName("common_themes_json")] string CommonThemesJson);

public record JointMediatorResult(
    [property: JsonPropertyName("response")] string? Response);

public record SessionClosingResult(
    [property: JsonPropertyName("closing")] string? Closing);

public record WikiContextResult(
    [property: JsonPropertyName("wiki_context")] string WikiContext,
    [property: JsonPropertyName("history_context")] string HistoryContext);

public record SessionSummaryResult(
    [property: JsonPropertyName("summary")] string Summary);

public interface IAiGatewayService
{
    Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog,
        string wikiContext = "", string historyContext = "", string gender = "");
    Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB,
        string nameA, string nameB);
    Task<string> GetJointMediatorResponseAsync(
        List<object> dialogA, List<object> dialogB,
        string sharedReport, List<object> jointHistory,
        string nameA, string nameB,
        string genderA = "", string genderB = "");
    Task<string> GenerateSessionClosingAsync(
        List<object> dialogA, List<object> dialogB,
        string sharedReport, List<object> jointHistory,
        string nameA, string nameB,
        string genderA = "", string genderB = "");
    Task<WikiContextResult> GetWikiContextAsync(Guid userId, Guid? contactId, string sessionSlug);
    Task UpdateSessionWikiAsync(Guid contactId, string sessionSlug, string sessionTopic,
        int roundNumber,
        IEnumerable<(Guid UserId, string DisplayName, string PersonalSummary)> participants,
        string sharedReport, string nameA, string nameB);
    Task<string> GetSessionSummaryAsync(Guid contactId, string sessionSlug, string topic,
        string nameA, string nameB, string genderA, string genderB,
        IReadOnlyList<(int RoundNumber, string SharedReport, string? Closing)> rounds);
}
