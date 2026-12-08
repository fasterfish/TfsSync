using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class PresetResolverTests
{
    [Fact]
    public void Resolve_MultiLevelInheritance_MergesScalarsFieldsAndTags()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Type = "Feature",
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
                Presets = ["base"],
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
                Presets = ["backend-task"],
                Type = "Task",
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
        preset.Presets.ShouldBeEmpty();
        preset.Type.ShouldBe("Task");
        preset.HtmlProfile.ShouldBe("default");
        preset.Fields["System.AreaPath"].ShouldBe("B");
        preset.Fields["System.IterationPath"].ShouldBe("I");
        preset.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
        preset.Tags.ShouldBe(["tfssync", "backend", "dotnet"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_DiamondInheritance_AppliesParentsInDeclarationOrder()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Type = "Feature",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["a"] = "base", ["b"] = "base" },
                Tags = ["base"],
            },
            new PresetDocument
            {
                Name = "left",
                Presets = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["b"] = "left", ["c"] = "left" },
                Tags = ["left"],
            },
            new PresetDocument
            {
                Name = "right",
                Presets = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["c"] = "right", ["d"] = "right" },
                Tags = ["right"],
            },
            new PresetDocument
            {
                Name = "leaf",
                Presets = ["left", "right"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["d"] = "leaf" },
                Tags = ["leaf"],
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Type.ShouldBe("Feature");
        preset.Fields["a"].ShouldBe("base");
        preset.Fields["b"].ShouldBe("left");
        preset.Fields["c"].ShouldBe("right");
        preset.Fields["d"].ShouldBe("leaf");
        preset.Tags.ShouldBe(["base", "left", "right", "leaf"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_FieldKeysMergeCaseInsensitivelyKeepingFirstSpelling()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Custom.Field"] = "base" },
            },
            new PresetDocument
            {
                Name = "leaf",
                Presets = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["custom.field"] = "leaf" },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Fields.Count.ShouldBe(1);
        result.Value.Fields.ContainsKey("Custom.Field").ShouldBeTrue();
        result.Value.Fields["CUSTOM.FIELD"].ShouldBe("leaf");
    }

    [Fact]
    public void Resolve_FieldAliasAndCanonicalName_MergeIntoOneCanonicalField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "2",
                },
            },
            new PresetDocument
            {
                Name = "leaf",
                Presets = ["base"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Microsoft.VSTS.Common.Priority"] = "1",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.FieldAliases["PRIORITY"].ShouldBe("Microsoft.VSTS.Common.Priority");
        preset.Fields.Count.ShouldBe(1);
        preset.Fields.ContainsKey("priority").ShouldBeFalse();
        preset.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
    }

    [Fact]
    public void Resolve_MixedShortAndQualifiedFieldNames_MergeIntoOneFieldKeepingLastValue()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "backend",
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

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve(["backend", "frontend"]);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Fields.Count.ShouldBe(1);
        preset.Fields.ContainsKey("Discipline").ShouldBeFalse();
        preset.Fields["Microsoft.VSTS.Common.Discipline"].ShouldBe("Frontend");
    }

    [Fact]
    public void Resolve_QualifiedThenShortFieldName_KeepsQualifiedSpellingWithLastValue()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "frontend",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Microsoft.VSTS.Common.Discipline"] = "Frontend",
                },
            },
            new PresetDocument
            {
                Name = "backend",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Discipline"] = "Architecture",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve(["frontend", "backend"]);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Fields.Count.ShouldBe(1);
        preset.Fields["Microsoft.VSTS.Common.Discipline"].ShouldBe("Architecture");
    }

    [Fact]
    public void Resolve_FieldAliasInheritance_ChildOverridesParentCaseInsensitively()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Custom.BasePriority",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "2",
                },
            },
            new PresetDocument
            {
                Name = "leaf",
                Presets = ["base"],
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["PRIORITY"] = "Custom.LeafPriority",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["PRIORITY"] = "3",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.FieldAliases.Count.ShouldBe(1);
        preset.FieldAliases["priority"].ShouldBe("Custom.LeafPriority");
        preset.Fields["Custom.BasePriority"].ShouldBe("2");
        preset.Fields["Custom.LeafPriority"].ShouldBe("3");
    }

    [Fact]
    public void Resolve_AliasAndTargetInSameFieldsBlock_ReportsCollision()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "2",
                    ["Microsoft.VSTS.Common.Priority"] = "1",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.FieldAliasCollision);
    }

    [Fact]
    public void Resolve_ReservedFieldAlias_ReportsError()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["title"] = "system.title",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedFieldAlias);
    }

    [Fact]
    public void Resolve_Cycle_ReportsCycleWithChain()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "a", Presets = ["b"] },
            new PresetDocument { Name = "b", Presets = ["a"] },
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
        PresetCatalog catalog = new PresetCatalog([new PresetDocument { Name = "loop", Presets = ["loop"] }]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("loop");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.PresetCycle);
    }

    [Fact]
    public void Resolve_MissingPreset_ReportsMissingPreset()
    {
        PresetResolver resolver = new PresetResolver(new PresetCatalog([]));

        Result<PresetDocument> result = resolver.Resolve("ghost");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.MissingPreset &&
            issue.Message.Contains("ghost", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_MultiplePresets_DiamondAncestorEmittedOnceBeforeDependents()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "shared",
                Type = "Feature",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["a"] = "shared", ["b"] = "shared" },
                Tags = ["shared"],
            },
            new PresetDocument
            {
                Name = "p1",
                Presets = ["shared"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["b"] = "p1", ["c"] = "p1" },
                Tags = ["p1"],
            },
            new PresetDocument
            {
                Name = "p2",
                Presets = ["shared"],
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["c"] = "p2", ["d"] = "p2" },
                Tags = ["p2"],
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve(["p1", "p2"]);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Type.ShouldBe("Feature");
        preset.Fields["a"].ShouldBe("shared");
        preset.Fields["b"].ShouldBe("p1");
        preset.Fields["c"].ShouldBe("p2");
        preset.Fields["d"].ShouldBe("p2");
        preset.Tags.ShouldBe(["shared", "p1", "p2"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_EmptyPresetList_ReportsSchemaError()
    {
        Result<PresetDocument> result = new PresetResolver(new PresetCatalog([])).Resolve([]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Resolve_IsCaseInsensitive()
    {
        PresetCatalog catalog = new PresetCatalog([new PresetDocument { Name = "Base", Type = "Feature" }]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("base");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Type.ShouldBe("Feature");
    }
}
