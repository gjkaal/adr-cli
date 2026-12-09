# 00017. Parse the full Context section from markdown instead of stopping at the first blank line

2026-10-15

## Status

__Proposed__

Related to [00016.adr_init must not overwrite an existing adr.config.json or set the tasks folder to the ADR folder](.\00016-adr_init-must-not-overwrite-an-existing-adr.config.json-or-set-the-tasks-folder-to-the-adr-folder)

## Context

Bug, reproduced 2026-10-15 in C:\git\adr-cli while writing ADR 00016. ADR 00016 was created with adr_new and a multi-paragraph Context (an intro, a bullet list, a numbered list of causes and a workaround paragraph); its .json held the full Context. After one sentence was added to the markdown Context by hand, adr_sync (record: 16), as prescribed by adr_workflow_guide item 2, reported "Metadatafile ... is modified" and left a .json Context of 814 characters: only the first paragraph, with the bullet lines joined into one line. The markdown is intact; the metadata lost everything after the first blank line, including the sentence the sync was meant to pick up.

Cause, verified in source:
1. AdrRecordExtensions.UpdateFromMarkdown (AdrRecordExtensions.cs lines 403-422) reads the Context section line by line and breaks on the first empty line, then joins the remaining lines with a single space. Decision and Consequences in the same method are read in full (string.Join(Environment.NewLine, ...)), so Context is the only section treated as a single paragraph.
2. adr_sync persists the truncated value and reports it as a normal modification, so the caller has no reason to check the .json.
3. The same parser is used on other paths:
   - AdrGitHubSync.LoadFullAdrAsync (AdrGitHubSync.cs line 383) overwrites the full .json Context with the truncated one before export, so GitHubProjectsAdrSyncProvider builds issue bodies (line 80) and compares local content hashes (line 181) from the first paragraph only. adr_find through that path (line 340) also only searches the first paragraph.
   - AdrLink rebuilds metadata from markdown when a record has no .json (lines 106, 112, 170) and stores the truncated Context.
4. The .json Context format depends on which tool last wrote it: adr_new stores the text as supplied (newlines kept), adr_sync stores a flattened single paragraph. adr_list -verbose and adr_find, which read the .json, show different text for equivalent records.

Workaround: none without hand-editing the .json, which adr_workflow_guide forbids. ADR 00016 is left with a truncated .json Context in this repository as a reproduction.

## Decision

1. Read the whole Context section. UpdateFromMarkdown takes every line between '## Context' and the next '## ' header, the same way it already reads Decision and Consequences, trims leading and trailing blank lines, and keeps the inner line breaks and blank lines.
2. Store one line-ending style. Context in .json is joined with "\n" (not Environment.NewLine), so metadata written on Windows and on Linux/macOS is identical and does not produce diffs or hash mismatches between platforms. adr_new normalizes a supplied Context the same way.
3. Repair through adr_sync. With the corrected parser, adr_sync (all records) restores the full Context for every record that a previous sync truncated, because the markdown still holds the complete text. No separate migration command is needed; the release note tells users to run it once.
4. Add regression tests for UpdateFromMarkdown: a Context with several paragraphs, a bullet list and a numbered list round-trips from markdown to metadata unchanged; a Context followed directly by '## Decision' stops at that header; Decision and Consequences are unaffected.

Out of scope: the export body format itself (AdrBodyFormat) and conflict handling for issues already exported with a truncated Context; those follow from ADR 00009/00010 once the local value is correct.

## Consequences

*Pro's:*
- adr_sync becomes safe after a hand edit of Context, which is the workflow adr_workflow_guide prescribes.
- adr_list -verbose, adr_find and the GitHub export see the same Context a reader sees in the markdown.
- The .json Context no longer depends on which tool wrote it last.

*Con's:*
- The first adr_sync after upgrading rewrites the .json of every record whose Context has more than one paragraph; in adr-cli itself that includes 00016 and any record previously synced or exported.
- ADRs already exported to GitHub with a truncated Context will show a local/remote content difference on the next adr_export, because the local hash changes. That is the correct outcome, but users will see it as a batch of updates or conflicts.
- adr_list -verbose prints the Context on one line today; a multi-line Context makes that output longer. The verbose formatter may need to indent or shorten it.



