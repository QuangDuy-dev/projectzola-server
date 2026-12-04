namespace MySocialApp.Application.Options;

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "MySocialApp";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    // Optional HTTP API / Webhook fallbacks for cloud hosts (like Railway Free) that block outbound SMTP ports 25/465/587
    public string BrevoApiKey { get; set; } = string.Empty;
    public string WebhookUrl { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;

    public bool UseWebhook =>
        !string.IsNullOrWhiteSpace(WebhookUrl);

    public bool UseBrevoApi =>
        !string.IsNullOrWhiteSpace(BrevoApiKey) &&
        !string.IsNullOrWhiteSpace(SenderEmail);

    public bool IsConfigured =>
        UseWebhook ||
        UseBrevoApi ||
        (!string.IsNullOrWhiteSpace(Host) &&
         !string.IsNullOrWhiteSpace(SenderEmail) &&
         !string.IsNullOrWhiteSpace(Username) &&
         !string.IsNullOrWhiteSpace(Password));
}
