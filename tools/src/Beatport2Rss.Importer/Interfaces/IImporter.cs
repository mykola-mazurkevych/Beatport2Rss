namespace Beatport2Rss.Importer.Interfaces;

internal interface IImporter
{
    int ImportGroup { get; }

    Task ImportAsync(ImportContext context, CancellationToken cancellationToken = default);
}
