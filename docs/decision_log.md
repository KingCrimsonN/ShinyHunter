# Decision Log

Reasoning behind non-obvious choices, so they don't get "fixed" back into a
bug later. Append-only going forward — add an entry whenever a "wait, why is
this weird" moment gets resolved during review or a new session.

## Never mutate a shared ScriptableObject asset at runtime

Early `CreatureAI` rolled a creature's rarity by writing `data.rarity = X`
directly onto the `CreatureData` asset. Since every instance of a species
shares the same asset, two creatures of the same species active at once
would stomp each other's rolled rarity, and the asset would stay dirtied in
the Editor. Fixed by keeping rolled rarity as a private field on `CreatureAI`
itself. This is now the standing rule for ALL runtime-varying data derived
from a shared asset — see `CLAUDE.md` convention #1.

## Capture chance moved out of CreatureAI and into an explicit parameter

Originally `CreatureAI.TryCapture()` rolled against its own
`CreatureData.baseCaptureChance`. Once the capture minigame (wheel) was
built, the chance needed to come from the player's performance (hits/total)
instead, so `TryCapture` now takes an explicit `float captureChance`
computed by whoever is resolving the attempt. `baseCaptureChance` is left on
`CreatureData` but unused, in case it gets folded back in as a per-species
multiplier later.

## Tool consumption signaled via an event, not a UseTool() return value

First attempt: `UseTool()` returned `bool`, and `ToolEquipController`
removed one from the inventory stack the instant it returned `true`. This
broke the VoodooDoll tool, whose actual "commitment" (throwing, starting the
capture minigame) happens asynchronously inside a coroutine — the inventory
removal triggered an immediate unequip/destroy sequence that killed the
doll's GameObject mid-coroutine, producing a null reference. Fixed by adding
`ToolBehaviour.OnConsumed` (an event), raised by the tool itself whenever
it's actually safe — synchronously for simple tools, or as the last line of
a coroutine for tools like the doll.

## Scene transitions need a persistent fade

`ExpeditionTimeIndicator` originally owned its own blackout `CanvasGroup`
and called `SceneManager.LoadScene` from inside its own fade coroutine. Once
the hub became an actual separate Scene (not just a teleport within one
scene), this broke: loading a new scene destroys the current scene's
GameObjects, killing the coroutine (and the CanvasGroup) before the
fade-back-in half could run. Fixed by moving the fade into a dedicated
persistent `SceneTransitionManager` that survives the load.

## Dialogue choices dispatch by string ID, not embedded UnityEvents

A dialogue choice needing to trigger real functionality (open the transform
station, give money) could have used a `UnityEvent` serialized directly on
the `DialogueChoice` data. Rejected: `DialogueNodeData` is meant to be a
reusable data asset, and a `UnityEvent` pointing at a specific scene object
only works for that one scene/session. Instead, choices carry a plain
`actionId` string; `DialogueManager` fires it as an event, and a
scene-specific `DialogueActionRouter` (or equivalent) does the actual
dispatch via a switch statement. Keeps dialogue data fully portable.

## Freeze-then-act ordering in DialogueManager.SelectChoice

A choice that both ends the dialogue AND triggers an action that itself
freezes the player (e.g. opening another popup) needs the dialogue's own
`EndDialogue()` (which unfreezes) to run BEFORE the action fires (which may
re-freeze) — not after. Otherwise the dialogue's unfreeze would run last and
incorrectly override the action's freeze. This ordering is why
`SelectChoice` resolves the node transition first, then fires
`OnChoiceAction` second.

## Ingredient Power resolves at transform time, not capture time

The stew modifier "chance of double resources from a creature" naturally
reads as a per-capture roll. But `InventoryManager` only tracks counts per
(species, rarity), not individual creature instances, so there's no way to
tag "this specific captured rabbit is double-yield." Rolled instead at the
point of turning creatures into resources
(`CreatureTransformStationUI.CompleteTransform`), once per unit being
transformed. Same player-facing outcome, different resolution point —
documented as a deliberate simplification, not an oversight.

## Chrono Power is banked, not applied to the current run

Its stated effect is "extra time for the NEXT expedition." Since
`PlayerHealth`'s temporary max-health modifier is cleared automatically on
every hub arrival (deliberately, for normal "one run" effects), a bonus
meant for the _next_ stew can't live there — it would be wiped before the
next stew gets picked. It lives in a separate `bankedChronoBonus` field on
`PlayerHealth` that survives hub arrival and is only consumed once, by
`ExpeditionStewManager.SetActiveStew`.

## ShopMoneyDisplayUI doesn't subscribe to MoneyManager.OnMoneyChanged

Doing so seems like the obvious way to keep the display live, but by the
time that event fires, `MoneyManager`'s total has already changed — there'd
be no "before" value left to animate the count-down from. Since nothing else
can spend money while the shop is open (player is frozen), every update this
display needs goes through an explicit `AnimateFrom(previousAmount)` call
made right before the purchase's money deduction, instead.

## Billboard sprites use a shared Lit+cutout material, not per-creature materials

Sprites needed to receive lighting and fog, which the default unlit
`SpriteRenderer` material doesn't support. Rather than authoring a material
per creature (impractical at scale), a single shader is built with its
texture property's Reference explicitly named `_MainTex` —
`SpriteRenderer` automatically feeds each instance's own sprite texture into
any material with that property name, so ONE shared material serves every
creature regardless of species/rarity/frame. No C# changes were needed for
this — purely a shader/material asset change.

## The Overlay is persistent; it shows/hides its own parts per scene

`UIManager` sits on the root of the `Overlay` prefab and calls
`DontDestroyOnLoad`, which makes the WHOLE Overlay (time/health dial, tool
hotbar, tablet, run summary, dialogue panel...) persistent. Every scene still
contains its own Overlay instance, but only the first one survives — later
ones destroy themselves in `UIManager.Awake`. Decision: keep it that way
(one shared HUD) rather than making each scene's Overlay independent, and
have `UIManager` show/hide scene-dependent parts on every `sceneLoaded`
(expedition-only: `ExpeditionTimeIndicator`, `ToolHotbarUI`; extra roots via
its inspector arrays). Consequences that look odd on purpose:

- Everything under the Overlay subscribes in `OnEnable`/`OnDisable` (with a
  `Start` fallback for the very first scene), never once in `Start`, because
  `Start` only ever runs once and objects get hidden/re-shown.
- A duplicate Overlay's components still run `Awake` before it is destroyed,
  so singleton/static setup there is guarded (`RunSummaryUI.Awake`,
  `ToolInventoryPopupUI.Awake`'s `DragIcon`) instead of overwriting the
  survivor. `ApplyButtonSounds` only hooks buttons from the surviving instance.
- Scene code must reach the HUD through `UIManager.Instance`, never a cached
  `FindFirstObjectByType<UIManager>()` (can return the doomed duplicate).
- `UIManager` holds no player references; tablet freezing goes through
  `PlayerStateManager` like every other popup.
- Per-scene overrides on the Overlay instance only take effect if that
  scene loaded first. Apply layout changes to the prefab itself.

## A capture attempt suspends the creature's stun timer

The capture wheel used to hand the creature a 5 s stun (`StartCapture(5)`)
while the wheel itself runs 5 s plus a 0.5 s end-of-minigame delay. Any
attempt that ran the timer out (or finished its last hit after ~4.5 s) reached
`TryCapture` after the creature had already recovered, and the result was
silently discarded. `StartCapture()` now just flags `captureInProgress`;
`TickStunned` doesn't count down while it's set, and any transition out of
`Stunned` (a failed capture sends it fleeing) clears it. The creature stays
stunned exactly until the attempt is resolved.

## ForceEndMinigame leaves the player frozen

`RunSummaryUI` force-ends an in-progress capture and immediately opens its
own popup. `EndMinigame(forceEnd: true)` therefore does NOT unfreeze (it used
to unfreeze and the caller re-froze, which flickered the cursor), and
`ForceEndMinigame` also cancels a normal end that was already pending in the
0.5 s delay window — otherwise that pending end would fire later and unfreeze
the player behind the summary popup. `cooldown`/`ending` are reset on begin
and end, since `StopAllCoroutines` can kill `CoolDown()` mid-flight.

## SceneTransitionManager freezes the player for the whole transition

`TransitionToScene` now returns `bool` (false = a transition is already
running, or the scene isn't loadable) and freezes the player from the start of
the fade until the new scene has loaded. Callers must NOT unfreeze before
transitioning — `ExpeditionStewSelectionUI.Confirm` hides its popup but stays
frozen, and `RunSummaryUI` likewise. `PlayerStateManager.OnSceneLoaded`
re-applies the frozen state to the new scene's player, so there is no window
where the player can move (or reuse the door, consuming a second stew and
stacking `AddTemporaryMaxHealth`). `Confirm` starts the transition BEFORE
consuming the stew, so a failed transition doesn't lose it.
`ExpeditionTimeIndicator` no longer has its own blackout/`LoadScene`; it
previously reintroduced the destroyed-coroutine bug the persistent fade fixed.

## ToolInventoryManager.SortSlots copies values, not slot references

`ToolSlot` is a class and the sort's rewrite loop overwrote the same slot
objects it was still reading from, duplicating/deleting items whenever a
sorted item moved to a lower index. It now copies `(data, count)` out first.

## Per-run tracking resets when an expedition scene loads (InventoryManager)

`InventoryManager.ResetRunTracking()` used to be called from
`PlayerCapture.Start()`, only when the scene was `"Hub"`. But `PlayerCapture`
is disabled on the hub's player (`m_Enabled: 0`), so `Start` never ran there,
and expedition scenes skipped it because of the `"Hub"` check - the tracking
was never reset and every run summary included all earlier runs' creatures
(and their reward). It now lives in `InventoryManager` itself, on
`sceneLoaded` for any non-hub scene, so it can't be skipped by a disabled or
missing player component.

## Creature targeting is aim-cone based and shared (CreatureTargeting)

The doll used a thin `Physics.Raycast` and the stick a `SphereCast`, both
against a `creatureLayer` mask that is set to Everything (creatures are on
Default). Physics returns the FIRST collider of any kind - terrain, trees,
grass, props - and "not a creature" was treated as a miss, so looking straight
at a creature could fail. The doll (range 3-4) and stick (2.5) also disagreed
about range, and one click fires BOTH (a click swings the stick, which stuns,
and throws the doll, which captures ~0.4 s later if the creature is stunned).
`CreatureTargeting.TryFind` now works from the creatures themselves
(`CreatureAI.Active`) and an aim cone: closest to the crosshair wins, range is
measured to the nearest point of the creature's bounds, and other colliders
can't interfere. Both tools use it with the same aim forgiveness. It has no
line-of-sight check on purpose (a check against an Everything mask would bring
the original false blocking back) - add one with a dedicated occluder mask if
needed. `CaptureTargetIndicator` (a code-built ring, created by the doll while
held) shows the result: red = too far, yellow = in reach but not stunned (the
click's stick swing will stun it - only valid within the stick's reach too),
green = ready. `ToolBehaviour.Update` was renamed `OnHeldUpdate` (a virtual
named `Update` ran twice per frame). `CaptureMinigameController.BeginCapture`
returns whether it started, and the doll is only consumed if it did.

## Stew carousel slides a track, it doesn't rebuild the layout

The carousel panel (`Horizontal Carousel`) has a visible background image and
its own `HorizontalLayoutGroup`, so moving the panel or its entries directly
would either move the background or fight the layout group. Bowls are
spawned into a runtime-created `CarouselTrack` child (which copies the
panel's spacing / top+bottom padding / alignment so the look still follows
the panel's inspector settings, and is ignored by the panel's own layout
group). The selected bowl's measured centre is what the track eases toward
(`SmoothDamp`), so the selected bowl is always in the middle and Next/Previous
slide the whole row. Not looped: the buttons disable at either end. Entries
scale/highlight by their continuous distance from the centre (`SetFocus`).
A `StewCarouselEntryUI` placed under the panel at design time is treated as
a layout preview and hidden at runtime (it used to sit beside the real ones).

## The default stew (Auntie's Stew) is not a bowl

The exit carousel must never be empty, so a built-in stew is always offered.
It is deliberately NOT stored in `StewInventoryManager`: it takes no bowl
capacity (so it can't make "all bowls full" block brewing), it doesn't appear
in the bowl inventory panel, and it is never consumed. `StewInstance.isDefault`
marks it; `ExpeditionStewSelectionUI.Confirm` skips `RemoveStew` for it and
otherwise runs the exact same `SetActiveStew` path (so time and any banked
Chrono bonus apply normally). It is appended LAST in the carousel, so the first
selection is a real bowl when the player has any. Its numbers (name, time,
scents, icon) live on `StewCalculationConfig`, per the balance-in-config
convention, and `ExpeditionStewManager.GetDefaultStew()` builds a fresh runtime
`StewInstance` from them on each call - the shared config asset is never written
to. It has no modifier by design; the point is a safe baseline, not a build.

## Scrollbar handles have a fixed size (FixedSizeScrollbarHandle)

A `ScrollRect` writes `Scrollbar.size` (= viewport / content) whenever content or
viewport changes, and the `Scrollbar` stretches the handle's anchors to that
fraction, so the handle length varies with the amount of content (and fills the
whole track when nothing scrolls). Fixed handle art needs a constant length that
still travels the full track. `Scrollbar.size` isn't virtual and the anchors are
driven by Unity, so rather than fight that, `FixedSizeScrollbarHandle` puts
`size` back to a fixed value AFTER the ScrollRect has written it
(`DefaultExecutionOrder(1000)`, applied in `LateUpdate`, so the wrong size is
never rendered). Scroll position (`value`) stays ScrollRect-driven, and Unity's
own drag handling reads the same fixed size, so dragging stays correct. Length is
in canvas units (`Pixels` mode, converted to a fraction of the track each frame
so it survives resizing) or a fraction of the track. Every scrollbar in the
project needs the component: `Tools > Scrollbars > Add Fixed Handle To All
Scrollbars` adds it to project prefabs + open scenes (prefab-instance
scrollbars are skipped - they take it from their prefab asset). A new scrollbar
needs the component added by hand (or `Tools > Scrollbars > Add Fixed Handle To
Selected`).

## The tool hotbar rotates 3 fixed cards instead of sliding a track

`ToolHotbarUI` used to be a plain row of `EquipCapacity` (3) equal tiles with
a highlight on the equipped one. It's now a carousel: a large centered card
(the equipped/held tool) flanked by two small cards (the other two equip
slots), matching `item_slot`/`item_slot_small` art already in
`Assets/Sprites/UI/gameplay/`.

Unlike `ExpeditionStewSelectionUI`'s carousel (a track that slides
continuously through an arbitrarily long, growable list of bowls), this one
has exactly 3 possible contents, ever — the 3 equip slots. So a selection
change isn't "slide toward the newly centered item," it's a ROTATION of the
three already-visible icons between three FIXED screen positions: moving to
the next slot shifts every icon one card to the left, and the vacated right
card is filled by whatever just fell off the left (wraps around); moving to
the previous slot is the mirror. `ToolHotbarUI` tracks this with three plain
ints (which equip-slot index each position is currently showing) and rotates
them with a tuple assignment — no track, no continuous position, no
`LayoutGroup` needed. On top of the rotation, the center card's frame flashes
to an alternate sprite (`item_slot_change`) briefly, as the "now equipped"
cue.

This only has a defined shape for exactly 3 equip slots (`EquipCapacity`
changing away from 3 falls back to a plain snap, no rotation animation - see
`ToolHotbarUI.HandleEquippedChanged`). If equip capacity ever needs to grow,
this carousel needs a different design (more cards, or a sliding track like
the stew carousel), not a tweak.

## Number keys are bounded by EquipCapacity, not by the full 20-slot storage

`ToolEquipController.HandleNumberKeyInput` used to loop through all 10
number keys regardless of `EquipCapacity`, so e.g. key "4" could equip slot 3
even though only the first `EquipCapacity` (3) slots are ever shown in the
hotbar or meant to be equippable - the scroll wheel (`CycleEquipped`) was
already correctly bounded, just not the number keys. This was harmless
before (equipping an "invisible" slot just meant the hotbar didn't highlight
anything), but it breaks the new carousel's math outright: `ToolHotbarUI`
assumes the equipped index never leaves `[0, EquipCapacity)` so it can always
name the other two equip slots as "left" and "right." Fixed by binding only
as many number keys as there are equip slots.

## Creatures have hated scents (scentAversion), not just loved ones

`CreatureData.scentPreference` only ever pulled spawn weight up (creatures had
no way to be repelled by a scent). Added a parallel `scentAversion` array
(same 5-axis shape) plus a shared `CreatureData.GetScentAffinity(currentScents,
out loved, out hated)` helper, so `Spawner` and `CreatureAI` always read the
exact same match instead of each re-deriving it:

- **Spawn weight** (`Spawner.GetEffectiveWeight`): `weight *= max(0.05, 1 +
  loved - hated)`. The floor (0.05, not 0) is deliberate - a stew a species
  maximally hates should make it very rare, not literally unspawnable for the
  whole run (which could block bestiary completion with no recourse).
- **Detection radius** (`CreatureAI.EffectiveDetectionRadius`): multiplied by
  `1 + hatedScore * data.detectionAversionScale` (a new per-species tunable,
  default 1 = doubles at maximum aversion match). This is INDEPENDENT of
  Soothing Power's multiplier (a stew-modifier-type effect keyed by ingredient
  family dominance) - both stack, since they're driven by different things
  (family dominance vs. the 5-axis scent profile).

Flee speed is NOT affected by aversion (only detection range, per the ask) -
a natural follow-up if "hated scents make them flee faster too" is wanted
later. `scentAversion` defaults to all-zero on every existing `CreatureData`
asset (no aversion authored yet) - same as any newly-added serialized field -
so this is a no-op until someone fills it in per species. Note:
`scentPreference`'s values aren't actually clamped to 0-1 despite its old
tooltip claiming that (e.g. Alien.asset has 4 on one axis) - `scentAversion`
follows the same unbounded-positive-weight convention, not a hard 0-1 range.

## Stew scents: divided by cauldron capacity, not a fixed constant; 0-100 scale

Two related fixes to `StewCalculator.CalculateScents`:

1. **"1-2 ingredients reach max smell" fix.** The old formula was `1 + rawSum
   / scentPerPoint` (scentPerPoint a fixed constant, 3) - completely
   independent of how many total ingredient slots the cauldron has, so a
   couple of strong ingredients could already sum to a near-max raw value.
   Fixed by dividing by `scentPerPoint * totalCapacity` instead - using only a
   few ingredients out of the cauldron's TOTAL slot count (not how many are
   currently unlocked, and not how many are actually used, but the cauldron's
   real physical size - see below) can now only ever reach a small fraction of
   the scale, however strong those ingredients are; reaching a high value on
   one axis means deliberately filling most/all of the cauldron with
   ingredients strong on THAT axis (which also means NOT using those slots for
   other axes/modifiers - a real tradeoff). `StewCalculator.Calculate` now
   takes an explicit `totalCapacity` parameter rather than a new config field,
   so it's always the real array size (`BrewingStationUI.cauldronSlots.Length`)
   with no possibility of drifting out of sync with a separately-tuned config
   number.

   Deliberately uses the cauldron's TOTAL capacity (8), not
   `unlockedSlotCount` (starts at 4, grows via `UnlockSlot()`): using the
   currently-unlocked count would mean the exact same recipe reads as a
   WEAKER stew after the player unlocks more slots, purely because the
   denominator grew - a confusing "my old recipe got nerfed" surprise for no
   in-fiction reason. Using the fixed total means a recipe's scent is always
   computed the same way, and instead unlocking slots is what makes STRONGER
   recipes possible (a normal, legible incentive to unlock more slots).

2. **Scale changed from 1-5 to 0-100** (temporary, explicitly for balance
   visibility while tuning - a later pass will remap this to whatever's shown
   to the player). Neutral/baseline changed from 1 (the old floor) to 0 (no
   stew = no scent presence on ANY axis, `ExpeditionStewManager.GetScents()`'s
   no-stew default is now `[0,0,0,0,0]`) - this also means a stew with no
   ingredients contributing to a given axis now shows literal 0 there, not a
   nonzero "ambient" floor. Every scent consumer was updated to match:
   `Spawner`'s stew-scent normalization (`/100f`, was `/5f`),
   `ExpeditionStewManager.GetDefaultStew()`'s clamp range, and
   `StewDisplayUtil.SetScentTexts`'s format (whole numbers, not one decimal).

   `StewCalculationConfig.scentPerPoint`'s serialized value on
   `Assets/StewCalculationConfig.asset` was changed 3 -> 5 (its OLD value was
   tuned for the OLD 1-5/fixed-divisor formula and is meaningless under the
   new one) and `defaultStewScents` 1,1,1,1,1 -> 0,0,0,0,0 (matching the new
   neutral baseline) - both need real playtesting to retune properly, these
   are just sane starting points, not balanced values.

   The MODIFIER power calculation (`StewCalculator.CalculateModifier`, which
   picks ShinyPower/IngredientPower/etc. and its power 0-1) has the exact same
   "few ingredients reach 100%" characteristic (it divides by the USED
   ingredient count, so e.g. one Animal-family ingredient alone hits
   IngredientPower at full power) but was deliberately left untouched here -
   the ask was specifically about scent/"smell". Flagged as a likely-wanted
   follow-up, not done speculatively.

## Scent preference simplified to one favorite + one hated axis (dropdowns)

`CreatureData.scentPreference[5]`/`scentAversion[5]` (a weighted value per
axis) was replaced with a single `favoriteScent`/`hatedScent` pair, each a
plain `ScentType` enum (a dropdown in the Inspector - `Assets/Scripts/
Resources/ScentType.cs`, order Sweet/Fresh/Putrid/Metallic/Marine, matching
`StewInstance.scents`'s index order). A species now only ever reacts to
ONE stew scent axis for love and ONE for hate - the other three are ignored
entirely, even if the stew maxes them out. `ResourceData`'s five separate
scent fields are UNCHANGED (an ingredient still contributes to all five axes
at once - only the CREATURE side simplified).

No separate "strength" field was added - the match score is just the active
stew's value on that one axis, normalized 0-1 (`CreatureData.
GetScentAffinity`). This was a deliberate simplification, not an oversight:
the ask was explicitly "just a dropdown," and `detectionAversionScale`
(unrelated - controls how much a hated-scent match affects detection
specifically, independent of which axis is chosen) already gives per-species
tuning room. Add a per-species multiplier back if per-creature intensity
turns out to matter later.

`Spawner`/`CreatureAI` needed NO changes - both already went through
`CreatureData.GetScentAffinity()` (added in the previous "hated scents" pass
specifically so callers wouldn't need to know the internal representation),
so this simplification was fully contained to `CreatureData.cs`.

**Migration of the 8 existing CreatureData assets**: each had exactly one
clearly-dominant nonzero `scentPreference` axis, so `favoriteScent` was set to
match it losslessly (e.g. Alien's `[0,0,0,0,4]` -> Marine). `scentAversion`
had no real authored data (it was only just added, still all-zero on every
asset) - there was nothing to migrate FROM, so `hatedScent` was set to an
ARBITRARY placeholder (the next axis after favorite) purely so it doesn't
default to the same axis as favoriteScent (which would be a directly
contradictory "loves and hates Sweet" state for 4 of the 8 creatures, since
they all defaulted toward Sweet). Every creature's hatedScent still needs a
real, intentional choice from the designer.

## Modifier power also divided by cauldron capacity, not used-ingredient count

`StewCalculator.CalculateModifier` had the exact same shape of bug as the
scent calculation (see the entry above): every family-count and the rarity
sum were divided by `ingredients.Count` (how many were actually USED), so a
single matching ingredient reached ratio=1.0 - 100% modifier power - outright
(e.g. one Animal-family ingredient alone maxed out Ingredient Power; one
Legendary ingredient alone maxed out Shiny Power). Fixed the same way: divide
by the cauldron's TOTAL capacity (the same `totalCapacity` parameter
`Calculate` already threads through for scents) instead. Reaching 100% power
on any modifier now needs filling the ENTIRE cauldron with ingredients of one
family (or all at max rarity, for Shiny Power) - a deliberately rare, top-tier
outcome, matching "modifiers are supposed to be more rare."

`modifierPower`'s numeric range is UNCHANGED (still 0-1, displayed as `*100`
%) - unlike scents, this wasn't switched to a 0-100 scale, since `modifierPower`
feeds directly into half a dozen OTHER config-scale constants in
`ExpeditionStewManager` (`shinyRarityMultiplierScale`,
`ingredientDoubleChanceScale`, `encounterFamilyWeightScale`,
`chronoMaxBonusSeconds`, `captureChanceBonusScale`,
`captureMaxAutoBreakAreas`, `soothingMaxSlowdown`) that all assume a 0-1
input - rescaling would have meant retuning every one of them too, which
wasn't asked for. Only the denominator changed.

Practical consequence worth knowing: with the live config's `modifierActivationThreshold`
(0.3) and the cauldron's real capacity (8), a modifier now needs AT LEAST 3
ingredients of the same family (`0.3 * 8 = 2.4`, rounds up) in the pot before
any modifier activates at all - fewer than that and every brew is
`StewModifierType.None`. This wasn't retuned; it's a direct, intentional
consequence of the capacity-based fix, called out so it isn't mistaken for a
new bug.

## Exit-door carousel entries were invisible: entryPrefab pointed at a hidden scene object

`ExpeditionStewSelectionUI.entryPrefab` in the Hub scene was wired to the
`StewExit` object sitting directly under the carousel panel (a placed
PrefabInstance in the scene), not to the standalone `Assets/Scripts/Stews/
StewExit.prefab` ASSET - almost certainly a drag-and-drop mistake (dragging
the scene object into the field instead of the Project-window asset). This
went unnoticed until the carousel itself was built: `HideDesignTimeEntries()`
(added when the carousel was built, to hide a leftover design-time preview
entry sitting in the panel) disables any `StewCarouselEntryUI` under
`carouselParent` - which includes that very `StewExit` object, since it's
what `entryPrefab` actually points to. `Instantiate()` copies its source's
active state onto the clone, so every spawned carousel entry (bowls AND the
default stew) came out disabled - not just missing an icon, invisible
entirely, which read as "the stew image doesn't appear."

Fixed in code: `BuildCarousel()` now explicitly force-activates each spawned
entry right after `Instantiate()`, so it no longer matters what state the
`entryPrefab` reference's source object happens to be in. This is written to
be correct regardless of the underlying wiring mistake, but the wiring itself
is still worth fixing directly in the Editor (rewire `entryPrefab` to the
actual `StewExit.prefab` asset) - as-is, deleting that specific scene object
would leave `entryPrefab` null and break the carousel outright.

## Spawner population scales with scent strength

`Spawner.populationCap` is now a MAXIMUM reached only at full scent strength.
`EffectivePopulationCap` scales it down via `StewCalculationConfig.
scentPopulationMinFraction` (0.4 by default - i.e. as low as 40% of
populationCap) when the active stew's scent is weak, up to the full cap when
it's strong. "Strength" = the loudest single scent axis (max, not average) on
the usual 0-100 scale - a stew is defined by whichever note is loudest, not a
blend, matching how `CreatureData.favoriteScent`/`hatedScent` already read
one axis at a time rather than a full profile. No stew (all axes 0) sits at
the configured minimum fraction, not zero - an expedition is never
completely empty even before the player has brewed anything. The result is
floored at 1 regardless of configuration, so a very low `scentPopulationMinFraction`
still spawns something. Recomputed live (not cached) since it's a cheap
5-element scan and the active stew is constant for the whole expedition
anyway, so there's no separate invalidation to get wrong.

## Shiny Power's rarity bonus is scoped to one family

Previously `ExpeditionStewManager.GetRarityChanceMultiplier()` (no
parameters) applied Shiny Power's bonus to every creature's rarity roll
regardless of species. It now takes the rolling creature's `IngredientFamily`
and only applies the bonus when it matches `ActiveStew.dominantFamily`
(`CreatureAI.RollRarity` passes `data.family`) - every other family rolls at
its normal odds. This makes Shiny Power consistent with every OTHER
family-scoped modifier (Ingredient/Encounter/Chrono/Capture/Soothing Power),
each of which already benefits exactly one family - except those five are
each permanently tied to ONE FIXED family (Ingredient Power is always
Animal, Encounter Power is always Stranger, etc. - both the ratio that
TRIGGERS them and the family they BENEFIT are the same fixed family). Shiny
Power stays the odd one out on purpose: it still TRIGGERS on average
ingredient RARITY (unrelated to family dominance - a recipe can be entirely
one family and never trigger Shiny Power, or mix families and trigger it),
but its BENEFIT now targets whichever family happens to dominate that
specific recipe (`StewInstance.dominantFamily`, already computed
unconditionally for every stew) rather than either a fixed family or every
creature at once.

## Every stew modifier is now scoped to a randomly-rolled family

`StewInstance.affectedFamily` (new field, `IngredientFamily`) is rolled
UNIFORMLY AT RANDOM once, whenever a modifier actually activates
(`StewCalculator.CalculateModifier` -> `RollRandomFamily`) - completely
independent of `dominantFamily` (which family had the most ingredients -
still only drives the stew's icon via `StewVisualConfig`) and independent of
whichever ratio actually triggered the modifier. Every modifier query on
`ExpeditionStewManager` now takes the relevant creature's family and checks
it against `ActiveStew.affectedFamily`:

- `GetRarityChanceMultiplier(family)` - Shiny Power (previously used
  `dominantFamily` for one pass, before this request generalized it to every
  modifier via a random roll instead).
- `TryRollDoubleIngredients(family)` - Ingredient Power (previously hardcoded
  to `IngredientFamily.Animal` only).
- `TryGetEncounterBoostFamily(out family, ...)` - Encounter Power
  (previously ALWAYS returned `Stranger`, regardless of the recipe).
- `GetCaptureChanceBonus(family)` / `GetCaptureAutoBreakCount(family)` -
  Capture Power (previously applied to ANY capture, unscoped).
- `GetSoothingMultiplier(family)` - Soothing Power (previously applied to
  ANY creature's detection/flee, unscoped).
- `ApplyChronoBonusIfMatching(family)` - Chrono Power (new mechanic
  entirely - see the next entry).

Trigger logic is UNCHANGED: which modifier activates still depends on the
same per-family/rarity dominance ratios as before (`CalculateModifier`'s
`ratios` dict, keyed by the same fixed families it always was: Ingredient
Power still triggers off Animal dominance, Encounter Power off Stranger, and
so on). Only the FAMILY THE EFFECT APPLIES TO decouples from that, via the
random roll. This means, for example, a recipe dominated by Stranger-family
ingredients can trigger Encounter Power, but that Encounter Power might end
up boosting Cold-family spawns rather than Stranger - deliberate, per the
request ("all powers should be linked to a random family").

Display now shows the family: `StewDisplayUtil.FormatModifier` produces e.g.
"Shiny Power: Bugs (73%)" (`FormatModifierName` spaces out the enum name,
`FormatFamily` maps to the informal nicknames already used in
`IngredientFamily`'s own comments - "Bugs" for Animal, "Freakies" for
Stranger; "Plants"/"Warm-Blooded"/"Cold-Blooded" were invented for the other
three and can be retuned freely in `StewDisplayUtil.FormatFamily`).

## Chrono Power grants time per matching capture, not banked for next run

Completely replaces the old mechanic (see the "Chrono Power is banked, not
applied to the current run" entry above - retired, not deleted, so the
reasoning stays visible). Old: picking a Chrono Power stew banked a flat
bonus (`modifierPower * chronoMaxBonusSeconds`) applied ONCE, automatically,
to whichever stew got picked for the NEXT expedition. New: Chrono Power does
nothing at selection time at all - `ExpeditionStewManager.SetActiveStew` no
longer touches it. Instead, `CreatureAI.TryCapture`'s success path calls
`ApplyChronoBonusIfMatching(data.family)` on every successful capture: if
Chrono Power is active and the captured creature's family matches
`ActiveStew.affectedFamily`, `PlayerHealth.AddTemporaryMaxHealth` grants
`modifierPower * chronoMaxBonusPerCapture` seconds immediately, to the
CURRENT run (the same "for one run" bucket normal potions use - it doesn't
need its own field any more). `chronoMaxBonusPerCapture` defaults to 60,
matching "up to a minute [per capture] at 100% power". `PlayerHealth`'s
`bankedChronoBonus` field and `AddBankedChronoBonus`/`ConsumeBankedChronoBonus`
methods were removed entirely - nothing else used them.

## No-tools warning at the hub exit door

`Doors.UseDoor()` now checks `ToolInventoryManager` for any tool anywhere in
the player's inventory (not just the 3 equip slots - owning a tool
un-equipped still counts) before opening the stew-selection carousel. The
STICK (`PlayerCapture`) is deliberately NOT counted - it's always available
regardless of the tool inventory, not a `ToolData` item, so "no tools" here
specifically means "nothing purchased/found yet". If nothing is found, a new
`NoToolsWarningUI` (scene-scoped to the Hub, same popup convention as
`BrewingStationUI`/`CreatureTransformStationUI`) gates the door: Yes proceeds
to open the stew carousel anyway, No just closes the warning and leaves the
player in the hub - "go back and buy tools" is left as the player's own next
move, not an automatic teleport to the shop. `HasAnyTools()` fails OPEN
(returns true, skipping the warning) if the tool inventory can't be checked
at all, so a missing/broken reference can never trap the player in the hub.

## Ingredient Power resolves at capture time, with a visible sparkle badge

Retires the "Ingredient Power resolves at transform time, not capture time"
entry above (kept, not deleted, for the historical reasoning - it explains
why this was hard before). The blocker was that `InventoryManager` only
tracked (species, rarity) -> COUNT, no way to tag "this specific captured
unit is double-yield". Resolved not by moving to full per-instance tracking
(overkill - individual captured creatures still don't need real identity),
but by adding a parallel per-stack SUB-COUNT: `InventoryManager.sparkleCounts`,
how many of a (species, rarity) stack's current stock are flagged. Flagged
units are always consumed FIRST by `RemoveCreatures` - this is what makes
"how many of the units being transformed were flagged" well-defined without
needing to track which SPECIFIC unit is which.

Flow: `CreatureAI.TryCapture`'s success path now rolls
`ExpeditionStewManager.TryRollDoubleIngredients(data.family)` immediately
and passes the result into `InventoryManager.AddCreature`'s new `doubleYield`
parameter. `CreatureTransformStationUI.CompleteTransform` no longer rolls
anything - it just reads `GetSparkleCount` (clamped to the amount being
removed, since flagged units are removed first) to compute the resource
yield, then calls `RemoveCreatures` as before.

Visible sparkle badge in both places the request asked for: `InventorySlotUI`
(regular inventory - simple `GetSparkleCount(species, rarity) > 0`, no
staging concept there) and `CreatureTransformEntryUI` (transform station,
which has TWO sides - available and staged - so `CreatureTransformStationUI`
exposes `GetAvailableSparkleCount`/`GetStagedSparkleCount`, splitting the
total sparkle count between "claimed by what's already staged" and "still in
the available pool", consistent with the same "flagged units go first"
rule). Both are a new `sparkleOverlay` GameObject field (e.g. a sparkle
graphic layered on the icon) toggled on/off - the actual art isn't something
this pass can add, see the editor setup notes.

## Capture minigame now driven by tool + creature rarity + stew (three sources)

Big rework of `CaptureMinigameController.BeginCapture`, previously a fixed
set of inspector defaults for every capture regardless of what you were
fighting or holding. Now configured from three independent sources every
single run:

- **Equipped tool** (`ToolData`, new fields): `minigameTimeLimit`,
  `minigameAttemptCount` (needle/nail count - now DECOUPLED from barrier
  count, previously the same number), `barrierSpeedMultiplier`,
  `extraIngredientChance`, `bonusFamily` + `bonusFamilyCaptureChance`. Read
  once at `BeginCapture` and cached (`equippedToolForThisRun`) - the player
  can't swap tools mid-minigame anyway (`PlayerStateManager.Freeze` disables
  `ToolEquipController` for the duration), so there's nothing to gain from
  re-fetching later, only a risk of reading something stale.
- **Creature rarity** (new `CaptureMinigameConfig` asset, indexed 0-3 =
  Normal/Uncommon/Rare/Legendary = the request's "Regular/Sparkling/Shiny/
  Radiant" - assumed to be the SAME 4-tier system with flavor names, not a
  5th axis - flag this assumption if wrong): barrier count, barrier width,
  whether barriers orbit the wheel at all (only Rare/Legendary do, per spec),
  and their base orbit speed (Legendary faster than Rare).
- **Active stew**: Capture Power's existing family-scoped bonus/auto-break,
  plus two NEW family-scoped effects - `GetCaptureTimeBonus` (extra seconds
  added to the tool's time limit) and `GetHitPowerBonus` (multiplies weapon
  damage, applied by `PlayerCapture`, not the controller).

`ICapturable` gained `Rarity` (so the controller can read it without needing
a full `CreatureData` cast) and `OnHit()` became `OnHit(float damage)` (see
the creature-health entry below).

`CaptureMinigameConfig` is referenced by `CaptureMinigameController`
(SerializeField, like `StewCalculationConfig` on `ExpeditionStewManager`),
NOT by `CreatureAI` directly - `CreatureAI` reads health values through
`CaptureMinigameController.Instance.GetMaxHealthForRarity()` /
`GetFailedCaptureHealthRestoreFraction()` instead of holding its own
reference. This was deliberate: `CaptureMinigameController` is scene-scoped,
NOT persistent (freshly created per expedition scene, unlike
`ExpeditionStewManager`), so `CreatureAI.Awake()` reading it directly would
race against scene-load order. Dodged entirely by reading health LAZILY
(`CreatureAI.CurrentHealth`'s nullable backing field only initializes on
first access) - by the time anything can actually hit a creature, the player
has had to walk up to it, so the scene (and `CaptureMinigameController`) has
long since finished loading. No new per-prefab wiring needed on the 8
creature prefabs as a result.

**Moving barriers** (`CaptureHitAreaUI.UpdateAngle`, `CaptureMinigameController
.TickBarrierOrbit`): all active (not-yet-hit) barriers orbit together as ONE
RIGID RING - a single direction (rolled once per minigame, not always
clockwise) and speed shared by all of them, so their relative spacing never
changes and they can never drift into overlapping each other however long
the wheel runs (a design choice: independent per-barrier movement would need
continuous overlap re-validation, which felt like needless complexity for a
mechanic that's about ADDING difficulty, not more collision logic). Each
barrier remembers its own spawn-time `BaseStartAngle`; every frame the
controller computes `BaseStartAngle + orbitOffset`, so there's no compounding
drift from repeatedly rotating a live value. A barrier STOPS moving once hit
(`TickBarrierOrbit` skips `IsHit` ones) - a deliberate visual "this one's
done" marker, not strictly requested but a natural fit for existing "broken
edge" hit feedback.

**Tool's `extraIngredientChance`** reuses the EXACT SAME sparkle/double-yield
mechanic Ingredient Power added (`InventoryManager.AddCreature`'s
`doubleYield` flag) rather than inventing a parallel bonus-ingredient system
- a successful capture rolls the stew's Ingredient Power chance first, and
only rolls the tool's own chance if that one didn't already succeed (either
is enough; no reason to roll a second, wasted chance). This means a
double-yield sparkle badge doesn't tell you WHICH source granted it, which
seems like an acceptable simplification (the design shape - "some of this
stack yields double" - is what the badge is communicating, not the reason).

## Creatures now have hit-point health, no visual bar

`CaptureMinigameConfig.healthPerRarity` (10/20/30/50 for Normal/Uncommon/
Rare/Legendary). `CreatureAI.OnHit(damage)` accumulates damage instead of
stunning on any hit at all like before; the creature only enters Stunned
once health reaches 0 or below. The base weapon (`PlayerCapture.baseDamage`,
10) means Regular stuns in exactly 1 hit (matching the OLD any-hit-stuns
behaviour, so nothing changes for the common case), Sparkling in 2, Shiny in
3, Radiant in 5 - scaled down if Capture Power's hit-power bonus is active
for a matching family. Already-stunned or already-captured creatures ignore
further hits entirely (no reason for a second hit mid-stun to do anything).

**Failed-capture health restore**: when a stun ends WITHOUT a successful
capture - either the stun timer just runs out (nobody engaged the wheel) or
`TryCapture`'s failure branch sends it fleeing - health resets to
`CaptureMinigameConfig.failedCaptureHealthRestoreFraction` (0.5) of BASE
(max), not a full heal and not "whatever it was" (which is always ≤0 by
definition of having been stunned). This lives in `CreatureAI.EnterState`,
checking the OLD state before it's overwritten, so it applies uniformly
regardless of which path ended the stun - the same pattern the stun-particle
cleanup already used, for the same reason (one central place instead of
duplicating logic per exit path).

Health has genuinely NO visual representation anywhere (per the request) -
no bar, no CritterDex stat, nothing. It's pure internal state.

## Post-hit dash (non-stunning hits push rarer creatures into a speed burst)

`CreatureAI.OnHit`, when a hit damages but doesn't stun, now briefly boosts
flee speed - rarity-scaled via new `CaptureMinigameConfig.dashSpeedMultiplierPerRarity`
/ `dashDurationPerRarity` (Regular gets 0 duration = no dash by default,
since it always stuns in one hit at base damage anyway; higher rarities get
a bigger, longer boost). Lives on `CaptureMinigameConfig` rather than a new
asset, since it's the same "rarity-indexed creature-combat number" shape as
health - see that class's updated doc comment.

`EffectiveFleeSpeed` applies the dash multiplier on top of Soothing Power's
existing one. Previously `agent.speed` was only SET once, on entering
`State.Flee` - a dash kicking in mid-flee (the common case: the creature is
almost always already fleeing by the time it's in hit range) would never
have taken effect until the NEXT full state transition. Fixed by having
`TickFlee` (and the new `TickAggressive` - see below) refresh `agent.speed =
EffectiveFleeSpeed` every tick instead of only on entry, matching how flying
creatures already recompute their effective speed live each frame via
`MoveTowardsFlyTarget`.

A hit that damages but doesn't stun also now forces the creature into Flee
if it wasn't already there (previously ANY hit unconditionally stunned, so
"hit while not fleeing" never happened) - getting hit is reason enough to
react, and the hit range and detection radius aren't guaranteed to be the
same value.

## Aggressive creatures: chase and attack instead of fleeing

New `CreatureData.isAggressive` (per-SPECIES toggle, not per-rarity) plus
`attackRange`/`attackCooldown`/`attackDamage`/`attackWindupDuration`. Two new
`CreatureAI.State` values, `Aggressive` (closing in) and `Attacking`
(landing a hit) - both ONLY ever reachable for `isAggressive` species,
gated in `CheckPlayerProximity`, which now branches early into a mirror
image of the existing flee logic: same `detectionRadius` to notice the
player, same `fleeDistance` threshold to give up and go back to Idle (reused
as-is rather than adding parallel aggression-specific radii - "the distance
this species reacts at" doesn't need a second definition depending on
whether the reaction is fleeing or charging).

`TickAggressive` is a literal mirror of `TickFlee` - moves TOWARD the player
instead of away, re-targeting every frame the same way (matches the
existing convention there, not a new one). It also reuses `fleeSpeed`/
`EffectiveFleeSpeed` as the chase speed rather than adding a separate
per-species field - one "urgent movement" speed number covers both fleeing
and charging, since a species is only ever doing one or the other.

Landing an attack (`EnterState(State.Attacking)`) applies `PlayerHealth
.TakeDamage(attackDamage)` immediately, not at the end of the windup -
`attackWindupDuration` is purely how long the creature holds still
afterward (animation + "recovery"), not a telegraph before the hit connects.
`attackCooldownTimer` is set at the same moment and ticks down independent
of state (alongside the dash timer, for the same reason: shouldn't pause
just because a stun briefly interrupts the chase), so the cooldown is
strictly time-based, not "time spent actively chasing".

A hit that damages but doesn't stun is a NO-OP for aggressive creatures
(`OnHit` returns early on `data.isAggressive` before the dash/forced-flee
logic) - they keep pressing the attack unaffected rather than fleeing or
dashing, which would contradict the whole point of being aggressive. This
wasn't explicitly specified either way; flagged as the interpretation taken.

New `CreatureAnimState.Attack` (appended at the END of the enum - inserting
would have shifted every existing authored `CreatureVariantVisuals` clip's
serialized `state` index). Only aggressive species ever play it; chasing
itself reuses the existing `Move` animation rather than adding a dedicated
"chase" state, since only the ATTACK was asked to have its own animation.

## Dash gained an instant "blink" before the speed boost

`CaptureMinigameConfig.dashBlinkDistancePerRarity` (new, alongside the
existing speed/duration arrays) - the moment a dash triggers, the creature
is instantly repositioned a short distance in the flee direction (`OnHit` ->
`BlinkAway`), THEN the eased speed boost takes over for the rest of the
dash's duration as before. This is what makes it read as a snappy "dash"
rather than just a quiet speed-up - the instant hop is the visible feedback.

`GetFleeDirection()` was factored out of `TickFlee` (previously computed
inline) so `BlinkAway` uses the EXACT same "away from player" direction the
ongoing flee target does - the blink and the flee that follows it always
point the same way, not two independently-computed directions that could
disagree.

Ground/swimming creatures blink via `NavMeshAgent.Warp` (sampling the
NavMesh first), not a direct `transform.position` set - a raw position
write would fight the agent's own internal tracking (same category of
problem noted elsewhere in this codebase for the player's CharacterController).
Flying creatures set `transform.position` directly, consistent with how
they're moved everywhere else (`MoveTowardsFlyTarget`).

## Aggressive creatures hold position once in attack range

`TickAggressive` used to only stop closing the distance if BOTH in range AND
off cooldown - meaning a creature that reached attack range while still on
cooldown kept walking, potentially straight through the player. Fixed by
splitting the check: entering `attackRange` at all now stops movement
(`agent.isStopped = true`, or for flying creatures simply not calling
`MoveTowardsFlyTarget`), and ONLY THEN checks cooldown to decide whether to
actually swing. On cooldown, it just waits at range instead of attacking or
drifting closer; movement only resumes once the player leaves attack range
again. Combined with `EnterState(State.Attacking)`'s existing `isStopped =
true`, an aggressive creature is now stationary for its entire time within
attackRange, not just during the swing itself.

## Use cooldowns on the stick and on tools; doll projectiles tracked per throw

Stick: `PlayerCapture.hitCooldown` (0.5s, serialized like `baseDamage`/`hitRange`)
gates the whole swing - animation, sound and damage - not just the damage.
Tools: `ToolData.useCooldown` (default 1s) enforced in
`ToolEquipController.TryUseCurrentTool` via a single `nextUseTime`. It's one
cooldown for the whole hand, not per tool, so swapping tools can't dodge it;
it isn't started when nothing is held. Uses `Time.time`, so it pauses with the
tablet's `timeScale = 0`. The cooldown lives on the controller (runtime
state) and only its duration on the shared `ToolData` (config), per
convention #1.

Doll bug: `VoodooDoll` kept its in-flight projectile in ONE field, but each
throw is its own coroutine. A second throw overwrote the reference, orphaning
the first projectile forever (the first coroutine then destroyed the SECOND
one instead). Each throw now owns a local reference, and a `HashSet` of all
in-flight projectiles lets `OnDestroy` clean up whatever's still flying if the
tool is unequipped mid-throw.

## CritterDex folded into the tablet; grid/detail rebuilt from scratch

The dex was a leftover from before the tablet existed: a standalone popup
toggled by `J`, setting `Time.timeScale`/cursor state directly rather than
going through `PlayerStateManager` like every other popup (convention #5).
Moved into `UIManager` as a fourth page (`critterDexPage` /
`ShowCritterDexPage()`, alongside Inventory/Map/Settings) - `CritterDexUI`
lost its popup/freeze/cursor logic entirely and now only wires the grid's
selection into the detail panel, same shape as every other tablet page's
controller. `UIManager`'s three `Show*Page` methods were also collapsed into
one shared `SetActivePage` helper rather than duplicating the four-way
mutual-exclusion by hand a fourth time.

Within the dex page, `CritterDexTabController` adds a SECOND level of tab
switching for the future compendium sections the request named (Tools,
Ingredients, NPCs, Locations) - each is just a placeholder panel for now
(e.g. a "Coming soon" label), no script needed until they're actually built.
"Critters" is the only sub-tab with real content.

**Why it looked broken**: `CritterDexGridUI` only ever built its grid ONCE
(a `built` guard) and only refreshed lock states while the popup was open
and subscribed to `InventoryManager.OnInventoryChanged` - which, because it
lived under an inactive `popupRoot`, never even ran `OnEnable` until the
first manual open. A capture during an expedition (dex closed) never
reached it. Rebuilt to match convention #8 (grid UIs rebuild fully on
refresh) exactly like `InventoryUI` does: subscribe in `OnEnable`, full
rebuild immediately and on every future `OnInventoryChanged` while the panel
is enabled. This is also what makes item 2 (dex updates the moment a
critter is captured) actually true now, not just while it happens to be open.

**Rarity frame on grid entries** (new): shows the frame for the HIGHEST
rarity of that species caught so far, styled like `InventorySlotUI`'s
existing rarity frames - the species icon itself stays the Normal-rarity
artwork; only the frame communicates "you've caught a Legendary of this."
Computed by checking `InventoryManager.GetCount` from Legendary down to
Normal per species on each grid rebuild (cheap - a handful of species x 4
checks).

**Detail panel now has two independent levels** driven by which rarity
button is selected: species-level fields (family via
`StewDisplayUtil.FormatFamily`, name, description, favorite/hated scent -
replacing the OLD detail panel's stale 5-axis `ResourceData` scent readout,
left over from before the scent-simplification pass in an earlier session)
stay fixed once a species is picked; rarity-level fields (portrait,
ingredient-drop icon+name) switch with the rarity buttons and silhouette
independently PER RARITY (a species caught only as Normal shows a real
Normal portrait but a silhouetted Legendary one) - `CritterDexRarityBadgeUI`
changed from a static "have I caught this" readout into a clickable
selector accordingly; its old count display (`x3`) was dropped since the
badges are navigational now, not informational - flag if you want it back
elsewhere.

**Family filter**: `CritterDexFamilyFilterUI`, one explicit method per
`IngredientFamily` value (5 families - a small fixed set, so hand-wired
buttons rather than a dynamically generated list, matching how `UIManager`'s
own tablet-page buttons are wired). Filtering preserves the current
selection if it's still visible, otherwise falls back to the first visible
entry, rather than always resetting to the top of the list.

## Per-tab tablet shortcuts (I/M/J + Escape)

`UIManager.Update` now has one shortcut key per tab: I -> Inventory, M ->
Map, J -> CritterDex, Escape -> Settings. All four go through one shared
`HandleTabletShortcut(page, showPage)`: closed -> opens straight to that
page (behind the same "don't open over another frozen popup" guard
`ToggleTabletUI` already used - factored out into `CanOpenTablet()` so both
share it rather than duplicating the check); open on a DIFFERENT page ->
just switches to this one; open on THIS SAME page -> closes, so each key
doubles as its own close shortcut (matches how `I` already behaved).

Escape is the one exception, kept as an explicit branch rather than routed
through `HandleTabletShortcut` from the top: it closes the tablet
UNCONDITIONALLY if it's open, regardless of which page is currently
showing, THEN falls through to "open to Settings" only once already closed
- the universal "back" key, not just Settings' toggle.

Incidental fix: the old Escape handler had `if
(CreatureTransformStationUI.Instance != null) ToggleTabletUI();` before
unconditionally calling `ShowSettingsPage()` - a leftover check that doesn't
actually test whether anything is OPEN (the station's Instance is set the
whole time its scene-scoped object exists, not just while its popup is
showing), so in expedition scenes (no transform station in that scene at
all) Escape would silently activate the Settings page without ever opening
the tablet - invisible, no visible effect. Removed as part of implementing
the explicit Settings shortcut properly.

## Fixed: CritterDexGridUI could destroy its own ScrollView

`CritterDexGridUI.Refresh()` destroys every child of its grid-parent
transform before rebuilding. The field meant to hold that transform
(`gridParent`, meant to be the ScrollView's Content object) used to fall
back to THIS COMPONENT'S OWN `transform` whenever left unassigned in the
inspector. If `CritterDexGridUI` sits on a panel that also parents the
ScrollView itself (a very natural way to build it, and what the class doc's
"attach to the panel that HOLDS the grid" advice invites), an unassigned
field meant the ScrollView (Viewport, Content, Scrollbar, all of it) got
destroyed the moment the page opened and `Refresh()` ran - reported as "the
ScrollView and content get removed, entries spawn in the wrong place without
size" (no Grid Layout Group parent left to size/position them once their
real Content object was gone).

Fixed by removing the fallback entirely: `Refresh()` now requires
`gridParent` to be explicitly assigned and logs an error + refuses to
rebuild (touching nothing) if it isn't, rather than silently guessing wrong.
A miswired reference is now loud and harmless instead of quiet and
destructive.

## CritterDex: caught-forever tracking, unwanted auto-open, single frame

**Transforming a creature un-discovered it in the dex.** The dex's "is this
unlocked" checks used `InventoryManager.GetCount`/`GetTotalCount`, which
read CURRENT STOCK - once every unit of a species+rarity was transformed
into resources, the count dropped to 0 and the dex treated it as never
caught. `InventoryManager` already had exactly this problem solved at the
SPECIES level (`everCapturedSpecies`, a HashSet that's only ever added to,
feeding the run-summary "new species" stat) - added the missing per-RARITY
equivalent (`everCapturedRarities`) and two `HasEverCaptured` overloads, and
switched every dex "unlocked"/"owned" check to them instead of
GetCount/GetTotalCount. Current-stock counts stay exactly as they were for
everything else (inventory display, transform station) - only the dex reads
the new persistent tracking.

**The detail popup was opening on its own.** `CritterDexGridUI.Refresh()`
used to auto-select the first visible entry whenever nothing was selected
and fire `OnSpeciesSelected` for it - meaning ANY refresh (opening the dex
tab, switching a family filter, an inventory change while the dex happened
to be open) could pop the detail panel open, since `CritterDexDetailUI.Show`
activates its own GameObject. Fixed by making refreshes silent: a refresh
now only re-applies the grid highlight if the previously-selected species is
still visible (no event fired either way), and `OnSpeciesSelected` fires
ONLY from an actual entry click. The user's own `Show`/`Hide` addition
(toggling the panel's own GameObject) is the correct, complete popup
open/close mechanism and needed no changes - the bug was entirely upstream
in what was triggering `Show` unprompted, not in `Show`/`Hide` themselves.

**Grid entry frame simplified.** Dropped the per-rarity frame-sprite
swapping added in an earlier pass (`rarityFrames[]`, "highest rarity
caught") - `CritterDexEntryUI.frame` is now one fixed sprite, tinted the
same silhouette color as the icon, no rarity distinction in the grid at all.

## Fixed: interaction prompt stayed visible while a popup was open

`Interactor.Update()` set a local `hitSomething = true` as soon as its
raycast found an interactable, BEFORE checking whether E was pressed. The
E-press branch called `HideInteractionText()` after `Interact()` - but
`hitSomething` was still true, so execution fell straight through to the
`if (hitSomething) ShowInteractionText(...)` a few lines later, on the SAME
frame, undoing the hide immediately. It ever looked hidden only because
`Interact()` (opening a shop/transform table/brewing/door popup) freezes the
player, which sets `Interactor.enabled = false` via `PlayerStateManager` -
but disabling a component mid-frame does NOT cancel its already-running
Update() call, so the prompt still got shown one more time on that exact
frame before the freeze actually stopped anything.

Fixed two ways: `Update()` now `return`s immediately after handling an
E-press, instead of falling through to the show/hide check below (fixes the
common case - Interact() called on this object, this frame). `OnDisable()`
also now explicitly hides the prompt (fixes every other path to getting
disabled - a freeze triggered by something other than this exact
interaction, e.g. a dialogue trigger volume). Applies uniformly to every
IInteractable (shop, transform table, brewing, doors) since it's all routed
through this one method - no per-interactable changes needed.

## CritterDex: closing the detail popup now clears the grid highlight too

`CritterDexDetailUI.Hide()` only ever touched the detail panel itself -
`CritterDexGridUI`'s own `selectedEntry`/`selectedSpecies` state was
untouched, so the just-viewed entry stayed visually selected after closing.
Added `CritterDexDetailUI.OnClosed` (fired from `Hide()`) and
`CritterDexGridUI.ClearSelection()`, wired together by `CritterDexUI` (which
already wires the grid->detail direction) - no new inspector wiring needed,
the existing Close button just keeps calling `Hide()` as before.

## CritterDex: closing the tablet also closes the detail popup and deselects

No new event needed for "the detail popup closes when the tablet closes" -
Unity already calls OnDisable on every active descendant when an ancestor
is deactivated, and closing the tablet (J/Esc/re-pressing the CritterDex
shortcut) deactivates `tabletUI`, which cascades down to the detail popup's
GameObject if it happened to be open. So `CritterDexDetailUI.Hide()` was
simplified to just `SetActive(false)` - the actual cleanup (clearing
`currentSpecies`, blanking the shown fields, firing `OnClosed`) moved into
`OnDisable()`, which now runs for BOTH the explicit close button and the
tablet-closing cascade, with no extra wiring for the latter.

One ordering risk this surfaced: `CritterDexGridUI` and `CritterDexDetailUI`
are separate objects both disabled by that same cascade, and Unity doesn't
guarantee which sibling's `OnDisable` runs first. If `CritterDexUI` (which
relays `OnClosed` into `ClearSelection`) happened to unsubscribe before the
detail panel's `OnDisable` fired, the grid's selection would silently fail
to clear on THIS path specifically (the explicit close-button path is
unaffected, since nothing unsubscribes mid-click). Rather than depend on
that ordering, `CritterDexGridUI.OnDisable()` now ALSO calls its own
`ClearSelection()` directly - redundant with the event on the close-button
path, but the only reliable guarantee on the tablet-closing path.

## Escape now centralized in UIManager - fixed shop/brewing/transform table

Two separate bugs, one root cause: nothing coordinated Escape across
popups. `Shop`/`PotionMaker` each ran their OWN `Update()` checking
`Input.GetKeyDown(KeyCode.Escape)` to close themselves, in the SAME frame
`UIManager.Update()` independently checked the SAME keypress to open the
tablet's Settings page - two separate `Update()` calls reacting to one
keypress with no defined order between them. Whichever ran first "won":
the popup's own handler closed it and called `Unfreeze()`, and if that
happened before `UIManager.Update()` read `PlayerStateManager.IsFrozen`,
the tablet's guard no longer saw anything frozen and opened Settings right
on top of the just-closed popup. `CreatureTransformStationUI` (and
`BrewingStationUI`, the actual "brewing menu" - `PotionMaker` turned out to
be a separate, older interactable, fixed too for consistency but not what
the brewing complaint was about) had NO Escape handling at all, so Escape
did nothing while they were open - `UIManager`'s guard correctly saw
`IsFrozen == true` and refused to open the tablet, but nothing else was
listening to actually close them.

Fixed by making `UIManager` the single authority over what Escape does,
and giving `PlayerStateManager.Freeze` an optional `closeOnEscape` callback
so a popup can register itself as "what Escape should close" without
needing its own key-listening code at all:

- `PlayerStateManager.Freeze(Action closeOnEscape = null)` stores the
  callback; `Unfreeze()` clears it. `TryCloseCurrentPopup()` invokes it if
  set - a no-op if the popup didn't register one (preserves old behavior
  for anything that doesn't pass a callback, e.g. dialogue, which has its
  own reasons to handle input differently).
- `UIManager.Update()` now checks Escape FIRST and unconditionally, ahead
  of the `extraOpened` early-return that gates I/M/J - it has to run even
  while `extraOpened` is true, since it's the thing that's supposed to turn
  `extraOpened` back off. `HandleEscape()` is strict priority order: tablet
  open -> close it; else something else has the player frozen -> close
  THAT via `TryCloseCurrentPopup` and STOP (never fall through to opening
  Settings while frozen, whether or not a closer was registered); else ->
  open to Settings.
- `Shop`/`PotionMaker` lost their own Escape-checking `Update()` entirely
  and now pass their own Close method into `Freeze()`. `BrewingStationUI`/
  `CreatureTransformStationUI` gained the same registration (they never had
  competing Update() code, just no way to get closed by Escape at all).

Other existing `Freeze()` callers (capture minigame, dialogue, run summary,
scene transitions, the stew-selection carousel, the no-tools warning)
were NOT touched - they weren't part of this request, and forcing a plain
Escape-closes behaviour onto e.g. dialogue could fight whatever input
handling it already does for choices. Worth revisiting if the same
complaint comes up for any of them.

## Shop: on-hand quantity, persistent selection, and the Vertical Layout bug

**On-hand quantity**: `ToolInventoryManager.GetTotalCount(ToolData)` (new,
mirrors `InventoryManager.GetTotalCount`) sums a tool across all slots, not
just one. `ShopItemButtonUI.onHandText` already existed as an unused field
(never wired up) - now set from it. `ShopCatalogUI` rebuilds its whole grid
(not just this one field) whenever `ToolInventoryManager.OnInventoryChanged`
fires while the shop is open, so a purchase updates the count immediately,
not just the next time the shop is reopened.

**Persistent selection**: same pattern as the CritterDex grid/detail work
earlier - `ShopPurchasePanelUI` gained `OnClosed` (fired from `Hide()` for
the normal cancel/purchase path, and again from a new `OnDisable()` for the
"whole shop closed while a panel was open" path, since that path never
calls `Hide()` - only cascades a deactivation down). `ShopCatalogUI` wires
`OnClosed` to drop the selected button's highlight, and re-applies it to
whichever NEW button instance matches the selected entry after every grid
rebuild (rebuilding destroys/recreates every button, so the OLD instance is
gone even though the entry is still selected - same reasoning as
`CritterDexGridUI`). The prefab already had an unused "Selection" child
object wired to `hoverHighlight` by mistake (a hover-only highlight,
cleared on pointer exit, can't be what stays lit while the purchase panel
is open) - `ShopItemButtonUI` gained a proper `selectedHighlight` field,
separate from `hoverHighlight`, for this.

**The grid layout bug** (diagnosed, not changed directly - this is scene
Inspector state, not code): the shop's `gridParent` has a
`VerticalLayoutGroup` with `Child Control Width/Height` AND `Child Force
Expand Width/Height` ALL off - meaning it only POSITIONS children (stacking
them with spacing), it does not SIZE them at all. The `ShopItem` prefab's
root `RectTransform` has `m_SizeDelta: {0, 0}` and no `LayoutElement` - so
every instantiated entry has zero width and zero height to lay out, and
only appears to render at all because its own children (Icon, Name, Money,
Selection) are anchored via fixed absolute offsets from that zero-size
rect, not relative to a real laid-out row. Every OTHER grid in the project
uses `GridLayoutGroup` (which enforces a uniform `cellSize` on every child
regardless of the child's own RectTransform, sidestepping this whole
class of bug) - this is why nothing like it showed up in script or
elsewhere: a `GridLayoutGroup` never needed a `LayoutElement` to begin
with. Fix is Editor-side (see chat) - not applied directly since this is
exactly the kind of live-tunable visual state the user is mid-adjusting.

## CritterDex became a book (critters only)

The dex no longer has Tools/Ingredients/NPCs/Locations sub-tabs (`CritterDexTabController` deleted) and the family
FILTER is gone (`CritterDexFamilyFilterUI` deleted). It is now a book: page 0 = the index grid, pages 1..N = one critter
each. Bookmarks (`CritterDexBookmarksUI`) replaced the filter buttons - index + one per family, jumping to the
family's first page.

**Ordering lives in one place**: `CritterDexRegistry.GetOrderedSpecies()`, sorted by `familyOrder` (a serialized list on
the registry, default Bug, Plant, Freaky, Warm, Cold) with a STABLE sort so registry order breaks ties. A family missing
from `familyOrder` sorts last instead of breaking. `CritterDexUI` owns that list and hands it to the grid
(`SetSpecies`) instead of the grid reading the registry itself - two readers of the same ordering could drift. Dex numbers
are now the position in book order, not registry order.

**Page flip**: squashing a container's X scale to 0, swapping content at the midpoint, opening back up (DOTween). Two
things that matter: it MUST use unscaled time (`SetUpdate(true)`) because the tablet freezes the game with
`Time.timeScale = 0`, and the swap reads `targetPage` at the midpoint so rapid arrow clicks retarget the in-flight flip
rather than queueing several. `OnDisable` kills the tween and restores the scale so closing the tablet mid-flip can't
leave the book squashed.

**Detail is a page, not a pop-up**: `CritterDexDetailUI` lost its self-`SetActive`, `OnClosed` and the whole
close/deselect cascade (grid selection no longer exists - selecting a critter just turns the page). The book toggles the
page object and calls `Show`/`Clear`.

**Locked icons**: `CreatureData.icons[4]` (`LockedIconIndex`, appended AFTER the four rarities so no existing index
shifts) is the silhouette for a rarity you haven't caught of a species you HAVE. Species never caught draws a solid
"undiscovered" look instead (no shape given away). Assets with only 4 icons fall back to the old dark tint until the
art exists. All three consumers go through `CritterDexIcons.Apply`; the look is a `CritterDexIconStyle` serialized on
each. Undiscovered with no `undiscoveredSprite` HIDES the icon (frame shows through, as in the reference screenshot)
rather than drawing a bare gray rectangle - the icons sit in round frames with no mask, so a rect would poke out.

**Ingredient pop-up** shows only for a caught rarity (an uncaught one would leak name/description/stats), closes on
rarity change / page change.

## Fixed: tool inventory grid looked empty (hand-placed tiles were switched off)

`ToolInventoryPopupUI.Start` maps tiles to slots: equip tiles by their own `SlotIndex`, then every hand-placed tile
under `slotParent` in hierarchy order from `equipCapacity` upward, then spawns the rest. The five hand-placed
`ToolSlotPop` tiles in `Overlay.prefab`'s inventory `Content` all had their root GameObject switched off (instance
override), but still received indices 3-7. Purchases fill the lowest free slot, so the first items bought went into slots
3-7 - displayed by invisible tiles - while the visible spawned tiles showed slots 8+, which stayed empty. Equip slots
(0-2) were unaffected, and the shop's "owned" count (summed from the slots) was correct, which is exactly the reported
symptom. Fix: a switched-off hand-placed tile is now skipped without consuming a slot index (with a warning naming it),
so a visible tile is spawned for that slot instead; spawned tiles are also forced active in case the slot prefab is saved
with its root off. Not fixed in code: the inventory `Content` has a fixed 300px height and no ContentSizeFitter, so rows
past the first couple can't be scrolled to - editor-side fix.

## Dialogue: first-time intro vs. repeat entry node

`DialogueData` gained an optional `repeatNode`. The first `StartDialogue(data)` begins at `startNode`; every later one
begins at `repeatNode` (or `startNode` again if none is set, so existing NPCs behave exactly as before). "Already talked
to" lives in `DialogueManager` (`startedDialogues`, keyed by the `DialogueData` asset), NOT on the asset - dialogue
assets are shared ScriptableObjects (#1), and writing runtime state to one persists across Play sessions in the editor.
It is marked when the conversation STARTS, not when it ends: the player is frozen mid-conversation with no way to
leave, so there's no "started the intro but never saw it" case worth the extra bookkeeping. Session-only like
`everCapturedSpecies` (no save system yet); `HasStarted` / `ResetStarted` exist for conditions and debugging.
Auntie: `AuntieData.repeatNode` -> new `AuntieQuestions` node (the "Do you need any help?" menu without the intro).

## Dialogue: TMP sub-mesh assertion, silent router, choices that end the conversation

**`Assertion failed ... TMP_SubMeshUI.AddSubTextObject`**: the typewriter did `lineText.text += c` per character, forcing
TMP to re-parse the whole string and rebuild its mesh dozens of times a second. Both UI fonts are *Dynamic* atlases with
tiny glyph tables (47 / 74 glyphs - apostrophes, digits and several capitals aren't pre-baked), so those rebuilds kept
hitting glyph population / sub-mesh creation mid-`SendWillRenderCanvases`. Now the line is assigned once and revealed via
`maxVisibleCharacters` (also stops words jumping lines while typing). The real long-term fix is a font asset that already
contains the characters (static atlas) - see chat.

**`DialogueActionRouter.OnEnable` NRE** (6x in the editor log): it subscribed to `DialogueManager.Instance` in OnEnable,
which can run before the persistent manager's Awake. The throw meant it never subscribed, so choice actions (GetTools)
silently did nothing on some loads. Now subscribes in OnEnable if it can, retries in Start, tracks what it subscribed to.

**Choices "closing the dialogue"**: (1) Auntie's intro "How do I make money?" had `actionId: Nothing` and no next node, so
it ended the conversation - now points at AuntieMoney. (2) `DialogueManager.Update` now ignores advance input on the frame
a choice was selected, so the press that picked a choice can't also skip a line of the node it leads to.

## Playtest pass: stew carousel rewrite, affordable shop quantity, dialogue camera focus

**Stew carousel offset on reopen.** `ExpeditionStewSelectionUI` built a runtime layout "track" and MEASURED where the
HorizontalLayoutGroup put each bowl. On reopen it `Destroy()`ed the old bowls - which only takes effect at the end of the
frame - then immediately force-rebuilt the layout and measured, so the old (still present) bowls sat in the layout and
shifted every new bowl's measured centre. Rewritten with no layout and no measuring: one float, `position` (the fractional
index in the middle), eased with SmoothDamp toward the selected index; each bowl is placed at `(index - position) * spacing`
and focused by its distance from the middle. Entries get `LayoutElement.ignoreLayout` and centre anchors in code, so a
leftover HorizontalLayoutGroup on the panel can't fight it. `entrySpacing` (0 = one bowl's width + the panel group's
spacing) replaces the copied layout settings. The "entryPrefab points at the hidden design-time object" workaround
(force-active after Instantiate) is kept. Escape is still NOT registered as the popup's close callback: after Confirm the
popup is hidden but the player stays frozen for the transition, and a registered closer would let Escape unfreeze them
mid-fade.

**Shop quantity.** The selector is now capped at `min(stack size, floor(money / price))` (never below 1), recomputed on
every change, so the total can't exceed money and the red tint (and its two serialized colours) is gone. If even one
isn't affordable the purchase button is disabled and the feedback line says so. The stack-size cap is unchanged - note
that it limits non-stackable items to buying one at a time.

**Dialogue camera.** `FirstPersonController.FocusOn(point, duration)` smoothly turns body yaw + camera pitch to a world
point (smoothstep, unscaled time). It lives on the controller because that's what owns `pitch`; it keeps `pitch` updated
each step so mouse look resumes from the new angle instead of snapping back, and mouse look is skipped while a turn is
running. It works while the controller is DISABLED (dialogue freezes the player by disabling it - a coroutine on a
disabled component keeps running). `DialogueManager.StartDialogue(data, Vector3? focusPoint)` triggers it;
`NPCDialogueTrigger` and `Auntie` pass `DialogueManager.GetHeadPoint(transform, lookTarget)` - an optional `lookTarget`
child at the head, else 75% up the NPC's collider bounds (the root transform sits at the feet, which is why the camera
was left staring at the floor). The camera is not restored when the dialogue ends.

## Stew revamp: base time, 1000 scent cap, brewing preview, default stew only as a fallback, Esc on the exit panel

**Base time.** `StewCalculationConfig.baseTimeSeconds` (60): every brewed stew's time = base + ingredients' per-rarity
seconds, still capped by `maxTimeSeconds`. An empty cauldron still makes no stew. The default stew keeps its own fixed time.

**Scent cap 1000.** The 0-100 scale was a `const` inside `StewCalculator` and a literal `/100f` in three consumers (creature
affinity, spawner population, default-stew clamp). It's now `StewCalculationConfig.scentMaxValue` (1000), read through
`ExpeditionStewManager.ScentMax`; `CreatureData.GetScentAffinity` takes the max as a parameter. The formula is unchanged -
`raw / (scentPerPoint * slots) * max` - so `scentPerPoint` now means "raw points per slot to reach the CAP": the same recipe
reads 10x higher, and every gameplay effect (which normalizes by the max) is unchanged. To let strong ingredients push
past what they used to reach, raise their raw scents or lower `scentPerPoint`; I did neither.

**Brewing preview.** `StewPreviewUI`, refreshed by `BrewingStationUI.RefreshPreview` on every place/clear/brew, using the
SAME `StewCalculator.Calculate` as the real brew. Caveat: a modifier's affected family is rolled randomly at brew time, so
`Calculate(..., preview: true)` skips the roll and `StewInstance.isPreview` makes `FormatModifier` print "???" for the
family (type and power are real). Showing a rolled family would be wrong half the time.

**Default stew = fallback only.** The exit panel offers the player's bowls; the default stew is added only when they have
none (it used to always be appended last).

**Esc closes the exit panel** via `Freeze(Close)`. `Confirm` re-freezes with no callback so Escape during the scene-fade
can't unfreeze the player mid-transition.

## Scents are now a plain sum

`StewCalculator.CalculateScents` is just the per-axis SUM of the ingredients' scent values, clamped to
`scentMaxValue` (1000) - no division by the cauldron's capacity, no scaling. This replaces `sum / (scentPerPoint x slots)
x max` (which made the result depend on how many cauldron slots exist and let a half-empty cauldron only reach a fraction
of the scale); `scentPerPoint` was removed from the config as dead. Modifiers are untouched: their power is still
family-count / rarity-sum divided by the cauldron's total capacity.

Consequence worth knowing: everything that reads scents normalizes by the cap (`ExpeditionStewManager.ScentMax`) -
creature spawn/detection bias and spawner population. With a plain sum, an axis only reaches the cap if ingredient scent
values are large (today's are single/double digits), so until `ResourceData` scent values are rebalanced for the
0-1000 scale those effects will be close to zero and population will sit at its minimum fraction.

## Scent effects: additive distance, exponential spawn weight

**Detection distance** (`CreatureAI.EffectiveDetectionRadius`): was `radius * (1 + hated * aversionScale)` - only a HATED
scent had any effect, and it made creatures notice you from FARTHER. Now additive: `(radius + (loved - hated) *
scentDistanceAtMax) * soothing`, floored at 0.5 so a hated scent can't shrink it to nothing (a creature that never notices
you). `CreatureData.detectionAversionScale` was replaced by `scentDistanceAtMax` (world units, default 3; negative flips
both signs). Note the direction: liked = larger radius, hated = smaller - for a FLEEING species that means a liked scent
makes it spot (and flee from) you from farther away; for an AGGRESSIVE one it extends its aggro range. Set negative on
fleeing species if the intent is "liked = easier to approach".

**Spawn weight** (`ExpeditionStewManager.GetScentSpawnMultiplier`): was `max(0.05, 1 + loved - hated)` (linear, x2 at the
cap). Now `atMax ^ (loved - hated)` with `StewCalculationConfig.scentSpawnMultiplierAtMax = 4`: x2 at half the cap, x4 at
the full cap, and hated mirrors it (x0.25 at the cap, never zero, so the old 0.05 floor is gone). Exponential is the only
simple curve satisfying "half the cap doubles, full cap quadruples"; it gives about +15% at 100 of 1000, not 10%.
This scales the species' WEIGHT, not its final probability, which also depends on the other species the spawner can pick
(2 equal species: x4 weight = 80% not 200%; 8 equal species: 12.5% -> 36%). Population (how many creatures exist) is
unchanged: still `lerp(minFraction, 1, loudestAxis / cap)`.

## Scent cap 1000 -> 500 (ingredient values untouched)

Ingredient scents stay as authored (28 `ResourceData`; strongest per axis 95 Sweet / 65 Fresh / 65 Putrid / 55 Metallic /
65 Marine, most others far lower). Every scent consumer already reads the cap through `StewCalculationConfig.scentMaxValue`
(calculator clamp, creature distance + spawn-weight fractions, spawner population, default-stew clamp), so halving it
scales all of them together with no code change beyond the default/fallback. The live asset's dead `scentPerPoint` line
was replaced with `scentMaxValue: 500`. Why 500: with the default 4 unlocked cauldron slots the strongest single-axis
stew is ~380 Sweet (4 Honey Jelly) / ~260 on the other axes, so a 1000 cap left even a perfect stew at 26-38% of the
scale (spawn weight x1.4-1.7); at 500 it's 52-76% (x2.0-2.9), while 8 slots can saturate the Sweet axis. My earlier
claim that ingredient values were "single/double digits, ~1% of the cap" was wrong - they run up to 95.

## Aggressive critters: hit flinch, lose aggro after a stun, no attacks during the capture minigame

**Flinch** (`CreatureData.hitStaggerDuration`, 0.6s): a hit that damages but doesn't stun an aggressive creature sets
`staggerTimer`; `TickAggressive` holds it still (agent stopped, Hit animation) until it runs out, then resumes the chase
(Move animation). If the hit lands mid-attack-recovery the flinch simply applies once it's back in the chase. Cleared
whenever the creature leaves the chase states.

**Lose aggro after a stun** (`aggroLossDuration`, 5s): when an aggressive creature leaves Stunned without being captured,
`aggroBlockedTimer` starts; while it runs `CheckPlayerProximity` drops any chase and refuses to re-notice the player.
Needed because the player is standing right next to it at that moment - without the timer it would re-aggro the next
frame. Also: an aggressive creature that "struggles free" from a failed capture now goes to Idle instead of Flee (it used
to enter Flee, which the aggressive branch of CheckPlayerProximity never exits - it would have fled forever).

**No attacks during the minigame**: `TickAggressive` won't enter Attacking while `CaptureMinigameController.IsRunning`.
It still closes in and holds at attack range, so it strikes as soon as the minigame ends (cooldown keeps ticking).
Deliberately the minigame only, not "any frozen player" - other freezes (tablet, dialogue) either pause time or don't
happen on expeditions.

## Main menu: ending the session properly (no more persistent UI on top of the menu)

**Cause.** "Back to main menu" called `SceneTransitionManager.TransitionToSceneImmediate("MainMenu")`, which loads the scene
and destroys the manager's own GameObject (the GameManagers root). The OVERLAY (HUD + tablet, persistent via UIManager)
was never destroyed, so it rendered and blocked raycasts over the menu, and `UIManager.ApplySceneVisibility` even switched
its expedition HUD on there. Separately, the Overlay's menu/quit buttons had `m_Target: {fileID: 0}` in the prefab - a
prefab can't hold a persistent OnClick reference to a scene object - so they only worked in scenes that overrode them by
hand (SampleScene did; Hub did not).

**Fix.** `GameSession.ReturnToMainMenu()` resets `timeScale` (the tablet leaves it at 0), destroys the roots of our
singletons (GameManagers via PlayerStateManager/InventoryManager/SceneTransitionManager, the Overlay via UIManager,
DialogueManager's root), then loads the menu. Destroying rather than resetting means the next session is rebuilt by the
same Awakes as a first launch, with no per-field reset list to keep in sync. It does NOT sweep the whole
DontDestroyOnLoad scene: that holds other packages' objects (DOTween's driver) that must survive.
`GameSessionButton` hooks a Button's own onClick in code (ReturnToMainMenu / QuitGame) so prefab buttons need no OnClick
target. `MainMenuController` is the menu scene's own non-persistent script (Start -> `SceneManager.LoadScene(Hub)`, Quit),
replacing the menu's use of SceneTransitionManager; the menu scene then needs no GameManagers instance - the Hub brings its
own, which become the persistent ones. `SceneTransitionManager.TransitionToSceneImmediate` is now unused by design and can
be deleted once no scene/prefab references it.

## Critters are individual records; grouped view is optional

**Before**: `InventoryManager` held a count per (species, rarity) plus a separate `sparkleCounts` sub-count of how many in
that stack were double-yield. Critters were interchangeable numbers, which forced the "double-yield units are always
consumed first" rule and made it impossible to act on one SPECIFIC critter - fatal once each critter gets its own tile.

**Now**: a `List<CapturedCritter>` (id, species, rarity, `doubleYield`), one per critter caught, in capture order.
`AddCreature` creates records; `RemoveCritters(IEnumerable<CapturedCritter>)` removes specific ones (one
OnInventoryChanged). `GetCount` / `GetSparkleCount` / `GetTotalCount` / `GetAll` are kept but computed from the list
(small, so on demand), so the CritterDex, run tracking and capture code needed no changes. `RemoveCreatures(species,
rarity, amount)` and `sparkleCounts` are gone.

**Display** is separate from storage: `CritterStack.Build(critters, grouped)` makes the tiles for any grid - grouped =
one per species+rarity (with a count), individual = one per critter but laid out group by group so identical critters sit
together. `CritterInventoryView` is ONE shared static setting (default individual), so toggling it in the inventory
also flips the transform table; `CritterViewToggleButton` flips it and wires itself (no OnClick target).

**Transform table** stages specific critters (`List<CapturedCritter>`); each side's tiles are built from that side's
critters, so the old "available vs staged sparkle" arithmetic (`GetAvailableSparkleCount` / `GetStagedSparkleCount`)
disappeared - a tile's sparkle is just its own critters' flags. Moving N out of a GROUP chooses which: double-yield first
into the selection (maximizes the transform), plain first back out. `CompleteTransform` grants each consumed critter's
resource x2 if it's double-yield and removes exactly those critters. `OnTransformInitiated` / `GetSelection` now use
`IReadOnlyList<CapturedCritter>` (nothing external used the old dictionary). The station also now unsubscribes in
OnDestroy, since it subscribes to the persistent inventory and the static view setting.

Not changed: the run summary grid stays grouped (it's a per-run tally, not an inventory) and reads `GetRunCaptures`.

## Fixed: the last doll in a stack never gave its extra-ingredient chance

`CreatureAI.TryCapture` rolled the tool's `extraIngredientChance` by reading `ToolInventoryManager.EquippedSlot` at the
moment the wheel resolved. But a consumable doll is consumed as soon as the throw lands (`VoodooDoll` raises
`OnConsumed` right after `BeginCapture` succeeds), so with exactly one doll the slot was already empty and the roll was
silently skipped. `CaptureMinigameController` already remembers the tool from when the wheel STARTED
(`equippedToolForThisRun`, used for time limit / attempts / family bonus), so it now passes the chance in:
`ICapturable.TryCapture(captureChance, extraDoubleYieldChance = 0)`. The creature no longer reads the tool inventory at
all. General rule: anything the capture outcome needs from the tool must be captured at BeginCapture, never looked up
at resolve time.

## Tools scale the minigame needle's speed

`ToolData.needleSpeedMultiplier` (default 1, min 0.1) scales the controller's base `defaultNeedleSpeed` (180 deg/s), read
from the tool remembered at `BeginCapture` like every other tool-driven minigame value. A multiplier (not an absolute
speed) to match `barrierSpeedMultiplier` and so retuning the base needle speed still moves every tool together. Rarity
still doesn't affect the needle - rarity drives barriers, tools drive the needle.


## Transform table redesign: result pop-up, click-to-inspect, ingredient rarity icons

**Result pop-up** (`TransformResultPopupUI` + `TransformResultEntryUI`): `CompleteTransform` already built a
resource -> amount dictionary (double-yield critters counted as 2), so it just hands that to the pop-up after granting.
One tile per ingredient with the TOTAL amount, rarest first then by name (the order of the dictionary depends on which
critter happened to be staged first, which would look random). Its close button closes only the pop-up.

**Escape is layered.** Escape on the table used to close the whole table (`Freeze(Close)`). With pop-ups on top that
would throw away the table when the player only wanted to dismiss the result. The station now registers
`HandleEscape`: result pop-up first, then the ingredient pop-up, and only then the table. `Open`/`Close` also hide both
pop-ups so a reopened table never shows stale ones.

**Click a critter -> ingredient pop-up.** Reuses `CritterDexIngredientPopupUI` as asked (each scene has its own
instance; the class keeps its name so the dex's existing scene references don't break). It gained an optional icon + the
rarity badge, since the new design shows them. A plain click opens it; shift+click / double-click / drag still move
critters, and any move closes the pop-up (the tile it described is being moved or rebuilt). The first click of a
double-click also opens it for an instant - the move that follows closes it again.

**Ingredient rarity icon.** `IngredientRarityIcons` (one shared asset: Uncommon/Rare/Legendary sprites; Normal is always
empty) + `IngredientRarityBadge` (goes on the small Image on an ingredient icon; `Set(resource)` shows
`ResourceData.rarity`'s icon or hides). One component for every view so they can't disagree: ingredient inventory
(`ResourceInventoryEntryUI`), brewing list (`BrewIngredientEntryUI`), cauldron slots (`BrewCauldronSlotUI`), dex
ingredient box (`CritterDexDetailUI`), the shared ingredient pop-up, and the result tiles. In the dex the badge, like the
ingredient's name, stays hidden for a rarity the player hasn't caught. The badge only toggles its own Image, never its
GameObject, so a view's Set can't deactivate the thing it's calling.

## Transform table ingredient pop-up: placed at the tile, closes on outside click / scroll

`CritterDexIngredientPopupUI.ShowAt(resource, tile)` positions the pop-up BESIDE the clicked tile (right of it, top edges
aligned; flips to the left if there's no room; clamped to the screen) and attaches it to that tile. Beside rather than on
top because the tile must stay clickable: a pop-up covering it would swallow the double-click / drag that moves the critter.
The gap is `anchorGap` (canvas units). Plain `Show` (the dex) still leaves it wherever it sits in the scene.

Closing: it watches its tile instead of listening to ScrollRects - it hides if the tile's position changes (scrolled, by
wheel/drag/scrollbar alike, or the grid re-laid out), the tile is destroyed (the grids rebuild on every change) or is
inactive. Outside clicks are checked on mouse DOWN (a tile is clicked on mouse UP), so clicking another critter closes the
old pop-up and then opens that one's. Outside-click closing is opt-in (`SetCloseOnOutsideClick`), switched on by the
station in its Awake, so the dex's pop-up behaves exactly as before.


## Stew read-out: radar chart, one shared panel, expandable modifiers, mid-run panel

**Radar chart** (`ScentRadarChart`): a custom UI `MaskableGraphic`. It overrides `OnPopulateMesh` to build a triangle fan
(centre vertex + one corner per axis at `radius * value / max`, one triangle per neighbouring pair), so it is an ordinary
UI element - canvas, masking, sorting and the Color tint all work - but its shape is data-driven, which a sprite Image
can't be. Only the FILL is drawn; the pentagon outline, coloured spokes and labels are plain art/text. Axes run clockwise
from the top (project angle convention); the default order Sweet, Fresh, Metallic, Marine, Putrid matches the art and is
decoupled from `ScentType`'s enum order (the chart looks each scent up by type). Values ease toward new targets on
unscaled time. `editorPreview` draws sample values outside play mode so it can be sized in the editor.

**One shared read-out** (`StewDetailsUI`): time (m:ss), chart + five numbers, modifier rows, optional icon/name/empty
hint. Used by the brewing preview, stew inventory entries, exit-door selection, post-brew result popup and the mid-run
panel, so they can't drift. It IS the old `StewPreviewUI`, renamed together with its .meta (same GUID), so existing scene
wiring (icon, time, scent numbers, empty hint) kept working; its single `modifierText` became rows. Inventory entry, exit
panel and result popup got an OPTIONAL `details` field - set, it replaces their plain text fields; unset, they behave as
before - so each screen can migrate when its art is ready.

**Modifiers expandable**: `StewInstance.GetModifiers()` returns the stew's modifiers as `StewModifierInfo` (type, power,
family); today zero or one. Every UI loops over that list, so supporting several modifiers later only changes that
method and the data behind it. Gameplay queries in `ExpeditionStewManager` still read the single modifier. Per-type icons
live in `StewVisualConfig.modifierIcons`. Not implemented: the mock's "lvl N" - a stew modifier has a 0-1 power, no level
concept; rows show the power as a percentage until levels are defined.

**Preview stays live** because `BrewingStationUI.RefreshPreview` already runs on open, every place, every clear and
after every brew; an empty cauldron calls `ShowEmpty()`.

**Mid-run panel** (`ExpeditionStewPanelUI`): `StewDetailsUI` for `ExpeditionStewManager.ActiveStew` plus time left in whole
seconds from `PlayerHealth.currentHealth` (which IS the expedition clock), refreshed each frame while visible. Not a popup
- no freeze. Toggle() from a button or an optional key; holds no references to the persistent managers (CLAUDE.md #3).


## Stew UI cleanup, six bowl slots, stew names, family-first modifier labels

**One read-out, no legacy copies.** `StewResultPopupUI`, `StewBowlEntryUI` and `ExpeditionStewSelectionUI` had grown an
optional `details` (StewDetailsUI) next to their own icon / time / scent / modifier text fields, so every screen
carried two parallel ways to show the same stew. The legacy fields and the helpers only they used
(`StewDisplayUtil.SetScentTexts`, `FormatModifier`) are gone: each screen holds a `StewDetailsUI` and nothing else
about the stew's stats. The selection UI's separate `nameText` went too (StewDetailsUI has `nameText`); its
"No stews available" message is now `StewDetailsUI.ShowEmpty(hint)`. Also removed: `print` debug lines in
`BrewingStationUI` / `StewInventoryPanelUI`, the panel's double destroy loop (children AND a parallel list), and the
duplicated icon-assignment in `BrewingStationUI` (preview and real brew now share `ApplyVisuals`). Left alone on
purpose: `BrewingStationUI.Open()` and `OnEnable()` do the same Freeze/clear/refresh - removing either could break
how the popup is opened, so it is flagged, not changed.

**Six bowl slots.** `StewInventoryManager.maxSlots` (6) is the number of slots the inventory shows; usable capacity is
still `baseCapacity (3) + sharedCapacity`, clamped to `maxSlots`, so three start locked. `StewInventoryPanelUI` now
always spawns `MaxSlots` copies of the slot prefab into the existing grid (full rebuild on refresh, convention #8):
index < Count = filled, < Capacity = vacant, otherwise locked. `StewBowlEntryUI` became that slot, with filled / vacant
/ locked state objects. `StewBowlCountLabel` shows "taken/total" (`Count / MaxSlots`, so 2/6 even though only 3 are
usable yet) and refreshes on enable and on `OnBowlsChanged`; it is a separate component so the brewing screen and the
inventory use the same one. Brewing is still blocked by `IsFull` (usable capacity), not by the six.

**Stew names.** `"{power word} {dish}"` - the modifier type picks the word, the DOMINANT family (not the rolled
affected family, so it is also known in the live preview) picks the dish: "Shiny Cake". No modifier = "Plain {dish}".
Both tables live in `StewVisualConfig` (`modifierNameWords`, `familyDishNames`, `noModifierWord`) per convention #10;
the words are placeholders. `BrewingStationUI.ApplyVisuals` sets `displayName` at brew time, so the name is stored
on the stew; the default stew keeps its own name.

**Modifier labels.** "{Family} {Power name}" with the percentage kept: "Bug Encounter Power  73%". The family
name is the enum's own (`Bug`, `Plant`, `Freaky`, `Warm`, `Cold`); a preview shows "??? Encounter Power" because the
affected family is only rolled at brew time. `StewModifierRowUI.familyText` was removed (merged into `nameText`).

## Mid-run stew panel: Tab, slider, close button

`ExpeditionStewPanelUI` now toggles on Tab (default `toggleKey`), has a `closeButton` and a `timeLeftSlider` (time left / `PlayerHealth.MaxHealth`, 0-1) next to the text. Tab is ignored in the Hub and while another popup has the player frozen (hiding is always allowed), and the panel hides on every scene load (the Overlay is persistent, so `Start` runs once). Tab used to open the tool inventory (`ToolInventoryPopupUI.toggleKey`, serialized as Tab on the Overlay prefab); its default is now T, and the Overlay's serialized value must be changed by hand. It is still not a popup (no freeze), so its Close button only works while the cursor is free.

## Stew inventory panel moved to the Overlay

The panel used to be a hub-scene object wired into `BrewingStationUI`, which a tablet button couldn't reference (scene refs die on scene change). It now lives on the persistent Overlay as `StewInventoryPanelUI.Instance` (duplicate-Overlay-safe Awake). Hosts open it with `Show()` (brewing via `Instance`, the tablet's hub-only button via OnClick). It is not its own popup: hosts own the freeze/Escape, and the panel hides itself when the player becomes unfrozen or a scene loads - so Esc/closing the host closes it too, with no coupling from UIManager or the brewing UI.


## Critter behaviours: temperament + composable behaviour components

**Composition, not subclasses.** Species traits are `CreatureBehaviour` components added next to `CreatureAI` on the
prefab (`Creatures/Behaviours/`). `CreatureAI` collects them in Awake and consults them at fixed hooks: take full
control for a while (`HasControl`/`ControlTick`), block targeting, override ground movement (`MoveTowards`), choose
wander targets, scale speed per state, and hear state changes/hits. Subclassing was rejected because traits are shared
and combine (Snipe = Appy minus aggression; any trait could later pair with any other) - with inheritance every new
combination is a new class. Pure-data traits (temperament, sounds) live on `CreatureData` instead.

**Temperament** replaces `bool isAggressive`: Passive 0 / Aggressive 1 / Neutral 2 - the numbers match the old bool,
the field has `FormerlySerializedAs("isAggressive")`, and the nine species assets were migrated in text (Bee and Alien
set to Neutral). Neutral flees like Passive until HIT; then that instance is `provoked` (a CreatureAI field, never the
shared asset) and behaves as Aggressive until it loses interest (fleeDistance) or is stunned. A bump (below) never
provokes.

**One ground-movement funnel.** Every agent call goes through `SetGroundTarget` / `StopGround` and is guarded by
`AgentReady` (enabled + on the NavMesh), because a behaviour may switch the agent off (climbing). A behaviour that
overrides ground movement gets the target every frame. Flying chase now holds a steady `flightHeightMin` above the
player instead of a new random height per frame (that jittered). (Correction to my earlier note: flying creatures
COULD already chase - the motor split I proposed was not needed; the funnel + Suspend/ResumeNavigation covers climbing.)

- `RecklessRunner` (Appy, Snipe): straight-line running via `NavMeshAgent.Move` (no pathing around obstacles), frequent
  wander sprints; a sphere cast ahead against `solidLayers` at >= `minBumpSpeed` on a steep surface = `CreatureAI.Bump()`,
  identical to a stunning hit (per design). Stuck on a NavMesh edge: wander leg ends / brief normal pathing.
- `PrefersHeights` (Alien): samples NavMesh points from above and usually wanders to the highest. Only reaches what the
  baked NavMesh reaches.
- `BurrowedStart` (Shroom): buried = NavMeshAgent Base Offset lowered (a pure Y offset, agent stays put on the mesh);
  untargetable and paused until the player is within `revealRadius`, then hops out and is a normal critter.
- `Climber` + `ClimbSpot` (Widemouth): option 1 of the three proposed (designer-placed spots; off-mesh links and true
  surface crawling rejected as fiddly / fighting billboards). Wander leg to a free spot's foot -> agent off -> climb ->
  perch -> descend -> agent back. Hit while up = falls, then the hit resolves normally.
- `CreatureAudio`: auto-added to every critter; 3D AudioSource on the critter (the shared SoundFXManager prefab is 2D
  and doesn't follow the critter). Clips per species on CreatureData.
- New anim states appended (`Emerge`, `Climb`) - appended so existing serialized clip states keep their numbers.

## Climbing follows the bark; climb spots generated from terrain trees

The first Climber moved in a straight line from foot to `top`, through the trunk. Now `ClimbSpot` sits at the trunk's
CENTRE (radius + climb height, no `top` child - old hand-placed spots must be re-placed), and every frame the Climber
raycasts at the trunk from outside at its current height and sits `barkGap` off the hit surface (falls back to the
radius). That follows any collider - a terrain tree's capsule (terrain tree colliders are raycastable through the
TerrainCollider), a rock's mesh. A billboard on the far side of a trunk still cuts through it whatever the path, so by
default the critter also creeps around the trunk to the camera's side (`stayOnCameraSide`); there a camera-facing sprite
plane is tangent to the trunk and can't intersect it.

`Tools > ShinyHunt > Generate Climb Spots` (editor window) creates spots for terrain trees, which can't hold components:
per enabled prototype, a chance per tree, min spacing (grid hash), optional NavMesh-nearby check, radius/height from the
prototype's Capsule/Box/Sphere collider times the instance's width/height scale. Output goes under one
"ClimbSpots (Generated)" child of the terrain that Generate replaces, seeded so re-runs are repeatable; Undo works.


## Stews renamed to meals; meal tiers, toppings, modifier tiers

**Rename.** "Stew" is "Meal" everywhere in code: every type, member, comment and string under Assets/Scripts
(`MealInstance`, `MealInventoryManager`, `ExpeditionMealManager`, `MealDetailsUI`, `MealModifierType`...), the
`Scripts/Stews` folder is `Scripts/Meals`, and each renamed file moved WITH its .meta - the script GUIDs are unchanged,
so scene and prefab references survive. `StewCarouseleEntryUI.cs` became `MealCarouselEntryUI.cs`, fixing the old
file/class name mismatch. Serialized fields whose names changed carry `FormerlySerializedAs` (the default meal's
name/time/scents/icon on the calculation config, the brewing screen's inventory button). Asset and prefab FILES
(StewUI.prefab, StewVisualConfig.asset, StewCalculationConfig.asset, StewExit.prefab) and the default meal's name
value ("Auntie's Stew") were left alone - content, not code. Older decision-log entries keep the old names.

**Meal tier (1-4)** from its time, thresholds on `MealCalculationConfig.mealTierTimeThresholds` (was hardcoded
120/180/210 in the calculator - convention #10). **Modifier tier (1-4)** from its power,
`modifierTierThresholds` (35/50/80%); the UI shows just the tier number instead of a percentage. Display only - effects still
scale with the exact power.

**Art picked once.** `BrewingStationUI.ApplyVisuals` stamps `icon` (dominant family + tier) and `topping` (same, only
when there is a modifier) onto the `MealInstance`; `MealDetailsUI` and the carousel just show those, hiding an image
with no sprite. Fixed on the way: both lookups indexed the tier arrays by FAMILY instead of tier; the topping was
never hidden for a meal without a modifier; `MealDetailsUI` enabled its icon from a stale parameter and threw when
no topping Image was wired; the carousel needed its own config reference. Removed as redundant: `familyIcons` /
`GetFamilyIcon` (replaced by the tier art), the visual config's unassigned `defaultMealIcon` (the calculation
config's default-meal icon is the one in use), and the `Show(meal, sprite)` overload.

## Player spawn points and scene exits (world grid)

`SceneExit` (interact or walk-in trigger) calls `SceneTransitionManager.TransitionToScene(scene, spawnId)`; the ID is
kept in a static on the transition manager (it must survive the load) and consumed by the new scene's
`ScenePlayerSpawns` in Start, which moves the player (`FirstPersonController.PlaceAt` - CharacterController off for the
move, yaw to the body, pitch to the camera) to that `PlayerSpawnPoint`. ID = index in the scene's list (as requested);
reordering the list re-numbers spawns, so append only. No ID / unknown ID = the player's default scene position. Every
transition sets the ID explicitly (-1 when none), so a stale one can't leak into a later load. Walk-in exits ignore the
player for `armDelay` after load so arriving on an exit can't bounce you back.

Continuity fix found on the way: `PlayerHealth` refilled the expedition clock and `InventoryManager` reset the run's
captures on EVERY non-hub scene load - fine with one expedition scene, wrong once you walk between grid scenes. Both now
start a new run only when entering an expedition scene from the hub (or when the game starts in one). Creature
spawners still repopulate a scene each time it loads - nothing remembers what was caught there.

## Critters moving while paused

Reported: during a pause (tablet, `Time.timeScale = 0`) some critters shot off and clipped through scenery. No script
movement can happen at deltaTime 0, so the likely cause is engine-side: flying critters (Bee, Cuelebre) had an ENABLED
NavMeshAgent they never use. The agent keeps its own ground position and writes it back to the transform whenever
the script stops moving it, so the critter snapped away through things. Flyers now switch their agent off in Awake.
Also hardened: `CreatureAI.Update` does nothing while paused (a RecklessRunner could otherwise still bump and stun),
hits are ignored while paused, and the post-hit dash blink can no longer pass through things - flyers stop short of
the first collider, ground critters only warp as far as `NavMesh.Raycast` allows (`SamplePosition` alone could pick
a point on the far side of a tree or wall). Not reproduced here: if it still happens, note which critter and what
it was doing.

**Correction (same issue):** the flyer explanation above was wrong. Flyers need their enabled NavMeshAgent (it keeps
them from sinking into uneven ground), so it is back. The bug only showed on Appy and Snipe, the RecklessRunners.
What is fixed there: (1) the runner does nothing while paused, by itself and through CreatureAI's pause guard - its
look-ahead could still trigger a bump-stun at time 0; (2) the hand-over between its two movers was unclean. Its
stuck fallback lets the agent path (`isStopped = false`, a path, agent velocity), and when the fallback ended only the
path was cleared - the agent was left un-stopped with its momentum while `agent.Move` drove it too. `SetPathing` now
switches cleanly (straight running = path cleared, velocity zeroed, agent stopped), and every non-moving state
resets it. Still not reproduced here, so whether (2) was the visible cause is unconfirmed.
Flyer-specific code is back to the committed version on request (agent kept as it was, and the flyer dash blink is a
plain teleport again). Note: Bee/Cuelebre data showed flightHeightMin/Max changed from 10/20 to 0.25/1 outside code.
Then restored again: the flight-height data was the cause, so the flyer dash blink stops short of colliders again
(the flyers' NavMeshAgent stays enabled, as committed).

## Provoked Neutrals stay angry through a stun

Changed on request: a Neutral critter (e.g. Bee) that is hit stays provoked when its stun ends - it comes straight
out of the stun into the chase, with no aggro-loss pause (that pause is only for species that are Aggressive by
nature). It's also provoked by the hit that stuns it, not only by one that doesn't, so a Bee stunned in one blow
wakes up angry too. It calms down (back to fleeing like a Passive) only when the player gets beyond fleeDistance.

## Widemouth: harmless on the ground, flees up trees, pounces from them

Widemouth's temperament is now Passive (data edit) - it never attacks on the ground. `Climber` adds:
- **Flee to a tree:** new `CreatureBehaviour.TryGetFleeTarget` hook (CreatureAI asks it every ground flee tick).
  Climber steers to the nearest free ClimbSpot within `refugeSearchRadius` that the player isn't closer to, and
  climbs on arrival. No tree = ordinary flee; a failed search waits 0.5 s before retrying (forests can hold
  thousands of spots). Up there it doesn't climb down while the player is within its detection radius.
- **Pounce:** while ascending/perched (at least `minPounceHeight` up), the player within `pounceRange` and in sight
  (`sightBlockers`), not during the capture minigame, off `pounceCooldown`: a parabolic leap to the player's NavMesh
  position (straight line + `4h*t*(1-t)` on top), Attack animation. On landing the player takes the species'
  `attackDamage` if still within `pounceHitRadius` - so it can be dodged. Then it is a passive ground critter again
  and flees to a tree.
- **Falls** (hit up a tree or mid-leap) go straight down to the NavMesh below it, not back to the trunk's foot.

## Plain meals and modifier forks

**Plain meals.** A meal has a dominant family only if the top family is a clear winner: no tie for first place, and at
least `MealCalculationConfig.dominantFamilyMinShare` (0.25) of the cauldron's TOTAL slots - with 8 slots, one
ingredient of a family is not enough, two is. Otherwise `MealInstance.hasDominantFamily` is false and the meal uses
`MealVisualConfig.plainDish` (per tier) and `plainDishName` ("Shiny Meal" / "Plain Meal"). "<25" in the request was read as
"under 25% of the cauldron"; the threshold is tunable. Modifiers, scents and the rolled affected family are unchanged.
A flag rather than a new IngredientFamily value: the family enum indexes many per-family arrays and drives gameplay.

**Forks.** One sprite per modifier type (`MealVisualConfig.modifierForks`, index = MealModifierType), stamped as
`MealInstance.fork` by `BrewingStationUI.ApplyVisuals` like the icon and topping; `MealDetailsUI.modifierFork` and
`MealCarouselEntryUI.forkIcon` show it, hidden when the meal has no modifier.

**Changed right after (requested):** dishes follow the DOMINANT SMELL, not the family. `MealInstance.dominantScent` +
`hasDominantScent` (MealCalculator.GetDominantScent): the strongest scent, unless another ties it or it is below
`MealCalculationConfig.dominantScentMinValue` (25 scent points) - then the meal is plain. That is the natural reading
of "<25": very little of any smell. The family-based plain check (`hasDominantFamily`, `dominantFamilyMinShare`) is
gone again. Config names follow the smells: `sweetDish`/`freshDish`/`putridDish`/`metallicDish`/`marineDish` and
`scentDishNames` (index = ScentType), each `FormerlySerializedAs` its old family name, so the assigned placeholders
carry over in enum order (Bug->Sweet, Plant->Fresh, Freaky->Putrid, Warm->Metallic, Cold->Marine). Toppings stay
per family (the modifier's affected family). `dominantFamily` is still computed but no longer drives any visual.

**Forks per tier:** `modifierForks` (one per modifier) became one 4-sprite array per modifier (`shinyForks`,
`ingredientForks`, `encounterForks`, `chronoForks`, `captureForks`, `soothingForks`), picked by the MODIFIER's tier
(`MealInstance.modifierTier`, from its power) - the same tier the modifier rows show. Toppings stay on the meal's own
tier. Nothing had been assigned to the old array, so no migration was needed.
Then changed (the art is drawn per meal level): forks are picked by the MEAL's tier (time), like the toppings - not
the modifier's tier. The modifier tier is still what the modifier rows show.

## Chrono Power took time away

Chrono Power called `PlayerHealth.AddTemporaryMaxHealth` on a matching capture. Mid-run that only raises the
MAXIMUM: the time left is unchanged, so the player gained nothing, and the time dial (time left / maximum) jumped
down, which looks like losing time. New `PlayerHealth.AddTime(seconds)` adds to the time left (growing the maximum
only by any overflow, so the dial never exceeds full); Chrono uses it. `SetActiveMeal` keeps AddTemporaryMaxHealth
- it runs before the run starts, and the start refills to the new maximum.

## MovesWhenUnseen ("weeping angel" behaviour)

A `CreatureBehaviour` that takes control (`HasControl`) while the player looks at the critter, so CreatureAI's
detection, movement and attacks all pause, and calls `CreatureAI.HoldStill()` every frame: path cleared and agent
velocity zeroed, so it stops dead instead of coasting. Its sprite animation optionally freezes too. Looking away
(after `unfreezeDelay`) hands control back via `ResumeAfterControl`, which picks the current state back up.
"Seen" = in the camera viewport (`viewMargin`), within `watchDistance`, and a clear ray from the camera to any of
centre/top/bottom of its collider, ignoring the player and itself. Camera math rather than `OnBecameVisible`, which
also fires for shadows and the Scene view camera. Never freezes a Stunned/Captured critter, so the stun still runs
out and capture works while you stare. Aggression itself is the species' temperament (Aggressive).

## New critter animation sheets sliced and assigned (scripted)

All unsliced sheets under `Sprites/creatures/<family>/<critter>/<Animation>/` were sliced by writing their `.meta`
directly: import settings copied from an existing sliced sheet (all creature sheets share PPU 100 / max 2048), each
texture's GUID kept, one sprite per FILLED grid cell (cells 1024x1084, or 1280 wide for the Snipe run; empty cells
detected from alpha), named `<file>_<n>` in reading order, full-cell rects with a centre pivot. Clips were then added
to each `CreatureData` following the folder READMEs (no README = sheet order). Rarity index: Base 0, Sparking/Sparkling
1, Shining 2, Radiant 3. Existing base clips were left alone except where broken. KO -> `Hit` (plays once), KO idle ->
`Captured` (the looping stunned state CreatureAI switches to 0.5 s into a stun).

Two states were added (appended, so stored state numbers don't shift): `Angry` - played while aggressive instead of
Move (the Bee's AngryIdle) - and `Perch` - Climber's tree rest; Widemouth's `Idle` is now its GROUND idle
(GroundIDLE sheets) and its old 4-frame idle became `Perch`. Also fixed: Candy's base Move/Flee pointed at a deleted
file, Cuelebre Sparking had two Move clips (second -> Flee), Widemouth Radiant idle mixed base and radiant frames.

## Chasenut sheets; attack damage delay; mirrored walk loops

Chasenut's sheets (`Sprites/creatures/plants/chasenut/`) went through the same scripted slicing/assignment: Idle
(replacing the static frame), KO -> Hit, IdleKO -> Captured, Run -> Move/Flee, all four variants, sheet order per the
READMEs. Its run sheet is a single step ("rotate it for the other direction"), so `CreatureAnimationClip.mirrorEachLoop`
was added: `CreatureSpriteAnimator` flips the sprite (flipX) each time a looping clip restarts, and resets the flip on
every new clip, so the steps alternate sides and no other animation inherits a flip.

**Damage delay:** `CreatureData.attackDamageDelay` - seconds after an attack starts before the hit lands (`LandAttack`),
so it can line up with the Attack animation's strike frame after the wind-up. The attack state lasts at least that long.
An attack interrupted before the hit (stunned, lost aggro, a MovesWhenUnseen critter frozen and released) never lands.
The red hurt flash now fires once, with the hit - it used to be re-triggered every frame of the attack, holding the
screen red for the whole attack.

## CritterDex: family pop-up + hover badge, scent icons/colors, page numbers

- **Family pop-up** reuses `CritterDexIngredientPopupUI` (the scene's Family Popup already carried it) through a new
  text-only `ShowText`, which only sets Description Text. Clicking the family badge toggles it; it closes on every
  page change. Text = `CritterFrames.familyDescriptions` (placeholder wording).
- **Hover badge:** `SetFamilyFrame` writes the family's focus sprite (`CritterFrames.familyBadgesHover`) into the
  badge Button's highlighted/pressed sprites (Sprite Swap transition), per page. Selected is left empty, so the
  badge doesn't stay focused after a click.
- **Scents:** loved/hated each show their scent's icon (`favoriteScentIcons` / `hatedScentIcons`) and their name in
  `scentColors` (defaults sampled from the icon art: Sweet B24E75, Fresh 02B1A0, Putrid 615D4D, Metallic 931E34,
  Marine 415FBA). Empty/undiscovered pages fall back to the prefab's own icon and text color.
- **Page number** (`CritterDexUI.pageNumberText`): the index shows `indexPageLabel` ("I"), critter pages their dex
  number as "00" (01, 02...), matching the mock-ups.
All dex art/colors live on the `CritterFrames` asset; the sprites were assigned there directly.

## Capture popup; Auntie refuses her meal; run-end lock

- **Capture popup** (`CapturePopupUI` on the Overlay's CapturePopup): `InventoryManager.AddCreature` now fires a
  static `OnCritterCaptured` with species, rarity, double-yield and `firstOfRarity` (= first time that species was
  caught at THAT rarity, from `everCapturedRarities`, so a Shining Appy is NEW even after Normal ones). Static so the
  persistent Overlay can subscribe in Awake regardless of manager wake order; Awake/OnDestroy (not OnEnable) because
  the popup deactivates itself between toasts. It slides in from wherever it's placed in the prefab, starting just
  past the left screen edge (measured each time, since the name resizes the layout). Captures queue.
- **Default meal refusal:** the default (Auntie's) meal is still the only choice when you own no bowls, but picking it
  while holding any ingredient (`ResourceInventoryManager.HasAnyResources`) closes the popup and plays
  `AuntieRefusalData` (camera turns to Auntie) instead of starting the expedition. Only ingredients count, not held
  critters.
- **Death bug** (dying in the capture wheel / on a loading screen left the player free): several causes.
  `PlayerHealth.Die()` was empty, and the run ended only through the time dial's `OnHealthChanged` handler, so a
  hidden dial meant no end at all. A doll still in flight could start a wheel after the summary opened, whose end
  unfroze the player. A transition's fade-in `Unfreeze()` also fired under a summary opened mid-transition. Fixes:
  `Die()` now ends the run. The summary freezes with `PlayerStateManager.LockForRunEnd`, which makes `Unfreeze()` a
  no-op until the summary releases it right before the hub transition (it's also cleared on arriving in the hub).
  `BeginCapture` refuses once the run is over. The clock and damage pause during scene transitions, so you can't die
  behind a loading screen.

## Playtest tweaks: freeze delay, staged Capture Power, cauldron sorting

- `MovesWhenUnseen.freezeDelay`: seconds a watched critter keeps moving before it freezes (default 0 = the old
  instant freeze). The sprite animator is simply disabled on freeze, so it stops on whatever walk frame it reached -
  mid-step, as intended for the Chasenut.
- Capture Power's head-start is staged (`CaptureMinigameController.AutoBreakRoutine`): the wheel opens on hold
  (needle, timer, input, barrier orbit all wait), `autoBreakDelay` later each barrier breaks with
  `CaptureHitAreaUI.PlayBreakFocus` (pop + flash) and the hit sound, `autoBreakInterval` apart, then play starts.
  It used to break them instantly on open, which was easy to miss.
- Cauldron sorting buttons (Stats / Family / Rarity) call one-off reorders on `ResourceInventoryManager`, like the
  existing rarity sort, so the order is shared with the tablet's ingredient inventory. Stats = grouped by each
  ingredient's strongest scent (ScentType order), strongest first.

## Time-linked lights; head-start vignette

- `ExpeditionTimeLight` (World/): put on any Light in an expedition scene. During the last `dimSeconds` (30) of the
  run it eases (curve) from its editor intensity/colour to `endIntensity` x intensity and `endColor`, hitting the end
  look exactly at zero time. It polls `PlayerHealth.currentHealth` each frame instead of subscribing, so wake order
  doesn't matter and Chrono Power time brightens it back up. Optional `alsoDimAmbient` scales RenderSettings ambient
  too (use on one light per scene).
- Capture Power head-start: the nails (attempt icons) are hidden while it plays and pop back in when play starts.
  An optional full-screen `breakVignette` Graphic fades in for it and out after it. Both are reset in EndMinigame,
  so a forced end mid head-start can't leave them hidden/visible.

## Shiny particles (per the particles README)

- One prefab for all shiny rarities, `FX/Shiny/ShinyFX.prefab`, GENERATED by `Tools > ShinyHunt > Build Shiny FX Prefab`
  (`ShinyFXBuilder`). It's built by code because hand-writing ParticleSystem YAML isn't practical and the numbers
  stay readable and rebuildable. Rebuilding overwrites hand tweaks (there's a confirm).
- `ShinyEffects` (on the prefab root): `Setup(rarity)` enables that rarity's Constant group only; its Spawn burst
  plays the first time the player sees the critter (on screen, within `seenDistance`, line of sight). A burst at
  spawn time would almost always be missed. The trigger can be switched to OnSpawn/Never. Optional per-rarity sound.
- `CreatureAI` keeps the existing `shinyParticles` field: it's still toggled on for non-Normal rarities, and if the
  object has a `ShinyEffects` it also gets `Setup`. So the old SparkleAreaYellow still works until it's swapped.
- Random colours = random sprite from `shiny__stars.png` (Texture Sheet Animation, Sprites mode, random start
  frame). Behind/front layering uses local Z (Billboard turns +Z to the camera): flash/glow/rays at -Z, so the
  sprite covers them; big star at +Z. Hierarchy scaling, so effects scale with `CreatureData.size`.
- Flash/glow/rays reuse Epic Toon FX textures (glow1, lightray1) through duplicated materials in
  `FX/Shiny/Materials`. The star materials are the same ETFX material with the shiny textures swapped in, so
  everything uses the particle shader the old sparkles already render with.

## Capture wheel: break particles and the result reveal

- Break particles: `CaptureMinigameController.breakParticlesPrefab` is instantiated under `hitAreaParent` at the
  broken barrier's middle angle (`CaptureHitAreaUI.MidAngle`) x `breakParticlesRadius`, rotated so local up points
  outward (`alignBreakParticles`). Both player hits and Capture Power breaks spawn it. Instances are destroyed after
  `fxLifetime` or when the wheel closes.
- The capture canvas ("Gameplay UI Canvas") is Screen Space - Overlay, and plain ParticleSystems don't draw over an
  Overlay canvas. The particle prefabs need a UI-particle renderer (e.g. the UI Particle package's `UIParticle`
  component on their root) or the canvas must become Screen Space - Camera. The code only positions/plays them in the
  canvas' local space, so it works either way.
- Result reveal: the result is ROLLED when the wheel ends (`RollResult`, same chance formula as before) but APPLIED
  only after the reveal (`CloseMinigame` -> new `ICapturable.ResolveCapture(bool)`). Applying it first would have
  destroyed the critter, played its world capture particles and slid in the capture popup behind the wheel, all
  unseen. `TryCapture(float)` now just rolls and calls `ResolveCapture`.
- `IsRunning` stays true through the reveal, so `ForceEndMinigame` (death / run end) still works mid-reveal: it
  resolves with the already-rolled result. The success/fail sound plays at the reveal moment (or at close if force-ended).
- Chosen fix: UI Particle (`com.coffee.ui-particle`, git URL pinned to 4.14.2 in Packages/manifest.json; actively
  maintained, has Unity 6.x fixes). Since 4.2 it does NOT support built-in shaders, so the ETFX-based particle
  materials (built-in legacy particle shader) can't be used on capture-screen particles. Use
  `FX/Shiny/Materials/ShinyStars_UI` (UI/Default, alpha blend), or the package's UI/Additive shader for additive
  looks. World-space critter particles keep their original materials.
- The reveal also shrinks away the needle and the needle marks on the doll. The needle's Animator is disabled during
  the reveal (re-enabled on close) so its clips can't write the scale back over the tween.

## Settings menu

- `GameSettings` is a static class rather than another persistent singleton: settings must work in every scene
  (main menu has no GameManagers; pressing Play from a level must still apply them) and hold no scene refs. It
  loads/applies itself via `RuntimeInitializeOnLoadMethod`; statics are reset in SubsystemRegistration for
  disabled domain reload. Mixer references can't live on a static class, so they're in
  `Resources/GameSettingsConfig.asset` (also the balance-style defaults, per convention 10).
- Settings apply immediately (no Apply/Revert). PlayerPrefs.Save only on panel close / app quit, not per slider tick.
- First run takes the window mode, resolution, quality and VSync the game already has, so it doesn't override
  Player Settings with made-up defaults. Quality is applied before VSync because changing the quality level resets
  `vSyncCount`.
- Window modes: Fullscreen = exclusive, Borderless = FullScreenWindow, Windowed. Resolution list = distinct
  sizes from `Screen.resolutions` (refresh rates merged), biggest first.
- Mouse sensitivity is a multiplier on `FirstPersonController.mouseSensitivity` (1 = as designed), so the designed
  base stays tunable separately.
- Volumes: slider 0-1 -> dB via 20*log10 (0 -> -80 dB), set through exposed mixer parameters. AudioMixer.SetFloat
  can be ignored before the first frame, so audio is applied again from a hidden one-shot object's Start.
- Found during the reconciliation: the three mixers were independent (Music/SoundFX not routed into Master), had no
  exposed parameters, and only the level scenes' music used Music.mixer - the SFX AudioSource prefab and the Hub
  music had no output group. Routed Music/SoundFX into Master and exposed the volumes; the AudioSource outputs
  are set in the Editor.
- Language is saved and has a `LanguageChanged` event, but nothing is translated yet.
- AudioSources created or configured in code get their Output from `GameSettings.SfxGroup` / `MusicGroup` (the
  mixer's Master group, found via the config). `CreatureAudio` uses SfxGroup unless its `outputGroup` override is
  set - it's added to critters at runtime by CreatureAI, so an Inspector-only field would be empty on most of them.

## Target marker, ballistic doll throw, dex "new" badges

- Target marker moved from the doll to the STICK: `PlayerCapture` owns a `TargetLockMarker` and feeds it the exact
  target its swing would hit (same `CreatureTargeting.TryFind(hitRange, hitRadius)`), every frame while active. So
  it means "a click now hits this", whatever tool is held. A small camera-facing sprite (soft dot if none set),
  constant screen size, pops in / fades out; no red/yellow/green states. The old LineRenderer ring
  (`CaptureTargetIndicator`) is deleted; its `CaptureTargetState` enum now lives in VoodooDoll.cs (only the doll's
  own Classify uses it).
- Doll throw is ballistic (`ThrownDoll`, added at runtime to the projectile prefab - Rigidbody + sphere collider
  added if missing, player colliders ignored). At a critter: the arc is COMPUTED (p0 + v0 t + g t^2/2, v0 solved
  to land on the critter; T from the arc height, T = sqrt(8h/g)) and bent toward the critter if it drifts - so
  colliders on the way can't ruin a good throw. On arrival it asks the doll whether it caught (same rule as
  before: alive + stunned -> BeginCapture/consume). If not - or with no target at all - it becomes a real physics
  body (gravity, bounces, rolls), lies there for `missedDollLifetime`, then shrinks away. A doll whose thrower was
  destroyed mid-flight just counts as a miss.
- The doll visual is a camera-facing sprite, so the "tumble" is a roll around the view axis; ThrownDoll disables
  the prefab's Billboard and does the facing itself. Rigidbody rotation is frozen (rotation is purely visual).
- Dex "new": `InventoryManager.newInDex` = (species, rarity) caught for the first time and not looked at yet.
  Showing that rarity on its dex page clears it (`MarkSeenInDex`); a page opens on its rarest new rarity so the new
  thing is what you see. Static `OnDexNewChanged` for the Overlay (Notes tab `CritterDexNewIndicator`) and the grid.
  Not saved anywhere yet - like the rest of InventoryManager, it lasts for the play session.

## Dialogue sounds (typing "voice")

- Undertale/Celeste-style: the typewriter plays a short blip as letters appear (every `lettersPerBlip` letters;
  spaces/punctuation silent and not counted; counter resets per line so each line starts with one). Random clip +
  random pitch in `pitchRange` per blip. Skipping the typewriter plays nothing more.
- Voice is per speaker (`DialogueData.voice`) with a `defaultVoice` on DialogueManager as fallback, so every NPC
  can sound different without per-node setup.
- DialogueManager adds its own two 2D AudioSources (blips / one-shots) routed to `GameSettings.SfxGroup` instead
  of SoundFXManager: that spawns a GameObject per sound, too heavy at 20+ blips a second. Each blip Stops the
  previous one - overlapping blips at fast text speeds turn to mush.
- Optional `sentencePause`/`commaPause` (default 0) give the typing a speaking rhythm.

## Playtest tweaks: refusal voice, dex keys, inventory tabs, knockback

- `AuntieRefusalData` is its own DialogueData, so it had no voice (voice is per DialogueData). Copied Auntie's voice
  into it. Any other DialogueData for the same speaker needs the same voice.
- Dex page turning via the Input System (first use of it in the project; Active Input Handling is "Both"):
  `CritterDexUI` has optional `InputActionReference`s for previous/next/index; empty = built-in actions with keyboard
  + gamepad bindings (arrows/A/D, W/Up/Backspace for the index, D-pad, shoulders). Asset actions are borrowed (never
  disabled/disposed); built-in ones are owned. Enabled only while the dex page is open (OnEnable/OnDisable).
- Inventory tabs stacked because nothing owned "which tab is visible": opening the tablet only turned Creatures on,
  leaving a previously opened Tools/Resources panel on, and T toggled the Tools panel by itself (also re-locking the
  cursor inside the tablet). Now `UIManager.ShowInventoryTab` shows exactly one; opening the tablet / the inventory
  page always lands on Creatures; T asks UIManager to switch tabs and does nothing unless the inventory is open.
  The existing tab buttons' OnClick wiring still works; `ShowCreaturesTab/ShowToolsTab/ShowResourcesTab` are single-call
  replacements.
- Aggressive critter hit (not stunned) -> pushed `hitKnockbackDistance` (1.5 m) away over `hitKnockbackDuration`,
  eased out, on top of the existing stagger. Ground: NavMeshAgent.Move (stays on the NavMesh); flying: direct move
  that stops at obstacles. With attackRange 1.5 + 1.5 m it ends past the stick's 2.5 m reach, so hits can't be
  chained. The stunning hit doesn't push (it has to stay capturable). Skipped while a behaviour is in control.
- Critter attack lands -> `CreatureAI.KnockBackPlayer` -> `FirstPersonController.ApplyKnockback`: horizontal shove
  added to movement and decayed exponentially (`knockbackDamping`), plus a small hop through normal gravity. Cleared
  when the controller is disabled (frozen), so it isn't saved up. Also on the Climber's pounce.

## Save system

- Easy Save 3 for I/O/serialization, our own structure on top: `ISaveable` per manager (its own section of the slot
  file), one persistent `SaveManager` that only orchestrates, static `SaveSystem` for anything the main menu needs
  (no managers exist there). Registration is static so wake order doesn't matter.
- Saves never contain UnityEngine.Object references. Easy Save CAN save them through its reference manager, but
  that ties saves to scene objects/prefab instances and breaks across our persistent-singleton scenes. Instead:
  asset GUIDs via `SaveAssetDatabase`, auto-built by the editor (Play mode / build), so new content needs no setup
  and renaming/moving assets doesn't break saves. A missing ID (deleted content) is skipped with a warning.
- Meal sprites aren't saved; `MealVisualConfig.ApplyTo` re-derives them on load (same method brewing uses), so art
  changes reach old saves.
- Loading relies on GameSession's "fresh session" design: the menu always starts a brand-new set of managers, so a
  load only APPLIES saved data onto the new-game state - no reset logic. New game = load nothing.
- Each save writes a whole new ES3File (no stale keys from removed sections), keeps the previous file as a backup,
  and Easy Save writes via a temp file + swap. One failing section logs and doesn't block the others.
- Autosave when arriving at the Hub from an expedition, one frame late so hub-arrival handlers (run end etc.) have
  run. Also on leaving the game from the Hub (main menu / quit), so hub purchases aren't lost - toggle
  `saveWhenLeavingFromHub`. Never mid-expedition: quitting a run returns you to the last hub save.
- New Game takes the first EMPTY slot (interpretation of "the latest slot"); with all 3 full it opens the slot menu
  to pick one to overwrite (suggests the least recently played). The slot is written immediately so it's claimed.
- Settings are global, not per slot: moved from PlayerPrefs to `Settings.es3` (`SettingsStore`), with PlayerPrefs
  read as a fallback once so existing settings carry over.
- Play time counts unscaled time while a slot is active (tablet pause still counts; the menu doesn't).
- Not saved (run-only state): PlayerHealth/expedition time, the active expedition meal, per-run capture counts.
  Dialogue "already started" IS saved (otherwise intros replay every load).
- Without the menu (Play from a scene in the editor) there's no slot and nothing is saved, unless
  `SaveManager.slotWithoutMenu` is set.

## Save slots: no renaming, New Game always picks a slot

- Slot renaming removed (menu, `SaveSystem.RenameSlot`, `SaveSlotInfo.name`). Slots are always "Save Slot N"; a name
  stored in an older save is ignored on load. Supersedes "New Game takes the first EMPTY slot" above.
- New Game always opens the slot menu. Clicking an empty slot starts at once, a taken one opens the overwrite prompt
  (Cancel has the focus). Without a prompt assigned it refuses and logs an error - it never overwrites unasked. A
  slot file that exists but can't be read looks empty, but still prompts.
- Row focus (highlight) and row click (act) are separate callbacks, or moving through the rows with a gamepad would
  start games.
- `HoldToConfirmButton` has an empty `OnPointerClick` on purpose: the delete button sits inside the row's Button and
  Unity bubbles unhandled clicks to the parent, so releasing after a delete would have started a game in that slot.

## World-size tiling shader

- Multiplying UVs by the object's scale (the first attempt, `Tiling Shader.shadergraph`) only works on faces whose U/V
  happen to run along X/Y - not a cube's sides or top, not imported meshes. `WorldSizeTiling` projects by position in
  metres instead. Only for tileable textures: atlases/painted props need their UVs.
- Shader Graph with one Custom Function node: URP keeps handling lighting, shadows, lightmaps and SSAO. The normal is
  output in world space, so meshes need no tangents.
- Object mode reads the object's matrix, which static batching bakes away: on "Batching Static" objects the texture
  keeps its size in builds but may shift or turn. Use World Aligned for those, or untick Batching Static.

## Main menu navigation: one focus for mouse, keyboard and controller

- The Load button is gone: choosing a slot acts at once in both modes. Supersedes "in Load mode a click selects". Empty
  rows are disabled when loading, so navigation skips them.
- `MenuNavigation` keeps exactly one focused control. Hovering focuses (only while the mouse moves, so a resting mouse
  doesn't fight the keyboard), and it clears the separate hover look at runtime - otherwise a button under a resting
  mouse stays lit while the focus is elsewhere. Editing a button's Highlighted colour/sprite therefore only matters when
  it has no Selected one.
- Slot rows, the overwrite prompt and the settings list use explicit links: automatic navigation can't reach the delete
  button inside a row, and could wander from the prompt to the rows behind it. The main buttons stay Automatic.
- Back uses its own InputAction, whose callback runs before the EventSystem's Update. That's why `SettingsMenuUI.Back`
  still sees an open dropdown list and closes only that.
- Settings rows are dark, and a tint multiplies, so tinting can't show focus there: one highlight image moves between
  rows instead. Dropdown list items had a black background with the same problem (fixed in code).

## Localization: the package, and a collector that only reads

- Unity's Localization package over I2 (no update since 2024) or our own CSV system: translator import/export, plurals
  and editor tools come with it.
- `LocalizationTextCollector` COPIES text; assets, prefabs and scenes stay as they are, so the game works the same until
  each part is switched to the tables. Until then English is edited in the assets, then collected again.
- The same text in one table is one entry: the four rarities of an ingredient share their name and description, and
  "Close" is translated once. If two uses need different translations, they need a second entry.
- `CollectedTextLog` remembers the text and its places. A re-run matches by text first, then by place, so inserting a
  dialogue line doesn't shift the translations of the lines after it. English edited in a table is never overwritten, and
  entries deleted from a table aren't added again (that's how to get rid of a placeholder).
- Labels a script refers to are skipped: what's typed in them is a placeholder. A leftover script on a fixed label hides
  it from the tool - see the skipped list in the report.
- The computer's language is not used at startup (no System Locale Selector): the game's own Settings will choose.
  Missing translations fall back to English.
- `Hub_new` is in the build list but nothing loads it, so it's skipped.

## Localization: how the game reads the tables

- Fixed labels use the package's Localize String Event, added by `LocalizationTextLinker` rather than by hand. It shows
  the TABLE's text, so after changing a label's English the tool has to run again. Labels linked by hand to another
  entry are kept (`CollectedTextLog.labelLinks` tells them apart).
- Data keeps its plain string fields plus a hidden `TextLinks`, instead of `LocalizedString` fields: writing dialogue in
  the assets stays easy. Links are found by a hash of the English text, not by index, so editing or reordering lines can
  never show another line's translation - an edited text just shows in English until the tool runs.
- Texts that were in C# live in one asset (`GameTexts`), not on each UI component: one place to edit, no prefab wiring.
- Meal names: every finished name ("Shiny Cake") is its own entry, since word order and gender differ per language.
  Meals still save the English name; `MealInstance.nameLinks` translates it when shown, so old meals follow the language.
- "Sparkling {0}" and "{0} {1}" (family + power) are formats, so a translation can change the order.
- The collector switches off the editor's language preview first, or previewed Spanish would be collected as English.
- Localization initializes synchronously, so labels don't show English on the first frame.

## Swimmer; family dolls' activation

- **Swimmer** (Mermaid): a `CreatureBehaviour`. "In water" = the NavMesh area under it is the area named `Water`, not a
  trigger collider. Reasons: the water planes in the levels are flat non-convex MeshColliders (can't be triggers, and a
  point can't be "inside" a plane), creatures have no Rigidbody (trigger events need one), and seeking water needs
  reachable targets anyway - `NavMesh.SamplePosition` with the water mask gives exactly those. Setup per scene: a
  NavMeshModifier (Override Area: Water) on the water meshes, or a NavMeshModifierVolume around a pond covering the bed
  and the surface, then rebake. Land critters can later be kept out of water with their agent's Area Mask.
- `NavMeshAgent.nextPosition` includes the Base Offset (tested: the Mermaid's pivot reads 3 above the mesh), so the
  in-water check samples down that far. The water search reaches `verticalReach` (20) up/down: Level 5's water lies
  ~15 below the spawners.
- New hook `CreatureBehaviour.RemapAnimation`: CreatureAI plays every animation through `PlayAnim`, which asks the
  behaviours for a swap (Swimmer: Swim for Move/Flee/Angry, SwimIdle for Idle) and falls back to the asked state when
  the variant has no frames for the swap. `CreatureAI.RefreshAnimation` / `RefreshSpeed` apply a change mid-leg (the
  wander speed was otherwise only set when a leg starts). `Swim`/`SwimIdle` appended at the end of `CreatureAnimState`.
- **Family activation**: a doll with a family bonus used on that family activates after Capture Power's head-start
  (same hold: vignette, nails hidden): it grows to `dollActivationScale` and settles while its particles play
  (`ToolData.activationParticles`, else the wheel's default), and at the peak `sparklyBarrierCount` (default 1) random
  whole barriers turn sparkly (pulse + optional `sparkleEffect` child). Breaking one scores `sparklyBarrierPoints`
  (default 2): the chance is now points/barriers, while the wheel still ends when every barrier is broken. The flat
  `bonusFamilyCaptureChance` is still added on top. "Family doll" = `bonusFamilyCaptureChance > 0`, so the five
  family dolls work without asset edits and the Fat/Voovoo dolls (Bug family, chance 0) never activate.
- Swimmer `playerDeadzone` (3): water whose way there passes within that distance of the player (along the NavMesh path
  from `NavMesh.CalculatePath`, else the straight line; height ignored) is never picked - for wandering or fleeing. A
  fleeing Mermaid then tries other water, or flees the ordinary way. Paths are only worked out for water points that
  passed the cheap checks, nearest first, stopping at the first that passes.
- Doll colour: `ToolData.activationColor` recolours the activation particles, the sparkly barrier's pulse and its
  `sparkleEffect`, and the sparkly break particles (`EffectRecolor`). Recolour, not multiply: each colour keeps its
  brightness/alpha and takes the doll's hue and saturation - multiplying the existing blue particles by a red doll would
  give black. Colour over lifetime is turned grey (brightness only) so the colour isn't applied twice. The barrier's own
  `sparklyColor` field is gone - the doll decides.

## Dialogue choice actions on the NPC (the shopkeeper opens the shop)

- Choice actions now go to whoever started the conversation first: `DialogueManager.StartDialogue(data, focus,
  IDialogueActionHandler)`. `NPCDialogueTrigger` implements it with an inspector list (actionId -> UnityEvent), so
  Virgil's "OpenShop" calls the `Shop` next to him. Only actions the NPC doesn't list reach `OnChoiceAction` /
  `DialogueActionRouter`. Why: the router lives on the persistent Overlay, which holds no scene references (CLAUDE.md
  #3), so it could never reach a scene's shop or station. The NPC is in the scene and can.
- The handler is passed in rather than subscribed to an event: `SelectChoice` ends the conversation BEFORE firing the
  action (so a popup's freeze wins over the dialogue's unfreeze), so an NPC listening only "while its conversation
  runs" would already have stopped listening. The handler is kept in a local across the end.
- `Auntie` and `Virgil` were copies of `NPCDialogueTrigger`; they are now empty subclasses of it, so the scene
  components keep their fields (`dialogueData`, `lookTarget` - same names in the base class) and
  `FindFirstObjectByType<Auntie>` (meal refusal, which now also starts through her) keeps working.
- `Shop` is no longer an `IInteractable`: it sat on Virgil's object, and Interactor only uses the first
  `IInteractable` it finds, so component order decided between the shop and the dialogue. `Open()` replaced the toggling
  `Interact()`.

## Capture wheel: no hit after the last nail; the needle Animator is rebound on reset

- Input is ignored once the wheel is `ending` (and whenever no attempts are left). The needle keeps spinning through
  EndSequence's 0.5 s delay, and the hit cooldown (0.3 s) is shorter than that delay, so a press there used to score
  with a nail that was already spent.
- The needle's stab clip animates `anchoredPosition.y`, and its idle state has Write Defaults on. Unity takes the
  "default" an Animator writes from the property's value at the moment it is bound - i.e. when it is enabled or its
  object activated. The reveal disables it, and closing the popup deactivates it; if that happened mid-stab (easy with
  the extra press above), the half-way position became the new rest, and every later run the needle circled too close
  to the doll. This was first fixed with a reset + `Rebind()`; it is now gone entirely, as the stab became a tween (see
  "Capture wheel performance" below) - don't bring an Animator back onto the needle.

## Capture wheel performance (profiled)

- Profiled in a copy of the project (Level 5, Editor play mode, 1920x1080, vsync off, a stand-in creature, a Legendary
  wheel with a family doll, 6 full runs). The wheel did NOT cost more per frame than normal play - the 3D camera
  render (~2.7 ms CPU here) and the GPU kept running behind the 91% black panel, and the wheel's own UI added only
  ~0.2 ms. Why it felt laggy on weak PCs: (1) it is the only precision-timing part of the game, so a frame rate that
  is fine for walking reads as lag; (2) hitches at open/press/reveal (instantiating effects, barriers, nails, marks and
  a new AudioSource object per sound).
- So: the world isn't drawn while the wheel is open (`WorldRenderPause`; the camera keeps running so `Camera.main`
  users still work, it just draws the UI layer only over black). Measured: wheel frames 9.8 ms -> 1.9 ms CPU, 3.6 ms ->
  0.9 ms GPU. Post-processing stays ON: turning it off too saved another 0.3 ms GPU but made every close a ~25 ms
  frame (URP rebuilding its render targets), vs ~11 ms with it left on.
- Only on low settings: the faint world behind the panel is part of the look, so it is hidden only when the quality
  level is at or below `hideWorldUpToQualityLevel` (default 0, the lowest level - "Mobile"; -1 = never). Read when the
  wheel opens (Settings can't be opened during it).
- Pooling broke `EffectRecolor`: it recoloured the effect's CURRENT colours, multiplying in the doll colour's
  brightness each time, so a reused activation / sparkly-break effect got darker on every wheel (4 of the 5 dolls'
  colours are below full brightness; the Plant doll's would be at ~1/3 after three wheels). It now remembers each
  instance's original colours on the first call and always recolours from those. Checked in the profiling copy: 10
  wheels cycling all five dolls - every effect active and emitting the same particle count as the original code, and
  each doll's colour unchanged on reuse. Pooled effects are also switched on only after being placed and recoloured. A press is judged over the
  needle's whole step since the last frame, not only its end position. Everything the wheel spawns is pooled, the
  always-used effects made at scene load. `SoundFXManager` pools its sources.
- The stab is a DOTween now. The Animator wrote the needle's position every frame even at rest, and got stuck half-way
  when disabled mid-stab (previous entry). An Animator still assigned in `needleAnimator` is switched off and its
  object used as `needleBody`, so the prefab works unchanged until it is cleaned up.
- Not done, on purpose: a nested Canvas for the moving parts. All of the wheel's canvas work measured ~0.2 ms a frame,
  so splitting it would gain nothing measurable.
- Still there: the FIRST wheel of a session has a 17-28 ms frame as it opens (measured in every setup, before and
  after) - first use of its shaders/effects. Pooling and prewarming made it a little smaller, not gone. Measured in the
  Editor; a built player precompiles shaders, so it may be smaller there. If it shows in builds, warm the effects'
  shaders up at load (a ShaderVariantCollection, or drawing each effect once off-screen).

## Capture wheel: every barrier moves, scent sets the pace, the last nail stays in the doll

- `barriersMovePerRarity` is gone: a speed of 0 already means "still".
- Barrier speed = rarity x tool x scent. Scent = favorite minus hated (`GetScentAffinity`, 0-1 each), taking the
  multiplier from 1 to `favoriteScentSpeedMultiplier` (2) or `hatedScentSpeedMultiplier` (0.5). Linear, so half-strength
  favorite is x1.5. The hated end isn't 0: every barrier is supposed to move. So a favorite-scent meal attracts a
  critter but makes it harder to capture.
- The last nail's stab ends inside the doll: the needle is hidden there (its mark stays) instead of coming back.

## Family dolls' quirks

- Always active with that doll, whatever the critter. Only a doll used on its own family has a sparkly barrier, so on
  another family Cold and Warm go on until the end. `endsWithSparklyBarrier` is per asset.
- Teleport fades the barriers out first and moves them at the END of the fade: they can be hit where they were
  meanwhile, so a well-timed press isn't lost to a jump. New places also avoid the current ones, so a barrier that finds
  no room can stay put without overlapping.
- Opacity goes through a CanvasGroup (added in code) since the arcs' colours have tweens of their own (sparkle pulse).
- The barrier art is dark gold and UI colours multiply, so an ice colour came out brown. While tinted, a barrier uses
  light grey copies of its sprites (`ring_light`, `edge_light`).

## Selling

- Buying and selling share the list, the button and the quantity panel (`ShopOffer` hides what kind of thing it is).
- The last tool can't be sold: Auntie gives free dolls to a player with none, so it would be endless money.
- Tools sell for a share of the CATALOG's price rather than a price of their own, so the two can't drift into a profit.
- Critters are always grouped here, whatever the inventory's view setting, and the double-yield ones of a group get a line of their own with a mark (same price), so they are never sold by accident.

## Tutorials

- Triggered from code where each part opens, not by scene components: every scene that has the part gets it.
- Time is stopped with `timeScale` 0 and the PREVIOUS value restored, since the tablet has already stopped it.
- "Seen" is set when it opens. Topics are saved by name, so the enum can be reordered.
- `UIManager.SetTabletOpen` doesn't trigger it: a shortcut key opens the tablet on its last page before switching, which
  would have shown the inventory's tutorial for the CritterDex key.
