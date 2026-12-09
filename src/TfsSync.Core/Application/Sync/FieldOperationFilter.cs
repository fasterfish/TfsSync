using System.Globalization;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Decides whether a planned field patch is redundant against the current server state.
/// </summary>
internal static class FieldOperationFilter
{
    private const string FieldPathPrefix = "/fields/";

    /// <summary>
    /// Gets the field name addressed by <paramref name="operation"/>.
    /// </summary>
    /// <param name="operation">The patch operation to inspect.</param>
    /// <returns>
    /// The field name without the <c>/fields/</c> prefix, or <see langword="null"/> when the
    /// operation does not target a field.
    /// </returns>
    public static string? GetFieldName(WorkItemPatchOperation operation) =>
        operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal)
            ? operation.Path[FieldPathPrefix.Length..]
            : null;

    /// <summary>
    /// Determines whether <paramref name="operation"/> leaves <paramref name="fields"/> unchanged.
    /// </summary>
    /// <param name="operation">The planned patch operation.</param>
    /// <param name="fields">The current server field values keyed by reference name.</param>
    /// <returns>
    /// <see langword="true"/> when applying the operation would not change the server value;
    /// otherwise <see langword="false"/>.
    /// </returns>
    public static bool IsRedundantFieldOperation(
        WorkItemPatchOperation operation,
        IReadOnlyDictionary<string, string> fields)
    {
        if (operation.Kind is not (PatchOperationKind.Add or PatchOperationKind.Replace)
            || !operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string fieldName = operation.Path[FieldPathPrefix.Length..];
        if (!fields.TryGetValue(fieldName, out string? currentValue)
            || operation.Value is not string desiredValue)
        {
            return false;
        }

        if (string.Equals(fieldName, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase))
        {
            return DescriptionHtmlComparer.AreEquivalent(currentValue, desiredValue);
        }

        // Titles are opaque text: "007" and "7" are different titles, not the same number.
        if (string.Equals(fieldName, WorkItemFields.Title, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(currentValue, desiredValue, StringComparison.Ordinal);
        }

        // TFS returns identity fields such as System.AssignedTo or custom user fields as
        // "DisplayName <uniqueName>"; a manifest that names the user by display name is unchanged.
        if (IdentityValueComparer.IsIdentityValue(currentValue))
        {
            return IdentityValueComparer.AreEquivalent(currentValue, desiredValue);
        }

        // Only plain decimal syntax is numeric equivalence; thousands separators ("1,000" vs
        // "1000") are intentionally not treated as equal.
        if (decimal.TryParse(
                currentValue,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out decimal currentNumber)
            && decimal.TryParse(
                desiredValue,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out decimal desiredNumber))
        {
            return currentNumber == desiredNumber;
        }

        return string.Equals(currentValue, desiredValue, StringComparison.Ordinal);
    }
}
