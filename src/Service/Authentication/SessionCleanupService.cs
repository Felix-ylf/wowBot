using cn.felix.wowBot.Agent.Database;
using Microsoft.EntityFrameworkCore;
namespace cn.felix.wowBot.Service.Authentication;

public sealed class SessionCleanupService(IServiceScopeFactory scopes, ILogger<SessionCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<DatabaseAgent>();
                var cutoff = DateTime.UtcNow.AddDays(-7);
                await db.TAuthSession.Where(x => x.RefreshExpiresAtUtc < cutoff)
                    .ExecuteDeleteAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "清理过期登录会话失败，将于下次重试。"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
