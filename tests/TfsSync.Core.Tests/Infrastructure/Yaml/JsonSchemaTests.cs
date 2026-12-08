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
    public void PresetSchema_DeclaresEveryPresetYamlAlias()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SchemaPath("preset.schema.json")));

        AssertAliasesAreDeclared(typeof(PresetYaml), document.RootElement, document.RootElement);
    }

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
