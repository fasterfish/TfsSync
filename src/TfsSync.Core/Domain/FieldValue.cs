namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a field value, which is either a scalar or a collection of strings.
/// </summary>
/// <remarks>
/// Collection fields such as <c>System.Tags</c> accept a YAML sequence or a semicolon-delimited
/// string; every other field is scalar. Use <see cref="IsList"/> to distinguish an explicitly
/// declared empty list from an omitted field.
/// </remarks>
public sealed record FieldValue
{
    /// <summary>
    /// Gets the scalar value, or <see langword="null"/> when the value is a list.
    /// </summary>
    public string? Scalar { get; init; }

    /// <summary>
    /// Gets the collection values when <see cref="IsList"/> is <see langword="true"/>.
    /// </summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the value was declared as a YAML sequence.
    /// </summary>
    public bool IsList { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value contributes no elements.
    /// </summary>
    public bool IsEmpty => IsList ? Values.Count == 0 : string.IsNullOrEmpty(Scalar);

    /// <summary>
    /// Creates a scalar field value.
    /// </summary>
    /// <param name="value">The scalar text.</param>
    /// <returns>A scalar <see cref="FieldValue"/>.</returns>
    public static FieldValue FromScalar(string value) => new() { Scalar = value };

    /// <summary>
    /// Creates a collection field value.
    /// </summary>
    /// <param name="values">The collection elements.</param>
    /// <returns>A collection <see cref="FieldValue"/>.</returns>
    public static FieldValue FromList(IReadOnlyList<string> values) => new() { IsList = true, Values = values };

    /// <summary>
    /// Returns the value as a collection; a scalar is a single-element collection.
    /// </summary>
    /// <returns>The scalar or list elements.</returns>
    public IReadOnlyList<string> ToCollection()
    {
        if (IsList)
        {
            return Values;
        }

        return Scalar is null ? [] : [Scalar];
    }
}
