# RealCustomers

A [MelonLoader](https://melonloader.co) mod for the Steam game **[Data Center](https://store.steampowered.com/app/4170200/)** that replaces the 34 built-in joke customers (*Dad Joke Database*, *EvilCorp*, *Bermuda Triangle Backup*…) with real technology companies — name, logo and border colour.

Customers are mapped onto the game's own difficulty curve, so the company you sign scales with the contract: **Xerox** is the tutorial customer, **AWS** is the endgame one.

Nothing in the game's install is modified. The mod patches the property getters at runtime, so it survives game updates and is removed by deleting one DLL.

---

## Requirements

| | |
|---|---|
| Game | Data Center (Unity 6000.6.10f1, IL2CPP, x64). For older game builds use v1.2.3 |
| Loader | [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) **v0.7.3** or newer |
| Also needed | [Il2CppAssemblyFixer](https://github.com/mleem97/Il2CppAssemblyFixer) — see below |

> **Warning: stock MelonLoader v0.7.3 does not work on Unity 6000.6 yet.** It fails before any mod loads. Until MelonLoader or Il2CppInterop ships support ([Il2CppInterop PR #298](https://github.com/BepInEx/Il2CppInterop/pull/298) is part of it), you need a patched loader, which this repo does not provide.

> **Il2CppAssemblyFixer is required for _any_ mod to load in this game.**
> Cpp2IL emits a `UnityEngine.CoreModule.dll` containing a duplicate `<>O` type. MelonLoader fails to load it (`BadImageFormatException: Duplicate type with name '<>O'`), which takes down the Il2Cpp support module and with it every mod — you'll see `No Support Module Loaded!` in the log. The fixer strips the duplicate types on startup. This is a game/toolchain issue, not something this mod causes.

## Install

1. Install MelonLoader into the Data Center folder and run the game once so it generates its Il2Cpp assemblies.
2. Install Il2CppAssemblyFixer (drop its `Plugins/` contents into the game folder).
3. Download this repo's `pack/` and `RealCustomers.dll` from [Releases](../../releases), then:

```
Data Center/
├─ Mods/
│  └─ RealCustomers.dll
└─ UserData/
   └─ RealCustomers/
      ├─ customers.json
      └─ logos/*.png
```

4. Launch **through Steam**. Launching `Data Center.exe` directly trips Steam's DRM check (`No licenses`).

> **After a game update, the first launch loads no mods.** MelonLoader regenerates its Il2Cpp assemblies on that launch *after* Il2CppAssemblyFixer has already run, so the fresh `UnityEngine.CoreModule.dll` still has its duplicate type and the log says `No Support Module Loaded!`. Just quit and launch again - the fixer repairs the new files on the second launch and everything loads.

Confirm it worked — the log at `MelonLoader/Logs/` should contain:

```
[RealCustomers] loaded 34 customer overrides from ...\UserData\RealCustomers
```

## App icons

All eleven application icons are replaced with real datacenter software, driven by `UserData/RealCustomers/apps.json`:

```json
[ { "id": 0, "name": "Oracle Database", "logo": "00_Oracle_Database.png" } ]
```

`id` is the game's **logo slot**, 0-10: id *i* replaces stock sprite `app{i+1}`, and slot 10 replaces the one named `searchApp` (a magnifying glass - shipped as Elasticsearch).

### How the game actually assigns icons

The game does **not** map an app to an icon directly. It picks a logo slot for each customer's app **at random, per save**, and stores the choice in `MainGameManager.assignedAppsLogos` - a `List<Vector3>` of `(customerID, appID, slot)` triples that is also written into your save file. Everything that draws an app icon then reads `appTypesLogos[slot]`: servers, customer-base signs, service-request rows, timed objectives.

So the mod swaps the sprites **inside** `appTypesLogos` rather than intercepting any one lookup. Every path then resolves through the game's own assignment to the replacement icon for that slot, and images that were set before the swap are re-pointed by a few bounded sweeps after each scene load. Your save is never touched - only the in-memory sprite array is.

> **Up to v1.2.2 this was broken.** Those versions postfixed `GetAppLogo(customerID, appID)` and returned an icon keyed by `appID`. But `appID` is not the logo slot, so one code path disagreed with the game's assignment, and the paths that index the array or cache an `Image` never called `GetAppLogo` at all. Result: an icon like IBM appeared on some servers and not others. They also refused to touch slot 10, believing `searchApp` was a UI button - a live dump showed 6 of 38 customer apps assigned it, so those apps kept stock art.

### Icons are not tied to server type

A customer's app *k* always runs on server type *k* (blue RISC, green GPU, purple Mainframe, yellow System x), but its logo slot is random - in one save, yellow servers showed slots 1, 3, 5 and 10. Any icon can land on any server type, so there is no meaningful "Oracle belongs on RISC" pairing; order `apps.json` however you like. (Earlier versions carried a `serverType` field and an `appID % 4` pairing hypothesis. Both were wrong; the field is now ignored.)

## Customising

Everything lives in `UserData/RealCustomers/customers.json`. No rebuild needed — edit and restart the game.

```json
[
  { "id": 0, "name": "Xerox", "color": "ED1C24", "logo": "00_Xerox.png" },
  { "id": 1, "name": "Ricoh", "color": "A01318", "logo": "01_Ricoh.png" }
]
```

| field | meaning |
|---|---|
| `id` | Customer id, **0–33**. Also the difficulty tier — see below. |
| `name` | Display name. Omit or leave empty to keep the game's original. |
| `color` | Border/accent colour, `RRGGBB` or `RRGGBBAA`. Empty keeps the game's own colour. |
| `logo` | PNG filename inside `logos/`. Empty keeps the game's original sprite. Any size; square works best. |

Drop an entry to leave that customer untouched. An empty `[]` disables the mod without uninstalling it.

### Swapping in your own company

Two steps, no rebuild:

1. Put a 512x512 PNG in `UserData/RealCustomers/logos/`.
2. Point that customer's entry at it and restart the game.

```json
{ "id": 6, "name": "Fastly", "color": "FF282D", "logo": "06_Fastly.png",
  "originalName": "ClimateChange Industries" }
```

To keep your logo looking like the rest of the pack (brand mark centred on a white rounded tile), `tools/make_logo.py` builds one for you:

```bash
pip install pillow resvg-py

python tools/make_logo.py --icon fastly  --out 06_Fastly.png   # Simple Icons, brand colour
python tools/make_logo.py --vlz  docker  --out 06_Docker.png   # vectorlogo.zone, full colour
python tools/make_logo.py --file mine.svg --out 06_Mine.png    # your own svg/png/jpg
```

App icons work identically via `apps.json`; they use a slightly smaller mark, so pass `--fit 0.62`.

**You can replace customers, but not add them.** The game has exactly 34 customer slots (ids 0-33) and 11 app logo slots (ids 0-10); those are baked into its data, and new ids would need new `CustomerItem` ScriptableObjects.

**`originalName` matters.** It is how stale service request text gets rewritten (see below). If you rename a customer *after* requests already exist, set `originalName` to whatever those requests currently say, or they will keep the old name.

### Customer ids are the difficulty curve

`id` is not cosmetic — it is the progression tier the game assigns:

| id | reputation req. | SLA | downtime fine/hr |
|---:|---:|---:|---:|
| 0 | 0 | 90.0% | 50 |
| 1 | 10 | 90.0% | 75 |
| 17 | 480 | 97.5% | 5 400 |
| 33 | 7 000 | 99.6% | 41 100 |

So id 0 is the tutorial customer and id 33 is the largest contract in the game. Order your list accordingly if you want the fiction to track the economy.

### About the colours

Real brand colours cluster badly — Xerox, Ricoh and Canon are all red, and they're customers 0/1/2, i.e. the three you see on screen together in the early game. 18 of the 34 keep their exact official colour; the other 16 are nudged **in lightness only** (hue and saturation preserved) so that no two customers within 5 ids of each other are hard to tell apart. Worst-case separation within such a window improves from 21 to 57 (RGB distance).

Per-customer detail is in [`pack/SOURCES.md`](pack/SOURCES.md). If you'd rather have strictly accurate brand colours, that table lists every original value.

## Building

Requires the .NET SDK 8. References are resolved straight out of your game install:

```bash
dotnet build src/RealCustomers -c Release
```

If the game isn't at the default Steam path:

```bash
dotnet build src/RealCustomers -c Release -p:GameDir="D:\Games\Data Center"
```

Output lands in `src/RealCustomers/bin/Release/net6.0/RealCustomers.dll`.

`tools/Inspect` is a small helper that dumps fields and method signatures from the generated Il2Cpp assemblies — useful if the game updates and something moves:

```bash
dotnet run --project tools/Inspect -- "<game>/MelonLoader/Il2CppAssemblies" CustomerItem CustomerColor
```

## How it works

Two different mechanisms, because the game exposes these three things very differently.

**Colours — Harmony patches.** `CustomerColor.GetColorForCustomerId` and its `…Float4` sibling are ordinary static methods, so postfixes bind cleanly:

| patched | effect |
|---|---|
| `GetColorForCustomerId` → `Color` | base sign borders, UI accents |
| `GetColorForCustomerIdFloat4` → `float4` | managed callers of the float4 colour |

**Packets — raw ECS writes, because Burst blocks everything else.** The blobs travelling the cables are DOTS entities whose colour is baked in when `PacketSpawnerSystem.SpawnPacket` creates them. That system is a Burst-compiled `ISystem`: Burst runs its own native copy of the colour helper, so the Harmony patch above never applies to packet spawning. (Verified — a patch on `SpawnPacket` bound without a single warning and never fired.) `CustomerColor` has no static palette to overwrite either; its colours are constants in the method body.

So the mod rewrites the component data instead. Two things are easy to get wrong here, and both cost a debugging round:

**Write the component that actually renders.** A packet entity carries *both* `PacketComponent.color` and `Unity.Rendering.URPMaterialPropertyBaseColor`. The first is the gameplay-side value; the renderer reads the second. Writing only `PacketComponent.color` succeeds, changes nothing on screen, and looks like the ECS layer failing when it hasn't. Since the Unity 6000.6 update the game is **URP** (older builds were HDRP). The value is the colour helper's output verbatim — no linear/sRGB conversion.

**Avoid generics entirely.** The obvious ECS accessors are all generic over the component type, which is a trap under IL2CPP: it is AOT-compiled, so a generic instantiation the game itself never uses may not exist to call at all. Unity.Entities also exposes a fully non-generic path, which is what this uses:

```
TypeManager.GetTypeIndex(Type)  ->  ComponentType.ReadWrite(TypeIndex)
  ->  EntityManager.CreateEntityQuery(ComponentType[])
  ->  EntityManager.GetComponentDataRawRW(entity, typeIndex)  ->  void*
```

The raw pointers are cast to the blittable generated structs, so field offsets come from the interop types rather than hardcoded numbers. It runs each frame (packets spawn continuously), skips packets already carrying the right colour, and self-disables with a single log line if any call throws rather than spamming or risking a crash.

If you ever need to find where a value like this lives, `EntityManager.GetComponentTypes(entity, allocator)` plus `TypeManager.GetType(typeIndex)` dumps an entity's whole component list by name — that is how the render component above was identified.

**Names and logos — direct field writes.** These *cannot* be patched. Il2CppInterop generates `CustomerItem.customerName` and `.logo` as field accessors with no managed body, and Harmony refuses them:

```
Failed to init IL2CPP patch backend for ... CustomerItem::get_customerName()
... is a field accessor, it can't be patched.
```

So the mod enumerates `Resources.FindObjectsOfTypeAll<CustomerItem>()` and writes the fields on the ScriptableObjects instead — writing an accessor is fine, only interception isn't. It applies on scene init and re-sweeps every 2 s until all ids in the pack have been seen, since ScriptableObjects can stream in after a scene reports ready.

`CustomerBase` copies the sprite into a UI `Image` inside `SetUpBase`, so bases that spawned *before* the overrides landed are re-pointed at their (now patched) `CustomerItem` by the same sweep. That matters if you add the mod to an existing save.

Sprites are created with `HideFlags.HideAndDontSave` and held in a static list so Unity never unloads them.

> On the base signs the customer name is part of the logo artwork, not separate text — replacing the logo is what changes the sign. `CustomerCard` (the selection screen) is the one place the name renders as its own text field.

## Licence

Mod source is [MIT](LICENSE).

The logos in `pack/logos/` are **not** covered by that licence — each remains the trademark of its owner and is included for use in a single-player game mod. Sources and attribution are listed in [`pack/SOURCES.md`](pack/SOURCES.md). This project is not affiliated with, endorsed by, or sponsored by any company depicted, nor by Waseku.
