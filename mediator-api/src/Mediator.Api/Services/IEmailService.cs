namespace Mediator.Api.Services;

public interface IEmailService
{
    Task SendMagicLinkAsync(string toEmail, string magicLinkUrl);
}
