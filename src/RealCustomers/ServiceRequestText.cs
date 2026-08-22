using UnityEngine;

namespace RealCustomers;

/// <summary>
/// Service request descriptions are built into plain strings when the request
/// is created, and those strings are persisted in ServiceRequestsSaveData. So
/// a request raised before this mod was installed - or before a customer was
/// renamed - keeps the stock name in its text forever, even though its logo
/// (fetched live) shows the new company. Result: "Internet access for FakeNews
/// Daily" sitting next to the HPE logo.
///
/// This rewrites the stored strings in place, swapping each customer's stock
/// name for its replacement. Idempotent, so it can run on a timer and catch
/// requests loaded from a save as well as any created later.
/// </summary>
internal static class ServiceRequestText
{
    private static float _next;
    private static int _fixedCount;

    internal static void Tick()
    {
        if (Mod.Defs.Count == 0) return;
        if (Time.realtimeSinceStartup < _next) return;
        _next = Time.realtimeSinceStartup + 2f;

        try
        {
            var srs = Il2Cpp.ServiceRequests.instance;
            var list = srs?.requests;
            if (list == null || list.Count == 0) return;

            var changed = false;
            for (var i = 0; i < list.Count; i++)
            {
                var sr = list[i];
                if (sr == null) continue;

                var shortText = sr.shortDescription;
                var longText = sr.longDescription;
                var newShort = Rewrite(shortText);
                var newLong = Rewrite(longText);

                if (!ReferenceEquals(newShort, shortText)) { sr.shortDescription = newShort; changed = true; _fixedCount++; }
                if (!ReferenceEquals(newLong, longText)) { sr.longDescription = newLong; changed = true; }
            }

            if (changed)
            {
                Mod.Log.Msg($"rewrote stale customer names in {_fixedCount} service request(s)");
                srs.RebuildUI();
            }
        }
        catch (Exception e)
        {
            Mod.Log.Warning($"service request text rewrite failed: {e.Message}");
        }
    }

    /// <summary>Returns the same reference when nothing needed changing.</summary>
    private static string Rewrite(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        foreach (var def in Mod.Defs.Values)
        {
            var from = def.OriginalName;
            var to = def.Name;
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to) continue;
            if (text.Contains(from)) text = text.Replace(from, to);
        }
        return text;
    }
}
