// TEMPORARY DIAGNOSTIC - not part of the shipped mod.
//
// Answers two things before any tuning is designed:
//   1. What requiredServerCount does the game actually pick for a
//      CreateSubnetAndMoveServersSR, relative to the servers that customer
//      already has? That is the difference between "shuffle what you own"
//      and "go buy more", which is the lever worth pulling.
//   2. Which SR types get created, for whom, and when.
using HarmonyLib;

namespace RealCustomers;

internal static class SRProbe
{
    /// <summary>customerID -> most recent server count the game reported.</summary>
    internal static readonly Dictionary<int, int> ServerCount = new();

    private static float _next;
    private static bool _dumpedText;

    /// <summary>
    /// UpdateCustomerServerCountAndSpeed never fires in normal play, so count
    /// the servers directly instead. Also dumps one raw longDescription to
    /// settle whether the "Reward: N" line is stored in the string or composed
    /// by the UI from the SRMoneyReward static.
    /// </summary>
    internal static void Tick()
    {
        if (UnityEngine.Time.realtimeSinceStartup < _next) return;
        _next = UnityEngine.Time.realtimeSinceStartup + 5f;

        try
        {
            var servers = UnityEngine.Resources.FindObjectsOfTypeAll<Il2Cpp.Server>();
            if (servers != null)
            {
                var tally = new Dictionary<int, int>();
                foreach (var s in servers)
                {
                    if (s == null) continue;
                    var cid = s.GetCustomerID();
                    tally[cid] = tally.TryGetValue(cid, out var n) ? n + 1 : 1;
                }

                foreach (var kv in tally)
                {
                    if (ServerCount.TryGetValue(kv.Key, out var prev) && prev == kv.Value) continue;
                    ServerCount[kv.Key] = kv.Value;
                    Mod.Log.Msg($"[sr] customer {kv.Key} has {kv.Value} server(s)");
                }
            }

            if (!_dumpedText)
            {
                var list = Il2Cpp.ServiceRequests.instance?.requests;
                if (list != null && list.Count > 0)
                {
                    _dumpedText = true;
                    var sr = list[0];
                    Mod.Log.Msg($"[sr] raw shortDescription: {sr.shortDescription}");
                    Mod.Log.Msg($"[sr] raw longDescription: {sr.longDescription?.Replace("\n", " | ")}");
                    Mod.Log.Msg($"[sr] SRMoneyReward static = {Il2Cpp.ServiceRequests.SRMoneyReward}");
                }
            }
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"[sr] count probe failed: {e.Message}");
        }
    }
}

// NetworkMap's overload carries the customer id explicitly, so it does not
// depend on resolving customerItem off the instance (which came back empty).
[HarmonyPatch(typeof(Il2Cpp.NetworkMap), nameof(Il2Cpp.NetworkMap.UpdateCustomerServerCountAndSpeed))]
internal static class Probe_ServerCountMap
{
    private static void Postfix(int __0, int __1, float __2)
    {
        if (!SRProbe.ServerCount.TryGetValue(__0, out var prev) || prev != __1)
        {
            SRProbe.ServerCount[__0] = __1;
            Mod.Log.Msg($"[sr] customer {__0} now has {__1} server(s)");
        }
    }
}

[HarmonyPatch(typeof(Il2Cpp.CustomerBase), nameof(Il2Cpp.CustomerBase.UpdateCustomerServerCountAndSpeed))]
internal static class Probe_ServerCountBase
{
    private static void Postfix(Il2Cpp.CustomerBase __instance, int count, float speed)
    {
        var item = __instance?.customerItem;
        if (item == null) return;
        SRProbe.ServerCount[item.customerID] = count;
    }
}

[HarmonyPatch(typeof(Il2Cpp.ServiceRequests), nameof(Il2Cpp.ServiceRequests.AddRequest))]
internal static class Probe_AddRequest
{
    private static void Postfix(Il2Cpp.ServiceRequest sr)
    {
        try
        {
            if (sr == null) return;

            var subnet = sr.TryCast<Il2Cpp.CreateSubnetAndMoveServersSR>();
            if (subnet != null)
            {
                var cid = subnet.targetCustomerID;
                var have = SRProbe.ServerCount.TryGetValue(cid, out var n) ? n.ToString() : "?";
                Mod.Log.Msg($"[sr] CreateSubnetAndMoveServers  customer={cid} app={subnet.targetAppID} " +
                            $"required={subnet.requiredServerCount}  customerCurrentlyHas={have}");
                return;
            }

            var inet = sr.TryCast<Il2Cpp.InternetAccessSR>();
            if (inet != null)
            {
                Mod.Log.Msg($"[sr] InternetAccess  customer={inet.targetCustomerID} app={inet.targetAppID}");
                return;
            }

            Mod.Log.Msg($"[sr] other SR type: {sr.GetIl2CppType().FullName}");
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"[sr] probe failed: {e.Message}");
        }
    }
}
