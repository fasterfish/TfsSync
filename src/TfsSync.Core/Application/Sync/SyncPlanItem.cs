namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Identifies whether a planned work item is created or updated.
/// </summary>
public enum SyncOperationKind
{
    /// <summary>
    /// The work item does not exist yet and is created by the executor.
    /// </summary>
    Create = 0,

    /// <summary>
    /// The work item already exists and is updated by the executor.
    /// </summary>
    Update = 1,
}

/// <summary>
/// Represents one work item action in a topologically ordered <see cref="SyncPlan"/>.
/// </summary>
public sealed record SyncPlanItem
{
    /// <summary>
    /// Gets the stable display reference of the work item.
    /// </summary>
    /// <remarks>
    /// A created local item uses its manifest id (for example <c>feat-auth</c>), an updated item
    /// uses <c>#1234</c>, and an anonymous created item uses <c>item[0]</c>.
    /// </remarks>
    public required string Reference { get; init; }

    /// <summary>
    /// Gets the local manifest id of a created item, or <see langword="null"/> for updates and
    /// anonymous items.
    /// </summary>
    public string? LocalId { get; init; }

    /// <summary>
    /// Gets the zero-based depth of the item in the manifest tree.
    /// </summary>
    public required int Depth { get; init; }

    /// <summary>
    /// Gets the local manifest id of the parent work item, or <see langword="null"/> for root items
    /// and items whose parent is an existing external work item.
    /// </summary>
    public string? ParentReference { get; init; }

    /// <summary>
    /// Gets the arbitrary links declared for the item, with link types and local targets resolved.
    /// </summary>
    /// <remarks>
    /// The executor attaches these relations after the parent link because targets declared by local
    /// id may not have identifiers until later items are processed.
    /// </remarks>
    public IReadOnlyList<WorkItemLink> Links { get; init; } = [];

    /// <summary>
    /// Gets the identifier of an existing work item that becomes the parent of this item.
    /// </summary>
    public int? ParentId { get; init; }

    /// <summary>
    /// Gets the project that receives a newly created work item.
    /// </summary>
    public string? Project { get; init; }

    /// <summary>
    /// Gets the identifier of an existing work item to update, or <see langword="null"/> when the item is created.
    /// </summary>
    public int? TfsId { get; init; }

    /// <summary>
    /// Gets the Azure DevOps work item type used when the item is created.
    /// </summary>
    public string? WorkItemType { get; init; }

    /// <summary>
    /// Gets the title used for display and patch operations.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the canonical HTML description, or <see langword="null"/> when no description was declared.
    /// </summary>
    public string? DescriptionHtml { get; init; }

    /// <summary>
    /// Gets the field and description patch operations that create or update the item.
    /// </summary>
    /// <remarks>
    /// Parent hierarchy relations and <c>System.Tags</c> are reconciled by the executor because they
    /// depend on the current server state. The operations contain neither.
    /// </remarks>
    public required IReadOnlyList<WorkItemPatchOperation> Operations { get; init; }

    /// <summary>
    /// Gets the canonical multi-target link types that the manifest manages.
    /// </summary>
    public IReadOnlySet<string> LinkTypes { get; init; } = FrozenSet<string>.Empty;

    /// <summary>
    /// Gets a value indicating whether <c>System.Tags</c> is managed by the manifest.
    /// </summary>
    public bool TagsDeclared { get; init; }

    /// <summary>
    /// Gets the resolved desired tags.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether an explicit <c>links.parent: null</c> detaches the server parent.
    /// </summary>
    public bool ClearsParent { get; init; }

    /// <summary>
    /// Gets the effective server reconciliation policy for collections.
    /// </summary>
    public ReconcilePolicy Reconcile { get; init; } = new();

    /// <summary>
    /// Gets the absolute directory of the manifest that declares the item, or <see langword="null"/>
    /// when the plan was created without a manifest path.
    /// </summary>
    /// <remarks>
    /// Local attachment and Markdown image paths resolve against this sandbox root, never against
    /// <see cref="Directory.GetCurrentDirectory"/>.
    /// </remarks>
    public string? ManifestDirectory { get; init; }

    /// <summary>
    /// Gets the absolute directory that relative Markdown image paths in the description start from,
    /// falling back to <see cref="ManifestDirectory"/> when the item declares no description file.
    /// </summary>
    public string? DescriptionBaseDirectory { get; init; }

    /// <summary>
    /// Gets the attachments declared for the item, in manifest order.
    /// </summary>
    public IReadOnlyList<WorkItemAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// Gets the kind of operation that the executor performs for this item.
    /// </summary>
    public SyncOperationKind Operation => TfsId is null ? SyncOperationKind.Create : SyncOperationKind.Update;

    /// <summary>
    /// Gets a value indicating whether the item must be linked to a parent.
    /// </summary>
    public bool RequiresParentLink => ParentReference is not null || ParentId is not null;
}
