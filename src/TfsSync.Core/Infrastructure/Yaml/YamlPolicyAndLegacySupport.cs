namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Builds inherit/reconcile policies and reports removed v0.7 template and work item properties.
/// </summary>
internal static class YamlPolicyAndLegacySupport
{
    /// <summary>
    /// Reports removed v0.7 template properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw template-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyTemplateProperties(
        WorkItemTemplateYaml model,
        string? location,
        List<ValidationIssue> issues)
    {
        Report(model.TagsDeclared, "tags", "declare 'System.Tags' (or the 'Tags' alias) under 'fields'", location, issues);
        Report(model.AssignedToDeclared, "assignedTo", "declare 'System.AssignedTo' under 'fields'", location, issues);
        Report(model.AreaPathDeclared, "areaPath", "declare 'System.AreaPath' under 'fields'", location, issues);
        Report(model.IterationPathDeclared, "iterationPath", "declare 'System.IterationPath' under 'fields'", location, issues);
        Report(model.StateDeclared, "state", "declare 'System.State' under 'fields'", location, issues);
        Report(model.DescriptionMarkdownDeclared, "descriptionMarkdown", "rename it to 'description'", location, issues);
    }

    /// <summary>
    /// Reports removed v0.7 work item properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw work item YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyWorkItemProperties(
        WorkItemYaml model,
        string? location,
        List<ValidationIssue> issues)
    {
        Report(model.KeyDeclared, "key", "use 'id' for both local ids and TFS ids", location, issues);
        Report(model.ParentDeclared, "parent", "declare 'links.parent'", location, issues);
        Report(model.ParentIdDeclared, "parentId", "declare 'links.parent'", location, issues);
        Report(model.InlineDeclared, "inline", "declare named presets under 'inlinePresets' and reference them from 'presets'", location, issues);
    }

    /// <summary>
    /// Builds the inherit policy from its raw YAML model.
    /// </summary>
    /// <param name="raw">The raw policy, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="policy">The normalized policy.</param>
    public static void TryBuildInheritPolicy(
        PolicyYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out InheritPolicy policy)
    {
        if (raw is null)
        {
            policy = new InheritPolicy();
            return;
        }

        if (!TryBuildPolicyMap(raw, location, issues, out FrozenDictionary<string, InheritMode> fields, out FrozenDictionary<string, InheritMode> links))
        {
            policy = new InheritPolicy();
            return;
        }

        policy = new InheritPolicy { Fields = fields, Links = links };
    }

    /// <summary>
    /// Builds the reconcile policy from its raw YAML model.
    /// </summary>
    /// <param name="raw">The raw policy, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="policy">The normalized policy.</param>
    public static void TryBuildReconcilePolicy(
        PolicyYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out ReconcilePolicy policy)
    {
        if (raw is null)
        {
            policy = new ReconcilePolicy();
            return;
        }

        if (!TryBuildPolicyMap(raw, location, issues, out FrozenDictionary<string, ReconcileMode> fields, out FrozenDictionary<string, ReconcileMode> links))
        {
            policy = new ReconcilePolicy();
            return;
        }

        policy = new ReconcilePolicy { Fields = fields, Links = links };
    }

    private static bool TryBuildPolicyMap<TMode>(
        PolicyYaml raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, TMode> fields,
        out FrozenDictionary<string, TMode> links)
        where TMode : struct, Enum
    {
        if (!TryBuildPolicyEntries(raw.Fields, $"{location}.fields", issues, out fields)
            || !TryBuildPolicyEntries(raw.Links, $"{location}.links", issues, out links))
        {
            fields = FrozenDictionary<string, TMode>.Empty;
            links = FrozenDictionary<string, TMode>.Empty;
            return false;
        }

        return true;
    }

    private static bool TryBuildPolicyEntries<TMode>(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, TMode> entries)
        where TMode : struct, Enum
    {
        Dictionary<string, TMode> result = new Dictionary<string, TMode>(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, object?> pair in raw)
            {
                string key = pair.Key.Trim();
                if (key.Length == 0)
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Policy keys must not be empty.",
                        location));
                    entries = FrozenDictionary<string, TMode>.Empty;
                    return false;
                }

                if (!YamlDocumentSupport.TryConvertScalar(pair.Value, out string text)
                    || !Enum.TryParse(text.Trim(), ignoreCase: true, out TMode mode)
                    || !Enum.IsDefined(mode))
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"Policy '{key}' must be one of: {string.Join(", ", Enum.GetNames<TMode>())}.",
                        $"{location}.{key}"));
                    entries = FrozenDictionary<string, TMode>.Empty;
                    return false;
                }

                result[key] = mode;
            }
        }

        entries = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    private static void Report(
        bool declared,
        string property,
        string replacement,
        string? location,
        List<ValidationIssue> issues)
    {
        if (!declared)
        {
            return;
        }

        issues.Add(YamlDocumentSupport.CreateSchemaIssue(
            ValidationCodes.InvalidSchema,
            $"'{property}' was removed in manifest v0.8; {replacement}.",
            YamlDocumentSupport.Child(location, property)));
    }
}
