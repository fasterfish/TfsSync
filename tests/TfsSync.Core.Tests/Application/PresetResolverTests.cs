using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class PresetResolverTests
{
    [Fact]
    public void Resolve_MultiLevelInheritance_MergesScalarsFieldsAndTags()
    {
        var catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                WorkItemType = "Feature",
                HtmlProfile = "default",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["System.AreaPath"] = "A",
                    ["System.IterationPath"] = "I",
                },
                Tags = ["tfssync"],
            },
            new PresetDocument
            {
                Name = "backend-task",
                Extends = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["System.AreaPath"] = "B",
                    ["Microsoft.VSTS.Common.Priority"] = "2",
                },
                Tags = ["backend"],
            },
            new PresetDocument
            {
                Name = "leaf",
                Extends = ["backend-task"],
                WorkItemType = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Microsoft.VSTS.Common.Priority"] = "1",
                },
                Tags = ["TFSSYNC", "dotnet"],
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Name.ShouldBe("leaf");
        preset.Extends.ShouldBeEmpty();
        preset.WorkItemType.ShouldBe("Task");
        preset.HtmlProfile.ShouldBe("default");
        preset.Fields["System.AreaPath"].ShouldBe("B");
        preset.Fields["System.IterationPath"].ShouldBe("I");
        preset.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
        preset.Tags.ShouldBe(["tfssync", "backend", "dotnet"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_DiamondInheritance_AppliesParentsInDeclarationOrder()
    {
        var catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                WorkItemType = "Feature",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["a"] = "base", ["b"] = "base" },
                Tags = ["base"],
            },
            new PresetDocument
            {
                Name = "left",
                Extends = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["b"] = "left", ["c"] = "left" },
                Tags = ["left"],
            },
            new PresetDocument
            {
                Name = "right",
                Extends = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["c"] = "right", ["d"] = "right" },
                Tags = ["right"],
            },
            new PresetDocument
            {
                Name = "leaf",
                Extends = ["left", "right"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["d"] = "leaf" },
                Tags = ["leaf"],
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.WorkItemType.ShouldBe("Feature");
        preset.Fields["a"].ShouldBe("base");
        preset.Fields["b"].ShouldBe("left");
        preset.Fields["c"].ShouldBe("right");
        preset.Fields["d"].ShouldBe("leaf");
        preset.Tags.ShouldBe(["base", "left", "right", "leaf"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_FieldKeysMergeCaseInsensitivelyKeepingFirstSpelling()
    {
        var catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["System.Title"] = "base" },
            },
            new PresetDocument
            {
                Name = "leaf",
                Extends = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["system.title"] = "leaf" },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Fields.Count.ShouldBe(1);
        result.Value.Fields.ContainsKey("System.Title").ShouldBeTrue();
        result.Value.Fields["SYSTEM.TITLE"].ShouldBe("leaf");
    }

    [Fact]
    public void Resolve_Cycle_ReportsCycleWithChain()
    {
        var catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "a", Extends = ["b"] },
            new PresetDocument { Name = "b", Extends = ["a"] },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("a");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.PresetCycle &&
            issue.Message.Contains("a -> b -> a", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_SelfCycle_ReportsCycle()
    {
        var catalog = new PresetCatalog([new PresetDocument { Name = "loop", Extends = ["loop"] }]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("loop");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.PresetCycle);
    }

    [Fact]
    public void Resolve_MissingPreset_ReportsMissingPreset()
    {
        var resolver = new PresetResolver(new PresetCatalog([]));

        Result<PresetDocument> result = resolver.Resolve("ghost");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.MissingPreset &&
            issue.Message.Contains("ghost", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_IsCaseInsensitive()
    {
        var catalog = new PresetCatalog([new PresetDocument { Name = "Base", WorkItemType = "Feature" }]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("base");

        result.IsSuccess.ShouldBeTrue();
        result.Value.WorkItemType.ShouldBe("Feature");
    }
}
