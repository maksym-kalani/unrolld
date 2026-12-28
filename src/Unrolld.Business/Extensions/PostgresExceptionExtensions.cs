using Npgsql;

namespace Unrolld.Business.Extensions;

internal static class PostgresExceptionExtensions
{
    extension(Exception exception)
    {
        public bool IsPostgresDeadlock() => exception.GetBaseException() is
            PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected };
    }
}
