using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Formats values as YAML scalars, quoting only when a plain scalar would change their meaning.
/// </summary>
internal static class YamlScalarQuoter
{
    /// <summary>
    /// Formats <paramref name="value"/> as a YAML scalar, quoting it only when required.
    /// </summary>
    /// <param name="value">The raw value to format.</param>
    /// <returns>The plain, single-quoted, or double-quoted representation of <paramref name="value"/>.</returns>
    public static string Quote(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (IsPlainSafe(value))
        {
            return value;
        }

        if (value.Any(char.IsControl))
        {
            return DoubleQuote(value);
        }

        return $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    /// <summary>
    /// Determines whether <paramref name="value"/> can be written as a plain YAML scalar.
    /// </summary>
    /// <param name="value">The non-empty value to inspect.</param>
    /// <returns><see langword="true"/> when the value needs no quotes; otherwise <see langword="false"/>.</returns>
    private static bool IsPlainSafe(string value)
    {
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) || char.IsDigit(value[0]))
        {
            return false;
        }

        if (value[0] is '-' or '+' or '.' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#'
            or '&' or '*' or '!' or '|' or '>' or '%' or '@' or '`' or '\'' or '"')
        {
            return false;
        }

        if (value.EndsWith(':') || value.Any(char.IsControl))
        {
            return false;
        }

        if (value.Contains(": ", StringComparison.Ordinal)
            || value.Contains(" #", StringComparison.Ordinal)
            || value.Contains('\n')
            || value.Contains('\r')
            || value.Contains('\t'))
        {
            return false;
        }

        return !value.Equals("null", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("~", StringComparison.Ordinal)
            && !value.Equals("true", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("false", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("no", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("on", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("off", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Double-quotes <paramref name="value"/>, escaping control characters and quotes.
    /// </summary>
    /// <param name="value">The value that contains control characters.</param>
    /// <returns>A double-quoted YAML scalar.</returns>
    private static string DoubleQuote(string value)
    {
        StringBuilder builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (char.IsControl(character))
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }
}
