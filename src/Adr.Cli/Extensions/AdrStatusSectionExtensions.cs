using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Adr.Cli.Extensions;

/// <summary>
/// The title and file name needed to render a link line to another ADR.
/// </summary>
public sealed record AdrLinkTarget(string Title, string FileName);

/// <summary>
/// Edits of the '## Status' section that leave everything but the status token and the ADR link
/// lines alone - see RFC 00018. ReplaceMdContent stays a whole-section replace for Context,
/// Decision and Consequences.
/// </summary>
public static partial class AdrStatusSectionExtensions
{
    /// <summary>
    /// A link line as adr_link writes it: "&lt;remark&gt; [00005.Title](./file.md)". The old format
    /// ('.\file', no extension) matches as well, so it is rewritten to the new one.
    /// </summary>
    [GeneratedRegex(@"^(?<remark>\S.*?) \[(?<id>\d{1,6})\.(?<title>.*)\]\((?<path>.*)\)\s*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinkLine();

    /// <summary>
    /// Render a link line: "&lt;remark&gt; [&lt;id:D5&gt;.&lt;title&gt;](./&lt;filename&gt;.md)". A target that
    /// no longer exists keeps its remark and id, with the title '(missing)' and an empty link.
    /// </summary>
    public static string RenderLinkLine(string remark, int targetId, AdrLinkTarget? target)
    {
        return target == null
            ? $"{remark} [{targetId:D5}.(missing)]()"
            : $"{remark} [{targetId:D5}.{target.Title}](./{target.FileName}.md)";
    }

    /// <summary>
    /// Replace only the status token (the first '__Status__' line) in the '## Status' section.
    /// Every other line of the section, including link lines, stays in place. A section without a
    /// token gets one directly below the header. A document without a Status section is returned
    /// unchanged.
    /// </summary>
    public static string[] ReplaceStatusToken(this string[] lines, AdrStatus status)
    {
        if (!TryFindStatusSection(lines, out var start, out var end))
        {
            return lines;
        }

        var result = lines.ToList();
        var token = $"__{status}__";
        for (var i = start + 1; i < end; i++)
        {
            if (IsStatusToken(result[i]))
            {
                result[i] = token;
                return [.. result];
            }
        }

        result.InsertRange(start + 1, ["", token]);
        return [.. result];
    }

    /// <summary>
    /// Make the link lines in the '## Status' section agree with <paramref name="references" />:
    /// every reference (and every ';' separated remark) has exactly one line, rendered in the
    /// current format and in a stable order (by target id). Lines in the AdrLink format are
    /// rewritten; lines in any other format, and link lines for ADRs that are not in
    /// <paramref name="references" />, are kept untouched.
    /// </summary>
    public static string[] ApplyLinkLines(
        this string[] lines,
        IReadOnlyDictionary<int, string> references,
        Func<int, AdrLinkTarget?> resolveTarget)
    {
        if (!TryFindStatusSection(lines, out var start, out var end))
        {
            return lines;
        }

        var section = lines.Skip(start + 1).Take(end - start - 1).ToList();
        var kept = new List<string>();
        var removedAny = false;
        foreach (var line in section)
        {
            var match = LinkLine().Match(line.Trim());
            if (match.Success
                && int.TryParse(match.Groups["id"].Value, out var id)
                && references.ContainsKey(id))
            {
                removedAny = true;
                continue;
            }
            kept.Add(line);
        }

        if (references.Count == 0 && !removedAny)
        {
            return lines;
        }

        while (kept.Count > 0 && string.IsNullOrWhiteSpace(kept[^1]))
        {
            kept.RemoveAt(kept.Count - 1);
        }

        foreach (var (targetId, remarks) in references.OrderBy(r => r.Key))
        {
            foreach (var remark in remarks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                kept.Add(string.Empty);
                kept.Add(RenderLinkLine(remark, targetId, resolveTarget(targetId)));
            }
        }
        // keep one blank line in front of the next header
        kept.Add(string.Empty);

        var result = new List<string>(lines.Take(start + 1));
        result.AddRange(kept);
        result.AddRange(lines.Skip(end));
        return [.. result];
    }

    /// <summary>
    /// Look up the title and file name for each referenced ADR. A missing record maps to null.
    /// </summary>
    public static async Task<Dictionary<int, AdrLinkTarget?>> ResolveLinkTargetsAsync(
        this IAdrRecordRepository repository,
        IEnumerable<int> targetIds)
    {
        var targets = new Dictionary<int, AdrLinkTarget?>();
        foreach (var id in targetIds.Distinct())
        {
            var meta = await repository.ReadMetadataAsync(id);
            targets[id] = meta == null || string.IsNullOrEmpty(meta.FileName)
                ? null
                : new AdrLinkTarget(meta.Title, meta.FileName);
        }
        return targets;
    }

    private static bool IsStatusToken(string line)
    {
        var text = line.Trim();
        return text.Length > 4 && text.StartsWith("__", StringComparison.Ordinal) && text.EndsWith("__", StringComparison.Ordinal);
    }

    private static bool TryFindStatusSection(string[] lines, out int start, out int end)
    {
        start = Array.FindIndex(lines, l => l.Trim().Equals("## Status", StringComparison.OrdinalIgnoreCase));
        end = lines.Length;
        if (start < 0)
        {
            return false;
        }

        for (var i = start + 1; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("## ", StringComparison.Ordinal))
            {
                end = i;
                break;
            }
        }
        return true;
    }
}
