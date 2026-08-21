# RealCustomers

A [MelonLoader](https://melonloader.co) mod for the Steam game **[Data Center](https://store.steampowered.com/app/4170200/)** that replaces the 34 built-in joke customers (*Dad Joke Database*, *EvilCorp*, *Bermuda Triangle Backup*…) with real technology companies — name, logo and border colour.

Customers are mapped onto the game's own difficulty curve, so the company you sign scales with the contract: **Xerox** is the tutorial customer, **AWS** is the endgame one.

Nothing in the game's install is modified. The mod patches the property getters at runtime, so it survives game updates and is removed by deleting one DLL.

---

## Requirements

| | |
|---|---|
| Game | Data Center (Unity 6000.4.12f1, IL2CPP, x64) |
| Loader | [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) **v0.7.3** or newer |
| Also needed | [Il2CppAssemblyFixer](https://github.com/mleem97/Il2CppAssemblyFixer) — see below |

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

Confirm it worked — the log at `MelonLoader/Logs/` should contain:

```
[RealCustomers] loaded 34 customer overrides from ...\UserData\RealCustomers
```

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

> **Packets are a known gap.** The blobs travelling the cables carry their colour in `PacketComponent.color`, baked in when `PacketSpawnerSystem.SpawnPacket` creates the entity. That system is a Burst-compiled `ISystem`, so Burst emits its own native copy of the colour helper and never calls the managed method the patch is attached to — the patch does fire (confirmed by probe), just not for packet spawning. `CustomerColor` keeps no static palette to overwrite either; the values are constants in the method body. Packets therefore keep the game's original per-customer colours.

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
