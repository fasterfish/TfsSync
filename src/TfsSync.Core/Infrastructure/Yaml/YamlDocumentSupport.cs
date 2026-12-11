using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Shared YAML parsing and normalization helpers used by the manifest and preset loaders.
/// </summary>
internal static class YamlDocumentSupport
{
    /// <summary>
    /// Creates the deserializer used for manifest and preset documents.
    /// </summary>
    /// <returns>A deserializer with camel-case names and duplicate-key detection.</returns>
    public static IDeserializer CreateDeserializer()
    {
        return new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .WithTypeConverter(new WorkItemIdYamlConverter())
            .WithTypeConverter(new WorkItemLinksYamlConverter())
            .Build();
    }

    /// <summary>
    /// Creates the lightweight deserializer used to index the preset names declared by a file.
    /// </summary>
    /// <returns>A deserializer that reads only <c>name</c> and ignores the rest of the document.</returns>
    public static IDeserializer CreatePresetNameDeserializer()
    {
        return new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .IgnoreUnmatchedProperties()
            .Build();
    }

    /// <summary>
    /// Creates the validation issue reported for an unparsable YAML document.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/> for in-memory YAML.</param>
    /// <param name="exception">The YamlDotNet parse failure.</param>
    /// <returns>An error issue with code <see cref="ValidationCodes.InvalidYaml"/>.</returns>
    public static ValidationIssue CreateParseIssue(string? sourcePath, YamlException exception)
    {
        return new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.InvalidYaml,
            Message = exception.Message,
            Location = FormatLocation(sourcePath, exception.Start.Line),
        };
    }

    /// <summary>
    /// Creates a schema validation error issue.
    /// </summary>
    /// <param name="code">The stable validation code.</param>
    /// <param name="message">The human-readable failure description.</param>
    /// <param name="location">The YAML location that caused the issue.</param>
    /// <returns>An error issue carrying the supplied values.</returns>
    public static ValidationIssue CreateSchemaIssue(string code, string message, string? location)
    {
        return new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = code,
            Message = message,
            Location = location,
        };
    }

    /// <summary>
    /// Trims optional text and maps blank input to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when it is blank.</returns>
    public static string? NormalizeOptionalText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Keeps description text verbatim (including indentation) but maps blank input to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The raw description.</param>
    /// <returns>The original text, or <see langword="null"/> when it is blank.</returns>
    public static string? NormalizeDescription(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>
    /// Combines a source path with a document-relative location for validation messages.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/>.</param>
    /// <param name="path">The document-relative location.</param>
    /// <returns>The combined location.</returns>
    public static string CombineLocation(string? sourcePath, string path) => sourcePath is null ? path : $"{sourcePath}:{path}";

    /// <summary>
    /// Converts a YAML scalar to its invariant string form.
    /// </summary>
    /// <param name="value">The raw scalar value.</param>
    /// <param name="text">The converted text when the method succeeds.</param>
    /// <returns><see langword="true"/> for scalar values; otherwise <see langword="false"/>.</returns>
    public static bool TryConvertScalar(object? value, out string text)
    {
        switch (value)
        {
            case null:
                text = string.Empty;
                return false;
            case string stringValue:
                text = stringValue;
                return true;
            case bool boolValue:
                text = boolValue ? "true" : "false";
                return true;
            case IFormattable formattable:
                text = formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty;
                return true;
            default:
                text = string.Empty;
                return false;
        }
    }

    /// <summary>
    /// Normalizes the <c>presets</c> value into a de-duplicated list of preset names.
    /// </summary>
    /// <param name="raw">The raw YAML value (scalar or sequence).</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="presets">The normalized preset names when the method succeeds.</param>
    /// <returns><see langword="true"/> when the value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryNormalizePresets(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<string> presets) =>
        YamlFieldAndPresetBuilder.TryNormalizePresets(raw, location, issues, out presets);

    /// <summary>
    /// Builds the immutable field dictionary from raw YAML field values.
    /// </summary>
    /// <param name="raw">The raw field mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="fields">The normalized fields when the method succeeds.</param>
    /// <returns><see langword="true"/> when every field has a valid value; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildFields(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, FieldValue> fields) =>
        YamlFieldAndPresetBuilder.TryBuildFields(raw, location, issues, out fields);

    /// <summary>
    /// Builds the immutable alias dictionary from raw YAML alias values.
    /// </summary>
    /// <param name="raw">The raw alias mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="aliases">The normalized aliases when the method succeeds.</param>
    /// <returns><see langword="true"/> when every alias has a non-empty key and target; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildFieldAliases(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> aliases) =>
        YamlFieldAndPresetBuilder.TryBuildFieldAliases(raw, location, issues, out aliases);

    /// <summary>
    /// Builds the immutable link alias dictionary from raw YAML alias values.
    /// </summary>
    /// <param name="raw">The raw alias mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="aliases">The normalized link aliases when the method succeeds.</param>
    /// <returns><see langword="true"/> when every alias has a non-empty key and target; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildLinkAliases(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> aliases) =>
        YamlFieldAndPresetBuilder.TryBuildLinkAliases(raw, location, issues, out aliases);

    /// <summary>
    /// Builds the normalized template body shared by preset files, inline presets, manifest defaults, and work items.
    /// </summary>
    /// <param name="model">The raw template-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="body">The normalized body when the method succeeds.</param>
    /// <returns><see langword="true"/> when every template value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildTemplateBody(
        WorkItemTemplateYaml model,
        string? location,
        List<ValidationIssue> issues,
        [NotNullWhen(true)] out TemplateBody? body)
    {
        int issuesBefore = issues.Count;

        YamlPolicyAndLegacySupport.ReportLegacyTemplateProperties(model, location, issues);
        TryNormalizePresets(model.Presets, Child(location, "presets"), issues, out IReadOnlyList<string> presets);
        TryBuildFields(model.Fields, Child(location, "fields"), issues, out FrozenDictionary<string, FieldValue> fields);
        TryBuildLinks(model.Links, Child(location, "links"), issues, out FrozenDictionary<string, LinkValue> links);
        TryBuildFieldAliases(model.FieldAliases, Child(location, "fieldAliases"), issues, out FrozenDictionary<string, string> fieldAliases);
        TryBuildLinkAliases(model.LinkAliases, Child(location, "linkAliases"), issues, out FrozenDictionary<string, string> linkAliases);
        YamlAttachmentsBuilder.TryBuildAttachments(
            model.Attachments,
            Child(location, "attachments"),
            issues,
            out IReadOnlyList<WorkItemAttachment> attachments);
        YamlPolicyAndLegacySupport.TryBuildInheritPolicy(model.Inherit, Child(location, "inherit"), issues, out InheritPolicy inherit);
        YamlPolicyAndLegacySupport.TryBuildReconcilePolicy(model.Reconcile, Child(location, "reconcile"), issues, out ReconcilePolicy reconcile);
        if (issues.Count > issuesBefore)
        {
            body = null;
            return false;
        }

        body = new TemplateBody
        {
            Presets = presets,
            Type = NormalizeOptionalText(model.Type),
            Title = NormalizeOptionalText(model.Title),
            Description = NormalizeDescription(model.Description),
            DescriptionFile = NormalizeOptionalText(model.DescriptionFile),
            HtmlProfile = NormalizeOptionalText(model.HtmlProfile),
            Attachments = attachments,
            Fields = fields,
            Links = links,
            FieldAliases = fieldAliases,
            LinkAliases = linkAliases,
            Inherit = inherit,
            Reconcile = reconcile,
        };

        return true;
    }

    /// <summary>
    /// Reports removed v0.7 template properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw template-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyTemplateProperties(
        WorkItemTemplateYaml model,
        string? location,
        List<ValidationIssue> issues) =>
        YamlPolicyAndLegacySupport.ReportLegacyTemplateProperties(model, location, issues);

    /// <summary>
    /// Reports removed v0.7 work item properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw work item YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyWorkItemProperties(
        WorkItemYaml model,
        string? location,
        List<ValidationIssue> issues) =>
        YamlPolicyAndLegacySupport.ReportLegacyWorkItemProperties(model, location, issues);

    /// <summary>
    /// Builds the immutable link dictionary from raw YAML link values.
    /// </summary>
    /// <param name="raw">The raw <c>links</c> mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="links">The normalized links when the method succeeds.</param>
    /// <returns><see langword="true"/> when every link is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildLinks(
        WorkItemLinksYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, LinkValue> links) =>
        YamlLinksBuilder.TryBuildLinks(raw, location, issues, out links);

    /// <summary>
    /// Combines a parent location with a child key for validation messages.
    /// </summary>
    /// <param name="location">The parent location, or <see langword="null"/>.</param>
    /// <param name="key">The child key.</param>
    /// <returns>The combined location.</returns>
    internal static string Child(string? location, string key) =>
        string.IsNullOrEmpty(location) ? key : $"{location}.{key}";

    /// <summary>
    /// Formats a YAML line number with its optional source path.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/>.</param>
    /// <param name="line">The one-based line number.</param>
    /// <returns>The formatted location.</returns>
    public static string FormatLocation(string? sourcePath, long line) => string.IsNullOrEmpty(sourcePath) ? $"line {line}" : $"{sourcePath}:{line}";
}
