namespace TfsSync.Core.Domain;

/// <summary>
/// Governs how a declaring template composes an inherited collection.
/// </summary>
public enum InheritMode
{
    /// <summary>
    /// Union the declared collection with the inherited collection, de-duplicating case-insensitively.
    /// </summary>
    Extend = 0,

    /// <summary>
    /// Replace the inherited collection; an explicit empty list clears it to empty.
    /// </summary>
    Override = 1,
}

/// <summary>
/// Governs how a resolved collection is reconciled with the server.
/// </summary>
public enum ReconcileMode
{
    /// <summary>
    /// Add missing values without removing any current server value.
    /// </summary>
    Append = 0,

    /// <summary>
    /// Make the server collection exactly match the desired collection.
    /// </summary>
    Replace = 1,
}

/// <summary>
/// Local composition policies keyed by canonical field and link type.
/// </summary>
/// <remarks>
/// The <c>links.default</c> key supplies the per-link-type fallback. Policies bind to the
/// declaring template, so derived templates and items inherit values but not the policy itself.
/// </remarks>
public sealed record InheritPolicy
{
    /// <summary>
    /// The policy key used as the fallback for every multi-target link type.
    /// </summary>
    public const string DefaultLinkKey = "default";

    /// <summary>
    /// Gets the per-field composition policies.
    /// </summary>
    public IReadOnlyDictionary<string, InheritMode> Fields { get; init; }
        = FrozenDictionary<string, InheritMode>.Empty;

    /// <summary>
    /// Gets the per-link-type composition policies, including the <c>default</c> fallback.
    /// </summary>
    public IReadOnlyDictionary<string, InheritMode> Links { get; init; }
        = FrozenDictionary<string, InheritMode>.Empty;

    /// <summary>
    /// Resolves the policy for a canonical field reference name.
    /// </summary>
    /// <param name="field">The canonical field reference name.</param>
    /// <returns>The declared policy, or <see cref="InheritMode.Extend"/>.</returns>
    public InheritMode GetField(string field) =>
        Fields.TryGetValue(field, out InheritMode mode) ? mode : InheritMode.Extend;

    /// <summary>
    /// Resolves the policy for a canonical link type, falling back to <c>links.default</c>.
    /// </summary>
    /// <param name="linkType">The canonical link type.</param>
    /// <returns>The declared policy, the default policy, or <see cref="InheritMode.Extend"/>.</returns>
    public InheritMode GetLink(string linkType)
    {
        if (Links.TryGetValue(linkType, out InheritMode mode))
        {
            return mode;
        }

        return Links.TryGetValue(DefaultLinkKey, out InheritMode fallback) ? fallback : InheritMode.Extend;
    }
}

/// <summary>
/// Server reconciliation policies keyed by canonical field and link type.
/// </summary>
/// <remarks>
/// The <c>links.default</c> key supplies the per-link-type fallback. Reconciliation is executed by
/// the planner and executor; templates only declare the policy.
/// </remarks>
public sealed record ReconcilePolicy
{
    /// <summary>
    /// The policy key used as the fallback for every multi-target link type.
    /// </summary>
    public const string DefaultLinkKey = "default";

    /// <summary>
    /// Gets the per-field reconciliation policies.
    /// </summary>
    public IReadOnlyDictionary<string, ReconcileMode> Fields { get; init; }
        = FrozenDictionary<string, ReconcileMode>.Empty;

    /// <summary>
    /// Gets the per-link-type reconciliation policies, including the <c>default</c> fallback.
    /// </summary>
    public IReadOnlyDictionary<string, ReconcileMode> Links { get; init; }
        = FrozenDictionary<string, ReconcileMode>.Empty;

    /// <summary>
    /// Resolves the policy for a canonical field reference name.
    /// </summary>
    /// <param name="field">The canonical field reference name.</param>
    /// <returns>The declared policy, or <see cref="ReconcileMode.Append"/>.</returns>
    public ReconcileMode GetField(string field) =>
        Fields.TryGetValue(field, out ReconcileMode mode) ? mode : ReconcileMode.Append;

    /// <summary>
    /// Resolves the policy for a canonical link type, falling back to <c>links.default</c>.
    /// </summary>
    /// <param name="linkType">The canonical link type.</param>
    /// <returns>The declared policy, the default policy, or <see cref="ReconcileMode.Append"/>.</returns>
    public ReconcileMode GetLink(string linkType)
    {
        if (Links.TryGetValue(linkType, out ReconcileMode mode))
        {
            return mode;
        }

        return Links.TryGetValue(DefaultLinkKey, out ReconcileMode fallback) ? fallback : ReconcileMode.Append;
    }
}
