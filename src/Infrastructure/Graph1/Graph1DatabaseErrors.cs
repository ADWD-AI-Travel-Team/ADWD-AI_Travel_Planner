using Npgsql;

namespace AITravelPlanner.Infrastructure.Graph1;

internal static class Graph1DatabaseErrors
{
    public static bool IsRetryableTransactionConflict(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException
                {
                    SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                })
                return true;
        }

        return false;
    }
}
