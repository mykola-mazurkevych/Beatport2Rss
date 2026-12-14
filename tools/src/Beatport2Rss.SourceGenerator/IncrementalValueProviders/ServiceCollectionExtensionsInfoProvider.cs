using System.Collections.Immutable;

using Beatport2Rss.SourceGenerator.Models;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Beatport2Rss.SourceGenerator.IncrementalValueProviders;

internal static class ServiceCollectionExtensionsInfoProvider
{
    public static IncrementalValueProvider<EquatableArray<GenerationTargetInfo>> Provide(
        IncrementalGeneratorInitializationContext context) =>
        context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is ClassDeclarationSyntax
                {
                    AttributeLists.Count: > 0,
                    Identifier.ValueText: "ServiceCollectionExtensions",
                },
                transform: static (context, cancellationToken) => context.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)context.Node, cancellationToken))
            .Where(static symbol => symbol is not null)
            .Collect()
            .Select(static (symbols, cancellationToken) =>
            {
                var targets = ImmutableArray.CreateBuilder<GenerationTargetInfo>();
                HashSet<string> seenTargets = [];

                foreach (var symbol in symbols)
                {
                    if (symbol is null)
                    {
                        continue;
                    }

                    var features = symbol.GetAttributes()
                        .Select(attribute => GetFeature(attribute.AttributeClass?.ToDisplayString()))
                        .Where(feature => feature is not null)
                        .Select(feature => feature!.Value)
                        .ToImmutableHashSet();

                    var fullyQualifiedName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (features.Count == 0 || !seenTargets.Add(fullyQualifiedName))
                    {
                        continue;
                    }

                    var declarations = symbol.DeclaringSyntaxReferences
                        .Select(reference => reference.GetSyntax(cancellationToken))
                        .OfType<ClassDeclarationSyntax>()
                        .ToArray();
                    var declaration = declarations[0];

                    var isPartial = declarations.All(part => part.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PartialKeyword)));
                    var isTopLevel = symbol.ContainingType is null;
                    var isGeneric = symbol.Arity > 0;
                    var isFileLocal = declarations.Any(part => part.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.FileKeyword)));
                    var isGlobalNamespace = symbol.ContainingNamespace.IsGlobalNamespace;
                    var isValid = symbol.IsStatic && isPartial && isTopLevel && !isGeneric && !isFileLocal && !isGlobalNamespace;

                    targets.Add(new GenerationTargetInfo(
                        symbol.Name,
                        symbol.ContainingNamespace.ToDisplayString(),
                        string.Join(" ", declaration.Modifiers.Select(modifier => modifier.Text)),
                        symbol.IsStatic,
                        isPartial,
                        isTopLevel,
                        isGeneric,
                        isFileLocal,
                        isGlobalNamespace,
                        isValid ? null : declaration.GetLocation(),
                        new EquatableArray<GeneratedFeature>(features.OrderBy(feature => feature).ToImmutableArray())));
                }

                return new EquatableArray<GenerationTargetInfo>(targets.ToImmutable());
            });

    private static GeneratedFeature? GetFeature(string? attributeName) => attributeName switch
    {
        "Beatport2Rss.SourceGenerator.GenerateValidatorsAttribute" => GeneratedFeature.Validators,
        "Beatport2Rss.SourceGenerator.GenerateRequireUserBehaviorsAttribute" => GeneratedFeature.RequireUserBehaviors,
        "Beatport2Rss.SourceGenerator.GenerateRequireFeedBehaviorsAttribute" => GeneratedFeature.RequireFeedBehaviors,
        "Beatport2Rss.SourceGenerator.GenerateRequireTagBehaviorsAttribute" => GeneratedFeature.RequireTagBehaviors,
        "Beatport2Rss.SourceGenerator.GenerateRequireSubscriptionBehaviorsAttribute" => GeneratedFeature.RequireSubscriptionBehaviors,
        _ => null,
    };
}
