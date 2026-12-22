# Custom hero base classes

`[HeroPreset("Name", HeroType.X)]` registers a `CustomHero` (gun) or `SwordHero` (melee) bro. The `HeroType` picks the vanilla prefab cloned as its base, and `[HeroPreset("Name")]` takes that of the nearest base class whose `[HeroPreset]` names one. The bro starts with every serialized value that prefab's bro component holds in `BroBase` and its base classes. A `SwordHero` keeps `meleeType` `Knife`.

## Lifecycle

```
PrefabSetup()   once per prefab, from LoadHero.CreateOriginal
  serialized fields copied from the vanilla bro component
  BeforePrefabSetup()
  sound holders copied from the vanilla prefab (one the prefab lacks stays null)
  AssignDirectoryPaths(LoadHero.currentInfo.path)
  LoadSettings()
  Character = this; Info = LoadHero.currentInfo
  SetupCustomHero()
  AfterPrefabSetup()

Awake()         per instance
  Character = this; Info = LoadHero.currentInfo
  EnableSyncing()
  CurrentVariant = GetVariant(); RegisterVariant() if deduplicateVariants; cache the variant's properties
  Info.BeforeAwake(this); CreateAbilities(); base.Awake()

Start()
  meleeType = currentMeleeType = Custom if useCustomMelee
```

- `PrefabSetup` holds no instance state. Prefabs are cached by `CustomBroInfo.name`, so two JSON bros sharing a C# type each get their own prefab.
- `HarmonyPatches`, `RegisterCustomTriggers` and `PreloadAssets` run once at startup, for every hero preset class a mod's assembly defines, on a throwaway component on an inactive holder GameObject, never on a spawned bro.
- Set `SoundHolderHeroType` and `SoundHolderVoiceType` in `BeforePrefabSetup`. `SoundHolderHeroType.None` uses the preset's `HeroType`; `SoundHolderVoiceType.None` takes the voice of `SoundHolderHeroType` (or the preset's `HeroType`); other values pick a vanilla bro's voice (`Female` is Ellen Ripbro's).

## Update

- Every `Update()` override calls `base.Update()` first, then `if (acceptedDeath) return;`. Skipping `base.Update()` freezes a dead bro mid-air.
- Register extra materials for the invulnerability tint with `RegisterTintMaterial(Material)`; `ResetTintColors()` resets them with the main and gun sprites, and runs when invulnerability ends if `trackInvulnerabilityTint` is set.

## Custom melee

`useCustomMelee` routes the melee through `StartCustomMelee`, `AnimateCustomMelee` and `RunCustomMeleeMovement`. Holding jump re-applies `jumpForce` while `jumpTime > 0`; `jumpTime` freezes during a melee, and `StartCustomMelee` doesn't zero it. A melee ending with `jumpTime` positive and jump held gets a fresh jump impulse; one that never reaches `CancelMelee` leaves `doingMelee` set and kills the hold-boost for good.

`CancelMelee` is the restore hook (`ResetMeleeValues` fires mid-combo and restores nothing). The base always restores `maxFallSpeed` to `originalMaxFallSpeed`, and clears the melee flags and re-derives `actionState` only while `doingMelee` is set. A `useCustomMelee` bro:

- reaches `CancelMelee()` on every terminal frame of `AnimateCustomMelee`;
- calls `base.CancelMelee()` from its override;
- zeroes `jumpTime` on entry or in `CancelMelee`;
- restores in `CancelMelee` every `speed`, `canWallClimb` or gravity write the melee makes.

## Variants

A variant property in `CustomBroInfo` is a list of one item (shared) or `VariantCount` items; `BroMakerLib/Infos/AGENTS.md` has the full length rule. With `deduplicateVariants`, `GetVariant()` avoids variants other instances of the same bro type use, falling back to random when all are taken.

## Settings

On any `ICustomHero` type, `[CustomHero.SaveableSetting]` (or `[CustomHero.SaveableSetting("json_key")]`) persists a static field or property per bro type to `Config/BroMaker/Bros/<TypeName>/<TypeName>_settings.json` in the Unity Mod Manager folder. Settings load at the prefab setup of a `CustomHero` and of a wrapper bro.

## Abilities

A JSON bro naming `CustomHero`, `SwordHero` or another subclass that hosts nothing as `CharacterPreset` gets a warning naming its ignored non-empty `special` / `melee` / `passives` blocks.

- `CustomAbilityHero` and `SwordAbilityHero` are generator output (`Scripts/AGENTS.md`), never edited by hand. Put hosting code in the `RambroM` template: `CustomHero`'s only hosting hook is the internal `CreateAbilities()`.
- A bro's override of a method its host dispatches to ability hooks replaces that method's hooks unless it calls `base`.
- A bro's code attaches abilities from its `Awake` once `base.Awake()` has returned. One attached earlier is replaced, with no `Cleanup`, when the host creates the JSON blocks' abilities.

A bro deriving from a wrapper has a `[HeroPreset]` of its own (the attribute isn't inherited) under a new preset name. It gets everything BroMaker calls on a `CustomHero` bro from outside the bro's class, through `ICustomHero`, and its own copies of its prefab's sound holders. Its `AfterPrefabSetup` runs before `SetupCustomHero`, which a wrapper runs per spawn in `Awake`. Variant choice (`GetVariant`, `deduplicateVariants`, `SwitchVariant`), `SoundHolderHeroType` / `SoundHolderVoiceType`, death and tint tracking and `useCustomMelee` stay `CustomHero`-only: a bro needing them with abilities derives from `CustomAbilityHero` or `SwordAbilityHero`.
