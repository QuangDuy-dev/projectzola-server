using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySocialApp.Application.Interfaces;
using MySocialApp.Application.Options;

namespace MySocialApp.Infrastructure.Services;

public class SmtpEmailService : IEmailService
{
    private static readonly HttpClient WebhookHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private static readonly HttpClient BrevoHttpClient = new()
    {
        BaseAddress = new Uri("https://api.brevo.com/"),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private readonly SmtpOptions _options;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IOptions<SmtpOptions> options, ILogger<SmtpEmailService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<bool> SendEmailAsync(string toEmail, string subject, string htmlBody, string? plainTextForLog = null)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning(
                "[DEV EMAIL FALLBACK] SMTP not configured. To: {ToEmail} | Subject: {Subject} | Content: {Content}",
                toEmail,
                subject,
                plainTextForLog ?? htmlBody);
            return false;
        }

        if (_options.UseWebhook)
        {
            return await SendViaWebhookAsync(toEmail, subject, htmlBody);
        }

        if (_options.UseBrevoApi)
        {
            return await SendViaBrevoApiAsync(toEmail, subject, htmlBody);
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_options.SenderEmail, _options.SenderName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true
        };
        message.To.Add(new MailAddress(toEmail));

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(_options.Username, _options.Password),
            Timeout = 10000
        };

        await client.SendMailAsync(message);
        _logger.LogInformation("Email sent via SMTP to {ToEmail} with subject '{Subject}'.", toEmail, subject);
        return true;
    }

    private async Task<bool> SendViaWebhookAsync(string toEmail, string subject, string htmlBody)
    {
        var payload = new
        {
            secret = _options.WebhookSecret?.Trim() ?? string.Empty,
            to = toEmail.Trim(),
            subject,
            html = htmlBody,
            senderName = string.IsNullOrWhiteSpace(_options.SenderName) ? "MySocialApp" : _options.SenderName.Trim()
        };

        using var response = await WebhookHttpClient.PostAsJsonAsync(_options.WebhookUrl.Trim(), payload);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode || body.Contains("\"ok\":false", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(
                "Email webhook failed ({StatusCode}) sending email to {ToEmail}: {Body}",
                (int)response.StatusCode,
                toEmail,
                body);
            throw new InvalidOperationException($"Failed to send email via webhook ({(int)response.StatusCode}).");
        }

        _logger.LogInformation("Email sent via HTTP webhook to {ToEmail} with subject '{Subject}'.", toEmail, subject);
        return true;
    }

    private async Task<bool> SendViaBrevoApiAsync(string toEmail, string subject, string htmlBody)
    {
        var payload = new
        {
            sender = new
            {
                email = _options.SenderEmail.Trim(),
                name = string.IsNullOrWhiteSpace(_options.SenderName) ? "MySocialApp" : _options.SenderName.Trim()
            },
            to = new[]
            {
                new { email = toEmail.Trim() }
            },
            subject,
            htmlContent = htmlBody
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "v3/smtp/email")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.TryAddWithoutValidation("api-key", _options.BrevoApiKey.Trim());
        request.Headers.TryAddWithoutValidation("accept", "application/json");

        using var response = await BrevoHttpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            _logger.LogError(
                "Brevo HTTP API failed ({StatusCode}) sending email to {ToEmail}: {Body}",
                (int)response.StatusCode,
                toEmail,
                body);
            throw new InvalidOperationException($"Failed to send email via Brevo API ({(int)response.StatusCode}).");
        }

        _logger.LogInformation("Email sent via Brevo HTTP API to {ToEmail} with subject '{Subject}'.", toEmail, subject);
        return true;
    }
}
