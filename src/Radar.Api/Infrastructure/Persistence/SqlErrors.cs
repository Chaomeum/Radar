using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>Recognizes SQL Server errors the code reacts to.</summary>
public static class SqlErrors
{
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int UniqueConstraintViolation = 2627;

    /// <summary>Whether the update failed because a unique index or constraint already had the value (a concurrent insert).</summary>
    public static bool IsUniqueViolation(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: DuplicateKeyInUniqueIndex or UniqueConstraintViolation })
            {
                return true;
            }
        }

        return false;
    }
}
