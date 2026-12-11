using System.Text;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Generates the offline scaffold written by <c>tfssync init</c>.
/// </summary>
internal static class ManifestScaffolder
{
    /// <summary>The manifest file name.</summary>
    public const string ManifestFileName = "manifest.yaml";

    /// <summary>The presets directory name.</summary>
    public const string PresetFolderName = "presets";

    /// <summary>The preset file name created by <c>--with-presets</c>.</summary>
    public const string PresetFileName = "team.yaml";

    private const string ManifestSchema =
        "https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/manifest.schema.json";

    private const string PresetSchema =
        "https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/preset.schema.json";

    /// <summary>
    /// Builds a valid v1 manifest with a schema hint, defaults, and two starter work items.
    /// </summary>
    /// <param name="project">The <c>tfs.project</c> value.</param>
    /// <param name="url">The optional <c>tfs.url</c> value.</param>
    /// <param name="auth">The optional <c>tfs.auth</c> value.</param>
    /// <param name="withPresets">Whether the manifest references the generated <c>team</c> preset.</param>
    /// <returns>The manifest YAML, starting with the <c>yaml-language-server</c> schema hint.</returns>
    public static string BuildManifest(string project, string? url, string? auth, bool withPresets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);

        StringBuilder yaml = new StringBuilder()
            .Append("# yaml-language-server: $schema=").AppendLine(ManifestSchema)
            .AppendLine("version: \"1\"")
            .AppendLine("tfs:")
            .Append("  project: ").AppendLine(Quote(project.Trim()));

        if (!string.IsNullOrWhiteSpace(url))
        {
            yaml.Append("  url: ").AppendLine(Quote(url.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(auth))
        {
            yaml.Append("  auth: ").AppendLine(Quote(auth.Trim()));
        }

        if (withPresets)
        {
            yaml.AppendLine("presetsPaths: [./presets]");
        }

        yaml.AppendLine()
            .AppendLine("defaults:");
        if (withPresets)
        {
            yaml.AppendLine("  presets: [team]");
        }

        yaml.AppendLine()
            .AppendLine("items:")
            .AppendLine("  - id: feature-parent")
            .AppendLine("    type: Feature")
            .AppendLine("    title: \"Starter feature\"")
            .AppendLine("    description: |")
            .AppendLine("      # Starter feature")
            .AppendLine()
            .AppendLine("      Replace this description with your own Markdown.")
            .AppendLine()
            .AppendLine("  - id: task-child")
            .AppendLine("    type: Task")
            .AppendLine("    title: \"Starter task\"")
            .AppendLine("    links:")
            .AppendLine("      parent: feature-parent");

        return yaml.ToString();
    }

    /// <summary>
    /// Builds the starter <c>presets/team.yaml</c> document.
    /// </summary>
    /// <returns>The preset YAML, starting with the <c>yaml-language-server</c> schema hint.</returns>
    public static string BuildPreset() =>
        new StringBuilder()
            .Append("# yaml-language-server: $schema=").AppendLine(PresetSchema)
            .AppendLine("name: team")
            .AppendLine("htmlProfile: inline-styled")
            .AppendLine("fields:")
            .AppendLine("  System.Tags: [team]")
            .ToString();

    /// <summary>
    /// Quotes a YAML scalar using double quotes and standard escape sequences.
    /// </summary>
    /// <param name="value">The scalar text.</param>
    /// <returns>The escaped, double-quoted scalar.</returns>
    private static string Quote(string value)
    {
        StringBuilder builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }
}
