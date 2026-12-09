using System.Reflection;
using System.Text.RegularExpressions;
using TfsSync.Core.Domain;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Domain;

public sealed partial class ValidationCodesParityTests
{
    [Fact]
    public void ActiveConstants_AreListedInSummaryTableAndExplainedInSection()
    {
        string documentation = ReadDocumentation();
        HashSet<string> retired = ReadMatches(documentation, RetiredRow());
        HashSet<string> summary = ReadMatches(documentation, SummaryRow());
        HashSet<string> headings = ReadMatches(documentation, SectionHeading());

        foreach (string code in ReadConstantCodes())
        {
            if (retired.Contains(code))
            {
                continue;
            }

            summary.Contains(code).ShouldBeTrue($"The summary table must list {code}.");
            headings.Contains(code).ShouldBeTrue($"docs/validation-codes.md must document {code} under its own heading.");
        }
    }

    [Fact]
    public void SummaryTableCodes_AreDeclaredInValidationCodes()
    {
        string documentation = ReadDocumentation();
        HashSet<string> declared = [.. ReadConstantCodes()];

        foreach (string code in ReadMatches(documentation, SummaryRow()))
        {
            declared.Contains(code).ShouldBeTrue($"The summary table lists {code}, but ValidationCodes does not declare it.");
        }
    }

    [Fact]
    public void EveryDeclaredCode_IsDocumentedOrExplicitlyRetired()
    {
        string documentation = ReadDocumentation();
        HashSet<string> retired = ReadMatches(documentation, RetiredRow());
        HashSet<string> summary = ReadMatches(documentation, SummaryRow());

        foreach (string code in ReadConstantCodes())
        {
            (summary.Contains(code) || retired.Contains(code)).ShouldBeTrue(
                $"{code} must appear in the summary table or in the retired codes table.");
        }
    }

    private static string[] ReadConstantCodes() =>
        typeof(ValidationCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field is { IsLiteral: true, FieldType: var type } && type == typeof(string))
            .Select(static field => field.GetRawConstantValue())
            .OfType<string>()
            .Where(static code => code.StartsWith("TFSSYNC", StringComparison.Ordinal))
            .ToArray();

    private static string ReadDocumentation()
    {
        string path = Path.Combine(RepositoryPaths.Root, "docs", "validation-codes.md");
        File.Exists(path).ShouldBeTrue($"Expected the validation code documentation at '{path}'.");
        return File.ReadAllText(path);
    }

    private static HashSet<string> ReadMatches(string documentation, Regex pattern) =>
        pattern.Matches(documentation)
            .Select(static match => match.Groups["code"].Value)
            .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"^\|\s*\[(?<code>TFSSYNC\d{4})\]\(#tfssync\d{4}\)", RegexOptions.Multiline, 1000)]
    private static partial Regex SummaryRow();

    [GeneratedRegex(@"^###\s+(?<code>TFSSYNC\d{4})\s*$", RegexOptions.Multiline, 1000)]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^\|\s*`(?<code>TFSSYNC\d{4})`\s*\|", RegexOptions.Multiline, 1000)]
    private static partial Regex RetiredRow();
}
