using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace Telegram_bot.Services;

/// <summary>
/// Фоновый сервис long-polling: опрашивает Telegram и передаёт апдейты в BotUpdateHandler.
/// </summary>
public class TelegramBotPollingService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramBotPollingService> _logger;

    public TelegramBotPollingService(
        ITelegramBotClient botClient,
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramBotPollingService> logger)
    {
        _botClient = botClient;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Telegram long-polling service started");

        var offset = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Простое long-polling получение апдейтов
                Update[] updates = await _botClient.GetUpdates(offset, timeout: 30, cancellationToken: stoppingToken);

                foreach (var update in updates)
                {
                    offset = update.Id + 1;
                    using var scope = _scopeFactory.CreateScope();
                    var handler = scope.ServiceProvider.GetRequiredService<BotUpdateHandler>();
                    await handler.HandleUpdateAsync(update);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при получении апдейтов Telegram");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        _logger.LogInformation("Telegram long-polling service stopped");
    }
}


