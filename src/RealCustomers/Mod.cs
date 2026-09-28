using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: MelonInfo(typeof(RealCustomers.Mod), "RealCustomers", "1.2.3", "tiiow-fedora")]
[assembly: MelonGame("Waseku", "Data Center")]

namespace RealCustomers;

public class Mod : MelonMod
{
    internal static readonly Dictionary<int, CustomerDef> Defs = new();
    internal static MelonLogger.Instance Log;

    private static string _root;
    private static readonly Dictionary<int, Sprite> _sprites = new();
    private static readonly List<UnityEngine.Object> _keepAlive = new();

    // CustomerItem.customerName / .logo are IL2CPP field accessors, so Harmony
    // cannot patch their getters ("is a field accessor, it can't be patched").
    // The fields are written directly on the ScriptableObjects instead. Colours
    // stay on a Harmony patch because GetColorForCustomerId is a real method.
    private static int _applied;
    private static float _nextSweep;

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        _root = Path.Combine(MelonEnvironment.UserDataDirectory, "RealCustomers");

        try
        {
            foreach (var d in CustomerPack.LoadOrCreate(_root)) Defs[d.Id] = d;
            Log.Msg($"loaded {Defs.Count} customer overrides from {_root}");
            AppLogos.Load();
        }
        catch (Exception e)
        {
            Log.Error($"failed to load customer pack: {e}");
        }
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName) { Apply(); AppLogos.OnScene(); }

    public override void OnUpdate()
    {
        // Packets spawn continuously and carry their colour per-entity, so this
        // is called every frame - but it self-throttles internally (~12 Hz), so
        // most frames it returns immediately.
        PacketColors.Tick();
        ServiceRequestText.Tick();
        AppLogos.Tick();

        // ScriptableObjects can stream in after a scene reports ready, so keep
        // sweeping cheaply until every id in the pack has been seen.
        if (Defs.Count == 0 || _applied >= Defs.Count) return;
        if (Time.realtimeSinceStartup < _nextSweep) return;
        _nextSweep = Time.realtimeSinceStartup + 2f;
        Apply();
    }

    private static void Apply()
    {
        if (Defs.Count == 0) return;

        Il2CppArrayBase<Il2Cpp.CustomerItem> items;
        try
        {
            items = Resources.FindObjectsOfTypeAll<Il2Cpp.CustomerItem>();
        }
        catch (Exception e)
        {
            Log.Error($"could not enumerate CustomerItems: {e.Message}");
            return;
        }
        if (items == null) return;

        var seen = 0;
        foreach (var item in items)
        {
            if (item == null) continue;
            if (!Defs.TryGetValue(item.customerID, out var def)) continue;
            seen++;

            if (!string.IsNullOrEmpty(def.Name) && item.customerName != def.Name)
                item.customerName = def.Name;

            var sprite = SpriteFor(item.customerID);
            if (sprite != null && item.logo != sprite)
                item.logo = sprite;
        }

        if (seen > _applied)
        {
            _applied = seen;
            Log.Msg($"applied {_applied}/{Defs.Count} customer overrides");
        }

        RefreshLiveBases();
    }

    /// <summary>
    /// CustomerBase copies the sprite into a UI Image inside SetUpBase, so bases
    /// that spawned before the overrides landed still show the old art. Re-point
    /// each live base's Image at its (now patched) CustomerItem.
    /// </summary>
    private static void RefreshLiveBases()
    {
        Il2CppArrayBase<Il2Cpp.CustomerBase> bases;
        try
        {
            bases = Resources.FindObjectsOfTypeAll<Il2Cpp.CustomerBase>();
        }
        catch (Exception e)
        {
            Log.Error($"could not enumerate CustomerBases: {e.Message}");
            return;
        }
        if (bases == null) return;

        var fixedUp = 0;
        foreach (var b in bases)
        {
            if (b == null) continue;
            var item = b.customerItem;
            var img = b.customerLogo;
            if (item == null || img == null) continue;
            if (!Defs.ContainsKey(item.customerID)) continue;

            var want = item.logo;
            if (want != null && img.sprite != want)
            {
                img.sprite = want;
                fixedUp++;
            }
        }

        if (fixedUp > 0) Log.Msg($"refreshed {fixedUp} live customer base sign(s)");
    }

    /// <summary>
    /// Sprite for a customer id, built once from the pack's PNG and kept alive
    /// for the process lifetime. Returns null when the id has no logo override.
    /// </summary>
    internal static Sprite SpriteFor(int id)
    {
        if (_sprites.TryGetValue(id, out var cached)) return cached;
        _sprites[id] = null;

        if (!Defs.TryGetValue(id, out var def) || string.IsNullOrEmpty(def.Logo)) return null;
        var path = Path.Combine(_root, "logos", def.Logo);
        if (!File.Exists(path)) { Log.Warning($"missing logo for id {id}: {path}"); return null; }

        try
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            if (!ImageConversion.LoadImage(tex, (Il2CppStructArray<byte>)File.ReadAllBytes(path)))
            {
                Log.Warning($"could not decode {def.Logo}");
                return null;
            }

            var sprite = Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprite.name = $"RealCustomers_{id}";

            _keepAlive.Add(tex);
            _keepAlive.Add(sprite);
            _sprites[id] = sprite;
            return sprite;
        }
        catch (Exception e)
        {
            Log.Error($"sprite build failed for id {id}: {e}");
            return null;
        }
    }
}

// Both overloads are real static methods, so Harmony binds cleanly. This covers
// managed callers only - sign borders and UI accents. Packet entities are spawned
// from a Burst-compiled system that never calls these, and are handled separately
// by PacketColors, which writes their render component directly.

[HarmonyPatch(typeof(Il2Cpp.CustomerColor), nameof(Il2Cpp.CustomerColor.GetColorForCustomerId))]
internal static class Patch_Color
{
    private static void Postfix(int customerId, ref Color __result)
    {
        if (Mod.Defs.TryGetValue(customerId, out var d) && d.TryColor(out var c))
            __result = c;
    }
}

[HarmonyPatch(typeof(Il2Cpp.CustomerColor), nameof(Il2Cpp.CustomerColor.GetColorForCustomerIdFloat4))]
internal static class Patch_ColorFloat4
{
    private static void Postfix(int customerId, ref Unity.Mathematics.float4 __result)
    {
        if (Mod.Defs.TryGetValue(customerId, out var d) && d.TryColor(out var c))
            __result = new Unity.Mathematics.float4(c.r, c.g, c.b, c.a);
    }
}
