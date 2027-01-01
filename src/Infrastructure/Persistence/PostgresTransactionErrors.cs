using Npgsql;

namespace Infrastructure.Persistence;

internal static class PostgresTransactionErrors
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
