using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Radar.IntegrationTests.Support;

/// <summary>Makes every query carrying the given EF Core tag fail before it reaches SQL Server, to simulate a failed lookup.</summary>
public sealed class FailingQueryInterceptor(string tag) : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command.CommandText.Contains($"-- {tag}", StringComparison.Ordinal)
            ? throw new InvalidOperationException($"Simulated failure of the query tagged '{tag}'.")
            : base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
