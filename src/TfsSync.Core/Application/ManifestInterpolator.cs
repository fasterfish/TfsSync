namespace TfsSync.Core.Application;

/// <summary>
/// Interpolates <c>{{name}}</c> placeholders across a manifest and its resolved presets.
/// </summary>
internal static class ManifestInterpolator
{
    /// <summary>
    /// Merges manifest <c>vars</c> defaults with command-line overrides; overrides win.
    /// </summary>
    /// <param name="variables">The manifest defaults.</param>
    /// <param name="overrides">The optional command-line overrides.</param>
    /// <returns>A dictionary with ordinal key matching.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="variables"/> is <see langword="null"/>.</exception>
    public static IReadOnlyDictionary<string, string> MergeVariables(
        IReadOnlyDictionary<string, string> variables,
        IReadOnlyDictionary<string, string>? overrides)
    {
        ArgumentNullException.ThrowIfNull(variables);

        if (overrides is null || overrides.Count == 0)
        {
            return variables;
        }

        Dictionary<string, string> merged = new(variables.Count + overrides.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in variables)
        {
            merged[pair.Key] = pair.Value;
        }

        foreach (KeyValuePair<string, string> pair in overrides)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// Returns a copy of <paramref name="manifest"/> with every templated value interpolated.
    /// </summary>
    /// <param name="manifest">The parsed manifest.</param>
    /// <param name="variables">The effective variables (defaults plus overrides).</param>
    /// <param name="issues">The issue list that receives interpolation errors.</param>
    /// <returns>The interpolated manifest.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ManifestDocument Interpolate(
        ManifestDocument manifest,
        IReadOnlyDictionary<string, string> variables,
        List<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(variables);
        ArgumentNullException.ThrowIfNull(issues);

        return manifest with
        {
            PresetPaths = [.. manifest.PresetPaths.Select((path, index) => TextRequired(path, variables, $"presetPaths[{index}]", issues))],
            Tfs = manifest.Tfs with
            {
                Url = Text(manifest.Tfs.Url, variables, "tfs.url", issues),
                Auth = Text(manifest.Tfs.Auth, variables, "tfs.auth", issues),
                ApiVersion = Text(manifest.Tfs.ApiVersion, variables, "tfs.apiVersion", issues),
                Project = Text(manifest.Tfs.Project, variables, "tfs.project", issues),
            },
            Defaults = InterpolateTemplate(manifest.Defaults, variables, "defaults", issues),
            InlinePresets =
            [
                .. manifest.InlinePresets.Select((preset, index) =>
                    InterpolatePreset(preset, variables, issues, $"inlinePresets[{index}]")),
            ],
            Items =
            [
                .. manifest.Items.Select((item, index) =>
                    InterpolateItem(item, variables, $"items[{index}]", issues)),
            ],
        };
    }

    /// <summary>
    /// Returns a copy of <paramref name="preset"/> with its templated values interpolated.
    /// </summary>
    /// <param name="preset">The resolved preset.</param>
    /// <param name="variables">The effective variables.</param>
    /// <param name="issues">The issue list that receives interpolation errors.</param>
    /// <param name="location">The optional issue location prefix; defaults to the preset name.</param>
    /// <returns>The interpolated preset.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static Preset InterpolatePreset(
        Preset preset,
        IReadOnlyDictionary<string, string> variables,
        List<ValidationIssue> issues,
        string? location = null)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(variables);
        ArgumentNullException.ThrowIfNull(issues);

        WorkItemTemplate body = InterpolateTemplate(preset, variables, location ?? preset.Name, issues);
        return preset with
        {
            Type = body.Type,
            Title = body.Title,
            Description = body.Description,
            DescriptionFile = body.DescriptionFile,
            HtmlProfile = body.HtmlProfile,
            Attachments = body.Attachments,
            Fields = body.Fields,
            Links = body.Links,
        };
    }

    private static WorkItem InterpolateItem(
        WorkItem item,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues)
    {
        WorkItemTemplate body = InterpolateTemplate(item, variables, location, issues);
        return item with
        {
            Type = body.Type,
            Title = body.Title,
            Description = body.Description,
            DescriptionFile = body.DescriptionFile,
            HtmlProfile = body.HtmlProfile,
            Attachments = body.Attachments,
            Fields = body.Fields,
            Links = body.Links,
        };
    }

    private static WorkItemTemplate InterpolateTemplate(
        WorkItemTemplate template,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues) =>
        template with
        {
            Type = Text(template.Type, variables, $"{location}.type", issues),
            Title = Text(template.Title, variables, $"{location}.title", issues),
            Description = Text(template.Description, variables, $"{location}.description", issues),
            DescriptionFile = Text(template.DescriptionFile, variables, $"{location}.descriptionFile", issues),
            HtmlProfile = Text(template.HtmlProfile, variables, $"{location}.htmlProfile", issues),
            Attachments =
            [
                .. template.Attachments.Select((attachment, index) =>
                    InterpolateAttachment(attachment, variables, $"{location}.attachments[{index}]", issues)),
            ],
            Fields = InterpolateFields(template.Fields, variables, $"{location}.fields", issues),
            Links = InterpolateLinks(template.Links, variables, $"{location}.links", issues),
        };

    private static WorkItemAttachment InterpolateAttachment(
        WorkItemAttachment attachment,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues) =>
        attachment with
        {
            Path = TextRequired(attachment.Path, variables, $"{location}.path", issues),
            Name = Text(attachment.Name, variables, $"{location}.name", issues),
            Comment = Text(attachment.Comment, variables, $"{location}.comment", issues),
        };

    private static Dictionary<string, FieldValue> InterpolateFields(
        IReadOnlyDictionary<string, FieldValue> fields,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues)
    {
        Dictionary<string, FieldValue> result = new(fields.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, FieldValue> pair in fields)
        {
            string fieldLocation = $"{location}.{pair.Key}";
            result[pair.Key] = pair.Value.IsList
                ? pair.Value with
                {
                    Values =
                    [
                        .. pair.Value.Values.Select(value => TextRequired(value, variables, fieldLocation, issues)),
                    ],
                }
                : pair.Value with { Scalar = Text(pair.Value.Scalar, variables, fieldLocation, issues) };
        }

        return result;
    }

    private static Dictionary<string, LinkValue> InterpolateLinks(
        IReadOnlyDictionary<string, LinkValue> links,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues)
    {
        Dictionary<string, LinkValue> result = new(links.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, LinkValue> pair in links)
        {
            string linkLocation = $"{location}.{pair.Key}";
            if (pair.Value.Kind == LinkValueKind.Sequence)
            {
                result[pair.Key] = LinkValue.FromSequence(
                [
                    .. pair.Value.Targets.Select((target, index) =>
                        InterpolateTarget(target, variables, $"{linkLocation}[{index}]", issues)),
                ]);
            }
            else if (pair.Value.Target is { } target)
            {
                result[pair.Key] = LinkValue.FromScalar(InterpolateTarget(target, variables, linkLocation, issues));
            }
            else
            {
                result[pair.Key] = pair.Value;
            }
        }

        return result;
    }

    private static LinkTarget InterpolateTarget(
        LinkTarget target,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues) =>
        target.Comment is null
            ? target
            : target with { Comment = TextRequired(target.Comment, variables, $"{location}.comment", issues) };

    private static string TextRequired(
        string value,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues) =>
        TemplateInterpolator.Interpolate(value, variables, location, issues);

    private static string? Text(
        string? value,
        IReadOnlyDictionary<string, string> variables,
        string location,
        List<ValidationIssue> issues) =>
        value is null ? null : TemplateInterpolator.Interpolate(value, variables, location, issues);
}
