namespace Mediator.Api.Services;

public record CoachResponse(string Message, bool IsComplete);
public record SynthesisResult(string ReportA, string ReportB,
    string SharedReport, string CommonThemesJson);

public interface IAiGatewayService
{
    Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog);
    Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB);
}
