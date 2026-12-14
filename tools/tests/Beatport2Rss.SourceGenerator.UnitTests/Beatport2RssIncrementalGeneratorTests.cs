using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using Xunit;

namespace Beatport2Rss.SourceGenerator.UnitTests;

public sealed class Beatport2RssIncrementalGeneratorTests
{
    private static readonly ImmutableArray<MetadataReference> References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
    ];

    [Fact]
    public void GeneratesNoFeatureSourcesWithoutOptInAttributes()
    {
        var generatedSources = Generate("""
            namespace Demo.Application
            {
                public static partial class ServiceCollectionExtensions { }
            }
            """);

        Assert.Empty(generatedSources.Errors);
        Assert.All(generatedSources.GeneratedSources, source => Assert.Equal("GenerationAttributes.g.cs", source.HintName));
    }

    [Theory]
    [InlineData("GenerateValidators", "IRequireValidation", "Validators", "AddValidators", "AddRequireFeedBehaviors")]
    [InlineData("GenerateRequireUserBehaviors", "IRequireActiveUser", "RequireUser", "AddRequireUserBehaviors", "AddValidators")]
    [InlineData("GenerateRequireFeedBehaviors", "IRequireFeed", "RequireFeed", "AddRequireFeedBehaviors", "AddValidators")]
    [InlineData("GenerateRequireTagBehaviors", "IRequireTag", "RequireTag", "AddRequireTagBehaviors", "AddValidators")]
    [InlineData("GenerateRequireSubscriptionBehaviors", "IRequireSubscription", "RequireSubscription", "AddRequireSubscriptionBehaviors", "AddValidators")]
    public void GeneratesOnlySelectedFeatureInTargetNamespace(
        string attributeName,
        string markerInterface,
        string featureName,
        string expectedMethod,
        string unselectedMethod)
    {
        var generatedSources = Generate(CreateSource(attributeName, markerInterface));
        var generatedText = string.Join(Environment.NewLine, generatedSources.GeneratedSources.Select(source => source.SourceText.ToString()));

        Assert.Empty(generatedSources.Errors);
        Assert.Contains($"Add{featureName}", generatedText, StringComparison.Ordinal);
        Assert.Contains(expectedMethod, generatedText, StringComparison.Ordinal);
        Assert.DoesNotContain(unselectedMethod, generatedText, StringComparison.Ordinal);
        Assert.Contains("namespace Demo.Application.Behaviors;", generatedText, StringComparison.Ordinal);
        Assert.Contains("namespace Demo.Application;", generatedText, StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratesMultipleSelectedFeaturesTogether()
    {
        var generatedSources = Generate("""
            using Beatport2Rss.SourceGenerator;
            using Demo.Application.Interfaces.Messages;
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo.Application
            {
                public sealed record Result;
                public sealed record Request : Mediator.ICommand<Result>, IRequireValidation, IRequireFeed, IAudited;
                public interface IAudited { }
                internal sealed class RequestValidator : FluentValidation.IValidator<Request> { }

                [GenerateValidators]
                [GenerateRequireFeedBehaviors]
                public static partial class ServiceCollectionExtensions
                {
                    private static partial IServiceCollection AddValidators(this IServiceCollection services);
                    private static partial IServiceCollection AddRequireValidationBehaviors(this IServiceCollection services);
                    private static partial IServiceCollection AddRequireFeedBehaviors(this IServiceCollection services);
                }
            }
            """);
        var generatedText = string.Join(Environment.NewLine, generatedSources.GeneratedSources.Select(source => source.SourceText.ToString()));

        Assert.Empty(generatedSources.Errors);
        Assert.Contains("AddValidators", generatedText, StringComparison.Ordinal);
        Assert.Contains("AddRequireValidationBehaviors", generatedText, StringComparison.Ordinal);
        Assert.Contains(".AddTransient<IPipelineBehavior<Request, Result>, RequestRequireValidationBehavior>()", generatedText, StringComparison.Ordinal);
        Assert.Contains("AddRequireFeedBehaviors", generatedText, StringComparison.Ordinal);
        Assert.DoesNotContain("AddRequireTagBehaviors", generatedText, StringComparison.Ordinal);
        Assert.Contains("namespace Demo.Application.Behaviors;", generatedText, StringComparison.Ordinal);
    }

    [Fact]
    public void PreservesInternalStaticTargetModifiers()
    {
        var generatedSources = Generate(CreateSource("GenerateValidators", "IRequireValidation", "internal"));
        var generatedText = string.Join(Environment.NewLine, generatedSources.GeneratedSources.Select(source => source.SourceText.ToString()));

        Assert.Empty(generatedSources.Errors);
        Assert.Contains("internal static partial class ServiceCollectionExtensions", generatedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForNonStaticTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            namespace Demo.Application
            {
                [GenerateValidators]
                public partial class ServiceCollectionExtensions { }
            }
            """);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForNonPartialTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            namespace Demo.Application
            {
                [GenerateValidators]
                public static class ServiceCollectionExtensions { }
            }
            """);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForGenericTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            namespace Demo.Application
            {
                [GenerateValidators]
                public static partial class ServiceCollectionExtensions<T> { }
            }
            """);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForNestedTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            namespace Demo.Application
            {
                public class Outer
                {
                    [GenerateValidators]
                    public static partial class ServiceCollectionExtensions { }
                }
            }
            """);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForFileLocalTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            namespace Demo.Application
            {
                [GenerateValidators]
                file static partial class ServiceCollectionExtensions { }
            }
            """);
    }

    [Fact]
    public void ReportsDiagnosticAndSkipsGenerationForGlobalNamespaceTarget()
    {
        AssertInvalidTarget("""
            using Beatport2Rss.SourceGenerator;

            [GenerateValidators]
            public static partial class ServiceCollectionExtensions { }
            """);
    }

    [Fact]
    public void IgnoresSameNamedInterfaceFromDifferentNamespace()
    {
        var generatedSources = Generate("""
            using Beatport2Rss.SourceGenerator;
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo.Application
            {
                public interface IRequireFeed { }
                public sealed record Result;
                public sealed record Request : Mediator.ICommand<Result>, IRequireFeed, IAudited;
                public interface IAudited { }

                [GenerateRequireFeedBehaviors]
                public static partial class ServiceCollectionExtensions
                {
                    private static partial IServiceCollection AddRequireFeedBehaviors(this IServiceCollection services);
                }
            }
            """);
        var generatedText = string.Join(Environment.NewLine, generatedSources.GeneratedSources.Select(source => source.SourceText.ToString()));

        Assert.Empty(generatedSources.Errors);
        Assert.DoesNotContain("RequestRequireFeedBehavior", generatedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ReusesGenerationForUnchangedAndUnrelatedEditsButUpdatesForMessageChanges()
    {
        var source = CreateSource("GenerateValidators", "IRequireValidation");
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);
        var tree = CSharpSyntaxTree.ParseText(AddCompilationStubs(source), parseOptions, path: "input.cs", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("GeneratorTests", [tree], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new Beatport2RssIncrementalGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = RunAndAssertCompiles(driver, compilation);
        var initial = FeatureSource(driver, "Validators.g.cs");
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Cached);

        var unrelatedTree = CSharpSyntaxTree.ParseText(AddCompilationStubs(source + "\nnamespace Other { class Unrelated { int Value() => 1; } }"), parseOptions, path: "input.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(tree, unrelatedTree);
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Cached);
        Assert.Equal(initial, FeatureSource(driver, "Validators.g.cs"));

        var bodySource = source.Replace("IAudited;", "IAudited { public int Value() => 1; }", StringComparison.Ordinal);
        var bodyTree = CSharpSyntaxTree.ParseText(AddCompilationStubs(bodySource), parseOptions, path: "input.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(unrelatedTree, bodyTree);
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Cached);

        var noMarkerSource = bodySource.Replace(", IRequireValidation", string.Empty, StringComparison.Ordinal);
        var noMarkerTree = CSharpSyntaxTree.ParseText(AddCompilationStubs(noMarkerSource), parseOptions, path: "input.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(bodyTree, noMarkerTree);
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Modified);
        Assert.DoesNotContain("RequestValidator", FeatureSource(driver, "Validators.g.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("RequestRequireValidationBehavior", FeatureSource(driver, "ServiceCollectionExtensions.RequireValidationBehaviors.g.cs"), StringComparison.Ordinal);

        var changedSource = source.Replace("Request", "UpdatedRequest", StringComparison.Ordinal);
        var changedTree = CSharpSyntaxTree.ParseText(AddCompilationStubs(changedSource), parseOptions, path: "input.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(noMarkerTree, changedTree);
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Modified);
        Assert.Contains("UpdatedRequestValidator", FeatureSource(driver, "Validators.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void UpdatesDiagnosticsWhenTargetMovesChangesValidityOrIsRemoved()
    {
        const string invalid = """
            using Beatport2Rss.SourceGenerator;
            namespace Demo.Application
            {
                [GenerateValidators]
                public partial class ServiceCollectionExtensions { }
            }
            """;
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);
        var tree = CSharpSyntaxTree.ParseText(AddCompilationStubs(invalid), parseOptions, path: "target.cs", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("GeneratorTests", [tree], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new Beatport2RssIncrementalGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var first = Assert.Single(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "BP2RSSSG002");
        var moved = CSharpSyntaxTree.ParseText("\n\n" + AddCompilationStubs(invalid), parseOptions, path: "target.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(tree, moved);
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var second = Assert.Single(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "BP2RSSSG002");
        Assert.Equal(first.Location.GetLineSpan().StartLinePosition.Line + 2, second.Location.GetLineSpan().StartLinePosition.Line);
        Assert.Same(moved, second.Location.SourceTree);

        var validSource = CreateSource("GenerateValidators", "IRequireValidation");
        var valid = CSharpSyntaxTree.ParseText(AddCompilationStubs(validSource), parseOptions, path: "target.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(moved, valid);
        driver = RunAndAssertCompiles(driver, compilation);
        Assert.DoesNotContain(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "BP2RSSSG002");
        Assert.Contains("RequestValidator", FeatureSource(driver, "Validators.g.cs"), StringComparison.Ordinal);

        var removed = CSharpSyntaxTree.ParseText(AddCompilationStubs("namespace Demo.Application { }"), parseOptions, path: "target.cs", cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(valid, removed);
        driver = RunAndAssertCompiles(driver, compilation);
        Assert.DoesNotContain(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "BP2RSSSG002");
        Assert.DoesNotContain(driver.GetRunResult().Results.Single().GeneratedSources, generated => generated.HintName.EndsWith("Validators.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void UpdatesGenericResultAndFeaturesAcrossPartialDeclarations()
    {
        var source = CreateSource("GenerateValidators", "IRequireValidation")
            .Replace("public sealed record Result;", "public sealed record Result<T>; public sealed record Payload; public sealed record OtherPayload;", StringComparison.Ordinal)
            .Replace("ICommand<Result>", "ICommand<Result<Payload>>", StringComparison.Ordinal)
            + """

            namespace Demo.Application.Behaviors
            {
                internal abstract class RequireValidationBehavior<TMessage, TResult, TValue>
                {
                    protected RequireValidationBehavior(FluentValidation.IValidator<TMessage> validator) { }
                }
            }
            """;
        const string secondPart = """
            using Beatport2Rss.SourceGenerator;
            using Microsoft.Extensions.DependencyInjection;
            namespace Demo.Application
            {
                [GenerateRequireFeedBehaviors]
                public static partial class ServiceCollectionExtensions
                {
                    private static partial IServiceCollection AddRequireFeedBehaviors(this IServiceCollection services);
                }
            }
            """;
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);
        var tree = CSharpSyntaxTree.ParseText(AddCompilationStubs(source), parseOptions, cancellationToken: TestContext.Current.CancellationToken);
        var part = CSharpSyntaxTree.ParseText(secondPart, parseOptions, cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("GeneratorTests", [tree, part], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new Beatport2RssIncrementalGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = RunAndAssertCompiles(driver, compilation);
        Assert.Contains("Result<Payload>", FeatureSource(driver, "Demo.Application.RequireValidationBehaviors.g.cs"), StringComparison.Ordinal);
        Assert.Contains(
            ".AddTransient<IPipelineBehavior<Request, Result<Payload>>, RequestRequireValidationBehavior>()",
            FeatureSource(driver, "ServiceCollectionExtensions.RequireValidationBehaviors.g.cs"),
            StringComparison.Ordinal);
        Assert.Contains("AddRequireFeedBehaviors", FeatureSource(driver, "ServiceCollectionExtensions.RequireFeedBehaviors.g.cs"), StringComparison.Ordinal);

        var changed = CSharpSyntaxTree.ParseText(
            AddCompilationStubs(source.Replace("ICommand<Result<Payload>>", "ICommand<Result<OtherPayload>>", StringComparison.Ordinal)),
            parseOptions,
            cancellationToken: TestContext.Current.CancellationToken);
        compilation = compilation.ReplaceSyntaxTree(tree, changed);
        driver = RunAndAssertCompiles(driver, compilation);
        AssertGenerationReason(driver, IncrementalStepRunReason.Modified);
        Assert.Contains("Result<OtherPayload>", FeatureSource(driver, "Demo.Application.RequireValidationBehaviors.g.cs"), StringComparison.Ordinal);
    }

    private static GeneratorDriver RunAndAssertCompiles(GeneratorDriver driver, CSharpCompilation compilation)
    {
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return driver;
    }

    private static void AssertGenerationReason(GeneratorDriver driver, IncrementalStepRunReason expected)
    {
        var steps = driver.GetRunResult().Results.Single().TrackedOutputSteps["SourceOutput"];
        var output = Assert.Single(steps.SelectMany(step => step.Outputs));
        Assert.Equal(expected, output.Reason);
    }

    private static string FeatureSource(GeneratorDriver driver, string hintSuffix) =>
        Assert.Single(driver.GetRunResult().Results.Single().GeneratedSources,
            source => source.HintName.EndsWith(hintSuffix, StringComparison.Ordinal)).SourceText.ToString();

    private static GeneratorTestRun Generate(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp14);
        var compilation = CSharpCompilation.Create(
            "GeneratorTests",
            [CSharpSyntaxTree.ParseText(AddCompilationStubs(source), parseOptions)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new Beatport2RssIncrementalGenerator().AsSourceGenerator()],
            parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var compilationErrors = outputCompilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var errors = generatorDiagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Concat(compilationErrors)
            .ToImmutableArray();

        return new GeneratorTestRun(driver.GetRunResult().Results.Single().GeneratedSources, errors);
    }

    private static void AssertInvalidTarget(string source)
    {
        var result = Generate(source);

        var diagnostic = Assert.Single(result.Errors);
        Assert.Equal("BP2RSSSG002", diagnostic.Id);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.All(result.GeneratedSources, generatedSource => Assert.Equal("GenerationAttributes.g.cs", generatedSource.HintName));
    }

    private static string CreateSource(string attributeName, string markerInterface, string accessibility = "public")
    {
        var methodName = attributeName switch
        {
            "GenerateValidators" => "AddValidators",
            "GenerateRequireUserBehaviors" => "AddRequireUserBehaviors",
            "GenerateRequireFeedBehaviors" => "AddRequireFeedBehaviors",
            "GenerateRequireTagBehaviors" => "AddRequireTagBehaviors",
            "GenerateRequireSubscriptionBehaviors" => "AddRequireSubscriptionBehaviors",
            _ => throw new ArgumentOutOfRangeException(nameof(attributeName)),
        };

        return $$"""
        using Beatport2Rss.SourceGenerator;
        using Demo.Application.Interfaces.Messages;
        using Microsoft.Extensions.DependencyInjection;

        namespace Demo.Application
        {
            public sealed record Result;
            public sealed record Request : Mediator.ICommand<Result>, {{markerInterface}}, IAudited;
            public interface IAudited { }
            internal sealed class RequestValidator : FluentValidation.IValidator<Request> { }

            [{{attributeName}}]
            {{accessibility}} static partial class ServiceCollectionExtensions
            {
                private static partial IServiceCollection {{methodName}}(this IServiceCollection services);
                {{(attributeName == "GenerateValidators" ? "private static partial IServiceCollection AddRequireValidationBehaviors(this IServiceCollection services);" : string.Empty)}}
            }
        }
        """;
    }

    private static string AddCompilationStubs(string source) => $$"""
        {{source}}

        namespace FluentResults
        {
            public class Result { }
        }

        namespace FluentValidation
        {
            public interface IValidator<TMessage> { }
        }

        namespace Demo.Application.Interfaces.Messages
        {
            public interface IRequireActiveUser { }
            public interface IRequireFeed { }
            public interface IRequireSubscription { }
            public interface IRequireTag { }
            public interface IRequireValidation { }
        }

        namespace Mediator
        {
            public interface IMessage { }
            public interface ICommand<TResult> : IMessage { }
            public interface IPipelineBehavior<TMessage, TResult> { }
        }

        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }

            public static class ServiceCollectionServiceExtensions
            {
                public static IServiceCollection AddTransient<TService, TImplementation>(this IServiceCollection services)
                    where TImplementation : TService => services;

                public static IServiceCollection AddSingleton<TService, TImplementation>(this IServiceCollection services)
                    where TImplementation : TService => services;
            }
        }

        namespace Demo.Application.Interfaces.Persistence.Repositories
        {
            public interface IUserQueryRepository { }
            public interface IFeedQueryRepository { }
            public interface ISubscriptionQueryRepository { }
            public interface ITagQueryRepository { }
        }

        namespace Demo.Application.Behaviors
        {
            using Demo.Application.Interfaces.Persistence.Repositories;
            using FluentValidation;

            internal abstract class RequireUserBehavior<TMessage, TResult>
            {
                protected RequireUserBehavior(IUserQueryRepository repository) { }
            }

            internal abstract class RequireFeedBehavior<TMessage, TResult>
            {
                protected RequireFeedBehavior(IFeedQueryRepository repository) { }
            }

            internal abstract class RequireSubscriptionBehavior<TMessage, TResult>
            {
                protected RequireSubscriptionBehavior(ISubscriptionQueryRepository repository) { }
            }

            internal abstract class RequireTagBehavior<TMessage, TResult>
            {
                protected RequireTagBehavior(ITagQueryRepository repository) { }
            }

            internal abstract class RequireValidationBehavior<TMessage, TResult>
            {
                protected RequireValidationBehavior(IValidator<TMessage> validator) { }
            }
        }

        """;

    private sealed record GeneratorTestRun(
        ImmutableArray<GeneratedSourceResult> GeneratedSources,
        ImmutableArray<Diagnostic> Errors);
}
