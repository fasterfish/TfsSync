using System.Security.Cryptography;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Uploads declared attachments and local Markdown images and turns them into patch operations.
/// </summary>
/// <remarks>
/// One coordinator belongs to one execution run, so the SHA-256 upload cache deduplicates identical
/// files across every item in that run.
/// </remarks>
internal sealed class AttachmentSyncCoordinator
{
    private const string NameAttribute = "name";
    private const string CommentAttribute = "comment";

    private static readonly IEqualityComparer<(string Project, string Sha256, string FileName)> UploadKeyComparer =
        new UploadKeyEqualityComparer();

    private readonly ITfsClient _client;
    private readonly IDiagnosticLogger _logger;
    private readonly Dictionary<(string Project, string Sha256, string FileName), TfsAttachmentReference> _uploads =
        new(UploadKeyComparer);

    /// <summary>
    /// Initializes a new coordinator for a single execution run.
    /// </summary>
    /// <param name="client">The client used to upload attachment content.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public AttachmentSyncCoordinator(ITfsClient client, IDiagnosticLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    /// <summary>
    /// Gets the TFS relation reference name used for file attachments.
    /// </summary>
    public static string AttachedFileRelation => "AttachedFile";

    /// <summary>
    /// Determines whether <paramref name="existing"/> already carries the attachment.
    /// </summary>
    /// <param name="existing">The current server work item.</param>
    /// <param name="attachment">The desired attachment declaration.</param>
    /// <returns>
    /// <see langword="true"/> when an <c>AttachedFile</c> relation matches the file name and comment;
    /// otherwise <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="existing"/> or <paramref name="attachment"/> is <see langword="null"/>.
    /// </exception>
    public static bool HasExistingAttachment(TfsWorkItem existing, WorkItemAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(attachment);

        string fileName = attachment.EffectiveFileName;
        string comment = attachment.Comment?.Trim() ?? string.Empty;

        foreach (TfsWorkItemRelation relation in existing.Relations)
        {
            if (!string.Equals(relation.Rel, AttachedFileRelation, StringComparison.OrdinalIgnoreCase)
                || !relation.Attributes.TryGetValue(NameAttribute, out string? existingName)
                || !string.Equals(existingName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string existingComment = relation.Attributes.TryGetValue(CommentAttribute, out string? value)
                ? value?.Trim() ?? string.Empty
                : string.Empty;
            if (string.Equals(existingComment, comment, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the desired attachments that the server does not already carry.
    /// </summary>
    /// <param name="desired">The declared attachments, in manifest order.</param>
    /// <param name="existing">The current server work item.</param>
    /// <returns>The missing attachments in declaration order, without duplicates.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="desired"/> or <paramref name="existing"/> is <see langword="null"/>.
    /// </exception>
    public static IReadOnlyList<WorkItemAttachment> FindMissingAttachments(
        IReadOnlyList<WorkItemAttachment> desired,
        TfsWorkItem existing)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(existing);

        List<WorkItemAttachment> missing = new List<WorkItemAttachment>(desired.Count);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (WorkItemAttachment attachment in desired)
        {
            string key = string.Concat(
                attachment.EffectiveFileName.ToUpperInvariant(),
                "\u0000",
                attachment.Comment?.Trim() ?? string.Empty);
            if (!seen.Add(key) || HasExistingAttachment(existing, attachment))
            {
                continue;
            }

            missing.Add(attachment);
        }

        return missing;
    }

    /// <summary>
    /// Builds the JSON Patch operation that attaches an uploaded file.
    /// </summary>
    /// <param name="attachmentUrl">The absolute URL returned by the attachment service.</param>
    /// <param name="comment">An optional attachment comment.</param>
    /// <returns>An <c>add</c> operation targeting <c>/relations/-</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="attachmentUrl"/> is <see langword="null"/>.</exception>
    public static WorkItemPatchOperation BuildAttachmentOperation(Uri attachmentUrl, string? comment)
    {
        ArgumentNullException.ThrowIfNull(attachmentUrl);

        return WorkItemPatchOperation.AddRelation(new WorkItemRelationReference
        {
            Rel = AttachedFileRelation,
            Url = attachmentUrl,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment,
        });
    }

    /// <summary>
    /// Uploads local Markdown images and rewrites the <c>System.Description</c> operation.
    /// </summary>
    /// <param name="item">The planned item whose description may contain local images.</param>
    /// <param name="project">The project that receives the uploads.</param>
    /// <param name="operations">The planned field operations.</param>
    /// <param name="cancellationToken">A token that cancels the uploads.</param>
    /// <returns>The operations with any local image sources replaced by attachment URLs.</returns>
    /// <exception cref="TfsApiException">
    /// The plan has no manifest directory or project, an image path escapes the manifest, or the file
    /// cannot be read.
    /// </exception>
    public async Task<IReadOnlyList<WorkItemPatchOperation>> RewriteDescriptionImagesAsync(
        SyncPlanItem item,
        string? project,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(operations);

        int descriptionIndex = -1;
        string descriptionHtml = string.Empty;
        for (int index = 0; index < operations.Count; index++)
        {
            WorkItemPatchOperation operation = operations[index];
            if (string.Equals(
                    operation.Path,
                    WorkItemPatchOperation.FieldPath(WorkItemFields.Description),
                    StringComparison.OrdinalIgnoreCase)
                && operation.Value is string html)
            {
                descriptionIndex = index;
                descriptionHtml = html;
                break;
            }
        }

        if (descriptionIndex < 0)
        {
            return operations;
        }

        IReadOnlyList<string> sources = MarkdownImageRewriter.ExtractLocalImageSourcesFromHtml(descriptionHtml);
        if (sources.Count == 0)
        {
            return operations;
        }

        string manifestDirectory = RequireManifestDirectory(item);
        string uploadProject = RequireProject(project, item);
        Dictionary<string, Uri> replacements = new Dictionary<string, Uri>(StringComparer.Ordinal);
        foreach (string source in sources)
        {
            string localPath = StripQueryAndFragment(Uri.UnescapeDataString(source));
            AttachmentPathResolution resolution = AttachmentPathResolver.Resolve(
                manifestDirectory,
                localPath,
                item.DescriptionBaseDirectory);
            string fullPath = RequireResolvedFile(resolution, source);
            TfsAttachmentReference uploaded = await UploadAsync(
                    uploadProject,
                    fullPath,
                    Path.GetFileName(fullPath),
                    cancellationToken)
                .ConfigureAwait(false);
            replacements[source] = uploaded.Url;
        }

        string rewritten = MarkdownImageRewriter.RewriteHtmlImageSources(descriptionHtml, replacements);
        List<WorkItemPatchOperation> updated = new List<WorkItemPatchOperation>(operations.Count);
        for (int index = 0; index < operations.Count; index++)
        {
            updated.Add(index == descriptionIndex
                ? operations[index] with { Value = rewritten }
                : operations[index]);
        }

        return updated;
    }

    /// <summary>
    /// Uploads <paramref name="attachmentsToAdd"/> and builds their <c>AttachedFile</c> operations.
    /// </summary>
    /// <param name="item">The planned item that declares the attachments.</param>
    /// <param name="project">The project that receives the uploads.</param>
    /// <param name="attachmentsToAdd">The attachments that are missing on the server.</param>
    /// <param name="cancellationToken">A token that cancels the uploads.</param>
    /// <returns>The attachment operations, or an empty list when nothing must be added.</returns>
    /// <exception cref="TfsApiException">
    /// The plan has no manifest directory or project, or a declared file cannot be read.
    /// </exception>
    public async Task<IReadOnlyList<WorkItemPatchOperation>> UploadAndBuildAttachmentOperationsAsync(
        SyncPlanItem item,
        string? project,
        IReadOnlyList<WorkItemAttachment> attachmentsToAdd,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(attachmentsToAdd);

        if (attachmentsToAdd.Count == 0)
        {
            return [];
        }

        string manifestDirectory = RequireManifestDirectory(item);
        string uploadProject = RequireProject(project, item);
        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(attachmentsToAdd.Count);
        foreach (WorkItemAttachment attachment in attachmentsToAdd)
        {
            AttachmentPathResolution resolution = AttachmentPathResolver.Resolve(manifestDirectory, attachment.Path);
            string fullPath = RequireResolvedFile(resolution, attachment.Path);
            TfsAttachmentReference uploaded = await UploadAsync(
                    uploadProject,
                    fullPath,
                    attachment.EffectiveFileName,
                    cancellationToken)
                .ConfigureAwait(false);
            operations.Add(BuildAttachmentOperation(uploaded.Url, attachment.Comment));
        }

        return operations;
    }

    private async Task<TfsAttachmentReference> UploadAsync(
        string project,
        string fullPath,
        string fileName,
        CancellationToken cancellationToken)
    {
        string sha256 = await ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);
        (string Project, string Sha256, string FileName) key = (project, sha256, fileName);
        if (_uploads.TryGetValue(key, out TfsAttachmentReference? cached))
        {
            _logger.Log("attachment", $"reused upload of '{fileName}' ({sha256[..12]})");
            return cached;
        }

        using FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        TfsAttachmentReference uploaded = await _client
            .UploadAttachmentAsync(project, fileName, stream, cancellationToken)
            .ConfigureAwait(false);
        _uploads[key] = uploaded;
        _logger.Log("attachment", $"uploaded '{fileName}' as {uploaded.Id}");
        return uploaded;
    }

    private static async Task<string> ComputeSha256Async(string fullPath, CancellationToken cancellationToken)
    {
        using FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private static string StripQueryAndFragment(string source)
    {
        int separator = source.IndexOfAny(['?', '#']);
        return (separator < 0 ? source : source[..separator]).Trim();
    }

    private static string RequireManifestDirectory(SyncPlanItem item) =>
        !string.IsNullOrWhiteSpace(item.ManifestDirectory)
            ? item.ManifestDirectory
            : throw new TfsApiException(
                $"Work item '{item.Reference}' declares local attachment files, but the plan has no "
                + "manifest directory. Load the manifest from a file so relative paths resolve beside it.");

    private static string RequireProject(string? project, SyncPlanItem item) =>
        !string.IsNullOrWhiteSpace(project)
            ? project.Trim()
            : throw new TfsApiException(
                $"Work item '{item.Reference}' declares local attachment files, but no project is "
                + "available for the upload. Declare a project in the manifest or pass --project.");

    private static string RequireResolvedFile(AttachmentPathResolution resolution, string source)
    {
        if (resolution.IsSuccess && resolution.FullPath is { } fullPath)
        {
            return fullPath;
        }

        throw new TfsApiException(
            $"Attachment '{source}' cannot be uploaded: {resolution.ErrorCode} {resolution.ErrorMessage}");
    }

    private sealed class UploadKeyEqualityComparer : IEqualityComparer<(string Project, string Sha256, string FileName)>
    {
        public bool Equals(
            (string Project, string Sha256, string FileName) x,
            (string Project, string Sha256, string FileName) y) =>
            string.Equals(x.Project, y.Project, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Sha256, y.Sha256, StringComparison.Ordinal)
            && string.Equals(x.FileName, y.FileName, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Project, string Sha256, string FileName) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Project),
                StringComparer.Ordinal.GetHashCode(obj.Sha256),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.FileName));
    }
}
