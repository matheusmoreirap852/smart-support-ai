using SmartSupport.Application.Jobs;

namespace SmartSupport.Api.Jobs;

/// <summary>
/// Roda as rotinas de vagas que estão pendentes. Confere ao subir e depois a cada <c>CheckIntervalMinutes</c>;
/// como a Container App pode ficar com zero réplicas, o workflow "job-alerts" acorda a API todo dia no horário.
/// </summary>
public sealed class JobAlertScheduler(IServiceScopeFactory scopes, JobAlertOptions options, ILogger<JobAlertScheduler> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); // deixa a API (e as migrations) subir primeiro
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.CheckIntervalMinutes)));
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<JobAlertService>().RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Falha ao rodar as rotinas de vagas.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
