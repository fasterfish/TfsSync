using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class DomainModelTests
{
    [Fact]
    public void WorkItemNode_DefaultsToEmptyCollectionsAndNoDescription()
    {
        var node = new WorkItemNode { Key = "root" };

        node.Id.ShouldBeNull();
        node.Preset.ShouldBeNull();
        node.WorkItemType.ShouldBeNull();
        node.Title.ShouldBeNull();
        node.Fields.ShouldBeEmpty();
        node.Tags.ShouldBeEmpty();
        node.Children.ShouldBeEmpty();
        node.HasDescription.ShouldBeFalse();
        node.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void WorkItemNode_WithInlineDescription_ReportsDescriptionWithoutConflict()
    {
        var node = new WorkItemNode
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
        var node = new WorkItemNode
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
        var node = new WorkItemNode
        {
            Key = "root",
            DescriptionMarkdown = "# Heading",
            DescriptionFile = "description.md",
        };

        node.HasDescription.ShouldBeTrue();
        node.HasConflictingDescriptionSources.ShouldBeTrue();
    }

    [Fact]
    public void WorkItemNode_PreservesChildrenInDeclarationOrder()
    {
        var first = new WorkItemNode { Key = "first" };
        var second = new WorkItemNode { Key = "second" };

        var root = new WorkItemNode { Key = "root", Children = [first, second] };

        root.Children.ShouldBe([first, second]);
    }

    [Fact]
    public void PresetDocument_DefaultsToEmptyFieldsAndTags()
    {
        var preset = new PresetDocument { Name = "base" };

        preset.Extends.ShouldBeEmpty();
        preset.WorkItemType.ShouldBeNull();
        preset.HtmlProfile.ShouldBeNull();
        preset.Fields.ShouldBeEmpty();
        preset.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void ManifestDocument_DefaultsToEmptyPathsAndItemsWithDefaultsInstance()
    {
        var manifest = new ManifestDocument { Version = "1" };

        manifest.PresetPaths.ShouldBeEmpty();
        manifest.Items.ShouldBeEmpty();
        manifest.Defaults.ShouldNotBeNull();
        manifest.Defaults.Project.ShouldBeNull();
        manifest.Defaults.HtmlProfile.ShouldBeNull();
    }

    [Fact]
    public void ResolvedWorkItem_DefaultsToNoIdAndEmptyChildren()
    {
        var item = new ResolvedWorkItem
        {
            Key = "root",
            Spec = new WorkItemSpec { WorkItemType = "Feature", Title = "Root" },
        };

        item.Project.ShouldBeNull();
        item.Id.ShouldBeNull();
        item.Children.ShouldBeEmpty();
        item.Spec.Fields.ShouldBeEmpty();
        item.Spec.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void ValidationIssue_WithSameValues_AreEqual()
    {
        var first = new ValidationIssue
        {
            Severity = ValidationSeverity.Warning,
            Code = "TFSSYNC0002",
            Message = "Check this.",
            Location = "items[0]",
        };
        var second = first with { };

        first.ShouldBe(second);
    }
}
