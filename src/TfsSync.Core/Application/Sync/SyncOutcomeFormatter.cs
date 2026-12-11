using System.Text;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Formats the human-readable messages and diagnostics reported for sync outcomes.
/// </summary>
internal static class SyncOutcomeFormatter
{
    private const int MaxListedFields = 3;

    /// <summary>
    /// Builds the outcome message for a successfully created work item.
    /// </summary>
    /// <param name="workItemType">The created work item type.</param>
    /// <param name="created">The work item returned by the server.</param>
    /// <param name="item">The planned item that was created.</param>
    /// <param name="relationLinks">The number of relation links added during creation.</param>
    /// <param name="attachmentsAdded">The number of uploaded attachments added during creation.</param>
    /// <returns>The outcome message.</returns>
    public static string CreateMessage(
        string workItemType,
        TfsWorkItem created,
        SyncPlanItem item,
        int relationLinks,
        int attachmentsAdded = 0)
    {
        StringBuilder message = new StringBuilder(workItemType);
        if (created.Rev > 0)
        {
            message.Append(" (rev ").Append(created.Rev).Append(')');
        }

        if (item.ParentReference is { } parentKey)
        {
            message.Append(", linked to parent '").Append(parentKey).Append('\'');
        }
        else if (item.ParentId is { } externalParentId)
        {
            message.Append(", linked to #").Append(externalParentId);
        }

        if (relationLinks > 0)
        {
            message.Append(", ").Append(RelationLinkDetail(relationLinks, removed: 0));
        }

        if (attachmentsAdded > 0)
        {
            message.Append(", ").Append(AttachmentDetail(attachmentsAdded));
        }

        return message.ToString();
    }

    /// <summary>
    /// Builds the outcome message for an updated work item.
    /// </summary>
    /// <param name="existing">The work item state before the update.</param>
    /// <param name="updated">The work item state returned by the server.</param>
    /// <param name="changedFields">The field names that were patched.</param>
    /// <param name="linked">Whether a parent link was added.</param>
    /// <param name="relationLinks">The number of relation links added.</param>
    /// <param name="removedRelations">The number of relation links removed.</param>
    /// <param name="attachmentsAdded">The number of uploaded attachments added.</param>
    /// <returns>The outcome message.</returns>
    public static string UpdateMessage(
        TfsWorkItem existing,
        TfsWorkItem updated,
        List<string> changedFields,
        bool linked,
        int relationLinks,
        int removedRelations,
        int attachmentsAdded = 0)
    {
        StringBuilder body = new StringBuilder();
        int listed = Math.Min(changedFields.Count, MaxListedFields);
        for (int index = 0; index < listed; index++)
        {
            if (index > 0)
            {
                body.Append(", ");
            }

            body.Append(ShortFieldName(changedFields[index]));
        }

        if (changedFields.Count > MaxListedFields)
        {
            body.Append(", +").Append(changedFields.Count - MaxListedFields).Append(" more");
        }

        if (linked)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append("parent link added");
        }

        string relationDetail = RelationLinkDetail(relationLinks, removedRelations);
        if (relationDetail.Length > 0)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append(relationDetail);
        }

        if (attachmentsAdded > 0)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append(AttachmentDetail(attachmentsAdded));
        }

        if (body.Length == 0)
        {
            body.Append("updated");
        }

        return existing.Rev > 0 && updated.Rev > 0
            ? $"rev {existing.Rev} -> {updated.Rev}: {body}"
            : body.ToString();
    }

    /// <summary>
    /// Describes the number of relation links added and removed.
    /// </summary>
    /// <param name="added">The number of relation links added.</param>
    /// <param name="removed">The number of relation links removed.</param>
    /// <returns>The relation detail, or an empty string when nothing changed.</returns>
    public static string RelationLinkDetail(int added, int removed)
    {
        StringBuilder detail = new StringBuilder();
        if (added > 0)
        {
            detail.Append(added == 1 ? "1 relation link added" : $"{added} relation links added");
        }

        if (removed > 0)
        {
            if (detail.Length > 0)
            {
                detail.Append(", ");
            }

            detail.Append(removed == 1 ? "1 relation link removed" : $"{removed} relation links removed");
        }

        return detail.ToString();
    }

    /// <summary>
    /// Describes the number of attachment links added.
    /// </summary>
    /// <param name="added">The number of uploaded attachments added.</param>
    /// <returns>The attachment detail.</returns>
    public static string AttachmentDetail(int added) =>
        added == 1 ? "1 attachment added" : $"{added} attachments added";

    /// <summary>
    /// Formats one outcome diagnostic line for the <c>--verbose</c> log.
    /// </summary>
    /// <param name="position">The one-based position of the item in the plan.</param>
    /// <param name="total">The total number of planned items.</param>
    /// <param name="result">The outcome to format.</param>
    /// <returns>The diagnostic message without a trailing newline.</returns>
    public static string FormatOutcomeLog(int position, int total, SyncRunResult result)
    {
        StringBuilder message = new StringBuilder();
        message.Append('[').Append(position).Append('/').Append(total).Append("] ");
        message.Append(result.Reference).Append(": ");
        message.Append(result.Outcome.ToString().ToUpperInvariant());
        if (result.Id is { } id)
        {
            message.Append(" #").Append(id);
        }

        if (!string.IsNullOrEmpty(result.Message))
        {
            message.Append(" — ").Append(result.Message);
        }

        return message.ToString();
    }

    private static string ShortFieldName(string fieldName)
    {
        int separator = fieldName.LastIndexOf('.');
        return separator >= 0 && separator < fieldName.Length - 1
            ? fieldName[(separator + 1)..]
            : fieldName;
    }
}
