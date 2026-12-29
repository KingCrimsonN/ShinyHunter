# Systems Map

What exists and how it connects. Not a substitute for reading the actual
code — this is the "why would I touch this file" index. See `CLAUDE.md` for
the conventions these all share, and `decision_log.md` for the reasoning
behind the less obvious choices called out here.

## Player Core

| File                       | Role                                                                                                                                                                                                                                                                                                                                  |
| -------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `FirstPersonController.cs` | WASD + mouselook movement, camera bob, hand bob (independent params from camera bob)                                                                                                                                                                                                                                                  |
| `PlayerCapture.cs`         | Left-hand "hit with stick" swing — deals `baseDamage` (10, scaled by Capture Power's family-scoped hit-power bonus), only stuns once the creature's health reaches 0 (see `CaptureMinigameConfig`). Aims via `CreatureTargeting`, exposes `HitRange`/`HitRadius` so the doll knows what a click's stick swing can reach. Disabled on the hub's player. No longer touches run tracking                                                                                                                                                                                                                                                          |
| `PlayerHealth.cs`          | Persistent. The expedition "life"/time-remaining value. Inert while the active scene is the Hub. Exposes `AddTemporaryMaxHealth` (cleared on hub return — "for one run" effects), `AddPermanentMaxHealth` (forever), `AddBankedChronoBonus`/`ConsumeBankedChronoBonus` (survives hub return, consumed once by the next selected meal) |
| `PlayerStateManager.cs`    | Persistent. The single `Freeze()`/`Unfreeze()` entry point used by every popup. Re-finds player components on every scene load, since the player object itself isn't persistent                                                                                                                                                       |
| `UIManager.cs` (`UI/`)     | Persistent, on the root of the persistent `Overlay` prefab (HUD, tablet, run summary, dialogue panel). Shows/hides scene-dependent HUD parts on scene load (expedition-only vs hub-only) and owns the tablet (`I`/Esc) — see decision log |
| `Interactor.cs`            | Raycast-based `IInteractable` trigger (pre-existing, untouched throughout this whole build)                                                                                                                                                                                                                                           |

## Creatures

| File                                                                                                         | Role                                                                                                                                                                                                                                                                              |
| ------------------------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CreatureData.cs`                                                                                            | ScriptableObject. Per-species config: visuals per rarity, movement/detection/flee tuning, resources per rarity, `family` (`IngredientFamily`), `favoriteScent`/`hatedScent` (each a single `ScentType`, dropdown — not a weighted profile). `GetScentAffinity()` scores both against the active meal's scent profile — used by `Spawner` (weight) and `CreatureAI` (detection radius). `isAggressive` + `attackRange`/`attackCooldown`/`attackDamage`/`attackWindupDuration` — per-species, not per-rarity. See decision log |
| `CreatureAI.cs`                                                                                              | State machine: Idle/Wander/Flee/Stunned/Captured, plus Aggressive/Attacking (only ever entered by `isAggressive` species — a mirror of Flee that closes in and periodically attacks instead of running). Rolls rarity ONCE per instance in `Awake`, never writes back to the shared `CreatureData`. Implements `ICapturable`. Rarity roll and flee/chase behavior are live-modified by `ExpeditionMealManager` (Shiny Power / Soothing Power, both family-scoped). Has hit-point health now (no visual bar) — `OnHit(damage)` only stuns at 0 HP (non-aggressive creatures get a rarity-scaled speed "dash" on a non-stunning hit instead), see `CaptureMinigameConfig`. A successful capture also rolls Ingredient Power + the tool's own extra-ingredient chance (`AddCreature`'s `doubleYield` flag) and applies Chrono Power's per-capture time bonus — see decision log |
| `Behaviours/CreatureBehaviour.cs` + `RecklessRunner`, `PrefersHeights`, `BurrowedStart`, `Climber`/`ClimbSpot`, `Swimmer`, `CreatureAudio` | Composable species traits on the creature prefab, consulted by `CreatureAI` at fixed hooks (take control, block targeting, ground movement, wander target, speed, animation remap, state/hit events). `Swimmer` reads the NavMesh area under the creature (the `Water` area) for its in-water look/speed and water seeking. Temperament (Passive/Aggressive/Neutral) and sounds are data on `CreatureData`. See decision log |
| `ICapturable.cs`                                                                                             | `Rarity`, `OnHit(damage)` (damage-based now, not an instant stun), `IsStunned`, `TryCapture(float chance)` — chance is computed externally; `ResolveCapture(bool success)` — the roll itself made externally (the capture minigame rolls at the end of the wheel, applies after its result reveal)                                                                                                                                             |
| `CreatureAnimState.cs`, `CreatureAnimationClip.cs`, `CreatureVariantVisuals.cs`, `CreatureSpriteAnimator.cs` | Frame-by-frame flipbook animation per rarity variant, fully decoupled from `CreatureAI` (which only ever calls `Play(state)`). `Attack` is appended at the END of the enum (never insert — would shift every existing authored clip's serialized index) and only ever played by `isAggressive` species. `CreatureAI.PlayAnim` lets behaviours swap a state (`RemapAnimation`, e.g. `Swim` for `Move` in water) when the variant has frames for it                                                                                                                                                     |
| `CreatureTargeting.cs`, `CaptureTargetIndicator.cs` | Shared aim-cone targeting used by the stick and the doll (works from `CreatureAI.Active`, not physics), and the red/yellow/green ring drawn around the aimed-at creature while the doll is held. See decision log |
| `Billboard.cs`                                                                                               | Camera-facing rotation only. Lighting/fog is a material/shader concern, not this script                                                                                                                                                                                           |

## Inventories (three separate systems, same conventions)

| File                                                                                      | Role                                                                                                                                                                                            |
| ----------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `InventoryManager.cs` + `CapturedCritter` / `CritterStack` / `CritterInventoryView` | Critters held = a list of `CapturedCritter` (one per critter caught, own `doubleYield` flag). `CritterStack.Build(critters, grouped)` turns it into tiles for any grid; `CritterInventoryView` is the shared individual/grouped setting (`CritterViewToggleButton` flips it). Count queries are computed from the list. Also tracks per-run captures and ever-caught for `RunSummaryUI` / CritterDex; run tracking resets on `sceneLoaded` for any non-hub scene. See decision log |
| `ResourceData.cs` / `ResourceInventoryManager.cs`                                         | Crafting ingredients extracted from creatures. Dictionary + a separate ordered-key list backing a "Sort" button (see decision log for why a dictionary needs a side-list to be sortable at all) |
| `ToolData.cs` / `ToolBehaviour.cs` / `ToolInventoryManager.cs` / `ToolEquipController.cs` | Fixed-slot storage (`capacity`, default 20), of which only the first `equipCapacity` (default 3) are equippable — number keys and the hotbar are both bounded by it, see decision log. `ToolBehaviour.OnConsumed` event drives stack depletion — see CLAUDE.md convention #6. `ToolData` also carries per-tool capture-minigame numbers (time limit, attempt count, barrier speed multiplier, extra-ingredient/family-bonus chances, family activation: sparkly barriers + particles) — read by `CaptureMinigameController`, see decision log |
| `ToolHotbarUI.cs`                                                                         | 3-card carousel (center = equipped, left/right = the other two equip slots) — a fixed rotation between 3 screen positions, not a sliding track. See decision log                                |

## Spawning

| File         | Role                                                                                                                                                                                                                           |
| ------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Spawner.cs` | Weighted species list per spawn point, population cap with respawn delay. Weight is biased by (a) scent match between `CreatureData.scentPreference` and the active meal's scent profile, (b) Encounter Power's boosted family |

## Capture Minigame

| File                           | Role                                                                                                                                                                                                                                 |
| ------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `CaptureHitAreaUI.cs`          | One arc ("barrier") on the wheel — drawn via `Image.FillMethod.Radial360`, not a custom mesh. `UpdateAngle()` repositions it for moving barriers without touching hit state — see `CaptureMinigameController.TickBarrierOrbit`. Arcs are reused: `SetArc` resets everything (hit, sparkle, broken caps, tweens) |
| `CaptureMinigameConfig.cs`     | ScriptableObject. Rarity-indexed (0-3) barrier count/width/movement, creature max health, and post-hit dash speed/duration — read via `CaptureMinigameController.Instance`, not held directly by `CreatureAI` (scene-load-order reasons) — see decision log       |
| `CaptureMinigameController.cs` | Spins the needle, resolves hits, computes final chance = points/barriers (a sparkly barrier is worth `ToolData.sparklyBarrierPoints`) + Capture Power's meal bonus + the tool's own family bonus. Head-start before play (`HeadStartRoutine`): Capture Power breaks barriers, then a family doll used on its family activates (doll grows, particles) and turns `sparklyBarrierCount` barriers sparkly. The doll's `activationColor` recolours those effects (`EffectRecolor`). Every run's barrier count/size/movement (rarity), time limit/attempts (tool), and time bonus (meal) are resolved fresh in `BeginCapture` — see decision log. `ForceEndMinigame()` lets `RunSummaryUI` cleanly resolve an in-progress capture when the expedition's overall time runs out mid-attempt. `BeginCapture` refuses once the run is over (`PlayerHealth.IsRunning`). Spawns `breakParticlesPrefab` at each broken barrier. End of a normal run = `EndSequence`: rolls the result, plays the reveal (nails/timer shrink, doll shrinks + bounces, success particles or vanish), then `CloseMinigame` applies it via `ICapturable.ResolveCapture`; `IsRunning` stays true through the reveal. A press is judged over the needle's whole step since the last frame (`CaptureHitAreaUI.OverlapsSweep`), so low FPS doesn't make it late. The needle stab is a DOTween (no Animator). Barriers, nails, needle marks and effects are pooled (`UnityEngine.Pool.ObjectPool`), the always-used effects made at scene load. On low quality (`hideWorldUpToQualityLevel`, default 0 = "Mobile") the 3D world isn't drawn while it is open (`WorldRenderPause`) |
| `DollQuirk.cs` / `DollQuirkRunner.cs` | What a family doll does to the wheel now and then. `DollQuirk` = shared asset with the numbers (`ToolData.quirk`; the assets sit next to the dolls): Cold freezes the barriers, Warm speeds them up (both end when a sparkly barrier breaks), Plant holds the needle, Freaky teleports the barriers, Bug fades them. `DollQuirkRunner` = the running wheel's timer and state; the controller ticks it and multiplies its speeds by `OrbitMultiplier` / `NeedleMultiplier` |
| `CapturePopupUI.cs`            | Overlay toast on every capture (static `InventoryManager.OnCritterCaptured`): icon + rarity frame, "Shining Appy" name (`nameFormats`), NEW badge for the first catch of that species AT that rarity, double-yield badge. DOTween slide in from the left, hold, slide out; queued; unscaled time |

## Creature -> Resource Transform Station

| File                                                                                          | Role                                                                                                                                                                                                                                                                                               |
| --------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CreatureTransformStationUI.cs` + drag UI (`CreatureTransformEntryUI`, `TransformDropZoneUI`) | Freezes the player via `PlayerStateManager` in `Open()`/`Close()`. Stages SPECIFIC critters (a `List<CapturedCritter>`), shown as `CritterStack` tiles in the shared individual/grouped view; from a group, double-yield critters are staged first and plain ones un-staged first. `CompleteTransform()` removes exactly the staged critters and grants each one's resource (x2 if that critter is double-yield). NOTE: the animation hook is currently bypassed (`BeginTransform` calls `CompleteTransform` directly) Pop-ups: clicking a critter shows its ingredient (reused `CritterDexIngredientPopupUI`); finishing a transform shows `TransformResultPopupUI` (ingredient grid + close that only closes the pop-up); Escape closes result pop-up, then ingredient pop-up, then the table. |
| `IngredientRarityIcons.cs` / `IngredientRarityBadge.cs` (`Resources/`) | Rarity icon on ingredients (hidden for common). One shared sprite asset + one badge component used by every ingredient view: ingredient inventory, brewing list + cauldron slots, dex ingredient box, ingredient pop-up, transform result tiles |

## CritterDex (bestiary)

A BOOK on the `critterDexPage` tablet page (`UIManager.ShowCritterDexPage`, key `J`) - critters only. Page 0 is the
index grid; pages 1..N are one critter each, grouped by family in `CritterDexRegistry.familyOrder` (Bugs, Plants,
Freaky, Warm, Cold), registry order within a family - so a new critter only needs adding to the registry. Pages turn
via index-entry click, side arrows, or bookmarks, all through one flip animation. See decision log.

| File | Role |
| ---- | ---- |
| `CritterDexRegistry.cs` | Every species + `familyOrder`. `GetOrderedSpecies()` is the ONE place book order is decided (stable sort; nulls/duplicates skipped). Dex number = position in that list + 1 |
| `CritterDexUI.cs` | The book controller: page state (0 = index), `GoToIndex/GoToFamily/GoToSpecies/NextPage/PreviousPage`, the DOTween page flip (unscaled time - the tablet sets `timeScale = 0`), arrow visibility, `OnPageChanged`. Hands the ordered list to the grid; drives `CritterDexDetailUI` |
| `CritterDexGridUI.cs` | Index page. Full rebuild on refresh (#8) while enabled; fires `OnSpeciesClicked` only on a real click. Gets its species list from the book, not the registry |
| `CritterDexEntryUI.cs` | One index button: Normal-slot icon + dex number |
| `CritterDexDetailUI.cs` | Content of a critter page (no longer a self-toggling pop-up). Species info + rarity-dependent portrait/ingredient; clicking the ingredient opens the pop-up |
| `CritterDexRarityBadgeUI.cs` | Rarity-select button; clickable only once the species is discovered |
| `CritterDexIngredientPopupUI.cs` | Name / description / 5 scent values of the shown ingredient, with a close button |
| `CritterDexBookmarksUI.cs` | Index bookmark + one per family, wired in code; marks the active one, disables families with no critters |
| `CritterDexIcons.cs` | `CritterDexIconStyle` + the shared 3-state icon rule (caught / locked silhouette `icons[4]` / undiscovered) used by grid entry, rarity buttons and portrait |

| `CritterDexNewIndicator.cs` | Notification badge outside the dex (tablet Notes tab): shown while `InventoryManager.HasAnyNewInDex`. Grid entries / rarity buttons have their own optional `newBadge`; a critter page opens on its rarest new rarity, and showing a rarity calls `MarkSeenInDex` |

## Dialogue

| File                                      | Role                                                                                                                                                                                                     |
| ----------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `DialogueData.cs` / `DialogueNodeData.cs` | ScriptableObject node graph: lines, optional choices, `defaultNextNode` for auto-continue when there's no decision. `DialogueData` has `startNode` (first conversation) and optional `repeatNode` (every conversation after)                                                                                       |
| `DialogueManager.cs`                      | Persistent runner. Remembers which `DialogueData` were already started (session-only) to pick startNode vs repeatNode. Typewriter text; choice buttons fire an `actionId` string rather than embedding `UnityEvent`s in the data asset — keeps dialogue data reusable/scene-independent. The conversation's starter (`IDialogueActionHandler`, usually the NPC) gets the action first; what it doesn't handle goes to `OnChoiceAction` (`DialogueActionRouter`, on the Overlay: scene-independent actions only) |
| `DialogueVoice.cs`                        | Per-speaker typing sound (on `DialogueData.voice`): blip clips, pitch range, volume, letters per blip, optional open sound. `DialogueManager` plays a blip as letters are revealed (own 2D AudioSources -> SFX mixer), an open sound on `StartDialogue`, and optional pauses after punctuation |
| `NPCDialogueTrigger.cs`                   | `IInteractable` glue for NPCs, and their own choice actions: an Actions list (actionId -> UnityEvent) that can point at scene objects, e.g. Virgil's "OpenShop" -> `Shop.Open`. `Auntie` / `Virgil` are empty subclasses (kept for scene references and `FindFirstObjectByType<Auntie>`). `Shop` is no longer an `IInteractable` - only the dialogue opens it |
| `DialogueActionRouter.cs`                 | Example/template for dispatching `actionId` to real functionality (opening the transform station, etc.) — scene-specific, not persistent                                                                 |

## Shop

| File                                                                  | Role                                                                                                   |
| --------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `Shop.cs` | Open/close/freeze of the two screens: `Open` (buying) and `OpenSell` (selling), called by Virgil's dialogue actions |
| `ShopOffer.cs` | One line of a shop screen, buying or selling: what is shown, unit price, limit, and `transfer` (hands it over, returns what couldn't be moved) |
| `ShopGridUI.cs` -> `ShopCatalogUI.cs` / `ShopSellUI.cs` | The item list and its selection. Catalog = fixed tools and prices. Sell = what the player has, by category tab (critters, ingredients, tools) |
| `ShopQuantityPanelUI.cs` -> `ShopPurchasePanelUI.cs` / `ShopSellPanelUI.cs` | Quantity selector and the deal. Buying stops at what is affordable and refunds what doesn't fit |
| `ShopItemButtonUI.cs` | One button of either list |
| `SellPriceConfig.cs` | Critter and ingredient prices per rarity; tools sell for a share of the catalog's price |
| `HoldButtonUI.cs`                                                     | Hold-to-repeat with acceleration, used by the purchase panel's quantity +/- buttons                    |
| `ShopMoneyDisplayUI.cs`                                               | Deliberately does NOT subscribe to `MoneyManager.OnMoneyChanged` for live updates — see decision log   |

## Expedition Lifecycle

| File                         | Role                                                                                                                                                                  |
| ---------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ExpeditionTimeIndicator.cs` | Top-right clock-dial HUD for time remaining (a 0-1 ratio from `PlayerHealth`). Shown on expeditions, hidden in the hub by `UIManager`. Display only - running out of time is handled by `PlayerHealth.Die` (-> `RunSummaryUI`, or straight to the hub if there is no summary). The clock doesn't tick and damage is ignored during scene transitions |
| `RunSummaryUI.cs`            | Two-page end-of-run popup (creatures caught this run, stats + reward), then a money count-up animation before handing off to `SceneTransitionManager` for the fade back to the hub (stays frozen through the transition — see decision log). Locks the player (`PlayerStateManager.LockForRunEnd`: `Unfreeze()` is ignored) until right before that transition. Part of the persistent Overlay |
| `SceneTransitionManager.cs`  | Persistent fade-to-black -> `SceneManager.LoadScene` -> fade-in. Persistent because the fade has to survive the very scene unload it triggers. `TransitionToScene` returns false if already transitioning / scene unloadable, and freezes the player for the whole transition |

## Meal System

| File                                                                                                                                                  | Role                                                                                                                                                                                                                            |
| ----------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `IngredientFamily.cs` / `MealModifierType.cs`                                                                                                         | Shared enums                                                                                                                                                                                                                    |
| `MealCalculationConfig.cs`                                                                                                                            | Every tunable number for meal math — the single source of truth for balance                                                                                                                                                     |
| `MealCalculator.cs`                                                                                                                                   | Pure functions: ingredients + cauldron total capacity -> time/scents/modifier. No Unity lifecycle involved, easy to reason about or test in isolation. Scents (plain sum of ingredient scents, clamped to `scentMaxValue` = 500), time (`baseTimeSeconds` 60 + ingredients) and modifier power (0-1): modifier power is divided by TOTAL cauldron capacity, not used-ingredient count — reaching a strong value needs filling most/all of the cauldron. See decision log |
| `MealInstance.cs`                                                                                                                                     | Runtime result of a brew — not a ScriptableObject, since each meal is a unique result, not an authored asset. `dominantFamily` (most-used family, drives the icon) vs `affectedFamily` (randomly rolled, drives the modifier's effect) are deliberately different fields — see decision log |
| `MealDetailsUI.cs` / `ScentRadarChart.cs` / `MealModifierRowUI.cs` / `ExpeditionMealPanelUI.cs` | The shared meal read-out: time (m:ss), a scent radar chart (custom UI `MaskableGraphic` mesh) with the five numbers, and one icon row per modifier (`MealInstance.GetModifiers`, expandable to several). Used by the brewing preview (live - redrawn on every ingredient change), meal inventory entries, exit-door selection, post-brew result, and the mid-run panel (`ExpeditionMealPanelUI`: active meal effects + expedition time left in seconds). Per-modifier icons in `MealVisualConfig.modifierIcons`. See decision log |
| `MealBowlCountLabel.cs` | "taken/total" bowl count (`MealInventoryManager.Count / MaxSlots`) on any TMP text; used on the brewing screen and in the meal inventory. Meal inventory = `MaxSlots` (6) constant slots (`MealBowlEntryUI`: filled / vacant / locked), 3 usable by default. Meal names come from `MealVisualConfig.GetMealName` (power word + dominant-family dish). See decision log |
| `MealInventoryManager.cs`                                                                                                                             | Persistent. The "bowls."                                                                                                                                                                                                        |
| `ExpeditionMealManager.cs`                                                                                                                            | Persistent. THE central query point — every other system (`CreatureAI`, `Spawner`, `CaptureMinigameController`, `CreatureTransformStationUI`) asks this "what's my multiplier"; none of them know about `MealInstance` directly. Every modifier query now takes the creature/capture's family and checks it against `ActiveMeal.affectedFamily`. `ApplyChronoBonusIfMatching` (call once per capture) replaced the old banked-for-next-run Chrono Power entirely — see decision log |
| `BrewingStationUI.cs` + supporting UI (`MealDetailsUI` = live preview of the meal the current cauldron makes, `BrewIngredientEntryUI`, `BrewCauldronSlotUI`, `MealResultPopupUI`, `MealInventoryPanelUI`, `MealBowlEntryUI`) | The cauldron popup: 8 slots (4 unlocked by default), drag ingredients in, Brew -> result popup -> Accept/Dump                                                                                                                   |
| `ExpeditionMealSelectionUI.cs` + `MealCarouselEntryUI.cs`                                                                                             | Exit-door carousel: the selected bowl sits in the middle, Next/Previous slide a runtime-built track of bowls (not looped); confirm consumes the bowl and starts the scene transition. The always-available default meal (`ExpeditionMealManager.GetDefaultMeal()`, flagged `isDefault`) is appended last and is never consumed. Opened by `Doors.cs`, gated by `NoToolsWarningUI` if the player owns no tools — see decision log |

## Tutorials (Tutorials/)

| File | Role |
| --- | --- |
| `TutorialData.cs` | One asset per `TutorialTopic`: title and pages (picture + text). In `Assets/Tutorials` |
| `TutorialManager.cs` | Persistent (GameManagers), `ISaveable` ("Tutorials"). `TryShow(topic)` shows it once per save. Stops time and restores what it found; `IsOpen` for anything reading input behind it (capture wheel, dex pages, tablet keys). Escape: `UIManager.HandleEscape` |
| `TutorialPanelUI.cs` | The screen, on its own canvas above all others (HubCanvas 0, Overlay 45, UI Canvas 52) |

`TryShow` is called by `UIManager` (Inventory, CritterDex), `PotionMaker` / `BrewingStationUI.Open` (Cooking),
`CreatureTransformStationUI.Open` (Processing), `Shop` (either screen) and `CaptureMinigameController.BeginCapture`.

## Cross-cutting dependency notes

- `ExpeditionMealManager` is read by: `CreatureAI` (Shiny/Soothing on rarity
  roll and flee/detection, Ingredient Power roll and Chrono Power's
  per-capture bonus on a successful capture), `Spawner` (Encounter + scent
  bias + population cap), `CaptureMinigameController` (Capture power).
  `CreatureTransformStationUI` no longer reads it at all — Ingredient Power
  resolves at capture time now, not transform time (see decision log).
- `PlayerStateManager` is called by every popup's `Open()`/`Close()`. If you
  add a new popup, use it — don't hand-roll freeze logic again.
- `SceneTransitionManager` is called by `RunSummaryUI` (end of run, via the
  summary), `ExpeditionTimeIndicator` (fallback when there is no summary) and
  `ExpeditionMealSelectionUI` (start of run). Route any other scene changes
  through it too, for the fade and the player freeze. Scene names the code
  branches on live in `SceneNames`.

## World grid: scene exits and player spawns

| Script | Role |
| --- | --- |
| `World/SceneExit.cs` | Exit to a neighbouring scene (press E or walk-in trigger); names the target scene and the spawn ID there. Uses `SceneTransitionManager.TransitionToScene(scene, spawnId)` |
| `World/ScenePlayerSpawns.cs` | One per scene: `PlayerSpawnPoint[]`, index = spawn ID. On Start consumes `SceneTransitionManager.ConsumePendingSpawnId()` and places the player (`FirstPersonController.PlaceAt`); no/unknown ID = default position |
| `World/PlayerSpawnPoint.cs` | Marker on the spawn prefab - position + facing (forward) |

`PlayerHealth` and `InventoryManager` start a new run only when entering an expedition scene from the hub, so the clock and captures carry across grid scenes.

## Settings (player options)

| File | Notes |
|---|---|
| `Settings/GameSettings.cs` | Static, no scene object. Loads from PlayerPrefs and applies before the first scene (`RuntimeInitializeOnLoadMethod`), audio again on the first frame. `Set*` apply immediately and stage to PlayerPrefs; `Save()` flushes (panel close, app quit). Read-only values for gameplay: `MouseSensitivity` (multiplier, read by `FirstPersonController.HandleLook`), `CurrentLanguage` + `LanguageChanged` (saved only, nothing translated yet). |
| `Settings/GameSettingsConfig.cs` | `Assets/Resources/GameSettingsConfig.asset` (loaded by name). Mixer refs + exposed parameter names, volume defaults, sensitivity range/default. |
| `Settings/SettingsMenuUI.cs` | The panel. Optional refs to each row's control (Option prefab: Dropdown/Toggle/Slider). Fills dropdown options and slider ranges in code, writes changes straight to GameSettings, `Open`/`Close` (Escape / gamepad B closes, an open dropdown list first). Highlights the focused row. Doesn't freeze the player. |

Audio routing: Music.mixer and SoundFX.mixer output into Master.mixer's Master group; each mixer exposes its Master
volume (`MasterVolume`, `MusicVolume`, `SFXVolume`). An AudioSource only obeys a slider if its Output is set to that
mixer's group.

`Audio/SoundFXManager.cs` (persistent, lowercase `instance`) plays one-shot sounds from a pool of copies of its Sound
Object (`prewarmCount` made up front, more added on demand) - no AudioSource object is created or destroyed per sound.
A Single scene load stops what is still playing. `UI/WorldRenderPause` (static, counted Pause/Resume) stops the main
camera drawing the level behind a full-screen popup - the camera stays enabled for `Camera.main` users, and
post-processing stays on (toggling it costs a hitch).

## Save system (Save/)

Easy Save 3 does the file I/O. One file per slot: `persistentDataPath/Saves/Slot1..3.es3`; global settings in
`persistentDataPath/Settings.es3` (`SettingsStore`, used by `GameSettings`).

| File | Role |
|---|---|
| `ISaveable.cs` | `SaveKey`, `Save(SaveSection)`, `Load(SaveSection)`. Implemented by InventoryManager ("Critters": held critters + dex progress + dex "new"), ToolInventoryManager ("Tools": slot layout + equipped), ResourceInventoryManager ("Ingredients": stacks in display order), MealInventoryManager ("Meals": bowls without sprites + shared capacity), MoneyManager ("Money"), DialogueManager ("Dialogue": started conversations) |
| `SaveSection.cs` | A section's view of the slot file (keys prefixed "Key."), `Version` for migrations, asset ID helpers |
| `SaveAssetDatabase.cs` (+ `Editor/SaveAssetDatabaseBuilder.cs`) | `Resources/SaveAssetDatabase.asset`: asset GUID <-> CreatureData/ToolData/ResourceData/DialogueData, plus MealVisualConfig. Rebuilt automatically on entering Play mode and before builds |
| `SaveSystem.cs` | Static: slot paths, `GetSlotInfo`, `FirstEmptySlot`, `MostRecentSlot`, `DeleteSlot`, and the menu -> game hand-off (`RequestNewGame/RequestLoad`, consumed by SaveManager) |
| `SaveSlotInfo.cs` | Slot summary for the menu ("Meta.info"): slot, last played, play time, version |
| `SaveManager.cs` | Persistent (GameManagers). `Start`: consumes the request - load, or new game (written a frame later to claim the slot). Autosave a frame after the Hub loads coming from an expedition; also when leaving from the Hub (GameSession). Counts play time (unscaled). Each save: fresh ES3File of every section -> backup of the old file (.bac) -> write (temp file + swap). Load falls back to the backup |
| `UI/SaveSlotMenuUI.cs`, `UI/SaveSlotEntryUI.cs`, `UI/HoldToConfirmButton.cs` | Main menu slot sub-menu: rows, back button, hold-to-delete, overwrite prompt. `MainMenuController.NewGame` and `OpenLoadGame` both open it; choosing a row (click or Submit) acts at once. New Game: empty starts, taken prompts. Load: loads it, empty rows are disabled |

## Menu navigation (main menu)

| File | Role |
|---|---|
| `UI/MenuNavigation.cs` | One per menu canvas (added by `MainMenuController`). One focused control at a time, shared by mouse hover, keyboard and gamepad; restores lost focus, scrolls to it, gives it a visible look. Statics for panels: `Focus`, `LinkVertical`, `LinkPair`, `CreateBackAction`, `Modal`. Used by `SaveSlotMenuUI` and `SettingsMenuUI`; in-game popups don't use it yet |
| `UI/FocusScale.cs` | Grows a focused button a little (Yes/No, delete) |

## Shaders

| File | Role |
|---|---|
| `Assets/Shaders/WorldSizeTiling.shadergraph` (+ `.hlsl`) | Lit shader (`ShinyHunt/WorldSizeTiling`) for tileable textures: constant tile size in metres whatever the object's scale. Ignores UVs (box/triplanar projection). `World Aligned` off = sticks to the object, on = seamless across neighbouring pieces. Property names match URP/Lit, so a material keeps its maps when switched |

## Localization

Unity's Localization package (`com.unity.localization`, uses Addressables). Languages: English (source), Spanish,
Catalan; missing translations show English. English is written where it always was (labels, data assets,
`GameTexts.asset`), then **Tools > ShinyHunt > Localization > Link Text To Tables** updates the tables and the links.
The Settings language dropdown isn't connected yet; test with the language menu in the Game view.

| File | Role |
|---|---|
| `Localization/TextLinks.cs` | Hidden `textLinks` field on data assets and UI components with texts of their own: `Get(english)` gives the text in the current language. Unlinked, edited since, or untranslated = what was typed. |
| `Localization/GameTexts.cs` | `Assets/Resources/GameTexts.asset`: every text the code itself shows (messages; rarity, family, scent and power names). |
| `Localization/Editor/LocalizationTextLinker.cs` | The Link tool. Runs the collector, adds a Localize String Event to fixed labels (in their prefab or scene), fills `textLinks`. |
| `Localization/Editor/LocalizationTextCollector.cs` | Collect only (read-only for the game). Creates what's missing in `Assets/Localization`; tables `UI`, `Creatures`, `Items`, `Dialogue`. New text fields: a line in `AssetRules` or `ComponentRules`. |
| `Localization/Editor/CollectedTextLog.cs` | `Assets/Localization/Editor/CollectedText.asset`: which text went to which entry, where it's used, which labels the tool linked. Commit it with the tables. `skippedScenes` = build scenes to ignore. |
| `Assets/Localization/Editor/CollectReport.txt` | The last run: added, changed, linked, unused, translations to check, skipped labels. |

Show data through `DisplayName` / `DisplayDescription` / `DisplayNote` / `GetLine` / `GetLabel`, never the raw fields.
Text set by scripts changes language the next time it's shown; linked labels change at once.
