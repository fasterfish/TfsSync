using System.Collections.Frozen;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates manifest structure and resolves work items against their presets.
/// </summary>
public static class ManifestValidator
{
    private static readonly FrozenDictionary<string, string> EmptyFields = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Validates <paramref name="manifest"/> and resolves every work item using <paramref name="presets"/>.
    /// </summary>
    /// <param name="manifest">The manifest to validate.</param>
    /// <param name="presets">The resolver that flattens preset inheritance.</param>
    /// <returns>A report containing all issues and, when no errors occurred, the resolved item tree.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="manifest"/> or <paramref name="presets"/> is <see langword="null"/>.
    /// </exception>
    public static ValidationReport Validate(ManifestDocument manifest, PresetResolver presets)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(presets);

        var issues = new List<ValidationIssue>();
        if (!string.Equals(manifest.Version, "1", StringComparison.Ordinal))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.UnsupportedVersion,
                Message = $"Manifest version '{manifest.Version}' is not the supported version '1'.",
                Location = "version",
            });
        }

        if (string.IsNullOrWhiteSpace(manifest.Defaults.Project))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.MissingProject,
                Message = "The manifest does not declare defaults.project; the project must be supplied by the command.",
                Location = "defaults.project",
            });
        }

        if (manifest.Items.Count == 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.EmptyManifest,
                Message = "The manifest does not declare any work items.",
                Location = "items",
            });
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var resolved = new List<ResolvedWorkItem>(manifest.Items.Count);
        for (int index = 0; index < manifest.Items.Count; index++)
        {
            ResolvedWorkItem? item = ValidateItem(
                manifest,
                manifest.Items[index],
                $"items[{index}]",
                presets,
                keys,
                issues);
            if (item is not null)
            {
                resolved.Add(item);
            }
        }

        bool hasErrors = issues.Exists(static issue => issue.Severity == ValidationSeverity.Error);
        return new ValidationReport(issues, hasErrors ? [] : resolved);
    }

    private static ResolvedWorkItem? ValidateItem(
        ManifestDocument manifest,
        WorkItemNode node,
        string path,
        PresetResolver presets,
        HashSet<string> keys,
        List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(node.Key))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = "Every work item must declare a non-empty key.",
                Location = path,
            });
            return null;
        }

        if (!keys.Add(node.Key))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DuplicateWorkItemKey,
                Message = $"Work item key '{node.Key}' is declared more than once.",
                Location = $"{path}.key",
            });
            return null;
        }

        PresetDocument? preset = null;
        if (!string.IsNullOrWhiteSpace(node.Preset))
        {
            Result<PresetDocument> presetResult = presets.Resolve(node.Preset);
            if (presetResult.IsSuccess)
            {
                preset = presetResult.Value;
            }
            else
            {
                foreach (ValidationIssue issue in presetResult.Issues)
                {
                    issues.Add(issue with { Location = $"{path}.preset" });
                }
            }
        }

        if (node.Id is <= 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' declares an invalid id '{node.Id}'.",
                Location = $"{path}.id",
            });
        }

        string? workItemType = node.WorkItemType ?? preset?.WorkItemType;
        if (node.Id is null && string.IsNullOrWhiteSpace(workItemType))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' must declare a type or use a preset that declares one.",
                Location = $"{path}.type",
            });
        }

        if (node.Id is null && string.IsNullOrWhiteSpace(node.Title))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' must declare a title when it is created.",
                Location = $"{path}.title",
            });
        }

        string? descriptionFile = null;
        if (!string.IsNullOrWhiteSpace(node.DescriptionFile))
        {
            descriptionFile = ResolveDescriptionFile(manifest, node.DescriptionFile);
            if (!File.Exists(descriptionFile))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.MissingDescriptionFile,
                    Message = $"Description file '{node.DescriptionFile}' does not exist.",
                    Location = $"{path}.descriptionFile",
                });
            }
        }

        if (node.HasConflictingDescriptionSources)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DescriptionConflict,
                Message = $"Work item '{node.Key}' declares both descriptionMarkdown and descriptionFile; choose one.",
                Location = path,
            });
        }

        var fields = ValueMerger.MergeFields([preset?.Fields ?? EmptyFields, node.Fields]);
        IReadOnlyList<string> tags = ValueMerger.MergeTags([preset?.Tags ?? [], node.Tags]);

        var spec = new WorkItemSpec
        {
            WorkItemType = workItemType,
            Title = node.Title,
            DescriptionMarkdown = node.DescriptionMarkdown,
            DescriptionFile = descriptionFile,
            HtmlProfile = preset?.HtmlProfile ?? manifest.Defaults.HtmlProfile,
            Fields = fields,
            Tags = tags,
        };

        var children = new List<ResolvedWorkItem>(node.Children.Count);
        for (int index = 0; index < node.Children.Count; index++)
        {
            ResolvedWorkItem? child = ValidateItem(
                manifest,
                node.Children[index],
                $"{path}.children[{index}]",
                presets,
                keys,
                issues);
            if (child is not null)
            {
                children.Add(child);
            }
        }

        return new ResolvedWorkItem
        {
            Key = node.Key,
            Project = manifest.Defaults.Project,
            Id = node.Id,
            Spec = spec,
            Children = children,
        };
    }

    private static string ResolveDescriptionFile(ManifestDocument manifest, string descriptionFile)
    {
        string baseDirectory = manifest.SourcePath is null
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(manifest.SourcePath) ?? Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(baseDirectory, descriptionFile));
    }
}
