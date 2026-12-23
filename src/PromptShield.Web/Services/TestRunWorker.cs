using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Data;
using PromptShield.Web.Models;

namespace PromptShield.Web.Services;

/// <summary>
/// Single background worker. It restores queued/interrupted runs on startup
/// and executes one run at a time.
/// </summary>
public class TestRunWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITestRunQueue _queue;
    private readonly ITestRunCancellationRegistry _cancellations;
    private readonly ILogger<TestRunWorker> _logger;

    public TestRunWorker(
        IServiceScopeFactory scopeFactory,
        ITestRunQueue queue,
        ITestRunCancellationRegistry cancellations,
        ILogger<TestRunWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _queue = queue;
        _cancellations = cancellations;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RestorePendingRunsAsync(stoppingToken);

        await foreach (var runId in _queue.ReadAllAsync(stoppingToken))
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var run = await db.TestRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, stoppingToken);
            if (run is null || run.Status != RunStatus.Queued)
            {
                continue;
            }

            var token = _cancellations.Register(runId);
            try
            {
                var execution = scope.ServiceProvider.GetRequiredService<ITestExecutionService>();
                await execution.ExecuteAsync(runId, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                _logger.LogInformation("Run {RunId} stopped by cancel request.", runId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled worker error for run {RunId}.", runId);
            }
            finally
            {
                _cancellations.Release(runId);
            }
        }
    }

    private async Task RestorePendingRunsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var interrupted = await db.TestRuns
            .Where(r => r.Status == RunStatus.Running)
            .ToListAsync(cancellationToken);
        foreach (var run in interrupted)
        {
            run.Status = RunStatus.Queued;
        }

        if (interrupted.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Requeued {Count} interrupted run(s).", interrupted.Count);
        }

        var queued = await db.TestRuns
            .Where(r => r.Status == RunStatus.Queued)
            .OrderBy(r => r.Id)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        foreach (var runId in queued)
        {
            await _queue.EnqueueAsync(runId, cancellationToken);
        }

        if (queued.Count > 0)
        {
            _logger.LogInformation("Enqueued {Count} pending run(s).", queued.Count);
        }
    }
}
