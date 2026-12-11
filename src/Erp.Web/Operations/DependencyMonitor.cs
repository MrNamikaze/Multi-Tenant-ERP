using System.Diagnostics.Metrics;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Erp.Web.Operations;

public sealed class DependencyMonitor(HealthCheckService checks, ILogger<DependencyMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var meter = new Meter(DashboardCache.MeterName);
        var health = meter.CreateGauge<int>("erp.dependency.up");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var report = await checks.CheckHealthAsync(stoppingToken);
                foreach (var entry in report.Entries)
                    health.Record(entry.Value.Status == HealthStatus.Healthy ? 1 : 0,
                        new KeyValuePair<string, object?>("dependency", entry.Key));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError("Dependency monitoring stopped ({ErrorType}).", ex.GetType().Name);
            throw;
        }
    }
}
