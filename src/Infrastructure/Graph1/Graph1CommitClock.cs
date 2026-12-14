using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AITravelPlanner.Infrastructure.Graph1;

public sealed class Graph1CommitClock(TimeProvider timeProvider) : DbTransactionInterceptor
{
    private bool armed;
    private long? timestamp;

    public void Arm()
    {
        armed = true;
        timestamp = null;
    }

    public long TakeTimestamp()
    {
        var result = timestamp ?? throw new InvalidOperationException("The Graph 1 commit time was not observed.");
        armed = false;
        timestamp = null;
        return result;
    }

    public void Reset()
    {
        armed = false;
        timestamp = null;
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (armed)
            timestamp = timeProvider.GetTimestamp();
        return Task.CompletedTask;
    }
}
