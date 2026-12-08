using System.Text.RegularExpressions;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Compares work item identity values after accounting for the <c>DisplayName &lt;uniqueName&gt;</c>
/// rendering TFS returns for identity fields, so idempotent runs do not report false-positive updates.
/// </summary>
/// <remarks>
/// The comparison only applies when the server value looks like a TFS identity: a display name
/// followed by an angle-bracketed account or e-mail containing <c>\</c> or <c>@</c>. Outgoing
/// payloads are never rewritten; this type is used exclusively by client-side diffing.
/// </remarks>
internal static partial class IdentityValueComparer
{
    /// <summary>
    /// Determines whether <paramref name="value"/> is rendered as a TFS identity string.
    /// </summary>
    /// <param name="value">The field value reported by the server.</param>
    /// <returns>
    /// <see langword="true"/> when the value is <c>DisplayName &lt;uniqueName&gt;</c> with a unique
    /// name containing <c>\</c> or <c>@</c>.
    /// </returns>
    public static bool IsIdentityValue(string? value) =>
        value is not null && TryParseIdentity(Normalize(value), out _, out _);

    /// <summary>
    /// Determines whether <paramref name="current"/> and <paramref name="desired"/> represent the
    /// same identity value.
    /// </summary>
    /// <param name="current">The value reported by the server.</param>
    /// <param name="desired">The value declared in the manifest.</param>
    /// <returns>
    /// <see langword="true"/> when a display-only <paramref name="desired"/> matches the display name
    /// of <paramref name="current"/>, or when both sides carry the same full identity; otherwise
    /// <see langword="false"/>.
    /// </returns>
    public static bool AreEquivalent(string? current, string? desired)
    {
        if (ReferenceEquals(current, desired))
        {
            return true;
        }

        string normalizedCurrent = Normalize(current);
        string normalizedDesired = Normalize(desired);

        if (normalizedCurrent.Length == 0 || normalizedDesired.Length == 0)
        {
            return normalizedCurrent.Length == normalizedDesired.Length;
        }

        if (!TryParseIdentity(normalizedCurrent, out string displayName, out _))
        {
            return string.Equals(normalizedCurrent, normalizedDesired, StringComparison.Ordinal);
        }

        // A full identity in the manifest, for example switching accounts with the same display name,
        // is compared in full so the change still produces an update.
        return HasAngleBracketSuffix(normalizedDesired)
            ? string.Equals(normalizedCurrent, normalizedDesired, StringComparison.OrdinalIgnoreCase)
            : string.Equals(displayName, normalizedDesired, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : WhitespaceRegex().Replace(value, " ").Trim();

    private static bool HasAngleBracketSuffix(string value)
    {
        int open = value.IndexOf('<');
        return open >= 0 && value.IndexOf('>', open + 1) > open;
    }

    private static bool TryParseIdentity(string value, out string displayName, out string uniqueName)
    {
        Match match = IdentityRegex().Match(value);
        if (!match.Success || match.Groups["identity"].ValueSpan.IndexOfAny('\\', '@') < 0)
        {
            displayName = string.Empty;
            uniqueName = string.Empty;
            return false;
        }

        displayName = match.Groups["display"].Value.Trim();
        uniqueName = match.Groups["identity"].Value;
        return true;
    }

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"^(?<display>[^<>]*?)\s*<(?<identity>[^<>]+)>\s*$", RegexOptions.None, 1000)]
    private static partial Regex IdentityRegex();
}
