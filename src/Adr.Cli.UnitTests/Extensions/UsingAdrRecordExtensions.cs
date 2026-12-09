using System;
using System.Linq;

using Xunit;

namespace Adr.Cli.Extensions;

public sealed class UsingAdrRecordExtensions
{
    private static class TestSet
    {
        public const string MarkdownFile1 =
            "# 00003. Use testable database\r\n\r\n05-07-2023\r\n" +
            "## Supersedes: 2. Use testable database\r\n\r\n" +
            "## Supersedes file: 00002-use-testable-database\r\n\r\n\r\n" +
            "## Status\r\n\r\n__Proposed__\r\n\r\n" +
            "Explanation for [Use SQLite](00002-Use-SQLite.md)\r\n\r\n" +
            "## Context\r\n\r\nEntity framework is not testable for pure SQL Server models\r\n\r\n" +
            "## Decision\r\n\r\nSQLite should be used as the base line to enable integrations tests\r\n\r\n" +
            "## Consequences\r\n\r\nDescribe consequences here\r\n";
    }

    [Fact]
    public void Extension_CanUpdateAdrFromMarkdown()
    {
        var adr = new AdrRecord()
        {
            RecordId = 6,
            DateTime = new System.DateTime(2022, 10, 10)
        };

        var lines = TestSet.MarkdownFile1.Split(Environment.NewLine).Select(s => s.Trim()).ToArray();

        adr.UpdateFromMarkdown(8, lines, out var modified);

        Assert.Equal(8, adr.RecordId);
        Assert.Equal(2022, adr.DateTime.Year);
        Assert.Equal(10, adr.DateTime.Month);
        Assert.Equal(10, adr.DateTime.Day);

        Assert.True(modified);
        Assert.Equal(AdrStatus.Proposed, adr.Status);
        Assert.Equal("Use testable database", adr.Title);
        Assert.Equal("Entity framework is not testable for pure SQL Server models", adr.Context);
        Assert.Equal("SQLite should be used as the base line to enable integrations tests\r\n", adr.Decision);
        Assert.Equal("Describe consequences here\r\n", adr.Consequences);
    }

    private const string MultiParagraphContext =
        "Bug, reproduced in a repository.\n" +
        "\n" +
        "Causes:\n" +
        "- first cause\n" +
        "  - nested detail\n" +
        "- second cause\n" +
        "\n" +
        "1. numbered one\n" +
        "2. numbered two\n" +
        "\n" +
        "Workaround: none.";

    private static string[] Markdown(string context, string lineEnding = "\n") =>
        ("# 00007. Multi paragraph context\n\n2026-10-15\n\n## Status\n\n__Proposed__\n\n## Context\n\n"
            + context
            + "\n\n## Decision\n\nDecide this.\n\n## Consequences\n\nOne consequence.\n")
        .Replace("\n", lineEnding)
        .Split(lineEnding);

    [Fact]
    public void UpdateFromMarkdown_KeepsAMultiParagraphContextWithListsUnchanged()
    {
        var adr = new AdrRecord { RecordId = 7 };

        adr.UpdateFromMarkdown(7, Markdown(MultiParagraphContext), out var modified);

        Assert.True(modified);
        Assert.Equal(MultiParagraphContext, adr.Context);
    }

    [Fact]
    public void UpdateFromMarkdown_StopsTheContextAtTheNextHeader_AndLeavesDecisionAndConsequencesAlone()
    {
        var adr = new AdrRecord { RecordId = 7 };

        adr.UpdateFromMarkdown(7, Markdown("Only a single line."), out _);

        Assert.Equal("Only a single line.", adr.Context);
        Assert.Equal("Decide this.", adr.Decision.Trim());
        Assert.Equal("One consequence.", adr.Consequences.Trim());
    }

    [Fact]
    public void UpdateFromMarkdown_GivesTheSameContextForCrLfAndLfMarkdown()
    {
        var lf = new AdrRecord { RecordId = 7 };
        var crlf = new AdrRecord { RecordId = 7 };

        lf.UpdateFromMarkdown(7, Markdown(MultiParagraphContext, "\n"), out _);
        crlf.UpdateFromMarkdown(7, Markdown(MultiParagraphContext, "\r\n"), out _);

        Assert.Equal(lf.Context, crlf.Context);
        Assert.DoesNotContain("\r", crlf.Context);
    }

    [Fact]
    public void UpdateFromMarkdown_IsNotModifiedWhenTheStoredContextAlreadyMatches()
    {
        var adr = new AdrRecord { RecordId = 7, Title = "Multi paragraph context", Status = AdrStatus.Proposed, Context = MultiParagraphContext };

        adr.UpdateFromMarkdown(7, Markdown(MultiParagraphContext), out var modified);

        Assert.False(modified);
    }

    [Fact]
    public void VerboseString_PutsAMultiLineContextOnOneLine_AndTruncatesIt()
    {
        var adr = new AdrRecord { RecordId = 7, Context = MultiParagraphContext + "\n\n" + new string('x', 400) };

        var text = adr.VerboseString();

        var contextLine = text.Split(Environment.NewLine).Single(l => l.StartsWith("Context: "));
        Assert.StartsWith("Context: Bug, reproduced in a repository. Causes: - first cause", contextLine);
        Assert.EndsWith("...", contextLine);
        Assert.True(contextLine.Length <= "Context: ".Length + 303);
        Assert.Equal(4, text.Split(Environment.NewLine).Length);
    }
}