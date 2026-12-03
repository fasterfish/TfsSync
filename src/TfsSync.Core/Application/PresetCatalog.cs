using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Application;

/// <summary>
/// Provides case-insensitive lookup of the presets available to a manifest.
/// </summary>
public sealed class PresetCatalog
{
    private readonly FrozenDictionary<string, PresetDocument> _presets;

    /// <summary>
    /// Initializes a new catalog from <paramref name="presets"/>.
    /// </summary>
    /// <param name="presets">The presets to index by <see cref="PresetDocument.Name"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presets"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two presets share the same name.</exception>
    public PresetCatalog(IEnumerable<PresetDocument> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var index = new Dictionary<string, PresetDocument>(StringComparer.OrdinalIgnoreCase);
        foreach (PresetDocument preset in presets)
        {
            if (preset is null)
            {
                throw new ArgumentException("Presets must not contain null items.", nameof(presets));
            }

            if (!index.TryAdd(preset.Name, preset))
            {
                throw new ArgumentException($"Duplicate preset name '{preset.Name}'.", nameof(presets));
            }
        }

        _presets = index.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the number of presets in the catalog.
    /// </summary>
    public int Count => _presets.Count;

    /// <summary>
    /// Attempts to find a preset by name.
    /// </summary>
    /// <param name="name">The preset name; matching is case-insensitive.</param>
    /// <param name="preset">The matching preset when found.</param>
    /// <returns><see langword="true"/> when the preset exists; otherwise <see langword="false"/>.</returns>
    public bool TryGet(string name, [NotNullWhen(true)] out PresetDocument? preset)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _presets.TryGetValue(name, out preset);
    }
}
