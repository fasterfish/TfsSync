using TfsSync.Core.Application;

namespace TfsSync.Core.Tests.Application;

public sealed class WiqlFilterBuilderTests
{
    [Fact]
    public void Build_NoFilters_SelectsProjectAndOrdersByChangeDate()
    {
        string wiql = WiqlFilterBuilder.Build("Demo", new WiqlFilterCriteria());

        wiql.ShouldBe(
            "SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = 'Demo' "
            + "ORDER BY [System.ChangedDate] DESC, [System.Id] DESC");
    }

    [Fact]
    public void Build_AllFilters_AppendsPredicatesInDocumentedOrder()
    {
        string wiql = WiqlFilterBuilder.Build(
            "Demo",
            new WiqlFilterCriteria
            {
                State = "Active",
                WorkItemType = "Bug",
                AreaPath = "Demo\\Area",
                IterationPath = "Demo\\Sprint 1",
                AssignedTo = "user@example.com",
                Tag = "regression",
            });

        wiql.ShouldBe(
            "SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = 'Demo'"
            + " AND [System.State] = 'Active'"
            + " AND [System.WorkItemType] = 'Bug'"
            + " AND [System.AreaPath] UNDER 'Demo\\Area'"
            + " AND [System.IterationPath] UNDER 'Demo\\Sprint 1'"
            + " AND [System.AssignedTo] = 'user@example.com'"
            + " AND [System.Tags] CONTAINS 'regression'"
            + " ORDER BY [System.ChangedDate] DESC, [System.Id] DESC");
    }

    [Theory]
    [InlineData("state", "[System.State] = 'Active'")]
    [InlineData("type", "[System.WorkItemType] = 'Task'")]
    [InlineData("area", "[System.AreaPath] UNDER 'Demo\\Area'")]
    [InlineData("iteration", "[System.IterationPath] UNDER 'Demo\\Sprint 1'")]
    [InlineData("assigned", "[System.AssignedTo] = 'user@example.com'")]
    [InlineData("tag", "[System.Tags] CONTAINS 'tag'")]
    public void Build_SingleFilter_EmitsExpectedPredicate(string filter, string predicate)
    {
        WiqlFilterCriteria criteria = filter switch
        {
            "state" => new() { State = "Active" },
            "type" => new() { WorkItemType = "Task" },
            "area" => new() { AreaPath = "Demo\\Area" },
            "iteration" => new() { IterationPath = "Demo\\Sprint 1" },
            "assigned" => new() { AssignedTo = "user@example.com" },
            "tag" => new() { Tag = "tag" },
            _ => throw new InvalidOperationException($"Unknown filter '{filter}'."),
        };

        string wiql = WiqlFilterBuilder.Build("Demo", criteria);

        wiql.ShouldContain(predicate);
        wiql.ShouldStartWith("SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = 'Demo' AND ");
        wiql.ShouldEndWith(" ORDER BY [System.ChangedDate] DESC, [System.Id] DESC");
    }

    [Fact]
    public void Build_SingleQuotesInLiterals_AreEscaped()
    {
        string wiql = WiqlFilterBuilder.Build(
            "O'Brien",
            new WiqlFilterCriteria
            {
                State = "Won't Fix",
                WorkItemType = "Bug's Life",
                AreaPath = "O'Brien\\Area",
                IterationPath = "O'Brien\\Sprint",
                AssignedTo = "o'brien@example.com",
                Tag = "won't",
            });

        wiql.ShouldContain("[System.TeamProject] = 'O''Brien'");
        wiql.ShouldContain("[System.State] = 'Won''t Fix'");
        wiql.ShouldContain("[System.WorkItemType] = 'Bug''s Life'");
        wiql.ShouldContain("[System.AreaPath] UNDER 'O''Brien\\Area'");
        wiql.ShouldContain("[System.IterationPath] UNDER 'O''Brien\\Sprint'");
        wiql.ShouldContain("[System.AssignedTo] = 'o''brien@example.com'");
        wiql.ShouldContain("[System.Tags] CONTAINS 'won''t'");
    }

    [Theory]
    [InlineData("@Me")]
    [InlineData("@me")]
    [InlineData("  @ME  ")]
    public void Build_MeAssignedTo_IsEmittedUnquoted(string assignedTo)
    {
        string wiql = WiqlFilterBuilder.Build("Demo", new WiqlFilterCriteria { AssignedTo = assignedTo });

        wiql.ShouldContain(" AND [System.AssignedTo] = @Me");
        wiql.ShouldNotContain("'@Me'");
    }

    [Fact]
    public void Build_RegularAssignedTo_IsQuoted()
    {
        string wiql = WiqlFilterBuilder.Build("Demo", new WiqlFilterCriteria { AssignedTo = "jane@example.com" });

        wiql.ShouldContain(" AND [System.AssignedTo] = 'jane@example.com'");
    }

    [Fact]
    public void Build_AreaAndIteration_UseUnder()
    {
        string wiql = WiqlFilterBuilder.Build(
            "Demo",
            new WiqlFilterCriteria { AreaPath = "Demo\\Area", IterationPath = "Demo\\Sprint" });

        wiql.ShouldContain("[System.AreaPath] UNDER 'Demo\\Area'");
        wiql.ShouldContain("[System.IterationPath] UNDER 'Demo\\Sprint'");
    }

    [Fact]
    public void Build_Tag_UsesContains()
    {
        string wiql = WiqlFilterBuilder.Build("Demo", new WiqlFilterCriteria { Tag = "blocked" });

        wiql.ShouldContain("[System.Tags] CONTAINS 'blocked'");
    }

    [Fact]
    public void Build_WhitespaceFilters_AreIgnored()
    {
        string wiql = WiqlFilterBuilder.Build(
            "Demo",
            new WiqlFilterCriteria { State = " ", WorkItemType = "\t", AssignedTo = string.Empty });

        wiql.ShouldNotContain(" AND ");
    }

    [Fact]
    public void HasAny_ReflectsNonWhitespaceValues()
    {
        new WiqlFilterCriteria().HasAny.ShouldBeFalse();
        new WiqlFilterCriteria { Tag = "  " }.HasAny.ShouldBeFalse();
        new WiqlFilterCriteria { AssignedTo = "@Me" }.HasAny.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Build_BlankProject_Throws(string project)
    {
        Should.Throw<ArgumentException>(() => WiqlFilterBuilder.Build(project, new WiqlFilterCriteria()));
    }

    [Fact]
    public void Build_NullCriteria_Throws()
    {
        Should.Throw<ArgumentNullException>(() => WiqlFilterBuilder.Build("Demo", null!));
    }
}
