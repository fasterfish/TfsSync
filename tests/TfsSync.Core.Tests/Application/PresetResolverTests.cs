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
            new Preset
            {
                Name = "base",
                Type = "Feature",
                HtmlProfile = "default",
                Fields = F(
                    ("System.AreaPath", S("A")),
                    ("System.IterationPath", S("I")),
                    ("System.Tags", L("tfssync"))),
            },
            new Preset
            {
                Name = "backend-task",
                Presets = ["base"],
                Fields = F(
                    ("System.AreaPath", S("B")),
                    ("Microsoft.VSTS.Common.Priority", S("2")),
                    ("System.Tags", L("backend"))),
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["backend-task"],
                Type = "Task",
                Fields = F(
                    ("Microsoft.VSTS.Common.Priority", S("1")),
                    ("System.Tags", L("TFSSYNC", "dotnet"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Name.ShouldBe("leaf");
        preset.Presets.ShouldBeEmpty();
        preset.Type.ShouldBe("Task");
        preset.HtmlProfile.ShouldBe("default");
        preset.Fields["System.AreaPath"].Scalar.ShouldBe("B");
        preset.Fields["System.IterationPath"].Scalar.ShouldBe("I");
        preset.Fields["Microsoft.VSTS.Common.Priority"].Scalar.ShouldBe("1");
        preset.Fields["System.Tags"].Values.ShouldBe(["tfssync", "backend", "dotnet"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_DiamondInheritance_AppliesParentsInDeclarationOrder()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Feature",
                Fields = F(("a", S("base")), ("b", S("base")), ("System.Tags", L("base"))),
            },
            new Preset
            {
                Name = "left",
                Presets = ["base"],
                Fields = F(("b", S("left")), ("c", S("left")), ("System.Tags", L("left"))),
            },
            new Preset
            {
                Name = "right",
                Presets = ["base"],
                Fields = F(("c", S("right")), ("d", S("right")), ("System.Tags", L("right"))),
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["left", "right"],
                Fields = F(("d", S("leaf")), ("System.Tags", L("leaf"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Type.ShouldBe("Feature");
        preset.Fields["a"].Scalar.ShouldBe("base");
        preset.Fields["b"].Scalar.ShouldBe("left");
        preset.Fields["c"].Scalar.ShouldBe("right");
        preset.Fields["d"].Scalar.ShouldBe("leaf");
        preset.Fields["System.Tags"].Values.ShouldBe(["base", "left", "right", "leaf"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_FieldKeysMergeCaseInsensitivelyKeepingFirstSpelling()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "base", Fields = F(("Custom.Field", S("base"))) },
            new Preset { Name = "leaf", Presets = ["base"], Fields = F(("custom.field", S("leaf"))) },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Fields.Count.ShouldBe(1);
        result.Value.Fields.ContainsKey("Custom.Field").ShouldBeTrue();
        result.Value.Fields["CUSTOM.FIELD"].Scalar.ShouldBe("leaf");
    }

    [Fact]
    public void Resolve_FieldAliasAndCanonicalName_MergeIntoOneCanonicalField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = F(("priority", S("2"))),
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                Fields = F(("Microsoft.VSTS.Common.Priority", S("1"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.FieldAliases["PRIORITY"].ShouldBe("Microsoft.VSTS.Common.Priority");
        preset.Fields.Count.ShouldBe(1);
        preset.Fields.ContainsKey("priority").ShouldBeFalse();
        preset.Fields["Microsoft.VSTS.Common.Priority"].Scalar.ShouldBe("1");
    }

    [Fact]
    public void Resolve_MixedShortAndQualifiedFieldNames_MergeIntoOneFieldKeepingLastValue()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "backend", Fields = F(("Discipline", S("Architecture"))) },
            new Preset { Name = "frontend", Fields = F(("microsoft.vsts.common.discipline", S("Frontend"))) },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve(["backend", "frontend"]);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Fields.Count.ShouldBe(1);
        preset.Fields.ContainsKey("Discipline").ShouldBeFalse();
        preset.Fields["Microsoft.VSTS.Common.Discipline"].Scalar.ShouldBe("Frontend");
    }

    [Fact]
    public void Resolve_QualifiedThenShortFieldName_KeepsQualifiedSpellingWithLastValue()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "frontend", Fields = F(("Microsoft.VSTS.Common.Discipline", S("Frontend"))) },
            new Preset { Name = "backend", Fields = F(("Discipline", S("Architecture"))) },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve(["frontend", "backend"]);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Fields.Count.ShouldBe(1);
        preset.Fields["Microsoft.VSTS.Common.Discipline"].Scalar.ShouldBe("Architecture");
    }

    [Fact]
    public void Resolve_FieldAliasInheritance_ChildOverridesParentCaseInsensitively()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Custom.BasePriority",
                },
                Fields = F(("priority", S("2"))),
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["PRIORITY"] = "Custom.LeafPriority",
                },
                Fields = F(("PRIORITY", S("3"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.FieldAliases["priority"].ShouldBe("Custom.LeafPriority");
        preset.FieldAliases.ShouldContainKey("Tags");
        preset.Fields["Custom.BasePriority"].Scalar.ShouldBe("2");
        preset.Fields["Custom.LeafPriority"].Scalar.ShouldBe("3");
    }

    [Fact]
    public void Resolve_AliasAndTargetInSameFieldsBlock_ReportsCollision()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = F(
                    ("priority", S("2")),
                    ("Microsoft.VSTS.Common.Priority", S("1"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.FieldAliasCollision);
    }

    [Fact]
    public void Resolve_ReservedFieldAlias_ReportsError()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["title"] = "system.title",
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedFieldAlias);
    }

    [Fact]
    public void Resolve_Cycle_ReportsCycleWithChain()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "a", Presets = ["b"] },
            new Preset { Name = "b", Presets = ["a"] },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("a");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.PresetCycle &&
            issue.Message.Contains("a -> b -> a", StringComparison.Ordinal));
    }

    [Fact]
    public void Resolve_SelfCycle_ReportsCycle()
    {
        PresetCatalog catalog = new PresetCatalog([new Preset { Name = "loop", Presets = ["loop"] }]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("loop");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.PresetCycle);
    }

    [Fact]
    public void Resolve_MissingPreset_ReportsMissingPreset()
    {
        PresetResolver resolver = new PresetResolver(new PresetCatalog([]));

        Result<Preset> result = resolver.Resolve("ghost");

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
            new Preset
            {
                Name = "shared",
                Type = "Feature",
                Fields = F(("a", S("shared")), ("b", S("shared")), ("System.Tags", L("shared"))),
            },
            new Preset
            {
                Name = "p1",
                Presets = ["shared"],
                Fields = F(("b", S("p1")), ("c", S("p1")), ("System.Tags", L("p1"))),
            },
            new Preset
            {
                Name = "p2",
                Presets = ["shared"],
                Fields = F(("c", S("p2")), ("d", S("p2")), ("System.Tags", L("p2"))),
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve(["p1", "p2"]);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Type.ShouldBe("Feature");
        preset.Fields["a"].Scalar.ShouldBe("shared");
        preset.Fields["b"].Scalar.ShouldBe("p1");
        preset.Fields["c"].Scalar.ShouldBe("p2");
        preset.Fields["d"].Scalar.ShouldBe("p2");
        preset.Fields["System.Tags"].Values.ShouldBe(["shared", "p1", "p2"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_EmptyPresetList_ReportsSchemaError()
    {
        Result<Preset> result = new PresetResolver(new PresetCatalog([])).Resolve([]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Resolve_IsCaseInsensitive()
    {
        PresetCatalog catalog = new PresetCatalog([new Preset { Name = "Base", Type = "Feature" }]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("base");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Type.ShouldBe("Feature");
    }

    [Fact]
    public void Resolve_TagsOverridePolicy_ReplacesInheritedCollection()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Fields = F(("System.Tags", L("alpha", "beta"))),
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                Fields = F(("System.Tags", L("gamma"))),
                Inherit = new InheritPolicy
                {
                    Fields = new Dictionary<string, InheritMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = InheritMode.Override,
                    },
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Fields["System.Tags"].Values.ShouldBe(["gamma"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_ExplicitEmptyTagsWithExtend_KeepsInheritedCollection()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "base", Fields = F(("System.Tags", L("alpha"))) },
            new Preset { Name = "leaf", Presets = ["base"], Fields = F(("System.Tags", L())) },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Fields["System.Tags"].Values.ShouldBe(["alpha"], ignoreOrder: false);
    }

    [Fact]
    public void Resolve_ReconcilePolicy_IsInheritedAndExtendedByChild()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = ReconcileMode.Replace,
                    },
                },
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                Reconcile = new ReconcilePolicy
                {
                    Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = ReconcileMode.Replace,
                    },
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.Reconcile.GetField(WorkItemFields.Tags).ShouldBe(ReconcileMode.Replace);
        preset.Reconcile.GetLink("System.LinkTypes.Related").ShouldBe(ReconcileMode.Replace);
    }

    [Fact]
    public void Resolve_ReconcilePolicy_ChildOverridesInheritedLinkMode()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        [InheritPolicy.DefaultLinkKey] = ReconcileMode.Replace,
                    },
                },
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.LinkTypes.Related"] = ReconcileMode.Append,
                    },
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Reconcile.GetLink("System.LinkTypes.Related").ShouldBe(ReconcileMode.Append);
        result.Value.Reconcile.GetLink("System.LinkTypes.Dependency-Forward").ShouldBe(ReconcileMode.Replace);
    }

    private static Dictionary<string, FieldValue> F(params (string Key, FieldValue Value)[] values)
    {
        Dictionary<string, FieldValue> result = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, FieldValue value) in values)
        {
            result[key] = value;
        }

        return result;
    }

    private static FieldValue S(string value) => FieldValue.FromScalar(value);

    private static FieldValue L(params string[] values) => FieldValue.FromList(values);
}
