using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: MelonInfo(typeof(RealCustomers.Mod), "RealCustomers", "1.0.0", "tiiow-fedora")]
[assembly: MelonGame("Waseku", "Data Center")]

namespace RealCustomers;

public class Mod : MelonMod
{
    internal static readonly Dictionary<int, CustomerDef> Defs = new();
    internal static MelonLogger.Instance Log;

    private static string _root;
    private static readonly Dictionary<int, Sprite> _sprites = new();
    private static readonly List<UnityEngine.Object> _keepAlive = new();

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        _root = Path.Combine(MelonEnvironment.UserDataDirectory, "RealCustomers");

        try
        {
            var pack = CustomerPack.LoadOrCreate(_root);
            foreach (var d in pack) Defs[d.Id] = d;
            Log.Msg($"loaded {Defs.Count} customer overrides from {_root}");
        }
        catch (Exception e)
        {
            Log.Error($"failed to load customer pack: {e}");
        }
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

// The game reads these every time it draws a customer card / base sign, so
// patching the getters sidesteps any question of when the ScriptableObjects load.

[HarmonyPatch(typeof(Il2Cpp.CustomerItem), nameof(Il2Cpp.CustomerItem.customerName), MethodType.Getter)]
internal static class Patch_Name
{
    private static void Postfix(Il2Cpp.CustomerItem __instance, ref string __result)
    {
        if (Mod.Defs.TryGetValue(__instance.customerID, out var d) && !string.IsNullOrEmpty(d.Name))
            __result = d.Name;
    }
}

[HarmonyPatch(typeof(Il2Cpp.CustomerItem), nameof(Il2Cpp.CustomerItem.logo), MethodType.Getter)]
internal static class Patch_Logo
{
    private static void Postfix(Il2Cpp.CustomerItem __instance, ref Sprite __result)
    {
        var s = Mod.SpriteFor(__instance.customerID);
        if (s != null) __result = s;
    }
}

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
