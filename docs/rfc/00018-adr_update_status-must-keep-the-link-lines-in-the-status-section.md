# 00018. adr_update_status must keep the link lines in the Status section

2026-10-15

## Status

__Proposed__

Amends [00014.Own an ADR's status transitions and keep markdown/metadata in agreement](../adr/00014-own-an-adr's-status-transitions-and-keep-markdown-metadata-in-agreement.md)

Related to [00003.Linking ADR's is a wa to tie ADR's together](../adr/00003-linking-adr's-is-a-wa-to-tie-adr's-together.md)

Depends on [00017.Parse the full Context section from markdown instead of stopping at the first blank line](./00017-parse-the-full-context-section-from-markdown-instead-of-stopping-at-the-first-blank-line.md)

Implementation order: 00017 first (the section parser fix), then this record. It is independent of 00016.

## Context

Bug, found in C:\git\n2-terminal (handover 2026-10-15) and verified in source on 2026-10-15. adr_link records a relationship in the source ADR's metadata (References) and as a line under its '## Status' section ("Amends [00005...]"), per ADR 00003. adr_update_status (ADR 00014) changes the status and rewrites the '## Status' section. After adr_update_status on an ADR that has links, the markdown Status section holds only the status token; the link lines are gone, while References in the .json still lists them. In n2-terminal this was worked around by always setting the status before adding links (ADRs 00016-00028).

Cause, verified in source:
1. AdrNew.UpdateStatusAsync (src/Adr.Cli/CommandHandlers/AdrNew.cs line 232) calls content.ReplaceMdContent("Status", [$"__{status}__"]).
2. ReplaceMdContent (src/Adr.Cli/Extensions/AdrRecordExtensions.cs lines 236-278) drops every line between the '## Status' marker and the next '## ' header and writes only the new content. The link lines that AdrLink writes there with AddTextAtMdElement("Status", linkText) (src/Adr.Cli/CommandHandlers/AdrLink.cs line 123) are part of that block, so they are removed.
3. Metadata and markdown then disagree, which ADR 00003 ("link/rlink update both files in the same operation") and ADR 00014 ("keep markdown/metadata in agreement") are meant to prevent. A later adr_link to the same target appends to References and writes a fresh line, so the loss is silent until someone reads the markdown.
4. The copy/revision path in AdrRecordRepository (src/Adr.Cli/AdrRecordRepository.cs line 88) uses the same replace on the copied content. There dropping the source's links is arguably intended, because the new record gets its own Supersedes or Copied from link afterwards, but it is not stated anywhere.
5. The status log is not written to the markdown either; only the current status token is.

Workaround: set the status before adding links, or re-run adr_link for every reference after each status change (the remark is de-duplicated in metadata, and the markdown line is re-added).

## Decision

1. Replace only the status token. UpdateStatusAsync replaces only the status line (the first '__<Status>__' line) in the '## Status' section and keeps every other line of that section in place. A dedicated helper (for example ReplaceStatusToken) does this; ReplaceMdContent stays a whole-section replace for Context, Decision and Consequences. This is the primary mechanism and alone fixes the reported bug.
2. Metadata is the source for repair only. Whenever a tool writes the Status section it also checks the link lines against References in the metadata and adds any that are missing, one line per reference in a stable order, in the format "<remark> [<id:D5>.<title>](./<filename>.md)". Lines in the Status section that do not match the AdrLink format are never touched or removed, so a hand-written note under Status survives. This repairs files that already lost their lines: the next status change restores them. The target uses a forward slash and the .md extension so it resolves in GitHub and other markdown viewers; existing lines in the old format ('.\<filename>', no extension) are rewritten to the new one the first time.
3. Idempotent linking. AdrLink renders the link lines from References as in decision 2 instead of appending with AddTextAtMdElement, so linking the same target twice no longer adds a duplicate markdown line (today the remark is de-duplicated in metadata but the markdown line is appended again).
4. State the copy/revision behaviour. adr_copy and adr_new with revisionFor start the new record without the source's links and then add their own Supersedes or Copied from link; this is documented in the tool descriptions instead of being a side effect of the status replace.
5. Link text comes from the target's current metadata. Title and filename are read from the target record when the line is rendered, so a renamed target gets an updated line instead of stale text; a target that no longer exists keeps its remark and id and is marked '(missing)'.
6. The status log stays in the metadata. Logs in the .json are intentionally not written to the markdown; the Status section holds the current status token and the link lines. Context item 5 is recorded as a decision, not a defect.
7. Relation to ADR 00014. This amends 00014 only in how the Status section is written (token replaced, other lines kept). Ownership of status transitions and the markdown/metadata agreement rule in 00014 are unchanged.
8. Regression tests:
   - adr_update_status on an ADR with two links keeps both link lines and the References in the .json;
   - adr_link twice to the same target produces one markdown line;
   - an ADR whose markdown lost its link lines gets them back on the next status change;
   - Context, Decision and Consequences are unchanged by a status change.

## Consequences

*Pro's:*
- Status changes no longer silently break the markdown/metadata agreement that ADRs 00003 and 00014 promise.
- Repositories that already lost link lines are repaired by the next status change, without hand edits.
- Re-running adr_link becomes safe (no duplicate lines).

*Con's:*
- Link lines that match the AdrLink format are regenerated from metadata, so a hand-reworded line in that format is lost; lines in any other format are kept. adr_workflow_guide already says to use adr_link instead of writing reference lines by hand.
- The order of link lines may change once on the first rewrite (stable order from References instead of insertion order in the file).
- Two code paths (ReplaceMdContent for sections, a status/link renderer for Status) need to be kept apart in tests.





