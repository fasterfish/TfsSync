using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class ManifestIdPatcherTests
{
    [Fact]
    public void Patch_InsertsIdAfterKey_PreservingCommentsAndFormatting()
    {
        const string yaml = """
            version: "1"
            # keep this comment
            items:
              # first item
              - key: alpha
                title: "Alpha" # inline comment
              - key: beta
                title: "Beta"
            """;
        IReadOnlyDictionary<string, int> ids = CreatedIds(("ALPHA", 101));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldContain(
            """
              - key: alpha
                id: 101
                title: "Alpha" # inline comment
            """);
        patched.ShouldContain("# keep this comment");
        patched.ShouldContain("# first item");
        patched.ShouldNotContain("id: 101\nid: 101");
    }

    [Fact]
    public void Patch_PreservesCrlfLineEndings()
    {
        string yaml = "version: \"1\"\r\nitems:\r\n  - key: alpha\r\n    title: Alpha\r\n  - key: beta\r\n";
        IReadOnlyDictionary<string, int> ids = CreatedIds(("alpha", 7));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldContain("  - key: alpha\r\n    id: 7\r\n    title: Alpha\r\n");
        patched.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain("\n");
    }

    [Fact]
    public void Patch_HandlesDashOnItsOwnLine()
    {
        const string yaml = """
            items:
              -
                key: alpha
                title: Alpha
            """;
        IReadOnlyDictionary<string, int> ids = CreatedIds(("alpha", 5));

        string patched = ManifestIdPatcher.Patch(yaml, ids);

        patched.ShouldBe(
            """
            items:
              -
                key: alpha
                id: 5
                title: Alpha
            """);
    }

    [Fact]
    public void Patch_LeavesItemsThatAlreadyDeclareIdUntouched()
    {
        const string yaml = """
            items:
              - key: alpha
                id: 9
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 10)));

        patched.ShouldBe(yaml);
    }

    [Fact]
    public void Patch_OnlyPatchesProvidedCreatedIds()
    {
        const string yaml = """
            items:
              - key: alpha
                title: Alpha
              - key: beta
                title: Beta
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 1)));

        patched.ShouldContain("    id: 1");
        patched.ShouldNotContain("    id: 2");
        patched.ShouldContain("  - key: beta\n    title: Beta");
    }

    [Fact]
    public void Patch_NoMatchingKeys_ReturnsOriginalText()
    {
        const string yaml = """
            version: "1"
            items:
              - key: alpha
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
    public void Patch_ItemAtEndOfFileWithoutTrailingNewline_AddsIdLine()
    {
        const string yaml = "items:\n  - key: alpha";

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 3)));

        patched.ShouldBe("items:\n  - key: alpha\n    id: 3");
    }

    [Fact]
    public void Patch_QuotedKey_IsMatched()
    {
        const string yaml = """
            items:
              - key: "alpha"
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 4)));

        patched.ShouldContain("    id: 4");
    }

    [Fact]
    public void Patch_MultipleItems_InsertsEveryId()
    {
        const string yaml = """
            items:
              - key: alpha
                title: Alpha
              - key: beta
                title: Beta
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 1), ("beta", 2)));

        patched.ShouldBe(
            """
            items:
              - key: alpha
                id: 1
                title: Alpha
              - key: beta
                id: 2
                title: Beta
            """);
    }

    [Fact]
    public void Patch_BlockScalarContainingIdText_StillInsertsField()
    {
        const string yaml = """
            items:
              - key: alpha
                descriptionMarkdown: |
                  id: this is prose, not a field
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 8)));

        patched.ShouldBe(
            """
            items:
              - key: alpha
                id: 8
                descriptionMarkdown: |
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
                  key: Custom.Key
            items:
              - key: alpha
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("Custom.Key", 99)));

        patched.ShouldBe(
            """
            version: "1"
            inlinePresets:
              -
                name: base
                fields:
                  key: Custom.Key
            items:
              - key: alpha
                id: 1
                title: Alpha
            """);
    }

    [Fact]
    public void Patch_InlinePresetsAfterItems_AreNeverPatched()
    {
        const string yaml = """
            items:
              - key: alpha
                title: Alpha
            inlinePresets:
              -
                name: alpha
                fields:
                  key: Custom.Key
            """;

        string patched = ManifestIdPatcher.Patch(
            yaml,
            CreatedIds(("alpha", 1), ("Custom.Key", 99)));

        patched.ShouldBe(
            """
            items:
              - key: alpha
                id: 1
                title: Alpha
            inlinePresets:
              -
                name: alpha
                fields:
                  key: Custom.Key
            """);
    }

    [Fact]
    public void Patch_InlinePresetWithSameNameAsItem_PatchesOnlyTheItem()
    {
        const string yaml = """
            inlinePresets:
              - name: alpha
            items:
              - key: alpha
                title: Alpha
            """;

        string patched = ManifestIdPatcher.Patch(yaml, CreatedIds(("alpha", 7)));

        patched.ShouldBe(
            """
            inlinePresets:
              - name: alpha
            items:
              - key: alpha
                id: 7
                title: Alpha
            """);
    }

    private static Dictionary<string, int> CreatedIds(params (string Key, int Id)[] values) =>
        values.ToDictionary(
            static pair => pair.Key,
            static pair => pair.Id,
            StringComparer.OrdinalIgnoreCase);
}
