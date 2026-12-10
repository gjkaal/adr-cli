using Adr.Cli.Services;

using McpCore;

using Microsoft.Extensions.DependencyInjection;

using Moq;

using System.CommandLine;
using System.Threading.Tasks;

using Xunit;

namespace Adr.Cli.CommandHandlers;

/// <summary>
/// The 'sync' command must work without options: start at record 1 and cover all records.
/// </summary>
public sealed class WithSyncCommandOptions
{
    private readonly Mock<IAdrInit> adrInitMock = new();

    private async Task RunAsync(string commandLine)
    {
        adrInitMock.Setup(m => m.SyncMetadataAsync(It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(Response.Ok("done"));
        var services = new ServiceCollection()
            .AddSingleton(new Mock<IStdOut>().Object)
            .AddSingleton(adrInitMock.Object)
            .BuildServiceProvider();

        var command = CommandHandlerSetup.SyncMetadataCommand(services);
        await command.Parse(commandLine).InvokeAsync();
    }

    [Fact]
    public async Task Sync_WithoutOptions_StartsAtOneForAllRecords()
    {
        await RunAsync("");

        adrInitMock.Verify(m => m.SyncMetadataAsync(1, 0), Times.Once);
    }

    [Fact]
    public async Task Sync_WithRecordOnly_StartsAtOne()
    {
        await RunAsync("--record 3");

        adrInitMock.Verify(m => m.SyncMetadataAsync(1, 3), Times.Once);
    }

    [Fact]
    public async Task Sync_WithStartAtOnly_CoversAllRecords()
    {
        await RunAsync("--startAt 5");

        adrInitMock.Verify(m => m.SyncMetadataAsync(5, 0), Times.Once);
    }

    [Theory]
    [InlineData("--startAt x", -1, 0)]
    [InlineData("--record x", 1, -1)]
    public async Task Sync_WithANonNumericValue_PassesAnInvalidIdOn(string commandLine, int startAt, int record)
    {
        await RunAsync(commandLine);

        adrInitMock.Verify(m => m.SyncMetadataAsync(startAt, record), Times.Once);
    }
}
