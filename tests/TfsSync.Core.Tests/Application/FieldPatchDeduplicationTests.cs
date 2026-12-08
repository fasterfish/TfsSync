using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class FieldPatchDeduplicationTests
{
    private const string Discipline = "Microsoft.VSTS.Common.Discipline";

    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Plan_MultipleNamedPresetsWithMixedDisciplineSpellings_EmitsSingleOperation(bool create)
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "backend",
                Type = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Discipline"] = "Architecture",
                },
            },
            new PresetDocument
            {
                Name = "frontend",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["microsoft.vsts.common.discipline"] = "Frontend",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "task",
                Id = create ? null : 42,
                Presets = ["backend", "frontend"],
                Title = "Task",
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.Fields.Count.ShouldBe(1);
        report.Items[0].Spec.Fields[Discipline].ShouldBe("Frontend");

        IReadOnlyList<string> fieldPaths = PlannedFieldPaths(report.Items[0]);
        fieldPaths.Count(path => path.Contains("Discipline", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
        fieldPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(fieldPaths.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Plan_InlinePresetNamedPresetAndItemFields_ItemWinsWithSingleOperation(bool create)
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "team",
                Type = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [Discipline] = "Named",
                },
            },
            new PresetDocument
            {
                Name = "delivery",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Discipline"] = "Inline",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "task",
                Id = create ? null : 42,
                Presets = ["team", "delivery"],
                Title = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["microsoft.vsts.common.discipline"] = "Item",
                },
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.Fields.Count.ShouldBe(1);
        report.Items[0].Spec.Fields[Discipline].ShouldBe("Item");

        IReadOnlyList<string> fieldPaths = PlannedFieldPaths(report.Items[0]);
        fieldPaths.Count(path => path.Contains("Discipline", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
        fieldPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(fieldPaths.Count);
    }

    private static IReadOnlyList<string> PlannedFieldPaths(ResolvedWorkItem item)
    {
        Result<SyncPlan> result = SyncPlanner.Create([item], item.Project, Canonicalizer);
        result.IsSuccess.ShouldBeTrue();

        return
        [
            .. result.Value.Items
                .SelectMany(static planItem => planItem.Operations)
                .Select(static operation => operation.Path)
                .Where(static path => path.StartsWith("/fields/", StringComparison.Ordinal)),
        ];
    }

    private static ManifestDocument CreateManifest(params WorkItemNode[] items) => new()
    {
        Version = "1",
        Tfs = new TfsSettings { Project = "TestProject" },
        Items = items,
    };
}
