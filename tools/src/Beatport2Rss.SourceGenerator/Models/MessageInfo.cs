namespace Beatport2Rss.SourceGenerator.Models;

internal sealed record MessageInfo(
    string Name,
    string Namespace,
    EquatableArray<NamedTypeInfo> Interfaces);
