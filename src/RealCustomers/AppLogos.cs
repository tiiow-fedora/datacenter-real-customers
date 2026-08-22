using System.Text.Json;
using System.Text.Json.Serialization;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader.Utils;
using UnityEngine;

namespace RealCustomers;

public sealed class AppDef
{
    [JsonPropertyName("id")]         public int Id { get; set; }
    [JsonPropertyName("name")]       public string Name { get; set; }
    [JsonPropertyName("logo")]       public string Logo { get; set; }
    /// <summary>Informational only - which server colour this app is meant to pair with.</summary>
    [JsonPropertyName("serverType")] public string ServerType { get; set; }
}

/// <summary>
/// Replaces the ten application icons.
///
/// Unlike CustomerItem.logo, this one is straightforward:
/// MainGameManager.GetAppLogo(customerID, appID) is a real method, so a Harmony
/// postfix is enough and nothing has to be written into game data.
///
/// There are exactly ten apps, at appID 0-9 (sprites app1..app10). The live
/// appTypesLogos array has ELEVEN entries - index 10 is "searchApp", a UI search
/// icon, not a workload. Overriding it would replace the game's search button,
/// so ids outside 0-9 are deliberately left alone.
/// </summary>
internal static class AppLogos
{
    internal static readonly Dictionary<int, AppDef> Defs = new();

    private const int FirstAppId = 0;
    private const int LastAppId = 9;          // index 10 is searchApp - do not touch

    private static string _root;
    private static readonly Dictionary<int, Sprite> _sprites = new();
    private static readonly List<UnityEngine.Object> _keepAlive = new();

    internal static void Load()
    {
        _root = Path.Combine(MelonEnvironment.UserDataDirectory, "RealCustomers");
        var json = Path.Combine(_root, "apps.json");
        if (!File.Exists(json))
        {
            Mod.Log.Msg("no apps.json - app icons left stock");
            return;
        }

        try
        {
            var opts = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var defs = JsonSerializer.Deserialize<List<AppDef>>(File.ReadAllText(json), opts);
            if (defs == null) return;

            foreach (var d in defs)
            {
                if (d.Id < FirstAppId || d.Id > LastAppId)
                {
                    Mod.Log.Warning($"apps.json: id {d.Id} is outside 0-{LastAppId}, ignoring " +
                                    "(id 10 is the UI search icon)");
                    continue;
                }
                Defs[d.Id] = d;
            }
            Mod.Log.Msg($"loaded {Defs.Count} app icon override(s)");
        }
        catch (Exception e)
        {
            Mod.Log.Error($"failed to load apps.json: {e.Message}");
        }
    }

    internal static Sprite SpriteFor(int appId)
    {
        if (_sprites.TryGetValue(appId, out var cached)) return cached;
        _sprites[appId] = null;

        if (!Defs.TryGetValue(appId, out var def) || string.IsNullOrEmpty(def.Logo)) return null;
        var path = Path.Combine(_root, "apps", def.Logo);
        if (!File.Exists(path)) { Mod.Log.Warning($"missing app logo {appId}: {path}"); return null; }

        try
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            if (!ImageConversion.LoadImage(tex, (Il2CppStructArray<byte>)File.ReadAllBytes(path)))
            {
                Mod.Log.Warning($"could not decode app logo {def.Logo}");
                return null;
            }

            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                                       new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprite.name = $"RealApps_{appId}";

            _keepAlive.Add(tex);
            _keepAlive.Add(sprite);
            _sprites[appId] = sprite;
            return sprite;
        }
        catch (Exception e)
        {
            Mod.Log.Error($"app sprite build failed for {appId}: {e.Message}");
            return null;
        }
    }
}

[HarmonyPatch(typeof(Il2Cpp.MainGameManager), nameof(Il2Cpp.MainGameManager.GetAppLogo))]
internal static class Patch_AppLogo
{
    private static void Postfix(int customerID, int appID, ref Sprite __result)
    {
        var s = AppLogos.SpriteFor(appID);
        if (s != null) __result = s;
    }
}
