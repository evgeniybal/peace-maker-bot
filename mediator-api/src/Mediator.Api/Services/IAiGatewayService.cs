using System.Text.Json.Serialization;

namespace Mediator.Api.Services;

public record CoachResponse(
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("is_complete")] bool IsComplete);

public record SynthesisResult(
    [property: JsonPropertyName("report_a")] string ReportA,
    [property: JsonPropertyName("report_b")] string ReportB,
    [property: JsonPropertyName("shared_report")] string SharedReport,
    [property: JsonPropertyName("common_themes_json")] string CommonThemesJson);

public interface IAiGatewayService
{
    Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog);
    Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB);
}
