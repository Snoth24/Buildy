using System.Net;
using System.Net.Mail;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.WebUtilities;

namespace Buildy.Modules.Identity.Infrastructure.Email;

public sealed class SmtpIdentityEmailSender(
    IConfiguration configuration,
    IHostEnvironment environment) : IIdentityEmailSender
{
    public async Task<Result> SendPasswordResetAsync(
        string email,
        string token,
        CancellationToken cancellationToken)
    {
        var smtp = configuration.GetSection("Identity:Email:Smtp");
        var host = smtp["Host"];
        var from = smtp["From"];
        var passwordResetUrl = configuration["Identity:Email:PasswordResetUrl"];
        var username = smtp["Username"];
        var smtpPassword = smtp["Password"];
        var enableSsl = bool.TryParse(smtp["EnableSsl"], out var configuredEnableSsl) && configuredEnableSsl;
        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(passwordResetUrl) ||
            !int.TryParse(smtp["Port"], out var port) ||
            port is < 1 or > 65535 ||
            !MailAddress.TryCreate(from, out _) ||
            !MailAddress.TryCreate(email, out _) ||
            (string.IsNullOrWhiteSpace(username) != string.IsNullOrWhiteSpace(smtpPassword)) ||
            !Uri.TryCreate(passwordResetUrl, UriKind.Absolute, out var resetUri) ||
            (!environment.IsDevelopment() &&
                (resetUri.Scheme != Uri.UriSchemeHttps || !enableSsl)))
        {
            return Result.Failure(new Error(
                "identity.email_not_configured",
                "Password recovery email delivery is not configured."));
        }

        var resetLink = QueryHelpers.AddQueryString(
            passwordResetUrl,
            "token",
            token);
        resetLink = QueryHelpers.AddQueryString(resetLink, "email", email);

        using var message = new MailMessage(from, email)
        {
            Subject = "Reset your Buildy password",
            Body = $"Use this link to reset your Buildy password. If you did not request this, ignore this email.\n\n{resetLink}",
            IsBodyHtml = false
        };
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false
        };
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, smtpPassword);
        }

        await client.SendMailAsync(message, cancellationToken);
        return Result.Success();
    }
}
