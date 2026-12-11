namespace TfsSync.Core.Domain;

/// <summary>
/// Identifies an attachment uploaded to TFS / Azure DevOps.
/// </summary>
/// <param name="Id">The server-assigned attachment identifier.</param>
/// <param name="Url">The absolute attachment URL used in <c>AttachedFile</c> relations.</param>
public sealed record TfsAttachmentReference(Guid Id, Uri Url);
