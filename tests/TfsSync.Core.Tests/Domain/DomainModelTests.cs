using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class DomainModelTests
{
    [Fact]
    public void WorkItem_DefaultsToAnonymousCreateWithEmptyTemplateBody()
    {
        WorkItem item = new();

        item.Id.ShouldBe(WorkItemId.None);
        item.Id.IsPresent.ShouldBeFalse();
        item.Id.TfsId.ShouldBeNull();
        item.Id.LocalId.ShouldBeNull();
        item.Presets.ShouldBeEmpty();
        item.Type.ShouldBeNull();
        item.Title.ShouldBeNull();
        item.Fields.ShouldBeEmpty();
        item.Links.ShouldBeEmpty();
        item.FieldAliases.ShouldBeEmpty();
        item.LinkAliases.ShouldBeEmpty();
        item.Inherit.Fields.ShouldBeEmpty();
        item.Inherit.Links.ShouldBeEmpty();
        item.Reconcile.Fields.ShouldBeEmpty();
        item.Reconcile.Links.ShouldBeEmpty();
        item.HasDescription.ShouldBeFalse();
        item.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItemId_FromLocalId_IsPresentAndTargetable()
    {
        WorkItemId id = WorkItemId.FromLocalId("feat-auth");

        id.IsPresent.ShouldBeTrue();
        id.LocalId.ShouldBe("feat-auth");
        id.TfsId.ShouldBeNull();
    }

    [Fact]
    public void WorkItemId_FromTfsId_IsPresentAndUpdatesExistingItem()
    {
        WorkItemId id = WorkItemId.FromTfsId(42);

        id.IsPresent.ShouldBeTrue();
        id.TfsId.ShouldBe(42);
        id.LocalId.ShouldBeNull();
    }

    [Fact]
    public void WorkItemId_None_IsNotPresent()
    {
        WorkItemId.None.IsPresent.ShouldBeFalse();
        WorkItemId.None.TfsId.ShouldBeNull();
        WorkItemId.None.LocalId.ShouldBeNull();
        WorkItemId.None.ShouldBe(new WorkItemId());
    }

    [Fact]
    public void WorkItem_WithInlineDescription_ReportsDescriptionWithoutConflict()
    {
        WorkItem item = new()
        {
            Description = "# Heading",
        };

        item.HasDescription.ShouldBeTrue();
        item.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItem_WithDescriptionFile_ReportsDescriptionWithoutConflict()
    {
        WorkItem item = new()
        {
            DescriptionFile = "description.md",
        };

        item.HasDescription.ShouldBeTrue();
        item.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItem_WithBothDescriptionSources_ReportsConflict()
    {
        WorkItem item = new()
        {
            Description = "# Heading",
            DescriptionFile = "description.md",
        };

        item.HasDescription.ShouldBeTrue();
        item.HasConflictingDescriptionSources.ShouldBeTrue();
    }

    [Fact]
    public void LinkValue_ScalarTarget_ResolvesToSingleTarget()
    {
        LinkValue link = LinkValue.FromScalar(new LinkTarget
        {
            LocalId = "feat-auth",
            Comment = "parent",
        });

        link.Kind.ShouldBe(LinkValueKind.Scalar);
        link.IsNull.ShouldBeFalse();
        link.Target.ShouldNotBeNull();
        link.Target.LocalId.ShouldBe("feat-auth");
        link.Target.Id.ShouldBeNull();
        link.Target.Comment.ShouldBe("parent");
        link.ToTargets().ShouldHaveSingleItem().LocalId.ShouldBe("feat-auth");
    }

    [Fact]
    public void LinkValue_ExplicitNull_ClearsInheritedScalar()
    {
        LinkValue link = LinkValue.ExplicitNull();

        link.Kind.ShouldBe(LinkValueKind.Scalar);
        link.IsNull.ShouldBeTrue();
        link.Target.ShouldBeNull();
        link.ToTargets().ShouldBeEmpty();
    }

    [Fact]
    public void LinkValue_EmptySequence_IsAnExplicitEmptyCollection()
    {
        LinkValue link = LinkValue.FromSequence([]);

        link.Kind.ShouldBe(LinkValueKind.Sequence);
        link.IsNull.ShouldBeFalse();
        link.Targets.ShouldBeEmpty();
        link.ToTargets().ShouldBeEmpty();
    }

    [Fact]
    public void LinkTarget_WithNeitherLocalIdNorExternalId_IsEmpty()
    {
        LinkTarget empty = new();
        LinkTarget local = new() { LocalId = "feat-auth" };
        LinkTarget external = new() { Id = 42 };

        empty.IsEmpty.ShouldBeTrue();
        local.IsEmpty.ShouldBeFalse();
        external.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void FieldValue_ScalarAndList_DistinguishDeclaredShape()
    {
        FieldValue scalar = FieldValue.FromScalar("2");
        FieldValue list = FieldValue.FromList(["alpha", "beta"]);

        scalar.IsList.ShouldBeFalse();
        scalar.Scalar.ShouldBe("2");
        scalar.Values.ShouldBeEmpty();
        scalar.IsEmpty.ShouldBeFalse();
        scalar.ToCollection().ShouldBe(["2"], ignoreOrder: false);

        list.IsList.ShouldBeTrue();
        list.Scalar.ShouldBeNull();
        list.Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        list.IsEmpty.ShouldBeFalse();
        list.ToCollection().ShouldBe(["alpha", "beta"], ignoreOrder: false);
    }

    [Fact]
    public void FieldValue_ExplicitEmptyList_IsEmptyButDeclaredAsList()
    {
        FieldValue list = FieldValue.FromList([]);

        list.IsList.ShouldBeTrue();
        list.IsEmpty.ShouldBeTrue();
        list.Values.ShouldBeEmpty();
        list.ToCollection().ShouldBeEmpty();
    }

    [Fact]
    public void CollectionPolicies_DefaultToExtendAndAppend()
    {
        InheritPolicy inherit = new();
        ReconcilePolicy reconcile = new();

        inherit.GetField("System.Tags").ShouldBe(InheritMode.Extend);
        inherit.GetLink("related").ShouldBe(InheritMode.Extend);
        reconcile.GetField("System.Tags").ShouldBe(ReconcileMode.Append);
        reconcile.GetLink("related").ShouldBe(ReconcileMode.Append);
    }

    [Fact]
    public void Preset_DefaultsToEmptyTemplateBody()
    {
        Preset preset = new() { Name = "base" };

        preset.Name.ShouldBe("base");
        preset.Presets.ShouldBeEmpty();
        preset.Type.ShouldBeNull();
        preset.Description.ShouldBeNull();
        preset.DescriptionFile.ShouldBeNull();
        preset.HtmlProfile.ShouldBeNull();
        preset.Fields.ShouldBeEmpty();
        preset.Links.ShouldBeEmpty();
        preset.FieldAliases.ShouldBeEmpty();
        preset.LinkAliases.ShouldBeEmpty();
        preset.HasDescription.ShouldBeFalse();
    }

    [Fact]
    public void ManifestDocument_DefaultsToEmptyPathsAndItemsWithDefaultsInstance()
    {
        ManifestDocument manifest = new ManifestDocument { Version = "1" };

        manifest.PresetPaths.ShouldBeEmpty();
        manifest.Items.ShouldBeEmpty();
        manifest.Defaults.ShouldNotBeNull();
        manifest.Tfs.ShouldNotBeNull();
        manifest.Tfs.Project.ShouldBeNull();
        manifest.Defaults.HtmlProfile.ShouldBeNull();
        manifest.Defaults.Fields.ShouldBeEmpty();
        manifest.Defaults.Links.ShouldBeEmpty();
        manifest.Defaults.FieldAliases.ShouldBeEmpty();
        manifest.Defaults.LinkAliases.ShouldBeEmpty();
        manifest.Defaults.Inherit.Fields.ShouldBeEmpty();
        manifest.Defaults.Reconcile.Links.ShouldBeEmpty();
        manifest.InlinePresets.ShouldBeEmpty();
        manifest.WriteBack.ShouldBeFalse();
    }

    [Fact]
    public void TfsSettings_DefaultsToNoConnectionValues()
    {
        TfsSettings settings = new();

        settings.Url.ShouldBeNull();
        settings.Auth.ShouldBeNull();
        settings.ApiVersion.ShouldBeNull();
        settings.Project.ShouldBeNull();
    }

    [Fact]
    public void ResolvedWorkItem_DefaultsToNoProjectAndNoParent()
    {
        ResolvedWorkItem item = new ResolvedWorkItem
        {
            Id = WorkItemId.FromLocalId("root"),
            Spec = new WorkItemSpec { WorkItemType = "Feature", Title = "Root" },
        };

        item.Id.LocalId.ShouldBe("root");
        item.Project.ShouldBeNull();
        item.Spec.Fields.ShouldBeEmpty();
        item.Spec.Tags.ShouldBeEmpty();
        item.Links.ShouldBeEmpty();
        item.Parent.ShouldBeNull();
        item.ClearsParent.ShouldBeFalse();
        item.DeclaresTags.ShouldBeFalse();
        item.DeclaredLinkTypes.ShouldBeEmpty();
        item.Reconcile.Fields.ShouldBeEmpty();
        item.Reconcile.Links.ShouldBeEmpty();
    }

    [Fact]
    public void ValidationIssue_WithSameValues_AreEqual()
    {
        ValidationIssue first = new ValidationIssue
        {
            Severity = ValidationSeverity.Warning,
            Code = "TFSSYNC0002",
            Message = "Check this.",
            Location = "items[0]",
        };
        ValidationIssue second = first with { };

        first.ShouldBe(second);
    }
}
