# Architecture Decision Toolset

Architecture for agile projects has to be described and defined differently. Not all decisions will be made at once, nor will all of them be done when the project begins. This command-line toolset (`adr-cli`, packaged as `n2adr`) helps create and manage Architecture Decision Records (ADRs) and project planning tasks, storing each record as a paired markdown/JSON file that is easy to review and diff in source control. It also runs as a Model Context Protocol (MCP) server so AI tools such as Claude can create, query, and update ADRs and tasks directly.

The ADR approach is based on the ideas of [Michael Nygard](https://cognitect.com/authors/MichaelNygard.html) and his post on [documenting architecture decisions](https://cognitect.com/blog/2011/11/15/documenting-architecture-decisions).

## Functional areas

### Adr.Cli (`Adr.Cli`)

The main CLI application. It defines the domain models for both record types - `AdrRecord` (Status, Context, Decision, Consequences, SuperSedes, TemplateType) and `TaskRecord` (DueDate, Status, Description, Details, Related, status-update log) - and the repositories that read and write them, `AdrRecordRepository` and `AdrTasksRepository`, both built on a shared `DocumentBasedRepository` base that handles the dual `.md`/`.json` file format, template substitution, and file locking. Command handlers (`AdrInit`, `AdrNew`, `AdrQuery`, `AdrLink`, `ProjectPlanning`) implement the actual CLI commands and are exposed identically through the MCP server (`Mcp/AdrMcpServer.cs`), so a caller gets the same capabilities whether they use the CLI or an MCP tool call.

### Adr.Cli.Abstractions (`Adr.Cli.Abstractions`)

Interfaces and shared types with no implementation dependencies, safe to reference from any layer: `IAdrSettings`, `IAdrRecordRepository`, `IAdrTasksRepository`, `IProjectPlanning`, the `PlanningStatus`/`AdrStatus`/`TemplateType` enums, and the `IAdrProposalGenerator`/`ITaskProposalGenerator` interfaces used for AI-assisted drafting.

### Adr.Cli.Ai.AzureFoundry (`Adr.Cli.Ai.AzureFoundry`)

Drafts ADR and task content via an Azure AI Foundry chat model. `AzureFoundryProposalGenerator` fills in Context/Decision/Consequences for a new ADR; `AzureFoundryTaskProposalGenerator` fills in Description/Details for a new task. Both ground their prompt in the repository's existing records and its own markdown template, and both are best-effort - any failure (misconfiguration, auth, network) falls back to plain template-based creation rather than blocking the record from being created. See [AI-Setup.md](AI-Setup.md) for configuring a provider.

### McpCore (`McpCore`)

A standalone Model Context Protocol implementation: JSON-RPC 2.0 message types (`JsonRpc/JsonRpcModels.cs`), MCP protocol models (`Protocol/McpProtocolModels.cs`), and the base server loop used by `Adr.Cli`'s `AdrMcpServer` to expose ADR and task operations as MCP tools over stdio.

### CodeValidate (`CodeValidate`)

A small namespace-validation utility used during development to check that source files declare the namespace their folder location implies.

## Installing n2adr

`n2adr` is a single, self-contained Windows (x64) executable; you do not need to install .NET. Pick one of the options below, then open a **new** terminal and check the install with `n2adr --help`.

### Option 1: winget (recommended)

Requires Windows with [winget](https://learn.microsoft.com/windows/package-manager/winget/) (the "App Installer" from the Microsoft Store).

1. Once, from an **elevated** (administrator) prompt, allow installs from a manifest file:
   ```powershell
   winget settings --enable LocalManifestFiles
   ```
2. Clone or download this repository, then from its root run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\install.ps1
   ```

This downloads `n2adr.exe` from the GitHub release, checks its SHA256 against the manifest, installs it in `C:\Tools\Kaalenco\n2adr` and adds that folder to your PATH. Use `-Location <folder>` to install somewhere else.

To update, pull the repository and run the script again. To remove it, run `winget uninstall Kaalenco.n2adr`.

### Option 2: manual download

1. Download `n2adr.exe` from the [latest release](https://github.com/gjkaal/adr-cli/releases/latest).
2. Put it in a folder of your choice, for example `C:\Tools\Kaalenco\n2adr`.
3. Add that folder to your PATH (user level, no administrator needed):
   ```powershell
   $dir = 'C:\Tools\Kaalenco\n2adr'
   [Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path','User').TrimEnd(';') + ';' + $dir, 'User')
   ```
4. A downloaded file may be blocked by Windows. Unblock it with `Unblock-File "$dir\n2adr.exe"`.

### Using it with an AI tool (MCP)

After installing, register `n2adr mcp` as an MCP server in your AI tool, for example in `.claude/config.json`:

```json
{ "mcpServers": { "n2adr": { "command": "n2adr", "args": ["mcp"] } } }
```

See [AI-Setup.md](AI-Setup.md) for configuring AI-assisted drafting.

## Usage

Common commands (see `adr-cli --help` for the full list):

```bash
adr-cli init                    # create adr.config.json and the initial ADR
adr-cli new --title "..."       # create a new ADR (add --ai to draft Context/Decision/Consequences)
adr-cli new-task --title "..."  # create a new task (add --ai to draft Description/Details)
adr-cli generate-toc            # (re)generate docs/adr-toc.md - a table of every ADR
adr-cli task-toc                # (re)generate docs/tasks-toc.md - a table of every open task
adr-cli mcp                     # run as an MCP server over stdin/stdout
```

`docs/adr-toc.md` and `docs/tasks-toc.md` are generated files - run `generate-toc` / `task-toc` (or the equivalent `adr_generate_toc` / `task_generate_toc` MCP tools) after adding, linking, or changing the status of ADRs or tasks to keep them current.

## Project documentation

| Document | Description |
|----------|-------------|
| [CHANGELOG.md](CHANGELOG.md) | Full version history. |
| [AI-Setup.md](AI-Setup.md) | Configuring AI-assisted drafting for ADRs and tasks. |
| [docs/adr-toc.md](docs/adr-toc.md) | Table of contents for all ADRs. Regenerate with `adr-cli generate-toc`. |
| [docs/tasks-toc.md](docs/tasks-toc.md) | Table of contents for all open tasks. Regenerate with `adr-cli task-toc`. |

## Change log

See [CHANGELOG.md](CHANGELOG.md) for the full history. Current version: **1.0.0.10**.

## Releasing a new version (maintainers)

`installer\build-release.ps1` publishes the single-file `n2adr.exe` and generates the winget manifests in `installer\dist`. The release asset must be exactly the file that was hashed, so do not rebuild between these steps:

```powershell
powershell -ExecutionPolicy Bypass -File installer\build-release.ps1
gh release create v<version> installer\dist\n2adr.exe --title "n2adr <version>"
Copy-Item installer\dist\manifests\*.yaml installer\manifests\
```

Commit the updated `installer\manifests` so `install.ps1` installs the new version. To make `winget install Kaalenco.n2adr` work without a local manifest, submit the manifests to [winget-pkgs](https://github.com/microsoft/winget-pkgs).
