using TfsSync.Core.Application;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemFieldSelectorTests
{
    [Fact]
    public void Select_WithoutSelectors_HidesAuditFieldsButKeepsTypeTitleAndDescription()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(CreateFields());

        selected.Keys.ShouldBe(
            [
                "Custom.Notes",
                "Microsoft.VSTS.Common.Priority",
                "System.Description",
                "System.State",
                "System.Title",
                "System.WorkItemType",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void Select_WithAllFields_KeepsSystemAndAuditFields()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(
            CreateFields(),
            includeSystemFields: true);

        selected.ShouldContainKey("System.CreatedDate");
        selected.ShouldContainKey("System.Parent");
        selected.ShouldContainKey("System.Title");
        selected.ShouldContainKey("WEF_CustomField");
        selected.ShouldContainKey("Custom.Notes");
    }

    [Fact]
    public void Select_ByDefault_ExcludesSystemParent()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(CreateFields());

        selected.ShouldNotContainKey("System.Parent");
    }

    [Fact]
    public void Select_WithExplicitSystemParentSelector_KeepsIt()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(
            CreateFields(),
            "System.Parent");

        selected.Keys.ShouldBe(["System.Parent"]);
    }

    [Fact]
    public void Select_WithExactSelectors_MatchesCaseInsensitively()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(
            CreateFields(),
            "custom.notes,SYSTEM.STATE");

        selected.Keys.ShouldBe(["Custom.Notes", "System.State"], ignoreOrder: true);
    }

    [Fact]
    public void Select_WithWildcardMasks_ReturnsOnlyMatchingFields()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(
            CreateFields(),
            "Custom.*,Microsoft.VSTS.Common.*");

        selected.Keys.ShouldBe(
            ["Custom.Notes", "Microsoft.VSTS.Common.ClosedDate", "Microsoft.VSTS.Common.Priority"],
            ignoreOrder: true);
    }

    [Fact]
    public void Select_WithBareWildcard_ReturnsEveryField()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(CreateFields(), "*");

        selected.Count.ShouldBe(CreateFields().Count);
    }

    [Fact]
    public void Select_WithServerReadOnlyFields_RemovesThemEvenWhenAllFieldsAreKept()
    {
        HashSet<string> readOnlyFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system.state",
            "Custom.Notes",
        };

        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(
            CreateFields(),
            includeSystemFields: true,
            serverReadOnlyFields: readOnlyFields);

        selected.ShouldNotContainKey("System.State");
        selected.ShouldNotContainKey("Custom.Notes");
        selected.ShouldContainKey("System.CreatedDate");
    }

    [Fact]
    public void Select_WithBlankSelectors_FallsBackToDefaultFilter()
    {
        IReadOnlyDictionary<string, string> selected = WorkItemFieldSelector.Select(CreateFields(), " , ");

        selected.ShouldNotContainKey("System.CreatedDate");
        selected.ShouldContainKey("Custom.Notes");
    }

    private static Dictionary<string, string> CreateFields() =>
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["System.Id"] = "42",
            ["System.Rev"] = "3",
            ["System.WorkItemType"] = "User Story",
            ["System.Title"] = "Hello",
            ["System.Description"] = "<div>raw</div>",
            ["System.CreatedDate"] = "2026-01-01T00:00:00Z",
            ["System.CreatedBy"] = "Alice",
            ["System.BoardColumn"] = "Active",
            ["System.BoardColumnDone"] = "False",
            ["System.Parent"] = "7",
            ["Microsoft.VSTS.Common.Priority"] = "2",
            ["Microsoft.VSTS.Common.ClosedDate"] = "2026-01-02T00:00:00Z",
            ["System.State"] = "Active",
            ["Custom.Notes"] = "note",
            ["WEF_CustomField"] = "value",
        };
}
