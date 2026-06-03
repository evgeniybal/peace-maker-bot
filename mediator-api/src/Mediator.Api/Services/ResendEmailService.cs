using System.Text;
using System.Text.Json;

namespace Mediator.Api.Services;

public class ResendEmailService : IEmailService
{
    private readonly HttpClient _http;
    private readonly string _fromAddress;

    public ResendEmailService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _fromAddress = config["Email:From"] ?? "noreply@example.com";
    }

    public async Task SendMagicLinkAsync(string toEmail, string magicLinkUrl)
    {
        var payload = new
        {
            from = _fromAddress,
            to = new[] { toEmail },
            subject = "Your sign-in link",
            html = $"<p>Click to sign in (link expires in 15 minutes):</p><p><a href=\"{magicLinkUrl}\">{magicLinkUrl}</a></p>"
        };
        var content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var response = await _http.PostAsync("https://api.resend.com/emails", content);
        response.EnsureSuccessStatusCode();
    }
}
