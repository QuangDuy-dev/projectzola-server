using MySocialApp.Application.Interfaces;

namespace MySocialApp.Api.Services;

/// <summary>
/// Warms up the local Ollama chatbot model shortly after startup so the first user message avoids cold-start latency.
/// </summary>
public class ChatbotWarmupHostedService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ChatbotWarmupHostedService> _logger;

    public ChatbotWarmupHostedService(
        IServiceProvider serviceProvider,
        ILogger<ChatbotWarmupHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);

            using var scope = _serviceProvider.CreateScope();
            var chatbotService = scope.ServiceProvider.GetService<IChatbotService>();
            if (chatbotService == null) return;

            var healthy = await chatbotService.CheckHealthAsync(stoppingToken);
            if (!healthy) return;

            // Send a tiny warmup ping so Ollama keeps the model loaded in memory
            await chatbotService.ChatAsync(Guid.Empty, "Xin chào", stoppingToken);
            await chatbotService.ClearSessionAsync(Guid.Empty);
            _logger.LogInformation("Chatbot model warmup completed successfully.");
        }
        catch (OperationCanceledException)
        {
            // Ignore shutdown cancellation
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Chatbot warmup skipped (AI service unavailable or busy).");
        }
    }
}
