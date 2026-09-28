using System.Text.Json;
using System.Text.Json.Serialization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader.Utils;
using UnityEngine;

namespace RealCustomers;

public sealed class AppDef
{
    [JsonPropertyName("id")]         public int Id { get; set; }
    [JsonPropertyName("name")]       public string Name { get; set; }
    [JsonPropertyName("logo")]       public string Logo { get; set; }
    /// <summary>Ignored. Kept only so older apps.json files still parse - logo slots are not tied to server type.</summary>
    [JsonPropertyName("serverType")] public string ServerType { get; set; }
}

/// <summary>
/// Replaces the ten application icons.
///
/// The game does NOT map app -> icon directly. It assigns each customer's app a
/// logo slot per save (MainGameManager.assignedAppsLogos, a List&lt;Vector3&gt; that
/// is also written into SaveData) and then reads the sprite out of
/// MainGameManager.appTypesLogos[slot]. Several places read that array or cache
/// the result in a UI Image: servers, customer-base signs, service-request rows,
/// timed objectives.
///
/// v1.2.x postfixed GetAppLogo(customerID, appID) and returned SpriteFor(appID).
/// That was wrong twice over: appID is not the logo slot, so it disagreed with
/// the game's own assignment, and the paths that index the array or keep a
/// cached Image never called GetAppLogo at all - hence "some IBM icons show up
/// and some don't".
///
/// So instead the sprites INSIDE appTypesLogos are swapped for ours. Every path
/// then resolves through the game's own assignment to our icon for that slot.
/// Images already set before the swap are re-pointed by a short, bounded sweep
/// after each scene load. apps.json "id" is the logo slot: id i replaces stock
/// sprite app{i+1}, i.e. appTypesLogos[i].
///
/// appTypesLogos has ELEVEN entries. Slot 10's stock sprite is named
/// "searchApp", which looks like a UI search icon - v1.2.0-1.2.2 refused to
/// touch it on that assumption. A live dump of assignedAppsLogos showed 6 of 38
/// customer apps assigned slot 10, so it is a genuine app logo (a magnifying
/// glass - a "search" workload) and those apps were the only ones left wearing
/// stock art. All eleven slots are replaced now. Replacing the ARRAY entry never
/// touches the sprite asset itself, so any UI that references the asset directly
/// is unaffected.
///
/// Logo slots are NOT tied to server type: a customer's app k runs on server
/// type k, but its slot is picked at random per save, so any icon can land on
/// any server type.
/// </summary>
internal static class AppLogos
{
    internal static readonly Dictionary<int, AppDef> Defs = new();

    private const int FirstAppId = 0;
    private const int LastAppId = 10;         // slot 10 ("searchApp") IS an app logo - see below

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
                    Mod.Log.Warning($"apps.json: id {d.Id} is outside 0-{LastAppId}, ignoring");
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

    // --------------------------------------------------------------- apply

    // Stock sprite instance id -> our sprite, captured before the swap so live
    // Images still wearing a stock sprite can be re-pointed. Stock sprites are
    // assets, so their ids survive scene reloads.
    private static readonly Dictionary<int, Sprite> _stockToOurs = new();
    private static readonly float[] SweepOffsets = { 2f, 6f, 12f, 25f };
    private static float _sceneAt = -1;
    private static int _nextSweep;

    internal static void OnScene()
    {
        _sceneAt = Time.realtimeSinceStartup;
        _nextSweep = 0;
    }

    /// <summary>
    /// A handful of bounded sweeps after each scene load, then nothing - never a
    /// standing poll (Resources.FindObjectsOfTypeAll on a timer was the RackColors
    /// v1.0.0 microstutter).
    /// </summary>
    internal static void Tick()
    {
        if (Defs.Count == 0 || _sceneAt < 0 || _nextSweep >= SweepOffsets.Length) return;
        if (Time.realtimeSinceStartup < _sceneAt + SweepOffsets[_nextSweep]) return;
        _nextSweep++;

        try
        {
            if (!SwapManagerSprites()) return;       // no save loaded yet
            var n = RefreshImages();
            if (n > 0) Mod.Log.Msg($"re-pointed {n} app icon image(s)");
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"app icon sweep failed: {e.Message}");
        }
    }

    private static bool SwapManagerSprites()
    {
        var mgm = Il2Cpp.MainGameManager.instance;
        if (mgm == null) return false;
        var arr = mgm.appTypesLogos;
        if (arr == null) return false;

        var swapped = 0;
        var last = Math.Min(LastAppId, arr.Count - 1);
        for (var i = FirstAppId; i <= last; i++)
        {
            var ours = SpriteFor(i);
            if (ours == null) continue;
            var cur = arr[i];
            if (cur == ours) continue;
            if (cur != null) _stockToOurs[cur.GetInstanceID()] = ours;
            arr[i] = ours;
            swapped++;
        }
        if (swapped > 0)
        {
            mgm.appTypesLogos = arr;
            Mod.Log.Msg($"swapped {swapped} app icon(s) in appTypesLogos");
        }
        return true;
    }

    private static int RefreshImages()
    {
        if (_stockToOurs.Count == 0) return 0;
        var n = 0;

        bool Fix(UnityEngine.UI.Image img)
        {
            if (img == null) return false;
            var sp = img.sprite;
            if (sp == null || !_stockToOurs.TryGetValue(sp.GetInstanceID(), out var ours)) return false;
            img.sprite = ours;
            return true;
        }

        foreach (var s in Resources.FindObjectsOfTypeAll<Il2Cpp.Server>())
            if (s != null && s.gameObject.scene.IsValid() && Fix(s.appLogo)) n++;

        foreach (var b in Resources.FindObjectsOfTypeAll<Il2Cpp.CustomerBase>())
        {
            if (b == null || !b.gameObject.scene.IsValid()) continue;
            var imgs = b.appsLogos;
            if (imgs == null) continue;
            for (var i = 0; i < imgs.Count; i++) if (Fix(imgs[i])) n++;
        }

        foreach (var r in Resources.FindObjectsOfTypeAll<Il2Cpp.ServiceRequestRow>())
            if (r != null && r.gameObject.scene.IsValid() && Fix(r.imageAppLogo)) n++;

        foreach (var o in Resources.FindObjectsOfTypeAll<Il2Cpp.ObjectiveTimed>())
            if (o != null && o.gameObject.scene.IsValid() && Fix(o.appLogo)) n++;

        return n;
    }
}
