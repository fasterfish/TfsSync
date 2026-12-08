namespace TfsSync.Core.Domain;

/// <summary>
/// The JSON Patch operation applied to a work item.
/// </summary>
public enum PatchOperationKind
{
    /// <summary>
    /// Adds a new field or relation.
    /// </summary>
    Add,

    /// <summary>
    /// Replaces an existing field value.
    /// </summary>
    Replace,

    /// <summary>
    /// Removes an existing field value or relation.
    /// </summary>
    Remove,

    /// <summary>
    /// Verifies that a value matches before applying the remaining operations.
    /// </summary>
    Test,
}

/// <summary>
/// Represents a single JSON Patch operation for the Azure DevOps work item API.
/// </summary>
public sealed record WorkItemPatchOperation
{
    /// <summary>
    /// Gets the kind of patch operation.
    /// </summary>
    public required PatchOperationKind Kind { get; init; }

    /// <summary>
    /// Gets the JSON Pointer that identifies the target of the operation.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Gets the value assigned by the operation; <see langword="null"/> for remove operations.
    /// </summary>
    public object? Value { get; init; }

    /// <summary>
    /// Builds the JSON Pointer for a work item field.
    /// </summary>
    /// <param name="fieldName">The Azure DevOps field reference name, for example <c>System.Title</c>.</param>
    /// <returns>The field path in the form <c>/fields/{fieldName}</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="fieldName"/> is empty or whitespace.</exception>
    public static string FieldPath(string fieldName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        return $"/fields/{fieldName}";
    }

    /// <summary>
    /// Creates an operation that adds a field value.
    /// </summary>
    /// <param name="fieldName">The Azure DevOps field reference name.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>The add operation.</returns>
    public static WorkItemPatchOperation AddField(string fieldName, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Create(PatchOperationKind.Add, fieldName, value);
    }

    /// <summary>
    /// Creates an operation that replaces a field value.
    /// </summary>
    /// <param name="fieldName">The Azure DevOps field reference name.</param>
    /// <param name="value">The value to assign.</param>
    /// <returns>The replace operation.</returns>
    public static WorkItemPatchOperation ReplaceField(string fieldName, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Create(PatchOperationKind.Replace, fieldName, value);
    }

    /// <summary>
    /// Creates an operation that removes a field value.
    /// </summary>
    /// <param name="fieldName">The Azure DevOps field reference name.</param>
    /// <returns>The remove operation.</returns>
    public static WorkItemPatchOperation RemoveField(string fieldName) =>
        Create(PatchOperationKind.Remove, fieldName, value: null);

    /// <summary>
    /// Creates an operation that adds a relation to a work item.
    /// </summary>
    /// <param name="relation">The relation to attach.</param>
    /// <returns>The add operation targeting <c>/relations/-</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relation"/> is <see langword="null"/>.</exception>
    public static WorkItemPatchOperation AddRelation(WorkItemRelationReference relation)
    {
        ArgumentNullException.ThrowIfNull(relation);
        return new WorkItemPatchOperation
        {
            Kind = PatchOperationKind.Add,
            Path = "/relations/-",
            Value = relation,
        };
    }

    /// <summary>
    /// Creates an operation that removes a relation by its zero-based server index.
    /// </summary>
    /// <param name="index">The zero-based index of the relation in the fetched work item.</param>
    /// <returns>The remove operation targeting <c>/relations/{index}</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public static WorkItemPatchOperation RemoveRelation(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new WorkItemPatchOperation
        {
            Kind = PatchOperationKind.Remove,
            Path = $"/relations/{index}",
            Value = null,
        };
    }

    private static WorkItemPatchOperation Create(PatchOperationKind kind, string fieldName, object? value) =>
        new()
        {
            Kind = kind,
            Path = FieldPath(fieldName),
            Value = value,
        };
}
