using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class ManifestIdPatcherTests
{
    [Fact]
    public void Patch_ReplacesLocalId_PreservingCommentsAndFormatting()
    {
        const string yaml = """
            version: "1"
            # keep this comment
            items:
              # first item
              - id: alpha
                title: "Alpha" # inline comment
              - id: beta
                title: "Beta"
            """;
        IReadOnlyDictionary<string, int> ids = CreatedIds(("ALPHA", 101));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldContain(
            """
              - id: 101
                title: "Alpha" # inline comment
            """);
        patched.ShouldContain("# keep this comment");
        patched.ShouldContain("# first item");
        patched.ShouldContain("  - id: beta");
    }

    [Fact]
    public void Patch_PreservesCrlfLineEndings()
    {
        string yaml = "version: \"1\"\r\nitems:\r\n  - id: alpha\r\n    title: Alpha\r\n  - id: beta\r\n";
        IReadOnlyDictionary<string, int> ids = CreatedIds(("alpha", 7));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldContain("  - id: 7\r\n    title: Alpha\r\n");
        patched.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain("\n");
    }

    [Fact]
    public void Patch_HandlesIdOnItsOwnLine()
    {
        const string yaml = """
            items:
              -
                id: alpha
                title: Alpha
            """;
        IReadOnlyDictionary<string, int> ids = CreatedIds(("alpha", 5));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldBe(
            """
            items:
              -
                id: 5
                title: Alpha
            """);
    }

    [Fact]
    public void Patch_LeavesIntegerIdsUntouched()
    {
        const string yaml = """
            items:
              - id: 9
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("9", 10)));

        patched.ShouldBe(yaml);
    }

    [Fact]
    public void Patch_OnlyPatchesProvidedLocalIds()
    {
        const string yaml = """
            items:
              - id: alpha
                title: Alpha
              - id: beta
                title: Beta
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 1)));

        patched.ShouldContain("  - id: 1");
        patched.ShouldContain("  - id: beta");
    }

    [Fact]
    public void Patch_NoMatchingIds_ReturnsOriginalText()
    {
        const string yaml = """
            version: "1"
            items:
              - id: alpha
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("beta", 2)));

        patched.ShouldBe(yaml);
    }

    [Fact]
    public void Patch_NoItems_ReturnsOriginalText()
    {
        const string yaml = """
            version: "1"
            items: []
            """;

        ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 1))).ShouldBe(yaml);
    }

    [Fact]
    public void Patch_ItemAtEndOfFileWithoutTrailingNewline_ReplacesId()
    {
        const string yaml = "items:\n  - id: alpha";

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 3)));

        patched.ShouldBe("items:\n  - id: 3");
    }

    [Fact]
    public void Patch_QuotedLocalId_IsMatched()
    {
        const string yaml = """
            items:
              - id: "alpha"
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 4)));

        patched.ShouldContain("  - id: 4");
    }

    [Fact]
    public void Patch_MultipleItems_ReplacesEveryId()
    {
        const string yaml = """
            items:
              - id: alpha
                title: Alpha
              - id: beta
                title: Beta
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 1), ("beta", 2)));

        patched.ShouldBe(
            """
            items:
              - id: 1
                title: Alpha
              - id: 2
                title: Beta
            """);
    }

    [Fact]
    public void Patch_AnonymousItem_GetsInsertedId()
    {
        const string yaml = """
            items:
              - title: Anonymous
                type: Task
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("item[0]", 12)));

        patched.ShouldBe(
            """
            items:
              - title: Anonymous
                id: 12
                type: Task
            """);
    }

    [Fact]
    public void Patch_BlockScalarContainingIdText_IsNotPatched()
    {
        const string yaml = """
            items:
              - id: alpha
                description: |
                  id: this is prose, not a field
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 8)));

        patched.ShouldBe(
            """
            items:
              - id: 8
                description: |
                  id: this is prose, not a field
            """);
    }

    [Fact]
    public void Patch_InlinePresetsBeforeItems_AreNeverPatched()
    {
        const string yaml = """
            version: "1"
            inlinePresets:
              -
                name: base
                fields:
                  id: Custom.Id
            items:
              - id: alpha
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("Custom.Id", 99)));

        patched.ShouldBe(
            """
            version: "1"
            inlinePresets:
              -
                name: base
                fields:
                  id: Custom.Id
            items:
              - id: 1
                title: Alpha
            """);
    }

    [Fact]
    public void Patch_InlinePresetsAfterItems_AreNeverPatched()
    {
        const string yaml = """
            items:
              - id: alpha
                title: Alpha
            inlinePresets:
              -
                name: alpha
                fields:
                  id: Custom.Id
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("Custom.Id", 99)));

        patched.ShouldBe(
            """
            items:
              - id: 1
                title: Alpha
            inlinePresets:
              -
                name: alpha
                fields:
                  id: Custom.Id
            """);
    }

    [Fact]
    public void Patch_InlinePresetWithSameNameAsItem_PatchesOnlyTheItem()
    {
        const string yaml = """
            inlinePresets:
              - name: alpha
            items:
              - id: alpha
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 7)));

        patched.ShouldBe(
            """
            inlinePresets:
              - name: alpha
            items:
              - id: 7
                title: Alpha
            """);
    }

    [Fact]
    public void Patch_RewritesLocalIdsInsideLinksAcrossSections()
    {
        const string yaml = """
            version: "1"
            defaults:
              links:
                related: beta # defaults comment
            inlinePresets:
              - name: base
                links:
                  predecessor: [alpha, "beta"]
            items:
              - id: alpha
                title: Alpha
                links:
                  parent: "beta"
                  related: gamma
                  successor: [beta, gamma]
                  testedBy:
                    - beta
                    - target: gamma
                      comment: "gamma note"
                  duplicate: { target: beta, comment: "gamma note" }
              - id: beta
                title: Beta
              - id: gamma
                title: Gamma
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("beta", 2), ("gamma", 3)));

        patched.ShouldBe(
            """
            version: "1"
            defaults:
              links:
                related: 2 # defaults comment
            inlinePresets:
              - name: base
                links:
                  predecessor: [1, 2]
            items:
              - id: 1
                title: Alpha
                links:
                  parent: 2
                  related: 3
                  successor: [2, 3]
                  testedBy:
                    - 2
                    - target: 3
                      comment: "gamma note"
                  duplicate: { target: 2, comment: "gamma note" }
              - id: 2
                title: Beta
              - id: 3
                title: Gamma
            """);
    }

    [Fact]
    public void Patch_RewritesLinkReferences_PreservingCrlfLineEndings()
    {
        string yaml =
            "items:\r\n  - id: alpha\r\n    title: Alpha\r\n    links:\r\n      parent: \"beta\"\r\n"
            + "  - id: beta\r\n    title: Beta\r\n";

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 10), ("beta", 20)));

        patched.ShouldBe(
            "items:\r\n  - id: 10\r\n    title: Alpha\r\n    links:\r\n      parent: 20\r\n"
            + "  - id: 20\r\n    title: Beta\r\n");
        patched.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain("\n");
    }

    [Fact]
    public void Patch_LeavesUnrelatedLinkValuesAndCommentsUntouched()
    {
        const string yaml = """
            items:
              - id: alpha
                links:
                  related: existing-local
                  comment: alpha
                  successor: ["alpha", 42]
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 5)));

        patched.ShouldBe(
            """
            items:
              - id: 5
                links:
                  related: existing-local
                  comment: alpha
                  successor: [5, 42]
            """);
    }

    [Fact]
    public void Patch_RewritesFlowValues_WhenCommentsContainCommasQuotesAndBrackets()
    {
        const string yaml = """
            items:
              - id: alpha
                links:
                  related: [beta, { target: gamma, comment: "a, b [c] 'd' # e" }] # keep [this], "that"
                  duplicate: { target: beta, comment: 'x, "y" [z]' }
                  successor: [beta, gamma] # trailing, comment
              - id: beta
              - id: gamma
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("beta", 2), ("gamma", 3)));

        patched.ShouldBe(
            """
            items:
              - id: 1
                links:
                  related: [2, { target: 3, comment: "a, b [c] 'd' # e" }] # keep [this], "that"
                  duplicate: { target: 2, comment: 'x, "y" [z]' }
                  successor: [2, 3] # trailing, comment
              - id: 2
              - id: 3
            """);
    }

    private static Dictionary<string, int> CreatedIds(params (string Id, int TfsId)[] values) =>
        values.ToDictionary(
            static pair => pair.Id,
            static pair => pair.TfsId,
            StringComparer.OrdinalIgnoreCase);
}
