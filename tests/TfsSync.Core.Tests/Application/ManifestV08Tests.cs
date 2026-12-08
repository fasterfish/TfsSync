using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Application;

/// <summary>
/// Focused coverage for the v0.8.0 manifest surface: unified ids, collection policies, tags, and links.
/// </summary>
public sealed class ManifestV08Tests
{
    [Fact]
    public void Parse_UnifiedId_DistinguishesIntegerQuotedAndLocalIds()
    {
        const string yaml = """
            version: "1"
            items:
              - id: 42
              - id: "12345"
              - id: feat-auth
              - title: Anonymous
            """;

        Result<ManifestDocument> result = new ManifestLoader().Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItem> items = result.Value.Items;
        items[0].Id.TfsId.ShouldBe(42);
        items[0].Id.LocalId.ShouldBeNull();
        items[1].Id.TfsId.ShouldBeNull();
        items[1].Id.LocalId.ShouldBe("12345");
        items[2].Id.TfsId.ShouldBeNull();
        items[2].Id.LocalId.ShouldBe("feat-auth");
        items[3].Id.ShouldBe(WorkItemId.None);
    }

    [Fact]
    public void Validate_QuotedNumericId_ReportsAmbiguousNumericId()
    {
        ValidationReport report = Validate("""
            version: "1"
            tfs:
              project: P
            items:
              - id: "12345"
                type: Task
                title: Numeric
            """);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.AmbiguousNumericId);
    }

    [Fact]
    public void Parse_ParentLinkSequence_ReportsParentLinkSequence()
    {
        Result<ManifestDocument> result = new ManifestLoader().Parse("""
            version: "1"
            items:
              - id: child
                type: Task
                title: Child
                links:
                  parent: [one, two]
            """);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ParentLinkSequence);
    }

    [Fact]
    public void Validate_PolicyOnScalarField_ReportsPolicyOnScalar()
    {
        ValidationReport report = Validate("""
            version: "1"
            tfs:
              project: P
            items:
              - id: item
                type: Task
                title: Item
                inherit:
                  fields:
                    Microsoft.VSTS.Common.Priority: override
            """);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.PolicyOnScalar);
    }

    [Fact]
    public void Validate_PolicyOnParentLink_ReportsPolicyOnScalar()
    {
        ValidationReport report = Validate("""
            version: "1"
            tfs:
              project: P
            items:
              - id: item
                type: Task
                title: Item
                reconcile:
                  links:
                    parent: replace
            """);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.PolicyOnScalar);
    }

    [Fact]
    public void Validate_TagsExtendAndOverride_UseDeclaringNodePolicy()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            inlinePresets:
              - name: base
                type: Task
                fields:
                  System.Tags: [alpha, beta]
              - name: leaf
                presets: [base]
                fields:
                  System.Tags: [BETA, gamma]
            items:
              - id: extended
                presets: [leaf]
                title: Extended
              - id: overridden
                presets: [leaf]
                title: Overridden
                fields:
                  System.Tags: [gamma, delta]
                inherit:
                  fields:
                    System.Tags: override
            """;

        Result<ManifestDocument> manifest = new ManifestLoader().Parse(yaml);
        manifest.IsSuccess.ShouldBeTrue();
        Result<PresetCatalog> catalog = new PresetLoader().LoadForManifest(manifest.Value);
        catalog.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(manifest.Value, new PresetResolver(catalog.Value));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.LocalId == "extended").Spec.Tags
            .ShouldBe(["alpha", "beta", "gamma"], ignoreOrder: false);
        report.Items.Single(item => item.Id.LocalId == "overridden").Spec.Tags
            .ShouldBe(["gamma", "delta"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_ExplicitParentNull_ClearsInheritedParent()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            inlinePresets:
              - name: child-of-external
                type: Task
                links:
                  parent: 100
            items:
              - id: detached
                presets: [child-of-external]
                title: Detached
                links:
                  parent: null
            """;

        Result<ManifestDocument> manifest = new ManifestLoader().Parse(yaml);
        manifest.IsSuccess.ShouldBeTrue();
        Result<PresetCatalog> catalog = new PresetLoader().LoadForManifest(manifest.Value);
        catalog.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(manifest.Value, new PresetResolver(catalog.Value));

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Parent.ShouldBeNull();
        item.ClearsParent.ShouldBeTrue();
    }

    [Fact]
    public void Validate_LinkMappingWithComment_ResolvesComment()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            items:
              - id: source
                type: Task
                title: Source
                links:
                  related:
                    - target: 1234
                      comment: See the design notes
            """;

        ValidationReport report = Validate(yaml);

        report.HasErrors.ShouldBeFalse();
        WorkItemLink link = report.Items.ShouldHaveSingleItem().Links.ShouldHaveSingleItem();
        link.TargetId.ShouldBe(1234);
        link.Comment.ShouldBe("See the design notes");
    }

    [Fact]
    public void Validate_PresetInheritanceCycle_ReportsPresetCycle()
    {
        ValidationReport report = Validate("""
            version: "1"
            tfs:
              project: P
            inlinePresets:
              - name: a
                presets: [b]
              - name: b
                presets: [a]
            items:
              - id: item
                presets: [a]
                type: Task
                title: Item
            """);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.PresetCycle &&
            issue.Message.Contains("a -> b -> a", StringComparison.Ordinal));
    }

    private static ValidationReport Validate(string yaml)
    {
        Result<ManifestDocument> manifest = new ManifestLoader().Parse(yaml);
        manifest.IsSuccess.ShouldBeTrue();
        Result<PresetCatalog> catalog = new PresetLoader().LoadForManifest(manifest.Value);
        catalog.IsSuccess.ShouldBeTrue();
        return ManifestValidator.Validate(manifest.Value, new PresetResolver(catalog.Value));
    }
}
