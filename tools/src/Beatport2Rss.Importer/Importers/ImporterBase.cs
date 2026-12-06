#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities

using System.Data;
using System.Reflection;

using Beatport2Rss.Importer.Attributes;
using Beatport2Rss.Importer.Extensions;

using Microsoft.Data.SqlClient;

namespace Beatport2Rss.Importer.Importers;

internal abstract class ImporterBase
{
    protected static readonly TimeSpan MonitorInterval = TimeSpan.FromSeconds(5);
    protected static readonly TimeSpan MonitorTimeout = TimeSpan.FromMinutes(5);

    protected static async Task<IEnumerable<TModel>> LoadLegacyDataAsync<TModel>(
        string connectionString,
        SqlParameter[] parameters,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(connectionString);

        var commandText = BuildCommandText<TModel>(parameters);
        await using var command = new SqlCommand(commandText, connection);
        command.Parameters.AddRange(parameters);

        await connection.OpenAsync(cancellationToken);
        await using var dataReader = await command.ExecuteReaderAsync(cancellationToken);

        using var dataTable = new DataTable();
        dataTable.Load(dataReader);

        var models = dataTable.ToModels<TModel>();

        return models;
    }

    private static string BuildCommandText<TModel>(SqlParameter[] parameters)
    {
        var modelType = typeof(TModel);

        var columnNames = modelType
            .GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
            .Select(p => p.Name)
            .JoinStrings();

        var tableName =
            modelType.GetCustomAttribute<TableNameAttribute>()?.TableName ??
            throw new InvalidOperationException();

        var filter = parameters.Length == 0
            ? "1 = 1"
            : parameters
                .Select(p => $"{p.SourceColumn} = {p.ParameterName}")
                .JoinStrings(" AND ");


        var commandText = $"SELECT {columnNames} FROM {tableName} WHERE {filter}";

        return commandText;
    }
}