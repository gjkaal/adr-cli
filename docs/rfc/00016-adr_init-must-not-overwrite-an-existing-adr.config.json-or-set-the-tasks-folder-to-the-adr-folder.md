# 00016. adr_init must not overwrite an existing adr.config.json or set the tasks folder to the ADR folder

2026-10-15

## Status

__Proposed__

## Context

Bug, reproduced 2026-10-15 in C:\git\n2-terminal (n2adr MCP, adr_init called without arguments). The repository had a scaffolded adr.config.json ("Tasks": "docs\\tasks", lowercase "ai" section with provider/endpoint/deploymentName) and a docs/adr folder containing only Initialized.txt. adr_init created ADR 00001 as expected, but also rewrote adr.config.json:
- "Tasks" changed from "docs\\tasks" to "docs\\adr".
- All keys were re-cased to PascalCase ("ai" -> "Ai", "provider" -> "Provider", ...).
- An empty "ApiKeyName": "" was added to the ai section.
The tool result only said "Initialization complete, initial ADR is created in ...", so the config change was visible only in git status. Left unnoticed, every task created afterwards lands in docs\adr next to the ADRs, mixing two record types in one folder.

Cause, verified in source:
1. Copy-paste error in AdrInit.InitializeAsync (AdrInit.cs line 84): projectRootPath = GetPathWithDefault(adrRootPath, ...). The first argument should be projectRootPath. Because adrRootPath is already resolved to a non-empty value on line 83, the tasks folder always equals the ADR folder: the prjRoot argument (MCP) / --prjRoot (CLI) is ignored, and so is the Tasks value already in adr.config.json.
2. The existing config is replaced wholesale. InitializeAsync calls settings.Write() (AdrSettings.cs line 511), which serializes the complete AdrSettingsFile with default PascalCase naming and WhenWritingDefault (empty strings are not default, so ApiKeyName: "" is written). Reading is case-insensitive, so the re-casing is harmless functionally but produces a noisy diff, and any value init derived wrongly (item 1) is persisted.
3. The guard does not cover the config. RepositoryInitialized() only checks for an existing ADR .md, so a repository with a config and an empty (or pre-created) ADR folder counts as uninitialized and line 96 writes the config. The adr_init tool description promises it is "safe to call again ... does nothing rather than overwriting them", which holds for ADR files but not for adr.config.json.
4. The documented default disagrees with the code. The MCP prjRoot description (AdrMcpServer.cs line 105), the User manual (line 118) and CLAUDE.md say 'docs\planning'; AdrSettings.DefaultTasksPath is '\docs\tasks'. This already affects adr-cli itself: its adr.config.json has "Tasks": "", which resolves to '\docs\tasks', while its task records live in docs\planning. Writing this ADR (adr_new, adr_update_status) created an empty docs\tasks folder with an Initialized.txt marker in this repository, and the task_* tools here look in the wrong folder.

Workaround used: git restore adr.config.json, then adr_set_context to reload it (n2adr then reported tasks=docs\tasks again).

## Decision

1. Fix the tasks folder resolution. AdrInit.cs line 84 uses projectRootPath as the first argument of GetPathWithDefault. Add unit tests: init without arguments keeps the Tasks value from an existing config; init with prjRoot uses that value; init without arguments and without a config uses DefaultTasksPath - in none of these cases does the tasks folder silently equal the ADR folder.
2. Do not rewrite an existing adr.config.json. When a config exists, adr_init uses its folders and only creates the missing ADR 00001 (and templates). If explicit arguments (adrRoot, tmpRoot, prjRoot) conflict with the existing config, adr_init fails with a message naming each conflicting key and both values, instead of overwriting. The config is only written when none exists. A folder that holds only the Initialized.txt marker counts as having no ADR records. In CLI mode a conflict exits with a non-zero code; in MCP mode the tool result is an error.
3. Write new configs in the documented shape. When Write() does create a config, use camelCase property names (matching the User manual examples) and omit empty strings in the ai section, so a freshly written config looks like the documented one.
4. Report what init used. The result string names the config file and the ADR, template and tasks folders it resolved, and whether the config was created or left unchanged, so a caller sees folder changes in the tool result rather than only in git status.
5. Align the documented default with the code: 'docs\tasks'. Update the MCP prjRoot description, the User manual and CLAUDE.md. Changing the code default to 'docs\planning' instead would silently move tasks for every existing repository whose config has no Tasks key.

6. Fix this repository's own config. Tasks never live in the ADR folder; they live in a 'tasks' folder. adr-cli's adr.config.json gets an explicit "Tasks": "docs\\tasks" and its task records move from docs\planning to docs\tasks, so the repository follows the documented default (decision 5).
7. Detect affected repositories. adr_set_context and adr_init warn when the resolved tasks folder equals the ADR folder, naming the config file, so repositories damaged by earlier versions are noticed without reading git status.

Separability: decisions 1, 2 and 4 are the fix for the reported bug and belong together. Decisions 3 (camelCase for new configs) and 5 (documented default) can be accepted or rejected independently; if 3 is rejected, new configs keep the PascalCase output of today.

Out of scope: a general config-editing command (adr_init stays a one-time setup; adr_set_context stays read-only with respect to the config).

## Consequences

*Pro's:*
- adr_init becomes genuinely safe to call on a scaffolded repository, as its tool description already promises.
- The prjRoot / --prjRoot option starts working; until now it was ignored in every call.
- Folder decisions are visible in the tool result, so an agent or user can catch a wrong value immediately.
- Documentation and code agree on where tasks live.

*Con's:*
- Repositories initialized with an affected version already have "Tasks": "docs\\adr" (or the configured ADR folder) in their config, and possibly tasks stored there. The fix does not repair them; this needs a release note telling users to check their config and move any task files.
- Failing on conflicting arguments is stricter than today: a script that re-runs init with different folders to "reconfigure" a repository now gets an error and must edit adr.config.json instead.
- Switching new configs to camelCase changes the shape of files written by future inits; existing PascalCase configs keep working because reading is case-insensitive, but repositories will contain both styles.


