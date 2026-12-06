using JobPulse.Api.Services;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Workers;

public class WorkerOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 120;
    public int MaxAiCallsPerRun { get; set; } = 5;
}

public class JobIngestionWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerOptions _options;
    private readonly ILogger<JobIngestionWorker> _logger;

    public JobIngestionWorker(IServiceScopeFactory scopeFactory, IOptions<WorkerOptions> options, ILogger<JobIngestionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
        _logger.LogInformation("Interval: {Interval}, MaxAICalls: {MaxAiCalls}", _options.IntervalMinutes, _options.MaxAiCallsPerRun);
    }
    
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.IntervalMinutes)));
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
            await ingestion.IngestJobSourcesAsync(stoppingToken);
            var classificationService = scope.ServiceProvider.GetRequiredService<JobClassificationService>();
            await classificationService.ClassifyPendingAsync(_options.MaxAiCallsPerRun, stoppingToken);
            var notificationService = scope.ServiceProvider.GetRequiredService<JobNotificationService>();
            await notificationService.NotifyAsync(stoppingToken);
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