using Adr.Cli.Ai;
using Adr.Cli.Extensions;
using Adr.Cli.Services;
using Adr.Cli.XLogger;

using Moq;

using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Threading.Tasks;

using Xunit;
using Xunit.Abstractions;

namespace Adr.Cli.CommandHandlers;

/// <summary>
/// RFC 00018: a status change must keep the link lines of the '## Status' section, and linking
/// the same target twice must not add a second line.
/// </summary>
public sealed class WithAdrStatusLinks
{
    private readonly ITestOutputHelper testOutputHelper;
    private readonly Mock<IStdOut> stdOutMock = new();
    private readonly Mock<IProcessHelper> processHelperMock = new();
    private readonly Mock<IAdrProposalGenerator> proposalGeneratorMock = new();

    public WithAdrStatusLinks(ITestOutputHelper testOutputHelper)
    {
        this.testOutputHelper = testOutputHelper;
    }

    private sealed record Sut(AdrNew New, AdrLink Link, AdrRecordRepository Repository, AdrSettings Settings, MockFileSystem FileSystem);

    private async Task<Sut> CreateAsync()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory(@"C:\repo");
        fileSystem.Directory.SetCurrentDirectory(@"C:\repo");
        var settings = new AdrSettings(fileSystem);
        var fileLock = new FileLockService(fileSystem, XUnitLogger.CreateLogger<FileLockService>(testOutputHelper));
        var repository = new AdrRecordRepository(fileSystem, settings, stdOutMock.Object, fileLock, XUnitLogger.CreateLogger<AdrRecordRepository>(testOutputHelper));
        var adrInit = new AdrInit(settings, XUnitLogger.CreateLogger<AdrInit>(testOutputHelper), repository, stdOutMock.Object, processHelperMock.Object);
        var link = new AdrLink(XUnitLogger.CreateLogger<AdrLink>(testOutputHelper), repository, new Mock<IAdrTasksRepository>().Object, stdOutMock.Object);
        var adrNew = new AdrNew(settings, XUnitLogger.CreateLogger<AdrNew>(testOutputHelper), repository, stdOutMock.Object, processHelperMock.Object, link, proposalGeneratorMock.Object, adrInit);

        foreach (var title in new[] { "First decision", "Second decision", "Third decision" })
        {
            await repository.WriteRecordAsync(new AdrRecord { Title = title, Status = AdrStatus.Proposed, Context = "Some context.", TemplateType = TemplateType.Ad });
        }
        return new Sut(adrNew, link, repository, settings, fileSystem);
    }

    private static string[] StatusSection(string[] markdown)
    {
        var start = System.Array.FindIndex(markdown, l => l.Trim() == "## Status");
        return markdown.Skip(start + 1).TakeWhile(l => !l.StartsWith("## ")).Where(l => l.Trim().Length > 0).ToArray();
    }

    [Fact]
    public async Task UpdateStatus_OnAnAdrWithTwoLinks_KeepsBothLinkLinesAndTheReferences()
    {
        var sut = await CreateAsync();
        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        await sut.Link.LinkAdrAsync(3, 2, "Related to");

        var result = await sut.New.UpdateStatusAsync(3, AdrStatus.Accepted, "reviewed");

        Assert.True(result.Success, result.Message);
        var section = StatusSection(await sut.Repository.ReadContentAsync(3));
        Assert.Equal(3, section.Length);
        Assert.Equal("__Accepted__", section[0].Trim());
        Assert.Equal("Amends [00001.First decision](./00001-first-decision.md)", section[1].Trim());
        Assert.Equal("Related to [00002.Second decision](./00002-second-decision.md)", section[2].Trim());
        var meta = await sut.Repository.ReadMetadataAsync(3);
        Assert.Equal(AdrStatus.Accepted, meta!.Status);
        Assert.Equal(["Amends", "Related to"], meta.References.OrderBy(r => r.Key).Select(r => r.Value));
    }

    [Fact]
    public async Task Link_TwiceToTheSameTarget_ProducesOneMarkdownLine()
    {
        var sut = await CreateAsync();

        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        await sut.Link.LinkAdrAsync(3, 1, "Amends");

        var section = StatusSection(await sut.Repository.ReadContentAsync(3));
        Assert.Single(section, l => l.Contains("[00001."));
    }

    [Fact]
    public async Task UpdateStatus_WhenTheMarkdownLostItsLinkLines_RestoresThemFromTheReferences()
    {
        var sut = await CreateAsync();
        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        var mdFile = sut.Settings.DocFolderInfo().EnumerateFiles("00003-*.md").Single().FullName;
        var lines = sut.FileSystem.File.ReadAllLines(mdFile).Where(l => !l.Contains("[00001.")).ToArray();
        sut.FileSystem.File.WriteAllLines(mdFile, lines);
        Assert.DoesNotContain(StatusSection(await sut.Repository.ReadContentAsync(3)), l => l.Contains("[00001."));

        await sut.New.UpdateStatusAsync(3, AdrStatus.Accepted, "restore");

        Assert.Contains(StatusSection(await sut.Repository.ReadContentAsync(3)), l => l.Contains("Amends [00001.First decision](./00001-first-decision.md)"));
    }

    [Fact]
    public async Task UpdateStatus_RewritesALinkLineInTheOldFormat_AndKeepsAHandWrittenNote()
    {
        var sut = await CreateAsync();
        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        var mdFile = sut.Settings.DocFolderInfo().EnumerateFiles("00003-*.md").Single().FullName;
        var text = sut.FileSystem.File.ReadAllText(mdFile)
            .Replace("(./00001-first-decision.md)", @"(.\00001-first-decision)")
            .Replace("__Proposed__", "__Proposed__\n\nNote: decided in the architecture board.");
        sut.FileSystem.File.WriteAllText(mdFile, text);

        await sut.New.UpdateStatusAsync(3, AdrStatus.Accepted, "reformat");

        var section = StatusSection(await sut.Repository.ReadContentAsync(3));
        Assert.Contains("Note: decided in the architecture board.", section);
        Assert.Single(section, l => l.Contains("[00001."));
        Assert.Contains(section, l => l.Contains("(./00001-first-decision.md)"));
    }

    [Fact]
    public async Task UpdateStatus_LeavesContextDecisionAndConsequencesUnchanged()
    {
        var sut = await CreateAsync();
        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        var before = await sut.Repository.ReadContentAsync(3);

        await sut.New.UpdateStatusAsync(3, AdrStatus.Accepted, "check");

        var after = await sut.Repository.ReadContentAsync(3);
        string Section(string[] md, string header) => string.Join("\n", md.SkipWhile(l => l.Trim() != "## " + header).Skip(1).TakeWhile(l => !l.StartsWith("## "))).TrimEnd();
        foreach (var header in new[] { "Context", "Decision", "Consequences" })
        {
            Assert.Equal(Section(before, header), Section(after, header));
        }
    }

    [Fact]
    public async Task UpdateStatus_WhenALinkedAdrNoLongerExists_KeepsRemarkAndIdAsMissing()
    {
        var sut = await CreateAsync();
        await sut.Link.LinkAdrAsync(3, 1, "Amends");
        foreach (var file in sut.Settings.DocFolderInfo().EnumerateFiles("00001-*").ToArray())
        {
            sut.FileSystem.File.Delete(file.FullName);
        }

        await sut.New.UpdateStatusAsync(3, AdrStatus.Accepted, "target removed");

        Assert.Contains(StatusSection(await sut.Repository.ReadContentAsync(3)), l => l.Trim() == "Amends [00001.(missing)]()");
    }
}
