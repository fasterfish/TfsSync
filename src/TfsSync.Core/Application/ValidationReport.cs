namespace TfsSync.Core.Application;

/// <summary>
/// Represents the outcome of manifest validation.
/// </summary>
public sealed class ValidationReport
{
    internal ValidationReport(
        IReadOnlyList<ValidationIssue> issues,
        IReadOnlyList<ResolvedWorkItem> items)
    {
        Issues = issues;
        Items = items;
    }

    /// <summary>
    /// Gets the validation issues, including warnings.
    /// </summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>
    /// Gets the resolved work item roots when validation produced no errors; otherwise an empty list.
    /// </summary>
    public IReadOnlyList<ResolvedWorkItem> Items { get; }

    /// <summary>
    /// Gets the interpolated <c>tfs</c> settings when validation ran over a manifest; otherwise <see langword="null"/>.
    /// </summary>
    public TfsSettings? Tfs { get; init; }

    /// <summary>
    /// Gets a value indicating whether at least one error was reported.
    /// </summary>
    public bool HasErrors => Issues.Any(static issue => issue.Severity == ValidationSeverity.Error);
}
