// TEMPORARY DIAGNOSTIC - not part of the shipped mod.
//
// appIdToServerType lives per CustomerBase and only lists the apps that base
// actually runs, so the full picture has to be accumulated across every base
// and re-checked as more customers get signed. Also dumps appTypesLogos by
// index, which is the authoritative appID -> sprite mapping.
using MelonLoader;
using UnityEngine;

namespace RealCustomers;

internal static class ProbeApps
{
    private static readonly Dictionary<int, int> Map = new();
    private static bool _logos;
    private static float _next;

    internal static void Tick()
    {
        if (Time.realtimeSinceStartup < _next) return;
        _next = Time.realtimeSinceStartup + 4f;

        try
        {
            if (!_logos)
            {
                var mgm = Il2Cpp.MainGameManager.instance;
                var logos = mgm?.appTypesLogos;
                if (logos != null && logos.Count > 0)
                {
                    _logos = true;
                    Mod.Log.Msg($"[apps] appTypesLogos ({logos.Count}) by index:");
                    for (var i = 0; i < logos.Count; i++)
                        Mod.Log.Msg($"[apps]    [{i}] = {(logos[i] == null ? "<null>" : logos[i].name)}");
                }
            }

            var bases = Resources.FindObjectsOfTypeAll<Il2Cpp.CustomerBase>();
            if (bases == null) return;

            var grew = false;
            foreach (var b in bases)
            {
                var map = b?.appIdToServerType;
                if (map == null) continue;
                foreach (var kv in map)
                {
                    if (Map.TryGetValue(kv.Key, out var prev))
                    {
                        if (prev != kv.Value)
                            Mod.Log.Warning($"[apps] app {kv.Key} maps to BOTH {prev} and {kv.Value} " +
                                            "- mapping is per-base, not global");
                        continue;
                    }
                    Map[kv.Key] = kv.Value;
                    grew = true;
                }
            }

            if (grew)
            {
                var pairs = new List<string>();
                foreach (var kv in Map) pairs.Add($"app{kv.Key}=>type{kv.Value}");
                pairs.Sort();
                Mod.Log.Msg($"[apps] known mapping ({Map.Count}): {string.Join("  ", pairs)}");
            }
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"[apps] probe failed: {e.Message}");
        }
    }
}
