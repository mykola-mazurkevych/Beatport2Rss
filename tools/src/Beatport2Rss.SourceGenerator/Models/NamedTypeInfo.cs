using System.Collections.Immutable;

using Microsoft.CodeAnalysis;

namespace Beatport2Rss.SourceGenerator.Models;

internal sealed record NamedTypeInfo(
    string Name,
    string Namespace,
    string FullyQualifiedName,
    bool IsGenericType,
    EquatableArray<NamedTypeInfo> TypeArguments)
{
    public static NamedTypeInfo Create(INamedTypeSymbol symbol) =>
        new(
            symbol.Name,
            symbol.ContainingNamespace.ToString(),
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.IsGenericType,
            new EquatableArray<NamedTypeInfo>(
                symbol.TypeArguments.OfType<INamedTypeSymbol>().Select(Create).ToImmutableArray()));

    public string GenerateName(HashSet<string> namespaces)
    {
        namespaces.Add(Namespace);
        return IsGenericType
            ? Name + '<' + string.Join(", ", TypeArguments.Select(type => type.GenerateName(namespaces))) + '>'
            : Name;
    }
}
