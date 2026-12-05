using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class DomainModelTests
{
    [Fact]
    public void WorkItemNode_DefaultsToEmptyCollectionsAndNoDescription()
    {
        WorkItemNode node = new WorkItemNode { Key = "root" };

        node.Id.ShouldBeNull();
        node.Presets.ShouldBeEmpty();
        node.WorkItemType.ShouldBeNull();
        node.Title.ShouldBeNull();
        node.Fields.ShouldBeEmpty();
        node.Tags.ShouldBeEmpty();
        node.ParentKey.ShouldBeNull();
        node.ParentId.ShouldBeNull();
        node.HasDescription.ShouldBeFalse();
        node.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItemNode_WithInlineDescription_ReportsDescriptionWithoutConflict()
    {
        WorkItemNode node = new WorkItemNode
        {
            Key = "root",
            DescriptionMarkdown = "# Heading",
        };

        node.HasDescription.ShouldBeTrue();
        node.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItemNode_WithDescriptionFile_ReportsDescriptionWithoutConflict()
    {
        WorkItemNode node = new WorkItemNode
        {
            Key = "root",
            DescriptionFile = "description.md",
        };

        node.HasDescription.ShouldBeTrue();
        node.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItemNode_WithBothDescriptionSources_ReportsConflict()
    {
        WorkItemNode node = new WorkItemNode
        {
            Key = "root",
            DescriptionMarkdown = "# Heading",
            DescriptionFile = "description.md",
        };

        node.HasDescription.ShouldBeTrue();
        node.HasConflictingDescriptionSources.ShouldBeTrue();
    }

    [Fact]
    public void WorkItemNode_PreservesParentReferences()
    {
        WorkItemNode node = new WorkItemNode { Key = "child", ParentKey = "root", ParentId = 42 };

        node.ParentKey.ShouldBe("root");
        node.ParentId.ShouldBe(42);
    }

    [Fact]
    public void PresetDocument_DefaultsToEmptyFieldsAndTags()
    {
        PresetDocument preset = new PresetDocument { Name = "base" };

        preset.Presets.ShouldBeEmpty();
        preset.Type.ShouldBeNull();
        preset.HtmlProfile.ShouldBeNull();
        preset.Fields.ShouldBeEmpty();
        preset.Tags.ShouldBeEmpty();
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
        manifest.Defaults.FieldAliases.ShouldBeEmpty();
        manifest.Defaults.LinkAliases.ShouldBeEmpty();
        manifest.Defaults.Tags.ShouldBeEmpty();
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
    public void ResolvedWorkItem_DefaultsToNoIdAndNoParent()
    {
        ResolvedWorkItem item = new ResolvedWorkItem
        {
            Key = "root",
            Spec = new WorkItemSpec { WorkItemType = "Feature", Title = "Root" },
        };

        item.Project.ShouldBeNull();
        item.Id.ShouldBeNull();
        item.ParentKey.ShouldBeNull();
        item.ParentId.ShouldBeNull();
        item.Spec.Fields.ShouldBeEmpty();
        item.Spec.Tags.ShouldBeEmpty();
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
