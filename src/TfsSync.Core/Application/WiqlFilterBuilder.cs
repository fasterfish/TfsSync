using System.Text;

namespace TfsSync.Core.Application;

/// <summary>
/// Describes the optional work item filters used to build a WIQL query.
/// </summary>
public sealed record WiqlFilterCriteria
{
    /// <summary>
    /// Gets the value matched against <c>System.State</c>.
    /// </summary>
    public string? State { get; init; }

    /// <summary>
    /// Gets the value matched against <c>System.WorkItemType</c>.
    /// </summary>
    public string? WorkItemType { get; init; }

    /// <summary>
    /// Gets the area path matched with <c>UNDER</c> against <c>System.AreaPath</c>.
    /// </summary>
    public string? AreaPath { get; init; }

    /// <summary>
    /// Gets the iteration path matched with <c>UNDER</c> against <c>System.IterationPath</c>.
    /// </summary>
    public string? IterationPath { get; init; }

    /// <summary>
    /// Gets the value matched against <c>System.AssignedTo</c>; <c>@Me</c> is emitted unquoted.
    /// </summary>
    public string? AssignedTo { get; init; }

    /// <summary>
    /// Gets the value matched with <c>CONTAINS</c> against <c>System.Tags</c>.
    /// </summary>
    public string? Tag { get; init; }

    /// <summary>
    /// Gets a value indicating whether at least one filter is non-blank.
    /// </summary>
    public bool HasAny =>
        !string.IsNullOrWhiteSpace(State)
        || !string.IsNullOrWhiteSpace(WorkItemType)
        || !string.IsNullOrWhiteSpace(AreaPath)
        || !string.IsNullOrWhiteSpace(IterationPath)
        || !string.IsNullOrWhiteSpace(AssignedTo)
        || !string.IsNullOrWhiteSpace(Tag);
}

/// <summary>
/// Builds deterministic, read-only WIQL queries from structured filter criteria.
/// </summary>
public static class WiqlFilterBuilder
{
    /// <summary>
    /// Builds the WIQL query that selects the identifiers of the work items in <paramref name="project"/>.
    /// </summary>
    /// <param name="project">The project matched against <c>System.TeamProject</c>.</param>
    /// <param name="criteria">The optional filters applied after the project predicate.</param>
    /// <returns>The WIQL query ordered by last change and identifier, newest first.</returns>
    /// <exception cref="ArgumentException"><paramref name="project"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="criteria"/> is <see langword="null"/>.</exception>
    public static string Build(string project, WiqlFilterCriteria criteria)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentNullException.ThrowIfNull(criteria);

        StringBuilder query = new StringBuilder()
            .Append("SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = '")
            .Append(Escape(project.Trim()))
            .Append('\'');

        AppendEquals(query, "[System.State]", criteria.State);
        AppendEquals(query, "[System.WorkItemType]", criteria.WorkItemType);
        AppendUnder(query, "[System.AreaPath]", criteria.AreaPath);
        AppendUnder(query, "[System.IterationPath]", criteria.IterationPath);
        AppendAssignedTo(query, criteria.AssignedTo);
        AppendContains(query, "[System.Tags]", criteria.Tag);

        query.Append(" ORDER BY [System.ChangedDate] DESC, [System.Id] DESC");
        return query.ToString();
    }

    private static void AppendEquals(StringBuilder query, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        query.Append(" AND ").Append(field).Append(" = '").Append(Escape(value.Trim())).Append('\'');
    }

    private static void AppendUnder(StringBuilder query, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        query.Append(" AND ").Append(field).Append(" UNDER '").Append(Escape(value.Trim())).Append('\'');
    }

    private static void AppendContains(StringBuilder query, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        query.Append(" AND ").Append(field).Append(" CONTAINS '").Append(Escape(value.Trim())).Append('\'');
    }

    private static void AppendAssignedTo(StringBuilder query, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        string trimmed = value.Trim();
        query.Append(" AND [System.AssignedTo] = ");
        if (string.Equals(trimmed, "@Me", StringComparison.OrdinalIgnoreCase))
        {
            query.Append("@Me");
            return;
        }

        query.Append('\'').Append(Escape(trimmed)).Append('\'');
    }

    private static string Escape(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}
