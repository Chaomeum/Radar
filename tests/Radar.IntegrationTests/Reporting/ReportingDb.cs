using Microsoft.Data.SqlClient;

namespace Radar.IntegrationTests.Reporting;

/// <summary>Raw SQL against the database of the fixture, as Power BI would read it.</summary>
public static class ReportingDb
{
    /// <summary>Runs a query and returns every row as an array of values (DBNull becomes null).</summary>
    public static async Task<List<object?[]>> QueryAsync(string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        return await ReadAsync(connection, sql, parameters);
    }

    /// <summary>Runs a query on an open connection.</summary>
    public static async Task<List<object?[]>> ReadAsync(SqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object?[]>();
        while (await reader.ReadAsync())
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = await reader.IsDBNullAsync(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }
}
