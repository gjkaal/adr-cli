# 00015. Repair legacy ADR metadata without a Status and stop adr_generate_toc from overwriting the documented status

2026-10-08

## Status

__Proposed__

Extends [00014.Own an ADR's status transitions and keep markdown/metadata in agreement](../adr/00014-own-an-adr's-status-transitions-and-keep-markdown-metadata-in-agreement.md)

## Context

Bug, reproduced 2026-10-08 in C:\git\mediachoice\pipeline-templates: regenerating the TOC (adr_generate_toc, and again implicitly through adr_update_status) unexpectedly flipped seven existing ADRs (00001-00007 and 00011) from "Proposed" to "New" in docs/adr-toc.md, while their markdown says __Accepted__ (00001-00007) or __New__ (00011).

Cause, verified in source:
1. Legacy metadata. Before ADR 00014, AdrStatus.New was the enum's zero value and the .json serializer uses JsonIgnoreCondition.WhenWritingDefault, so a record written while its status was New lost its Status property. ADR 00014 reserved None = 0 for new writes, but did not repair .json files written before that. In pipeline-templates, 00001-00007 and 00011 have no Status property at all; 00009 and 00010 (written later) do, and kept "Proposed".
2. The TOC trusts only the .json. AdrInit.GenerateTocAsync reads each record through ReadMetadataAsync and prints record.Status. A .json without Status deserializes to AdrRecord's C# default, AdrStatus.New (AdrRecord.cs line 28). The markdown '## Status' section, the status a reader actually sees, is never consulted, and nothing reports the disagreement.
3. The TOC is rewritten wholesale. Every regeneration, including the automatic one in adr_update_status, rewrites every row, so a call about one ADR silently changes the status shown for unrelated ADRs. The caller only notices by reading the diff.
4. A record with markdown but no .json (pipeline-templates 00008) is skipped without any message (record == null -> continue), so it is missing from the TOC entirely.

Workaround used: restore adr-toc.md from git and add the new row by hand, against the file's own "auto generated" header.

## Decision

1. Read the status from the markdown when the metadata has none. When a record's .json has no Status (deserializes to the default) or None, ReadMetadataAsync (or GenerateTocAsync) takes the status from the markdown '## Status' section instead of defaulting to New. The markdown is what readers and reviewers see, and for legacy records it is the only correct source.
2. Repair the metadata. adr_sync (and the CLI equivalent) backfills a missing or None Status in .json from the markdown, and reports every record it changed. This removes the legacy drift once, instead of compensating for it on every read.
3. Report disagreement instead of hiding it. When .json and markdown both have a status and they differ, adr_generate_toc keeps generating but returns a warning naming each record and both values, so a caller sees it in the tool result rather than only in the diff.
4. Do not drop records silently. A markdown record without a .json is listed in the TOC from its markdown (title and status), or at least reported in the tool result, instead of being skipped.

Out of scope: lifecycle validation of status transitions (left open by ADR 00014).

## Consequences

*Pro's:*
- adr_generate_toc and adr_update_status stop changing the status shown for records nobody touched; regenerating a TOC becomes safe to do without reviewing every row.
- Legacy repositories are repaired by one adr_sync, and the TOC agrees with the documents.
- Drift that remains (a hand-edited markdown status) is visible in the tool result.

*Con's:*
- Markdown becomes a status source again for records without metadata status, which ADR 00014 had moved away from; the precedence (metadata first, markdown only when metadata has none) must be documented in adr_workflow_guide so it is not mistaken for two equal sources.
- adr_sync starts writing .json files in existing repositories; the first run after upgrading produces a diff in every affected repository (for pipeline-templates: 8 files).
- Parsing the '## Status' section relies on the template's '__Status__' formatting; a record that does not follow it still falls back to New, now with a warning.



