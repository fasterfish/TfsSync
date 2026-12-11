using System.Text;

namespace TfsSync.Core.Application;

/// <summary>
/// Expands <c>{{name}}</c> placeholders in manifest text using declared string variables.
/// </summary>
/// <remarks>
/// Interpolation is a single pass: values inserted from variables are never scanned again, so a
/// variable may safely contain literal braces. <c>\{{</c> emits a literal <c>{{</c>, and single
/// braces outside a placeholder are copied verbatim.
/// </remarks>
public static class TemplateInterpolator
{
    /// <summary>
    /// Determines whether <paramref name="name"/> is a valid variable name.
    /// </summary>
    /// <param name="name">The candidate variable name.</param>
    /// <returns>
    /// <see langword="true"/> when the name is non-empty, starts with an ASCII letter or <c>_</c>,
    /// and contains only ASCII letters, digits, <c>_</c>, or <c>-</c>.
    /// </returns>
    public static bool IsValidVariableName(string? name)
    {
        if (string.IsNullOrEmpty(name) || (!char.IsAsciiLetter(name[0]) && name[0] != '_'))
        {
            return false;
        }

        foreach (char character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_' && character != '-')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Interpolates every <c>{{name}}</c> placeholder in <paramref name="text"/>.
    /// </summary>
    /// <param name="text">The text that may contain placeholders.</param>
    /// <param name="variables">The declared variables; lookup is ordinal.</param>
    /// <param name="location">The issue location reported for malformed or undefined placeholders.</param>
    /// <param name="issues">The issue list that receives <see cref="ValidationCodes.UndefinedVariable"/>
    /// and <see cref="ValidationCodes.InvalidVariable"/> errors.</param>
    /// <returns>The interpolated text.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static string Interpolate(
        string text,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(variables);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(issues);

        StringBuilder builder = new(text.Length);
        int index = 0;
        while (index < text.Length)
        {
            char current = text[index];
            if (current == '\\' && index + 2 < text.Length && text[index + 1] == '{' && text[index + 2] == '{')
            {
                builder.Append("{{");
                index += 3;
                continue;
            }

            if (current != '{' || index + 1 >= text.Length || text[index + 1] != '{')
            {
                builder.Append(current);
                index++;
                continue;
            }

            int close = text.IndexOf("}}", index + 2, StringComparison.Ordinal);
            if (close < 0)
            {
                issues.Add(CreateIssue(
                    ValidationCodes.InvalidVariable,
                    "Unterminated '{{' placeholder; close it with '}}' or escape it as '\\{{'.",
                    location));
                builder.Append(text.AsSpan(index));
                break;
            }

            string name = text[(index + 2)..close];
            if (!IsValidVariableName(name))
            {
                issues.Add(CreateIssue(
                    ValidationCodes.InvalidVariable,
                    $"'{name}' is not a valid variable name; use [A-Za-z_][A-Za-z0-9_-]*.",
                    location));
            }
            else if (variables.TryGetValue(name, out string? value))
            {
                builder.Append(value);
            }
            else
            {
                issues.Add(CreateIssue(
                    ValidationCodes.UndefinedVariable,
                    $"Variable '{name}' is not declared in vars or --var overrides.",
                    location));
            }

            index = close + 2;
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reports every variable key that is not a valid variable name.
    /// </summary>
    /// <param name="variables">The variables to validate, or <see langword="null"/> when none were supplied.</param>
    /// <param name="locationPrefix">The location prefix, for example <c>vars</c> or <c>--var</c>.</param>
    /// <param name="issues">The issue list that receives <see cref="ValidationCodes.InvalidVariable"/> errors.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void ValidateVariables(
        IReadOnlyDictionary<string, string>? variables,
        string locationPrefix,
        List<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(locationPrefix);
        ArgumentNullException.ThrowIfNull(issues);

        if (variables is null)
        {
            return;
        }

        foreach (string name in variables.Keys)
        {
            if (!IsValidVariableName(name))
            {
                issues.Add(CreateIssue(
                    ValidationCodes.InvalidVariable,
                    $"'{name}' is not a valid variable name; use [A-Za-z_][A-Za-z0-9_-]*.",
                    $"{locationPrefix}.{name}"));
            }
        }
    }

    private static ValidationIssue CreateIssue(string code, string message, string location) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = code,
        Message = message,
        Location = location,
    };
}
