using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Importer.Interfaces;

using JasperFx.Events.Documents;

using Spectre.Console;

using ApiUser = Beatport2Rss.Api.Domain.Users.User;

namespace Beatport2Rss.Importer;

internal interface IApplication
{
    Task RunAsync(string[] args, CancellationToken cancellationToken = default);
}

internal sealed class Application(
    IQueryable<ApiUser> apiUsers,
    IEnumerable<IImporter> importers) :
    IApplication
{
    public async Task RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        var context = ReadInput();

        await EnsureUserExistsAsync(context.DestinationUserId, cancellationToken);

        foreach (var importer in importers.OrderBy(importer => importer.ImportGroup))
        {
            await importer.ImportAsync(context, cancellationToken);
        }
    }

    private static ImportContext ReadInput() =>
        new()
        {
            LegacyDatabaseConnectionString = AnsiConsole.Ask<string>("Legacy database connection string:"),
            SourceUserId = AnsiConsole.Ask<Guid>("Source user id:"),
            DestinationUserId = UserId.Create(AnsiConsole.Ask<Guid>("Destination user id:")),
        };

    private async Task EnsureUserExistsAsync(UserId destinationUserId, CancellationToken cancellationToken)
    {
        if (!await apiUsers.AnyAsync(user => user.Id == destinationUserId, cancellationToken))
        {
            throw new InvalidOperationException($"Destination user '{destinationUserId}' does not exist.");
        }
    }
}