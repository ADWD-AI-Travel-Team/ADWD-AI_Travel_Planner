using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Quartz;

namespace AITravelPlanner.Infrastructure.Graph1;

[DisallowConcurrentExecution]
public sealed class Graph1RecoveryJob(AppDbContext dbContext, ILogger<Graph1RecoveryJob> logger) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
        => await RecoverAsync(cancellationToken);

    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        var expiredWorkers = await dbContext.Database.ExecuteSqlRawAsync(
            """
            UPDATE agent_runs
            SET status = 'failed',
                failure_code = CASE
                    WHEN worker_started_at + interval '90 seconds' <= clock_timestamp()
                    THEN 'candidate-time-limit'
                    ELSE 'worker-interrupted'
                END
            WHERE status = 'collecting_candidates'
              AND worker_lease_id IS NOT NULL
              AND worker_lease_expires_at <= clock_timestamp()
            """, cancellationToken);
        if (expiredWorkers > 0)
            logger.LogWarning("Marked {Count} expired Graph 1 worker leases as failed.", expiredWorkers);

        var tracking = await dbContext.Database
            .SqlQueryRaw<string>("SELECT current_setting('track_commit_timestamp') AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!string.Equals(tracking, "on", StringComparison.Ordinal))
        {
            logger.LogError("Graph 1 dispatch recovery requires PostgreSQL track_commit_timestamp=on.");
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                UPDATE agent_runs
                SET status = 'failed', failure_code = 'worker-interrupted'
                WHERE status = 'collecting_candidates' AND worker_lease_id IS NULL
                """, cancellationToken);
            return;
        }

        var expiredDispatches = await dbContext.Database.ExecuteSqlRawAsync(
            """
            UPDATE agent_runs AS run
            SET status = 'failed',
                failure_code = CASE
                    WHEN pg_xact_commit_timestamp(intent.xmin) IS NULL THEN 'worker-interrupted'
                    ELSE 'candidate-dispatch-timeout'
                END
            FROM graph1_dispatch_intents AS intent
            WHERE run.run_id = intent.run_id
              AND run.status = 'collecting_candidates'
              AND run.worker_lease_id IS NULL
              AND (pg_xact_commit_timestamp(intent.xmin) IS NULL
                   OR pg_xact_commit_timestamp(intent.xmin) <= clock_timestamp() - interval '5 minutes')
            """, cancellationToken);
        if (expiredDispatches > 0)
            logger.LogWarning("Marked {Count} expired Graph 1 dispatches as failed.", expiredDispatches);
    }
}
