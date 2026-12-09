using Adr.Cli.Extensions;
using Adr.Cli.Services;
using Adr.Cli.Sync;
using Adr.Cli.XLogger;

using Microsoft.Extensions.Logging;

using Moq;

using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Threading.Tasks;

using Xunit;
using Xunit.Abstractions;

namespace Adr.Cli.CommandHandlers;

public sealed class WithAdrInit
{
    private readonly Mock<IAdrSettings> settingsMock = new();
    private readonly Mock<IAdrRecordRepository> repositoryMock = new();
    private readonly Mock<IProcessHelper> procesMock = new();
    private readonly Mock<IFileInfo> contentFileMock = new();
    private readonly Mock<IStdOut> stdOutMock = new();
    private readonly ITestOutputHelper testOutputHelper;
    private readonly ILogger<AdrInit> logger;

    // see https://www.meziantou.net/how-to-get-asp-net-core-logs-in-the-output-of-xunit-tests.htm
    // for information about xunit ilogger interception

    public WithAdrInit(ITestOutputHelper testOutputHelper)
    {
        this.testOutputHelper = testOutputHelper;
        logger = XUnitLogger.CreateLogger<AdrInit>(testOutputHelper);
        stdOutMock.Setup(m => m.WriteLine(It.IsAny<string>())).Callback<string>(s => testOutputHelper.WriteLine(s));
    }

    [Fact]
    public void AdrInitCommandHandler_CanInitialize()
    {
        IAdrInit sut = new AdrInit(
            new Mock<IAdrSettings>().Object,
            logger,
            new Mock<IAdrRecordRepository>().Object,
            new Mock<IStdOut>().Object,
            new Mock<IProcessHelper>().Object
            );
        Assert.NotNull(sut);
        testOutputHelper.WriteLine("AdrInit completed");
    }

    [Fact]
    public async Task AdrInitCommandHandler_ExecuteInitialize_Async()
    {
        settingsMock.SetupGet(m => m.DefaultDocFolder).Returns("\\adrInit\\tests\\docs");
        settingsMock.SetupGet(m => m.DefaultTemplates).Returns("\\adrInit\\tests\\templates");
        settingsMock.SetupGet(m => m.DefaultTasksFolder).Returns("\\adrInit\\tests\\tasks");
        settingsMock.Setup(m => m.GetContentFile(It.IsAny<DocumentType>(), It.IsAny<string>())).Returns(contentFileMock.Object);
        settingsMock.SetupGet(m => m.DocFolderInfo().FullName).Returns("testFolder");
        settingsMock.SetupGet(m => m.AiSettings).Returns(new AiProviderSettings());
        contentFileMock.SetupGet(m => m.Exists).Returns(true);
        AdrInit sut = new AdrInit(settingsMock.Object, logger, repositoryMock.Object, stdOutMock.Object, procesMock.Object);
        var result = await sut.InitializeAsync("doc", "template", "planning");
        Assert.True(result.Success);
    }

    /// <summary>
    /// Regression test for a real incident: an external process (a stale build of this tool, running
    /// as a long-lived MCP server) re-derived an ADR's metadata from its markdown and silently wiped
    /// SyncLinks/RelatedTasks/References in the process, because its own AdrRecord type predated
    /// those fields - any unknown JSON properties were dropped on deserialize, then never
    /// re-serialized. `sync`/`adr_sync` must only ever touch the fields it actually derives from
    /// markdown (Title, Status, Context, Decision, Consequences) and must leave every other field on
    /// the record exactly as it was, no matter what generated the JSON that's currently on disk.
    /// </summary>
    [Fact]
    public async Task SyncMetadataAsync_OnlyUpdatesMarkdownDerivedFields_LeavesSyncLinksRelatedTasksAndReferencesUntouched()
    {
        var fileSystem = new MockFileSystem();
        var rootPath = "C:\\repo";
        fileSystem.Directory.CreateDirectory(rootPath);
        fileSystem.Directory.SetCurrentDirectory(rootPath);

        var settings = new AdrSettings(fileSystem);
        var fileLock = new FileLockService(fileSystem, XUnitLogger.CreateLogger<FileLockService>(testOutputHelper));
        var repository = new AdrRecordRepository(fileSystem, settings, stdOutMock.Object, fileLock, XUnitLogger.CreateLogger<AdrRecordRepository>(testOutputHelper));

        var record = new AdrRecord
        {
            Title = "Sync should preserve non-markdown fields",
            Status = AdrStatus.Proposed,
            Context = "Original context.",
            TemplateType = TemplateType.Ad
        };
        record.References[2] = "Extends";
        record.RelatedTasks[5] = "Implements this";
        record.SyncLinks.Add(new SyncLink
        {
            Provider = "GitHubProjects",
            ExternalScope = "gjkaal/2",
            ExternalId = "ITEM1",
            ExternalContentType = "Issue",
            ExternalUrl = "https://github.com/gjkaal/adr-cli/issues/7",
            SyncState = SyncState.Synced
        });
        await repository.WriteRecordAsync(record);

        // Simulate someone hand-editing the markdown outside adr-cli, e.g. via a text editor.
        var content = await repository.ReadContentAsync(record.RecordId);
        var edited = content.ReplaceMdContent("Status", ["__Accepted__"]).ToArray();
        edited = edited.ReplaceMdContent("Context", ["Updated context from markdown."]).ToArray();
        await repository.UpdateContentAsync(record, edited);

        var sut = new AdrInit(settings, logger, repository, stdOutMock.Object, procesMock.Object);
        var result = await sut.SyncMetadataAsync(startFromRecordId: 1, onlyForRecordId: record.RecordId);
        Assert.True(result.Success);

        var afterSync = await repository.ReadMetadataAsync(record.RecordId);
        Assert.NotNull(afterSync);

        // Fields sync is actually supposed to derive from markdown - these should reflect the edit.
        Assert.Equal(AdrStatus.Accepted, afterSync!.Status);
        Assert.Equal("Updated context from markdown.", afterSync.Context);

        // Fields sync has no business touching - these must survive unchanged.
        Assert.Equal(record.References, afterSync.References);
        Assert.Equal(record.RelatedTasks, afterSync.RelatedTasks);
        Assert.Single(afterSync.SyncLinks);
        Assert.Equal("ITEM1", afterSync.SyncLinks[0].ExternalId);
        Assert.Equal("https://github.com/gjkaal/adr-cli/issues/7", afterSync.SyncLinks[0].ExternalUrl);
        Assert.Equal(SyncState.Synced, afterSync.SyncLinks[0].SyncState);
    }

    private (AdrInit sut, AdrRecordRepository repository, MockFileSystem fileSystem, AdrSettings settings) CreateRealInit(string? configJson = null)
    {
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory(@"C:\repo");
        fileSystem.Directory.SetCurrentDirectory(@"C:\repo");
        if (configJson != null)
        {
            fileSystem.File.WriteAllText(@"C:\repo\adr.config.json", configJson);
        }
        var settings = new AdrSettings(fileSystem);
        var fileLock = new FileLockService(fileSystem, XUnitLogger.CreateLogger<FileLockService>(testOutputHelper));
        var repository = new AdrRecordRepository(fileSystem, settings, stdOutMock.Object, fileLock, XUnitLogger.CreateLogger<AdrRecordRepository>(testOutputHelper));
        var sut = new AdrInit(settings, logger, repository, stdOutMock.Object, procesMock.Object);
        return (sut, repository, fileSystem, settings);
    }


    /// <summary>
    /// Remove the Status property from a metadata file, as files written before ADR 00014 look.
    /// </summary>
    private static void StripStatus(MockFileSystem fileSystem, string jsonFile)
    {
        var text = fileSystem.File.ReadAllText(jsonFile);
        var stripped = System.Text.RegularExpressions.Regex.Replace(text, @"^\s*""Status""\s*:\s*[^,\r\n]+,\r?\n", string.Empty, System.Text.RegularExpressions.RegexOptions.Multiline, System.TimeSpan.FromSeconds(5));
        Assert.NotEqual(text, stripped);
        fileSystem.File.WriteAllText(jsonFile, stripped);
    }
    private static string FileFor(AdrSettings settings, int id, string extension)
        => settings.DocFolderInfo().EnumerateFiles($"{id:D5}-*.{extension}").Single().FullName;

    private static async Task<string> ReadTocAsync(MockFileSystem fileSystem, AdrSettings settings)
        => await fileSystem.File.ReadAllTextAsync(fileSystem.Path.Combine(settings.DocFolderInfo().Parent!.FullName, "adr-toc.md"));

    [Fact]
    public async Task GenerateToc_LegacyMetadataWithoutStatus_ShowsTheMarkdownStatus()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Legacy record without status", Status = AdrStatus.Accepted, Context = "c", TemplateType = TemplateType.Ad });
        var md = await repository.ReadContentAsync(1);
        await repository.UpdateContentAsync(new AdrRecord { RecordId = 1 }, md.ReplaceMdContent("Status", ["__Accepted__"]).ToArray());

        StripStatus(fileSystem, FileFor(settings, 1, "json"));

        var result = await sut.GenerateTocAsync();

        Assert.True(result.Success);
        Assert.Contains("| Accepted |", await ReadTocAsync(fileSystem, settings));
        Assert.DoesNotContain("| New |", await ReadTocAsync(fileSystem, settings));
    }

    [Fact]
    public async Task GenerateToc_MetadataAndMarkdownDisagree_KeepsMetadataAndWarns()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Record with drifted markdown", Status = AdrStatus.Proposed, Context = "c", TemplateType = TemplateType.Ad });
        var mdFile = FileFor(settings, 1, "md");
        fileSystem.File.WriteAllText(mdFile, fileSystem.File.ReadAllText(mdFile).Replace("__Proposed__", "__Accepted__"));

        var result = await sut.GenerateTocAsync();

        Assert.True(result.Success);
        Assert.Contains("metadata Proposed, markdown Accepted", result.Message);
        Assert.Contains("| Proposed |", await ReadTocAsync(fileSystem, settings));
    }

    [Fact]
    public async Task GenerateToc_MarkdownWithoutMetadata_IsListedFromTheMarkdown()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Record that loses its json", Status = AdrStatus.Accepted, Context = "c", TemplateType = TemplateType.Ad });
        fileSystem.File.Delete(FileFor(settings, 1, "json"));

        var result = await sut.GenerateTocAsync();

        Assert.True(result.Success);
        Assert.Contains("has no metadata file", result.Message);
        var toc = await ReadTocAsync(fileSystem, settings);
        Assert.Contains("Record that loses its json", toc);
        Assert.Contains("| Accepted |", toc);
    }

    [Fact]
    public async Task SyncMetadata_LegacyMetadataWithoutStatus_BackfillsTheStatusFromTheMarkdown()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Legacy record to backfill", Status = AdrStatus.Proposed, Context = "c", TemplateType = TemplateType.Ad });
        var json = FileFor(settings, 1, "json");
        StripStatus(fileSystem, json);

        var result = await sut.SyncMetadataAsync(1, 1);

        Assert.True(result.Success);
        Assert.Contains("is modified", result.Message);
        Assert.Contains("\"Status\"", await fileSystem.File.ReadAllTextAsync(json));
    }

    private const string ScaffoldedConfig = """
        {
          "path": "docs\\adr",
          "tasks": "docs\\tasks",
          "ai": { "provider": "AzureFoundry", "endpoint": "https://example.test/", "deploymentName": "d" }
        }
        """;

    [Fact]
    public async Task Init_WithExistingConfig_KeepsTheConfigAndTheTasksFolder()
    {
        var (sut, _, fileSystem, settings) = CreateRealInit(ScaffoldedConfig);

        var result = await sut.InitializeAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal(ScaffoldedConfig, fileSystem.File.ReadAllText(@"C:\repo\adr.config.json"));
        Assert.Equal(@"docs\tasks", settings.TasksFolder);
        Assert.Contains("unchanged", result.Message);
        Assert.Contains(@"tasks=docs\tasks", result.Message);
        Assert.Single(settings.DocFolderInfo().EnumerateFiles("*.md"));
    }

    [Fact]
    public async Task Init_WithExistingConfigAndADocsFolderThatOnlyHoldsTheMarker_StillCreatesAdr1()
    {
        var (sut, _, fileSystem, settings) = CreateRealInit(ScaffoldedConfig);
        fileSystem.AddFile(@"C:\repo\docs\adr\Initialized.txt", new MockFileData("marker"));

        var result = await sut.InitializeAsync();

        Assert.True(result.Success, result.Message);
        Assert.Contains("initial ADR is created", result.Message);
        Assert.Single(settings.DocFolderInfo().EnumerateFiles("*.md"));
    }

    [Fact]
    public async Task Init_WithExistingConfigAndConflictingArguments_FailsAndChangesNothing()
    {
        var (sut, _, fileSystem, settings) = CreateRealInit(ScaffoldedConfig);

        var result = await sut.InitializeAsync(adrRootPath: @"other\adr", projectRootPath: "docs/tasks");

        Assert.False(result.Success);
        Assert.Contains(@"adrRoot 'other\adr' vs config 'docs\adr'", result.Message);
        Assert.DoesNotContain("prjRoot", result.Message);
        Assert.Equal(ScaffoldedConfig, fileSystem.File.ReadAllText(@"C:\repo\adr.config.json"));
        Assert.False(settings.DocFolderInfo().Exists && settings.DocFolderInfo().EnumerateFiles("*.md").Any());
    }

    [Fact]
    public async Task Init_WithoutConfigAndWithProjectRoot_UsesItAndWritesTheDocumentedShape()
    {
        var (sut, _, fileSystem, settings) = CreateRealInit();

        var result = await sut.InitializeAsync(projectRootPath: @"docs\planning");

        Assert.True(result.Success, result.Message);
        Assert.Contains("created", result.Message);
        Assert.Equal(@"docs\planning", settings.TasksFolder);
        var written = fileSystem.File.ReadAllText(@"C:\repo\adr.config.json");
        Assert.Contains("\"path\"", written);
        Assert.Contains("\"tasks\": \"docs\\\\planning\"", written);
        Assert.DoesNotContain("\"Path\"", written);
        Assert.DoesNotContain("apiKeyName", written);
    }

    [Fact]
    public async Task Init_WithoutConfigAndWithoutArguments_UsesTheDefaultTasksFolder_NotTheAdrFolder()
    {
        var (sut, _, _, settings) = CreateRealInit();

        var result = await sut.InitializeAsync();

        Assert.True(result.Success, result.Message);
        Assert.Equal(@"docs\tasks", settings.TasksFolder);
        Assert.NotEqual(settings.DocFolder, settings.TasksFolder);
        Assert.DoesNotContain("Warning", result.Message);
    }

    [Fact]
    public async Task Init_WhenTheTasksFolderEqualsTheAdrFolder_Warns()
    {
        var (sut, _, _, _) = CreateRealInit("{ \"path\": \"docs\\\\adr\", \"tasks\": \"docs\\\\adr\" }");

        var result = await sut.InitializeAsync();

        Assert.True(result.Success, result.Message);
        Assert.Contains("Warning: the tasks folder equals the ADR folder", result.Message);
    }

    private const string LongContext = "First paragraph.\n\n- bullet one\n- bullet two\n\nLast paragraph.";

    [Fact]
    public async Task Sync_AfterAHandEditOfAMultiParagraphContext_KeepsTheWholeContext()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Record with a long context", Status = AdrStatus.Proposed, Context = LongContext, TemplateType = TemplateType.Ad });
        var mdFile = FileFor(settings, 1, "md");
        fileSystem.File.WriteAllText(mdFile, fileSystem.File.ReadAllText(mdFile).Replace("Last paragraph.", "Last paragraph, edited."));

        var result = await sut.SyncMetadataAsync(1, 1);

        Assert.True(result.Success);
        Assert.DoesNotContain("Warning", result.Message);
        var stored = await repository.ReadMetadataAsync(1);
        Assert.Equal(LongContext.Replace("Last paragraph.", "Last paragraph, edited."), stored!.Context);
    }

    [Fact]
    public async Task Sync_WhenTheContextShrinksByMoreThanHalf_SavesItButWarns()
    {
        var (sut, repository, fileSystem, settings) = CreateRealInit();
        await repository.WriteRecordAsync(new AdrRecord { Title = "Record that loses its context", Status = AdrStatus.Proposed, Context = new string('c', 400), TemplateType = TemplateType.Ad });
        var mdFile = FileFor(settings, 1, "md");
        fileSystem.File.WriteAllText(mdFile, fileSystem.File.ReadAllText(mdFile).Replace(new string('c', 400), "short"));

        var result = await sut.SyncMetadataAsync(1, 1);

        Assert.True(result.Success);
        Assert.Contains("Warning: Context shrank from 400 to 5 characters", result.Message);
        Assert.Equal("short", (await repository.ReadMetadataAsync(1))!.Context);
    }

    [Fact]
    public async Task WriteRecord_NormalizesTheContextLineEndingsToLf()
    {
        var (_, repository, _, _) = CreateRealInit();

        await repository.WriteRecordAsync(new AdrRecord { Title = "Record with windows line endings", Status = AdrStatus.Proposed, Context = "one\r\ntwo\r\n\r\nthree", TemplateType = TemplateType.Ad });

        Assert.Equal("one\ntwo\n\nthree", (await repository.ReadMetadataAsync(1))!.Context);
    }
}
