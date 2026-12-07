#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities

using System.Data;

using Beatport2Rss.Importer.Extensions;

using Light.GuardClauses.FrameworkExtensions;

using Microsoft.Data.SqlClient;

namespace Beatport2Rss.Importer.Importers;

internal abstract class ImporterBase
{
    protected static readonly TimeSpan MonitorInterval = TimeSpan.FromSeconds(5);
    protected static readonly TimeSpan MonitorTimeout = TimeSpan.FromMinutes(5);

    protected static async Task<IReadOnlyCollection<TModel>> LoadLegacyDataAsync<TModel>(
        string connectionString,
        string commandText,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(connectionString);

        await using var command = new SqlCommand(commandText, connection);
        command.Parameters.Add(new SqlParameter("@userId", userId));

        await connection.OpenAsync(cancellationToken);
        await using var dataReader = await command.ExecuteReaderAsync(cancellationToken);

        using var dataTable = new DataTable();
        dataTable.Load(dataReader);

        var models = dataTable.ToModels<TModel>().AsReadOnlyList();

        return models;
    }
}