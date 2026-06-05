using System.Text;
using System.Text.Json;

namespace Mediator.Api.Services;

public class AiGatewayService : IAiGatewayService
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private static readonly JsonSerializerOptions _opts = new() { PropertyNameCaseInsensitive = true };

    public AiGatewayService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _baseUrl = config["AiService:BaseUrl"]
            ?? throw new InvalidOperationException("AiService:BaseUrl is not configured.");
        if (string.IsNullOrWhiteSpace(_baseUrl))
            throw new InvalidOperationException("AiService:BaseUrl is not configured.");
    }

    public async Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog,
        string wikiContext = "", string historyContext = "", string gender = "")
    {
        var body = JsonSerializer.Serialize(new
        {
            display_name = displayName,
            dialog,
            wiki_context = wikiContext,
            history_context = historyContext,
            gender,
        });
        var res = await _http.PostAsync($"{_baseUrl}/coach/message",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<CoachResponse>(await res.Content.ReadAsStringAsync(), _opts)!;
    }

    public async Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB,
        string nameA, string nameB)
    {
        var body = JsonSerializer.Serialize(new
        {
            dialog_a = dialogA,
            dialog_b = dialogB,
            name_a = nameA,
            name_b = nameB
        });
        var res = await _http.PostAsync($"{_baseUrl}/synthesize",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<SynthesisResult>(await res.Content.ReadAsStringAsync(), _opts)!;
    }

    public async Task<string> GetJointMediatorResponseAsync(
        List<object> dialogA, List<object> dialogB,
        string sharedReport, List<object> jointHistory,
        string nameA, string nameB,
        string genderA = "", string genderB = "")
    {
        var body = JsonSerializer.Serialize(new
        {
            dialog_a = dialogA,
            dialog_b = dialogB,
            shared_report = sharedReport,
            joint_history = jointHistory,
            name_a = nameA,
            name_b = nameB,
            gender_a = genderA,
            gender_b = genderB,
        });
        var res = await _http.PostAsync($"{_baseUrl}/joint/message",
            new StringContent(body, Encoding.UTF8, "application/json"));
        if (!res.IsSuccessStatusCode) return "";
        var result = JsonSerializer.Deserialize<JointMediatorResult>(
            await res.Content.ReadAsStringAsync(), _opts);
        var response = result?.Response ?? "";
        return response == "SILENT" ? "" : response;
    }

    public async Task<string> GenerateSessionClosingAsync(
        List<object> dialogA, List<object> dialogB,
        string sharedReport, List<object> jointHistory,
        string nameA, string nameB,
        string genderA = "", string genderB = "")
    {
        var body = JsonSerializer.Serialize(new
        {
            dialog_a = dialogA,
            dialog_b = dialogB,
            shared_report = sharedReport,
            joint_history = jointHistory,
            name_a = nameA,
            name_b = nameB,
            gender_a = genderA,
            gender_b = genderB,
        });
        var res = await _http.PostAsync($"{_baseUrl}/joint/closing",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var result = JsonSerializer.Deserialize<SessionClosingResult>(
            await res.Content.ReadAsStringAsync(), _opts);
        return result?.Closing ?? "";
    }

    public async Task<WikiContextResult> GetWikiContextAsync(Guid userId, Guid? contactId, string sessionSlug)
    {
        var body = JsonSerializer.Serialize(new
        {
            user_id = userId.ToString(),
            contact_id = contactId?.ToString() ?? "",
            session_slug = sessionSlug,
        });
        var res = await _http.PostAsync($"{_baseUrl}/wiki/context",
            new StringContent(body, Encoding.UTF8, "application/json"));
        if (!res.IsSuccessStatusCode)
            return new WikiContextResult(string.Empty, string.Empty);
        return JsonSerializer.Deserialize<WikiContextResult>(
            await res.Content.ReadAsStringAsync(), _opts)
            ?? new WikiContextResult(string.Empty, string.Empty);
    }

    public async Task<string> GetSessionSummaryAsync(Guid contactId, string sessionSlug, string topic,
        string nameA, string nameB, string genderA, string genderB,
        IReadOnlyList<(int RoundNumber, string SharedReport, string? Closing)> rounds)
    {
        var body = JsonSerializer.Serialize(new
        {
            contact_id = contactId.ToString(),
            session_slug = sessionSlug,
            session_topic = topic,
            name_a = nameA,
            name_b = nameB,
            gender_a = genderA,
            gender_b = genderB,
            rounds = rounds.Select(r => new
            {
                round_number = r.RoundNumber,
                shared_report = r.SharedReport,
                closing = r.Closing ?? "",
            }),
        });
        var res = await _http.PostAsync($"{_baseUrl}/session/summary",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        var result = JsonSerializer.Deserialize<SessionSummaryResult>(
            await res.Content.ReadAsStringAsync(), _opts);
        return result?.Summary ?? "";
    }

    public async Task UpdateSessionWikiAsync(Guid contactId, string sessionSlug, string sessionTopic,
        int roundNumber,
        IEnumerable<(Guid UserId, string DisplayName, string PersonalSummary)> participants,
        string sharedReport, string nameA, string nameB)
    {
        var body = JsonSerializer.Serialize(new
        {
            contact_id = contactId.ToString(),
            session_slug = sessionSlug,
            session_topic = sessionTopic,
            round_number = roundNumber,
            participants = participants.Select(p => new
            {
                user_id = p.UserId.ToString(),
                display_name = p.DisplayName,
                personal_summary = p.PersonalSummary,
            }),
            shared_report = sharedReport,
            name_a = nameA,
            name_b = nameB,
        });
        var res = await _http.PostAsync($"{_baseUrl}/wiki/update-session",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
    }
}
