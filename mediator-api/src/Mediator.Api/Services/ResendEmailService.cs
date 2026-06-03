using System.Text;
using System.Text.Json;

namespace Mediator.Api.Services;

public class ResendEmailService : IEmailService
{
    private readonly HttpClient _http;
    private readonly string _fromAddress;
    private readonly ILogger<ResendEmailService> _logger;

    public ResendEmailService(HttpClient http, IConfiguration config, ILogger<ResendEmailService> logger)
    {
        _http = http;
        _logger = logger;
        _fromAddress = config["Email:From"] ?? "noreply@example.com";
    }

    public async Task SendMagicLinkAsync(string toEmail, string magicLinkUrl)
    {
        var payload = new
        {
            from = _fromAddress,
            to = new[] { toEmail },
            subject = "Ваша ссылка для входа в AI Mediator",
            html = $"<p>Нажмите для входа (ссылка действует 15 минут):</p><p><a href=\"{magicLinkUrl}\">{magicLinkUrl}</a></p>"
        };
        var content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var response = await _http.PostAsync("https://api.resend.com/emails", content);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            _logger.LogError("Resend API error {Status}: {Body}", (int)response.StatusCode, body);
            throw new InvalidOperationException($"Email delivery failed ({(int)response.StatusCode}): {body}");
        }
    }
}
