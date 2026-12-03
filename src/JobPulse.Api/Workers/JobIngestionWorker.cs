using JobPulse.Api.Services;

namespace JobPulse.Api.Workers;

public class JobIngestionWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<JobIngestionWorker> _logger;

    public JobIngestionWorker(IServiceScopeFactory scopeFactory, ILogger<JobIngestionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }
    
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }
    
    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var ingestion = scope.ServiceProvider.GetRequiredService<JobIngestionService>();
            await ingestion.IngestArbeitnowAsync(stoppingToken);
            var classificationService = scope.ServiceProvider.GetRequiredService<JobClassificationService>();
            await classificationService.ClassifyPendingAsync(ct:stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown when stoppingToken is canceled
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during scheduled job ingestion and classification");
        }
    }
}