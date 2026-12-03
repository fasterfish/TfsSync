namespace TfsSync.Core.Domain;

/// <summary>
/// Classifies the impact of a <see cref="ValidationIssue"/>.
/// </summary>
public enum ValidationSeverity
{
    /// <summary>
    /// The input is invalid and must be corrected before syncing.
    /// </summary>
    Error,

    /// <summary>
    /// The input is accepted but may indicate a mistake.
    /// </summary>
    Warning,
}

/// <summary>
/// Describes a single validation problem found in a manifest or preset document.
/// </summary>
public sealed record ValidationIssue
{
    /// <summary>
    /// Gets the severity of the issue.
    /// </summary>
    public required ValidationSeverity Severity { get; init; }

    /// <summary>
    /// Gets a stable, machine-readable code that identifies the rule that produced the issue.
    /// </summary>
    public required string Code { get; init; }

    /// <summary>
    /// Gets the human-readable description of the issue.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// Gets the optional location of the issue, such as a YAML path or work item key.
    /// </summary>
    public string? Location { get; init; }
}
