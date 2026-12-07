using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Importer.Importers;

using FluentResults;

using Spectre.Console;

using Xunit;

namespace Beatport2Rss.Importer.UnitTests;

[CollectionDefinition("Console", DisableParallelization = true)]
public sealed class ConsoleCollection;

[Collection("Console")]
public sealed class ImportErrorTests
{
    [Fact]
    public void ConflictIsIgnoredButOtherErrorsAreReported()
    {
        using var output = new StringWriter();
        var originalConsole = AnsiConsole.Console;
        try
        {
            AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Out = new AnsiConsoleOutput(output),
            });
            TestImporter.Report(Result.Fail([new ConflictError("duplicate"), new Error("validation failed")]));

            Assert.DoesNotContain("duplicate", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("validation failed", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            AnsiConsole.Console = originalConsole;
        }
    }

    private sealed class TestImporter : ImporterBase
    {
        public static void Report(ResultBase result) => ReportErrors(result);
    }
}
