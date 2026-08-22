using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityEngine;

namespace RealCustomers;

public sealed class CustomerDef
{
    [JsonPropertyName("id")]    public int Id { get; set; }
    [JsonPropertyName("name")]  public string Name { get; set; }
    /// <summary>Border/accent colour as RRGGBB or RRGGBBAA. Empty keeps the game's own colour.</summary>
    [JsonPropertyName("color")] public string Color { get; set; }
    /// <summary>PNG filename inside the pack's <c>logos/</c> folder. Empty keeps the game's own logo.</summary>
    [JsonPropertyName("logo")]  public string Logo { get; set; }
    /// <summary>
    /// The customer's stock name. Service request descriptions are baked into
    /// strings when the request is created and then saved, so requests made
    /// before this mod (or before a rename) keep the old name forever. Knowing
    /// the original lets those stored strings be rewritten in place.
    /// </summary>
    [JsonPropertyName("originalName")] public string OriginalName { get; set; }

    private bool _parsed;
    private Color _cached;
    private bool _valid;

    public bool TryColor(out Color c)
    {
        if (!_parsed)
        {
            _parsed = true;
            _valid = Parse(Color, out _cached);
        }
        c = _cached;
        return _valid;
    }

    private static bool Parse(string hex, out Color c)
    {
        c = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6 && hex.Length != 8) return false;

        static bool Byte(string s, int i, out float v)
        {
            v = 0f;
            if (!int.TryParse(s.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                return false;
            v = b / 255f;
            return true;
        }

        if (!Byte(hex, 0, out var r) || !Byte(hex, 2, out var g) || !Byte(hex, 4, out var b2)) return false;
        var a = 1f;
        if (hex.Length == 8 && !Byte(hex, 6, out a)) return false;

        c = new Color(r, g, b2, a);
        return true;
    }
}

internal static class CustomerPack
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    /// <summary>
    /// Reads <c>customers.json</c> from the pack folder, creating an empty
    /// scaffold on first run so the folder is obvious to the user.
    /// </summary>
    public static List<CustomerDef> LoadOrCreate(string root)
    {
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "logos"));

        var json = Path.Combine(root, "customers.json");
        if (!File.Exists(json))
        {
            File.WriteAllText(json, "[]");
            Mod.Log?.Warning($"no customers.json found - wrote an empty one at {json}");
            return new List<CustomerDef>();
        }

        var defs = JsonSerializer.Deserialize<List<CustomerDef>>(File.ReadAllText(json), Opts)
                   ?? new List<CustomerDef>();
        return defs;
    }
}
