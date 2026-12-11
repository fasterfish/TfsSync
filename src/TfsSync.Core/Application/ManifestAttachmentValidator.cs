using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates attachment declarations and local Markdown image references offline.
/// </summary>
internal static class ManifestAttachmentValidator
{
    /// <summary>
    /// Validates the attachments and description images of one resolved work item.
    /// </summary>
    /// <param name="location">The item location, for example <c>items[0]</c>.</param>
    /// <param name="spec">The resolved work item specification.</param>
    /// <param name="manifestDirectory">The manifest directory, or <see langword="null"/> for in-memory manifests.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void Validate(
        string location,
        WorkItemSpec spec,
        string? manifestDirectory,
        List<ValidationIssue> issues)
    {
        if (manifestDirectory is null)
        {
            return;
        }

        ValidateAttachments(location, spec.Attachments, manifestDirectory, issues);
        if (spec.DescriptionFileContent is { } content)
        {
            ValidateSources(
                content,
                manifestDirectory,
                spec.DescriptionFile is null ? null : Path.GetDirectoryName(spec.DescriptionFile),
                $"{location}.descriptionFile",
                issues);
            return;
        }

        ValidateDescription(location, spec.EffectiveDescription, manifestDirectory, issues);
        ValidateDescriptionFile(location, spec.DescriptionFile, manifestDirectory, issues);
    }

    private static void ValidateAttachments(
        string location,
        IReadOnlyList<WorkItemAttachment> attachments,
        string manifestDirectory,
        List<ValidationIssue> issues)
    {
        foreach (WorkItemAttachment attachment in attachments)
        {
            AttachmentPathResolution resolution =
                AttachmentPathResolver.Resolve(manifestDirectory, attachment.Path);
            AddFailure(resolution, $"{location}.attachments", issues);
        }
    }

    private static void ValidateDescription(
        string location,
        string? description,
        string manifestDirectory,
        List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        ValidateSources(description, manifestDirectory, null, $"{location}.description", issues);
    }

    private static void ValidateDescriptionFile(
        string location,
        string? descriptionFile,
        string manifestDirectory,
        List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(descriptionFile) || !File.Exists(descriptionFile))
        {
            return;
        }

        string markdown;
        try
        {
            markdown = File.ReadAllText(descriptionFile);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        ValidateSources(
            markdown,
            manifestDirectory,
            Path.GetDirectoryName(descriptionFile),
            $"{location}.descriptionFile",
            issues);
    }

    private static void ValidateSources(
        string markdown,
        string manifestDirectory,
        string? baseDirectory,
        string location,
        List<ValidationIssue> issues)
    {
        foreach (string source in MarkdownImageRewriter.ExtractLocalImageSourcesFromMarkdown(markdown))
        {
            AttachmentPathResolution resolution =
                AttachmentPathResolver.Resolve(manifestDirectory, NormalizeSource(source), baseDirectory);
            AddFailure(resolution, location, issues);
        }
    }

    private static string NormalizeSource(string source)
    {
        string value = source.Trim();
        try
        {
            value = Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            // Keep the raw source so the resolver reports the malformed path.
        }

        int marker = value.IndexOfAny(['?', '#']);
        return marker > 0 ? value[..marker] : value;
    }

    private static void AddFailure(
        AttachmentPathResolution resolution,
        string location,
        List<ValidationIssue> issues)
    {
        if (resolution.IsSuccess)
        {
            return;
        }

        issues.Add(new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = resolution.ErrorCode!,
            Message = resolution.ErrorMessage ?? "The attachment path is invalid.",
            Location = location,
        });
    }
}
