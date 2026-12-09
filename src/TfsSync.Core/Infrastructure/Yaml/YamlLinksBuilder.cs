namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Builds immutable link dictionaries from raw manifest <c>links</c> mappings.
/// </summary>
internal static class YamlLinksBuilder
{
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
        out FrozenDictionary<string, LinkValue> links)
    {
        Dictionary<string, LinkValue> result = new(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, LinkValueYaml> pair in raw)
            {
                string linkType = pair.Key.Trim();
                if (linkType.Length == 0)
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Link type names must not be empty.",
                        location));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                bool isParent = string.Equals(linkType, "parent", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(linkType, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase);

                if (pair.Value.IsInvalid)
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"Link '{linkType}' targets must be non-empty scalar work item ids or local ids, sequences of them, or '{{ target, comment }}' mappings.",
                        $"{location}.{linkType}"));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                if (isParent && pair.Value.IsSequence)
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.ParentLinkSequence,
                        "links.parent accepts a single work item id, local id, or null; a sequence is not allowed.",
                        $"{location}.{linkType}"));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                if (pair.Value.IsSequence)
                {
                    List<LinkTarget> targets = new(pair.Value.Targets.Count);
                    foreach (LinkTargetYaml target in pair.Value.Targets)
                    {
                        if (target.Id is null && target.LocalId is null)
                        {
                            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                                ValidationCodes.InvalidSchema,
                                $"Link '{linkType}' targets must declare a work item id or local id.",
                                $"{location}.{linkType}"));
                            links = FrozenDictionary<string, LinkValue>.Empty;
                            return false;
                        }

                        targets.Add(new LinkTarget
                        {
                            Id = target.Id,
                            LocalId = target.LocalId,
                            Comment = target.Comment,
                        });
                    }

                    result[linkType] = LinkValue.FromSequence(targets);
                    continue;
                }

                if (pair.Value.Target is null)
                {
                    if (!isParent)
                    {
                        issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                            ValidationCodes.InvalidSchema,
                            $"Link '{linkType}' must declare targets; only links.parent accepts null.",
                            $"{location}.{linkType}"));
                        links = FrozenDictionary<string, LinkValue>.Empty;
                        return false;
                    }

                    result[linkType] = LinkValue.ExplicitNull();
                    continue;
                }

                result[linkType] = LinkValue.FromScalar(new LinkTarget
                {
                    Id = pair.Value.Target.Id,
                    LocalId = pair.Value.Target.LocalId,
                    Comment = pair.Value.Target.Comment,
                });
            }
        }

        links = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }
}
