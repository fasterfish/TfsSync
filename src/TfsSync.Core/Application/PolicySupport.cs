namespace TfsSync.Core.Application;

/// <summary>
/// Normalizes and validates <c>inherit</c> and <c>reconcile</c> policy declarations.
/// </summary>
internal static class PolicySupport
{
    /// <summary>
    /// Normalizes and validates an <c>inherit</c> policy.
    /// </summary>
    /// <param name="policy">The declared policy.</param>
    /// <param name="fieldAliases">The effective field aliases.</param>
    /// <param name="linkAliases">The effective link aliases.</param>
    /// <param name="location">The policy location prefix.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    /// <returns>The normalized policy.</returns>
    public static InheritPolicy Normalize(
        InheritPolicy policy,
        IReadOnlyDictionary<string, string> fieldAliases,
        IReadOnlyDictionary<string, string> linkAliases,
        string location,
        List<ValidationIssue> issues)
    {
        FrozenDictionary<string, InheritMode> fields =
            FieldAliasSupport.NormalizePolicyFields(policy.Fields, fieldAliases);
        FrozenDictionary<string, InheritMode> links =
            LinkAliasSupport.NormalizePolicyLinks(policy.Links, linkAliases);

        foreach (string field in fields.Keys)
        {
            ReportScalarField(field, $"{location}.fields.{field}", issues);
        }

        foreach (string link in links.Keys)
        {
            ReportScalarLink(link, $"{location}.links.{link}", linkAliases, issues);
        }

        return new InheritPolicy { Fields = fields, Links = links };
    }

    /// <summary>
    /// Normalizes and validates a <c>reconcile</c> policy.
    /// </summary>
    /// <param name="policy">The declared policy.</param>
    /// <param name="fieldAliases">The effective field aliases.</param>
    /// <param name="linkAliases">The effective link aliases.</param>
    /// <param name="location">The policy location prefix.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    /// <returns>The normalized policy.</returns>
    public static ReconcilePolicy Normalize(
        ReconcilePolicy policy,
        IReadOnlyDictionary<string, string> fieldAliases,
        IReadOnlyDictionary<string, string> linkAliases,
        string location,
        List<ValidationIssue> issues)
    {
        FrozenDictionary<string, ReconcileMode> fields =
            FieldAliasSupport.NormalizePolicyFields(policy.Fields, fieldAliases);
        FrozenDictionary<string, ReconcileMode> links =
            LinkAliasSupport.NormalizePolicyLinks(policy.Links, linkAliases);

        foreach (string field in fields.Keys)
        {
            ReportScalarField(field, $"{location}.fields.{field}", issues);
        }

        foreach (string link in links.Keys)
        {
            ReportScalarLink(link, $"{location}.links.{link}", linkAliases, issues);
        }

        return new ReconcilePolicy { Fields = fields, Links = links };
    }

    private static void ReportScalarField(string field, string location, List<ValidationIssue> issues)
    {
        if (FieldAliasSupport.IsCollectionField(field))
        {
            return;
        }

        issues.Add(new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.PolicyOnScalar,
            Message = $"The field '{field}' is scalar; inherit and reconcile policies apply only to collection fields such as System.Tags.",
            Location = location,
        });
    }

    private static void ReportScalarLink(
        string link,
        string location,
        IReadOnlyDictionary<string, string> aliases,
        List<ValidationIssue> issues)
    {
        if (string.Equals(link, InheritPolicy.DefaultLinkKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.Equals(link, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.PolicyOnScalar,
                Message = "The links.parent link is scalar; inherit and reconcile policies apply only to multi-target link types.",
                Location = location,
            });
            return;
        }

        if (LinkAliasSupport.Resolve(link, aliases) is null)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.UnknownLinkType,
                Message = $"Link type '{link}' is not a built-in alias, a declared linkAliases entry, or a reference name containing '.'.",
                Location = location,
            });
        }
    }
}
