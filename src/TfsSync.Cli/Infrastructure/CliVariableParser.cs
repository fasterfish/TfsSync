using System.Collections.Frozen;
using TfsSync.Core.Application;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Parses repeatable <c>--var key=value</c> command-line assignments into variable overrides.
/// </summary>
internal static class CliVariableParser
{
    /// <summary>
    /// Parses <paramref name="rawAssignments"/> into an ordinal variable dictionary.
    /// </summary>
    /// <param name="rawAssignments">The raw <c>--var</c> arguments, or <see langword="null"/> when none were passed.</param>
    /// <returns>
    /// A successful result with the parsed variables, or a failed result containing
    /// <see cref="ValidationCodes.InvalidVariable"/> issues when an assignment is malformed.
    /// </returns>
    /// <remarks>
    /// Each entry splits on the first <c>=</c>, so values may contain <c>=</c> or be empty. Repeated
    /// keys overwrite earlier values (last wins).
    /// </remarks>
    public static Result<IReadOnlyDictionary<string, string>> Parse(IReadOnlyList<string>? rawAssignments)
    {
        if (rawAssignments is null || rawAssignments.Count == 0)
        {
            return Result.Ok<IReadOnlyDictionary<string, string>>(FrozenDictionary<string, string>.Empty);
        }

        List<ValidationIssue> issues = [];
        Dictionary<string, string> variables = new(StringComparer.Ordinal);
        foreach (string assignment in rawAssignments)
        {
            int separator = assignment.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                issues.Add(CreateIssue(
                    "--var",
                    $"--var expects KEY=VALUE; '{assignment}' is malformed."));
                continue;
            }

            string key = assignment[..separator];
            string value = assignment[(separator + 1)..];
            if (!TemplateInterpolator.IsValidVariableName(key))
            {
                issues.Add(CreateIssue(
                    $"--var.{key}",
                    $"'{key}' is not a valid variable name; use [A-Za-z_][A-Za-z0-9_-]*."));
                continue;
            }

            variables[key] = value;
        }

        if (issues.Count > 0)
        {
            return Result.Fail<IReadOnlyDictionary<string, string>>(issues);
        }

        return Result.Ok<IReadOnlyDictionary<string, string>>(variables.ToFrozenDictionary(StringComparer.Ordinal));
    }

    private static ValidationIssue CreateIssue(string location, string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.InvalidVariable,
        Message = message,
        Location = location,
    };
}
