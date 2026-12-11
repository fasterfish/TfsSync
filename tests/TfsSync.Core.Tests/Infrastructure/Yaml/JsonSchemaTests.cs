using System.Reflection;
using System.Text.Json;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class JsonSchemaTests
{
    private const string SchemaRegistryRoot = "https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/";
    private const string Draft202012 = "https://json-schema.org/draft/2020-12/schema";

    [Theory]
    [InlineData("manifest.schema.json")]
    [InlineData("preset.schema.json")]
    public void SchemaFile_IsValidDraft202012JsonDocument(string fileName)
    {
        string path = SchemaPath(fileName);
        File.Exists(path).ShouldBeTrue($"Expected schema file '{path}'.");

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));

        document.RootElement.GetProperty("$schema").GetString().ShouldBe(Draft202012);
        document.RootElement.GetProperty("$id").GetString().ShouldBe(SchemaRegistryRoot + fileName);
        document.RootElement.GetProperty("type").GetString().ShouldBe("object");
        document.RootElement.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void ManifestSchema_DeclaresEveryManifestYamlAlias()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement root = document.RootElement;
        JsonElement properties = root.GetProperty("properties");

        AssertAliasesAreDeclared(typeof(ManifestYaml), root, root);
        AssertAliasesAreDeclared(typeof(TfsSettingsYaml), Resolve(properties.GetProperty("tfs"), root), root, excludedAlias: "pat");
        AssertAliasesAreDeclared(typeof(WorkItemTemplateYaml), Resolve(properties.GetProperty("defaults"), root), root);
        AssertAliasesAreDeclared(typeof(PresetYaml), Resolve(properties.GetProperty("inlinePresets").GetProperty("items"), root), root);
        AssertAliasesAreDeclared(typeof(WorkItemYaml), Resolve(properties.GetProperty("items").GetProperty("items"), root), root);

        Resolve(properties.GetProperty("tfs"), root).GetProperty("properties").TryGetProperty("pat", out _)
            .ShouldBeFalse("tfs.pat must stay undeclared so IDEs flag it; PATs come only from TFS_PAT.");
    }

    [Fact]
    public void ManifestSchema_DeclaresVarsAsValidatedScalarMap()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement vars = document.RootElement.GetProperty("properties").GetProperty("vars");

        vars.GetProperty("type").GetString().ShouldBe("object");
        vars.GetProperty("propertyNames").GetProperty("pattern").GetString()
            .ShouldBe("^[A-Za-z_][A-Za-z0-9_-]*$");

        HashSet<string> kinds =
        [
            .. vars.GetProperty("additionalProperties").GetProperty("type")
                .EnumerateArray()
                .Select(static kind => kind.GetString()!),
        ];
        kinds.ShouldBe(["string", "number", "boolean"]);
    }

    [Fact]
    public void PresetSchema_DeclaresEveryPresetYamlAlias()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("preset.schema.json")));

        AssertAliasesAreDeclared(typeof(PresetYaml), document.RootElement, document.RootElement);
    }

    [Fact]
    public void ManifestSchema_WorkItemTemplateSurfaceMatchesV08()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement root = document.RootElement;
        JsonElement definitions = root.GetProperty("$defs");

        HashSet<string> template = PropertyNames(definitions.GetProperty("template"));
        template.ShouldBe(
            [
                "presets",
                "type",
                "title",
                "description",
                "descriptionFile",
                "htmlProfile",
                "attachments",
                "fields",
                "links",
                "fieldAliases",
                "linkAliases",
                "inherit",
                "reconcile",
            ]);

        HashSet<string> workItem = PropertyNames(definitions.GetProperty("workItem"));
        workItem.SetEquals([.. template, "id"]).ShouldBeTrue();
        PropertyNames(definitions.GetProperty("preset")).SetEquals([.. template, "name"]).ShouldBeTrue();
        definitions.GetProperty("preset").GetProperty("properties").TryGetProperty("id", out _)
            .ShouldBeFalse("Presets are WorkItemTemplates and must not declare an id.");
    }

    [Fact]
    public void ManifestSchema_ParentIsScalarAndPoliciesExcludeParent()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement root = document.RootElement;
        JsonElement links = root.GetProperty("$defs").GetProperty("links");

        JsonElement parent = Resolve(links.GetProperty("properties").GetProperty("parent"), root);
        HashSet<string> parentKinds = [];
        foreach (JsonElement option in parent.GetProperty("oneOf").EnumerateArray())
        {
            JsonElement resolved = Resolve(option, root);
            parentKinds.Add(resolved.GetProperty("type").GetString() ?? "object");
        }

        parentKinds.ShouldBe(["string", "integer", "null"]);
        parent.ToString().ShouldNotContain("\"array\"");

        foreach (string policy in new[] { "inheritPolicy", "reconcilePolicy" })
        {
            JsonElement policyLinks = root.GetProperty("$defs")
                .GetProperty(policy)
                .GetProperty("properties")
                .GetProperty("links");
            HashSet<string> names = [];
            foreach (JsonElement name in policyLinks
                .GetProperty("propertyNames")
                .GetProperty("not")
                .GetProperty("enum")
                .EnumerateArray())
            {
                names.Add(name.GetString()!);
            }

            names.Contains("parent", StringComparer.Ordinal).ShouldBeTrue();
            names.Contains("System.LinkTypes.Hierarchy-Reverse", StringComparer.Ordinal).ShouldBeTrue();
        }
    }

    [Fact]
    public void ManifestSchema_RejectsLegacyV07Properties()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement root = document.RootElement;
        JsonElement definitions = root.GetProperty("$defs");
        string[] legacy =
        [
            "key",
            "parent",
            "parentId",
            "tags",
            "assignedTo",
            "areaPath",
            "iterationPath",
            "state",
            "relations",
            "inline",
            "descriptionMarkdown",
        ];

        foreach (string property in legacy)
        {
            PropertyNames(definitions.GetProperty("workItem")).Contains(property, StringComparer.Ordinal).ShouldBeFalse();
            PropertyNames(definitions.GetProperty("preset")).Contains(property, StringComparer.Ordinal).ShouldBeFalse();
            PropertyNames(definitions.GetProperty("template")).Contains(property, StringComparer.Ordinal).ShouldBeFalse();
            root.GetProperty("properties").TryGetProperty(property, out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void PresetSchema_UsesTheSameV08Shapes()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("preset.schema.json")));
        JsonElement root = document.RootElement;

        root.GetProperty("properties").TryGetProperty("id", out _)
            .ShouldBeFalse("Presets are WorkItemTemplates and must not declare an id.");
        root.GetProperty("properties").TryGetProperty("key", out _).ShouldBeFalse();
        root.GetProperty("properties").TryGetProperty("tags", out _).ShouldBeFalse();
        root.GetProperty("properties").TryGetProperty("parent", out _).ShouldBeFalse();
        root.GetProperty("properties").TryGetProperty("descriptionMarkdown", out _).ShouldBeFalse();

        JsonElement parent = Resolve(
            root.GetProperty("$defs").GetProperty("links").GetProperty("properties").GetProperty("parent"),
            root);
        parent.GetProperty("oneOf").GetArrayLength().ShouldBe(3);
    }

    [Theory]
    [InlineData("manifest.schema.json")]
    [InlineData("preset.schema.json")]
    public void Schema_TightensLocalIdAndLinkTargetPatterns(string fileName)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath(fileName)));
        JsonElement root = document.RootElement;
        JsonElement definitions = root.GetProperty("$defs");

        JsonElement linkTarget = definitions.GetProperty("linkTarget");
        AssertLocalIdPattern(Resolve(linkTarget.GetProperty("oneOf")[0], root));

        JsonElement targetString = Resolve(
            linkTarget.GetProperty("oneOf")[2].GetProperty("properties").GetProperty("target").GetProperty("oneOf")[0],
            root);
        AssertLocalIdPattern(targetString);

        JsonElement parentString = Resolve(
            definitions.GetProperty("parentTarget").GetProperty("oneOf")[0],
            root);
        AssertLocalIdPattern(parentString);
    }

    [Fact]
    public void ManifestSchema_WorkItemIdStringRejectsQuotedNumerics()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("manifest.schema.json")));
        JsonElement root = document.RootElement;
        JsonElement id = root.GetProperty("$defs").GetProperty("workItem").GetProperty("properties").GetProperty("id");

        JsonElement stringOption = id.GetProperty("oneOf")
            .EnumerateArray()
            .Single(option => Resolve(option, root).GetProperty("type").GetString() == "string");
        AssertLocalIdPattern(stringOption);
    }

    [Theory]
    [InlineData("manifest.schema.json")]
    [InlineData("preset.schema.json")]
    public void Schema_DocumentsTagsAndDefaultPolicyKeys(string fileName)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath(fileName)));
        JsonElement definitions = document.RootElement.GetProperty("$defs");

        foreach (string policyName in new[] { "inheritPolicy", "reconcilePolicy" })
        {
            JsonElement properties = definitions.GetProperty(policyName).GetProperty("properties");

            string fieldsDescription = properties.GetProperty("fields").GetProperty("description").GetString().ShouldNotBeNull();
            fieldsDescription.ShouldContain("System.Tags");
            fieldsDescription.ShouldContain("Tags");

            string linksDescription = properties.GetProperty("links").GetProperty("description").GetString().ShouldNotBeNull();
            linksDescription.ShouldContain("default");
        }
    }

    private static void AssertLocalIdPattern(JsonElement schema)
    {
        schema.GetProperty("type").GetString().ShouldBe("string");
        schema.GetProperty("pattern").GetString().ShouldBe("^(?=.*\\S)(?!-?\\d+$).+$");
    }

    private static HashSet<string> PropertyNames(JsonElement schemaObject) =>
        [.. schemaObject.GetProperty("properties").EnumerateObject().Select(static property => property.Name)];

    private static string SchemaPath(string fileName) => Path.Combine(RepositoryPaths.Root, "schemas", fileName);

    private static void AssertAliasesAreDeclared(Type yamlType, JsonElement schemaObject, JsonElement schemaRoot, string? excludedAlias = null)
    {
        HashSet<string> declared = [];
        CollectDeclaredProperties(schemaObject, schemaRoot, declared);
        string[] missing =
        [
            .. YamlAliases(yamlType).Where(alias =>
                !declared.Contains(alias) && !string.Equals(alias, excludedAlias, StringComparison.Ordinal)),
        ];

        missing.ShouldBeEmpty($"{yamlType.Name} properties missing from the JSON Schema: {string.Join(", ", missing)}.");
    }

    private static void CollectDeclaredProperties(JsonElement schemaObject, JsonElement schemaRoot, HashSet<string> declared)
    {
        if (schemaObject.TryGetProperty("properties", out JsonElement properties))
        {
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                declared.Add(property.Name);
            }
        }

        if (schemaObject.TryGetProperty("allOf", out JsonElement allOf))
        {
            foreach (JsonElement part in allOf.EnumerateArray())
            {
                CollectDeclaredProperties(Resolve(part, schemaRoot), schemaRoot, declared);
            }
        }
    }

    private static string[] YamlAliases(Type yamlType) =>
    [
        .. yamlType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(static property => property.GetCustomAttribute<YamlMemberAttribute>())
            .Where(static attribute => attribute?.Alias is not null)
            .Select(static attribute => attribute!.Alias!),
    ];

    private static JsonElement Resolve(JsonElement schemaObject, JsonElement schemaRoot)
    {
        JsonElement current = schemaObject;
        while (current.ValueKind == JsonValueKind.Object && current.TryGetProperty("$ref", out JsonElement reference))
        {
            string pointer = reference.GetString().ShouldNotBeNull();
            pointer.ShouldStartWith("#/");

            current = schemaRoot;
            foreach (string segment in pointer[2..].Split('/'))
            {
                current = current.GetProperty(segment);
            }
        }

        return current;
    }
}
