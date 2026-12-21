using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using System.Text.RegularExpressions;

namespace EZTBM.Copilot.AiService.Orchestration
{

/// <summary>
/// Brief 5.1 step 7: "check each number in the answer appears in the tool results, log a
/// warning if not." Deliberately simple and non-blocking (warning only, never fails the
/// request) — Iteration 1 scope.
///
/// Fixed after live production testing surfaced two real false-positive bugs that made this
/// fire on nearly every real, correct answer:
/// 1. Comparison was by normalized STRING, not numeric VALUE -- a tool result serializes
///    "4181667.0" (Newtonsoft's default decimal formatting) while the model's prose says
///    "$4,181,667" (no trailing ".0"). After stripping $/commas these are the strings
///    "4181667.0" vs "4181667" -- never equal, even though they're the same number. Now
///    compared as parsed decimal values (decimal equality ignores trailing-zero scale), so
///    4181667.0m == 4181667m == 4181667.00m all correctly match.
/// 2. The regex matched digits embedded in identifiers with no word boundary check -- "CC300"
///    extracted "300" as if it were a claimed numeric value, flagging it as unmatched on every
///    answer that merely mentions the cost center's own code. Fixed with a negative lookbehind
///    so a number directly preceded by a letter (no space) is never extracted as a token.
/// 3. The model routinely abbreviates large dollar figures ("$1.52M" for $1,523,445) -- a real,
///    desirable behavior for readability, not a hallucination. An abbreviation is inherently
///    lossy (rounded to a couple of significant figures), so exact-value matching alone will
///    never recognize it as the same number. Fixed by parsing K/M/B suffixes into their full
///    value, then matching with a tolerance wide enough to accept legitimate rounding but still
///    catch a genuinely wrong figure.
/// </summary>
public static class AnswerValidator
{
    // Matches integers/decimals, optionally with thousands separators, a leading $ or trailing %,
    // or a trailing K/M/B magnitude suffix (e.g. "$1.52M"). (?<![A-Za-z0-9]) excludes digits
    // glued onto a letter or another digit -- not just the first character of an embedded run
    // like the "300" in "CC300", but every position inside it, so the regex engine can't
    // "restart" partway through (e.g. matching a bare "00" after correctly skipping the "3").
    private static readonly Regex NumberToken =
        new Regex(@"(?<![A-Za-z0-9])[\$]?-?\d[\d,]*(?:\.\d+)?(?:%|[KkMmBb](?![A-Za-z]))?", RegexOptions.Compiled);

    // Legitimate rounding from abbreviation (e.g. "$1.52M" for $1,523,445) can be off by up to
    // roughly half a percent of the true value at 2-3 significant figures; 1% plus a small flat
    // allowance covers that without being so loose it stops catching real hallucinations.
    private const decimal RelativeTolerance = 0.01m;
    private const decimal AbsoluteTolerance = 1m;

    /// <summary>
    /// Returns null if every numeric token in <paramref name="answer"/> also appears (by value,
    /// within tolerance) somewhere in the concatenated tool-result JSON for this request;
    /// otherwise returns a short warning message listing the unmatched tokens.
    /// </summary>
    public static string Validate(string answer, IReadOnlyList<string> toolResultJsons)
    {
        if (string.IsNullOrWhiteSpace(answer)) return null;

        var haystack = string.Join(" ", toolResultJsons);
        var haystackNumbers = NumberToken.Matches(haystack)
            .Select(m => TryParseValue(m.Value))
            .Where(v => v.HasValue)
            .Select(v => v.Value)
            .Distinct()
            .ToList();

        var unmatched = NumberToken.Matches(answer)
            .Select(m => m.Value)
            .Select(raw => (raw, val: TryParseValue(raw)))
            .Where(t => t.val.HasValue && !haystackNumbers.Any(h => IsWithinTolerance(t.val.Value, h)))
            .Select(t => t.raw)
            .Distinct()
            .ToList();

        if (unmatched.Count == 0) return null;
        return $"Answer contains numbers not found in any tool result for this request: {string.Join(", ", unmatched)}";
    }

    // A raw tool payload always has this status field; seeing it verbatim in the final answer
    // means the model echoed JSON instead of composing prose -- exactly the "unexpected response
    // format" failure mode rule 7 (never mention tools/JSON) is meant to prevent.
    private static readonly Regex RawToolPayloadShape =
        new Regex(@"""status""\s*:\s*""(ok|error|not_authorized)""", RegexOptions.Compiled);

    /// <summary>
    /// Non-blocking (same as <see cref="Validate"/>): flags an answer that is empty/whitespace,
    /// or that leaks a raw tool-result JSON shape verbatim instead of natural-language prose.
    /// Both are "unexpected response format" failures distinct from the numeric-grounding check.
    /// </summary>
    public static string ValidateFormat(string answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return "Answer was empty.";

        if (RawToolPayloadShape.IsMatch(answer))
            return "Answer appears to contain raw tool-result JSON instead of natural-language text.";

        return null;
    }

    private static bool IsWithinTolerance(decimal value, decimal haystackValue)
    {
        var diff = Math.Abs(value - haystackValue);
        var allowed = Math.Max(AbsoluteTolerance, Math.Abs(haystackValue) * RelativeTolerance);
        return diff <= allowed;
    }

    private static decimal? TryParseValue(string token)
    {
        var cleaned = token.Trim();
        if (cleaned.Length == 0) return null;

        var multiplier = 1m;
        var last = cleaned[cleaned.Length - 1];
        if (last == 'K' || last == 'k') { multiplier = 1_000m; cleaned = cleaned.Substring(0, cleaned.Length - 1); }
        else if (last == 'M' || last == 'm') { multiplier = 1_000_000m; cleaned = cleaned.Substring(0, cleaned.Length - 1); }
        else if (last == 'B' || last == 'b') { multiplier = 1_000_000_000m; cleaned = cleaned.Substring(0, cleaned.Length - 1); }
        else { cleaned = cleaned.TrimEnd('%'); }

        cleaned = cleaned.Replace("$", "").Replace(",", "");
        if (cleaned.Length == 0) return null;

        return decimal.TryParse(cleaned, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d)
            ? (decimal?)(d * multiplier)
            : null;
    }
}
}
