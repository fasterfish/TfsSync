using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemTreeLoaderTests
{
    private const string HierarchyForward = "System.LinkTypes.Hierarchy-Forward";

    [Fact]
    public async Task LoadAsync_WithThreeLevelTree_FetchesOneLevelPerCall()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2),
            [2] = Item(2, 3),
            [3] = Item(3),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1], cancellationToken: TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1, 2, 3]);
        calls.Count.ShouldBe(3);
        calls[0].ShouldBe([1]);
        calls[1].ShouldBe([2]);
        calls[2].ShouldBe([3]);
    }

    [Fact]
    public async Task LoadAsync_WithMaxDepthZero_LoadsOnlyRoots()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2),
            [2] = Item(2, 3),
            [3] = Item(3),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1], maxDepth: 0, TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1]);
        calls.ShouldHaveSingleItem().ShouldBe([1]);
    }

    [Fact]
    public async Task LoadAsync_WithMaxDepthOne_LoadsRootsAndDirectChildren()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2),
            [2] = Item(2, 3),
            [3] = Item(3),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1], maxDepth: 1, TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1, 2]);
        calls.Count.ShouldBe(2);
    }

    [Fact]
    public async Task LoadAsync_WithCycle_DoesNotLoop()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2),
            [2] = Item(2, 1),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1], cancellationToken: TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1, 2]);
        calls.Count.ShouldBe(2);
    }

    [Fact]
    public async Task LoadAsync_WithDiamondShape_FetchesSharedChildOnce()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2, 3),
            [2] = Item(2, 4),
            [3] = Item(3, 4),
            [4] = Item(4),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1], cancellationToken: TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1, 2, 3, 4]);
        calls.Count.ShouldBe(3);
        calls[1].ShouldBe([2, 3]);
        calls[2].ShouldBe([4]);
    }

    [Fact]
    public async Task LoadAsync_WithMultipleRoots_DeduplicatesAndFetchesThemTogether()
    {
        Dictionary<int, TfsWorkItem> items = new Dictionary<int, TfsWorkItem>
        {
            [1] = Item(1, 2),
            [2] = Item(2),
            [10] = Item(10, 11),
            [11] = Item(11),
        };
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(items, calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([1, 10, 1], cancellationToken: TestContext.Current.CancellationToken);

        loaded.Select(static item => item.Id).ShouldBe([1, 10, 2, 11]);
        calls.Count.ShouldBe(2);
        calls[0].ShouldBe([1, 10]);
        calls[1].ShouldBe([2, 11]);
    }

    [Fact]
    public async Task LoadAsync_WithEmptyRoots_MakesNoRequest()
    {
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(new Dictionary<int, TfsWorkItem>(), calls);

        IReadOnlyList<TfsWorkItem> loaded = await new WorkItemTreeLoader(client)
            .LoadAsync([], cancellationToken: TestContext.Current.CancellationToken);

        loaded.ShouldBeEmpty();
        calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadAsync_WithNonPositiveRoot_ThrowsArgumentOutOfRangeException()
    {
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(new Dictionary<int, TfsWorkItem>(), calls);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => new WorkItemTreeLoader(client).LoadAsync([0], cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LoadAsync_WithNegativeMaxDepth_ThrowsArgumentOutOfRangeException()
    {
        List<IReadOnlyList<int>> calls = [];
        ITfsClient client = CreateClient(new Dictionary<int, TfsWorkItem>(), calls);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => new WorkItemTreeLoader(client).LoadAsync([1], maxDepth: -1, TestContext.Current.CancellationToken));
    }

    private static ITfsClient CreateClient(
        Dictionary<int, TfsWorkItem> items,
        List<IReadOnlyList<int>> calls)
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                IReadOnlyList<int> ids = callInfo.ArgAt<IReadOnlyList<int>>(0);
                calls.Add([.. ids]);
                return Task.FromResult<IReadOnlyList<TfsWorkItem>>(
                    [.. ids.Select(id => items[id])]);
            });
        return client;
    }

    private static TfsWorkItem Item(int id, params int[] childIds) =>
        new()
        {
            Id = id,
            Relations =
            [
                .. childIds.Select(static childId => new TfsWorkItemRelation
                {
                    Rel = HierarchyForward,
                    TargetId = childId,
                }),
            ],
        };
}
