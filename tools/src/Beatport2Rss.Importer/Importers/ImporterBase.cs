#pragma warning disable CA2100 // Review SQL queries for security vulnerabilities

using System.Data;

using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Importer.Extensions;

using FluentResults;

using Light.GuardClauses.FrameworkExtensions;

using Mediator;

using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

using Spectre.Console;

namespace Beatport2Rss.Importer.Importers;

internal abstract class ImporterBase(IServiceScopeFactory scopeFactory)
{
    private static readonly Style ErrorStyle = new(foreground: Color.Red);
    private static readonly Style WarningStyle = new(foreground: Color.Yellow);

    protected static void LogResult(IResultBase result)
    {
        switch (result)
        {
            case { IsSuccess: true }:
                break;
            case { IsConflict: true }:
                AnsiConsole.Console.WriteLine(result.Error.Message, WarningStyle);
                break;
            case { IsFailed: true }:
                AnsiConsole.Console.WriteLine(result.Error.Message, ErrorStyle);
                break;
        }
    }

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

    protected async Task<TResponse> SendAsync<TResponse>(
        ICommand<TResponse> command,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        return await mediator.Send(command, cancellationToken);
    }
}
