using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sator;

/// Visual-only personalization preferences for Sator Supporter.
/// Stored locally in %LOCALAPPDATA%\Sator\personalization.json.
/// Zero functional features are gated — strictly cosmetic styling.
public sealed record PersonalizationState(
    [property: JsonPropertyName("theme_mode")] string ThemeMode = "default",
    [property: JsonPropertyName("backdrop_material")] string BackdropMaterial = "mica",
    [property: JsonPropertyName("accent_preset")] string AccentPreset = "system",
    [property: JsonPropertyName("progress_style")] string ProgressStyle = "fluent",
    [property: JsonPropertyName("chart_palette")] string ChartPalette = "fluent",
    [property: JsonPropertyName("row_density")] string RowDensity = "compact",
    [property: JsonPropertyName("status_badges")] bool StatusBadges = true
)
{
    public static PersonalizationState Default { get; } = new();

    public PersonalizationState Normalize() => new(
        ThemeMode: ThemeMode is "oled" ? "oled" : "default",
        BackdropMaterial: BackdropMaterial is "mica_alt" or "acrylic" or "solid" ? BackdropMaterial : "mica",
        AccentPreset: AccentPalettes.IsValidPreset(AccentPreset) ? AccentPreset : "system",
        ProgressStyle: ProgressStyle is "glow" or "minimal" or "segmented" ? ProgressStyle : "fluent",
        ChartPalette: ChartPalette is "thermal" or "neon" or "mono" ? ChartPalette : "fluent",
        RowDensity: RowDensity is "comfortable" ? "comfortable" : "compact",
        StatusBadges: StatusBadges
    );
}

public sealed record AccentPresetInfo(string Id, string LocalizationKey, byte R, byte G, byte B);

public static class AccentPalettes
{
    public static IReadOnlyList<AccentPresetInfo> All { get; } = new[]
    {
        new AccentPresetInfo("system", "pers_accent_system", 56, 189, 248),
        new AccentPresetInfo("azure", "pers_accent_azure", 14, 165, 233),
        new AccentPresetInfo("emerald", "pers_accent_emerald", 52, 211, 153),
        new AccentPresetInfo("amber", "pers_accent_amber", 245, 158, 11),
        new AccentPresetInfo("coral", "pers_accent_coral", 248, 113, 113),
        new AccentPresetInfo("violet", "pers_accent_violet", 167, 139, 250),
        new AccentPresetInfo("monochrome", "pers_accent_monochrome", 228, 228, 231),
    };

    public static bool IsValidPreset(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        for (int i = 0; i < All.Count; i++)
            if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static AccentPresetInfo? GetPreset(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Count; i++)
            if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return All[i];
        return null;
    }
}

public static class ChartPalettes
{
    public static ((byte R, byte G, byte B) Down, (byte R, byte G, byte B) Up) GetSpeedColors(string palette) =>
        palette switch
        {
            "thermal" => ((249, 115, 22), (245, 158, 11)),
            "neon" => ((34, 211, 238), (192, 132, 252)),
            "mono" => ((226, 232, 240), (148, 163, 184)),
            _ => ((56, 189, 248), (52, 211, 153))
        };
}

public static class PersonalizationStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Sator",
        "personalization.json");

    public static PersonalizationState Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return PersonalizationState.Default;
            var json = File.ReadAllText(file);
            var parsed = JsonSerializer.Deserialize<PersonalizationState>(json);
            return parsed?.Normalize() ?? PersonalizationState.Default;
        }
        catch { return PersonalizationState.Default; }
    }

    public static void Save(PersonalizationState state, string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(file, JsonSerializer.Serialize(state.Normalize(), JsonOpts));
        }
        catch { }
    }

    public static PersonalizationState Effective(PersonalizationState raw, bool isSupporter) =>
        isSupporter ? raw.Normalize() : PersonalizationState.Default;
}
