using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RealCustomers;

/// <summary>
/// Recolours the packets travelling the cables.
///
/// Their colour is baked in when PacketSpawnerSystem.SpawnPacket builds the
/// entity. That system is a Burst-compiled ISystem, so Burst runs its own
/// native copy of CustomerColor.GetColorForCustomerIdFloat4 and no Harmony
/// patch can reach it - verified: a patch on SpawnPacket bound without a single
/// warning and never fired. CustomerColor also holds no static palette to
/// overwrite; its colours are constants in the method body.
///
/// So the component data is rewritten instead. Two details matter:
///
/// 1. What renders is <b>HDRPMaterialPropertyBaseColor</b>, the Entities
///    Graphics per-instance material property - NOT PacketComponent.color.
///    That field is the gameplay-side value; writing only it changes nothing
///    on screen. PacketComponent is still read here for customerId, and kept
///    in sync so the two never disagree.
///
/// 2. Every generic ECS accessor is a trap under IL2CPP: it is AOT-compiled,
///    so a generic instantiation the game itself never uses may not exist to
///    call. Unity.Entities also exposes a fully non-generic path, used here:
///        TypeManager.GetTypeIndex(Type) -> ComponentType.ReadWrite(TypeIndex)
///        -> EntityManager.CreateEntityQuery(...) -> GetComponentDataRawRW(...)
///    The raw pointers are cast to the blittable generated structs, so field
///    offsets come from the interop types rather than hardcoded numbers.
/// </summary>
internal static unsafe class PacketColors
{
    private static bool _init;
    private static bool _broken;
    private static bool _logged;

    private static TypeIndex _packetType;
    private static TypeIndex _baseColorType;
    private static EntityQuery _query;
    private static EntityManager _em;
    private static World _world;
    private static int _recoloured;

    // Loading a save tears the ECS World down and builds a new one, which
    // invalidates the cached EntityQuery/EntityManager and throws. That is
    // recoverable, so re-initialise instead of giving up; only stop for good
    // if it keeps failing, which would mean something genuinely wrong.
    private static int _failures;
    private static float _retryAt;
    private const int MaxFailures = 5;

    // Packets are transient DOTS entities spawned continuously during play, so
    // they can't be pre-coloured - they have to be caught after they spawn. But
    // catching them every frame is pure waste: rescanning and marshalling every
    // live packet across the IL2CPP boundary 60+ times a second dominated the
    // mod's cost. Running at ~12 Hz instead means a new packet wears the stock
    // colour for at most ~80 ms before it's corrected - invisible on small,
    // fast orbs - for a fraction of the per-frame cost.
    private static float _nextRun;
    private const float Interval = 0.08f;

    internal static void Tick()
    {
        if (_broken || Mod.Defs.Count == 0) return;
        if (UnityEngine.Time.realtimeSinceStartup < _retryAt) return;

        // Throttle: correcting packet colour a dozen times a second is plenty.
        if (UnityEngine.Time.realtimeSinceStartup < _nextRun) return;
        _nextRun = UnityEngine.Time.realtimeSinceStartup + Interval;

        // A new World means the cached handles are stale.
        var current = World.DefaultGameObjectInjectionWorld;
        if (current == null) return;
        if (_init && !ReferenceEquals(current, _world)) _init = false;

        if (!_init && !TryInit()) return;

        try
        {
            if (_query.CalculateEntityCount() == 0) return;

            var entities = _query.ToEntityArray(Allocator.Temp);
            try
            {
                var buf = (Entity*)entities.m_Buffer;
                for (var i = 0; i < entities.m_Length; i++)
                {
                    var e = buf[i];

                    var packet = (Il2Cpp.PacketComponent*)_em.GetComponentDataRawRW(e, _packetType);
                    if (packet == null) continue;
                    if (!Mod.Defs.TryGetValue(packet->customerId, out var def)) continue;
                    if (!def.TryColor(out var c)) continue;

                    if (!_em.HasComponentRaw(e, _baseColorType)) continue;
                    var tint = (float4*)_em.GetComponentDataRawRW(e, _baseColorType);
                    if (tint == null) continue;

                    // Already ours - skip, so this stays cheap once packets settle.
                    if (Nearly(tint->x, c.r) && Nearly(tint->y, c.g) && Nearly(tint->z, c.b))
                        continue;

                    *tint = new float4(c.r, c.g, c.b, tint->w);
                    packet->color = new float4(c.r, c.g, c.b, packet->color.w);
                    _recoloured++;
                }
            }
            finally
            {
                entities.Dispose();
            }

            if (!_logged && _recoloured > 0)
            {
                _logged = true;
                Mod.Log.Msg("packet recolouring active");
            }
        }
        catch (Exception e)
        {
            _init = false;                                   // drop stale handles, rebuild next go
            _retryAt = UnityEngine.Time.realtimeSinceStartup + 2f;
            _failures++;

            if (_failures >= MaxFailures)
            {
                _broken = true;
                Mod.Log.Error($"packet recolouring disabled after {_failures} failures: {e.Message}");
            }
            else
            {
                Mod.Log.Warning($"packet recolouring hiccup ({_failures}/{MaxFailures}), " +
                                $"reinitialising: {e.Message}");
            }
        }
    }

    private static bool Nearly(float a, float b) => a > b - 0.004f && a < b + 0.004f;

    private static bool TryInit()
    {
        try
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;                 // not up yet; retry next tick

            _world = world;
            _em = world.EntityManager;
            _packetType = TypeManager.GetTypeIndex(Il2CppType.Of<Il2Cpp.PacketComponent>());
            _baseColorType = TypeManager.GetTypeIndex(
                Il2CppType.Of<Unity.Rendering.HDRPMaterialPropertyBaseColor>());

            if (_packetType.Value == 0 || _baseColorType.Value == 0)
            {
                _broken = true;
                Mod.Log.Error("packet recolouring: missing ECS TypeIndex " +
                              $"(packet={_packetType.Value}, baseColor={_baseColorType.Value})");
                return false;
            }

            var types = new Il2CppStructArray<ComponentType>(1);
            types[0] = ComponentType.ReadWrite(_packetType);
            _query = _em.CreateEntityQuery(types);

            _init = true;
            _failures = 0;
            return true;
        }
        catch (Exception e)
        {
            _failures++;
            _retryAt = UnityEngine.Time.realtimeSinceStartup + 2f;
            if (_failures >= MaxFailures)
            {
                _broken = true;
                Mod.Log.Error($"packet recolouring unavailable after {_failures} attempts: {e}");
            }
            return false;
        }
    }
}
