# Technical Design

## Startup

`DependencyInjection/Bootstrapper` runs before the first scene loads and registers every service with the `ServiceLocator`:

| Service | Interface | Notes |
| ------- | --------- | ----- |
| `EventBus` | `IEventBus`, `IEventBusSender` | Events for UI, camera and gameplay |
| `SystemManager` | - | Ticks `IUpdateSystem`/`IFixedUpdateSystem`/`ILateUpdateSystem`. The scene's `SystemsRunner` drives it |
| `InputModeService` | `IInputModeService` | Gameplay, Menu or Station. Locks and frees the cursor |
| `InputProvider` | `ICharacterInputSource`, `ICameraInputSource`, `IMenuInputSource` | Buffers input; suppresses character input outside Gameplay |
| `PlayerContext`, `ActiveTargetController` | `IPlayerContext`, `IActiveTargetController` | The active `IObserverTarget` |
| `GameDatabase` | - | Loaded from `Resources/GameDatabase` |
| `SaveService` | `ISaveService` | JSON in `persistentDataPath`, autosaves every two minutes and on quit |
| `Inventory` | `IInventory` | |
| `RecipeBook` | `IRecipeBook` | |
| `SpellBook` | `ISpellBook` | |
| `CompanionRoster` | `ICompanionRoster` | |
| `PotionEffects` | `IPotionEffects` | |

Scene objects that are services register themselves: `CameraController` (`ICameraController`) and `HomeService` (`IHomeService`).

Anything with state implements `ISaveParticipant`; registering reads the current save into it, and `Save()` asks each one to write.

## Character

The structure mirrors Crewfall.

```text
UnityInputReader ──> InputProvider ──(FixedUpdate)──> PlayerCharacter ──> CharacterMotor
                                                                            ├─> MovementController (on foot)
                                                                            ├─> BroomController   (flying)
                                                                            └─> ActionController ──> SpellCaster ──> spell effects
```

* `PlayerCharacter` replaces Crewfall's `CharacterNetworkController`: it consumes input each physics step, passes it to the motor and exposes `ICharacterMovementState` for animation, UI and the cat.
* `CharacterMotor` turns input into camera relative movement, decides gait, toggles the broom and routes interact, spell slot, cast and adjust actions.
* `MovementController` is a Rigidbody controller with its own gravity: acceleration, coyote time, buffered and variable jumps, air jumps, launches, and moving platform carry. Potions modify it through `IPotionEffects`.
* `BroomController` suspends the movement controller while flying and owns the Rigidbody: charge, boost, banking, hover ceiling and updraft uplift.
* `ActionController` finds the nearest `IInteractable` on the Interactable layer in front of the witch and announces it for the HUD prompt.
* `CharacterAnimator` is procedural (squash, bob, lean) until a rigged model arrives.
* `ObserverTarget` exposes the camera target, movement, broom, broom seat and spell state to observers.

## Camera

`CameraController` is an orbit rig (root → yaw pivot → pitch pivot → camera) following the active target, with a sphere cast boom that pulls in against walls and hides the witch when squeezed. It blends to a fixed viewpoint when an override is set (the alchemy bench).

## Systems

* **Interaction**: `IInteractable` with `Gatherable` (respawning or infinite, interact or touch), `GlyphShrine`, `RecipeScroll`, `AlchemyStation`, `Hearth`, `CompanionRecruit`, `CompanionResident`, `CatCompanion`, `StoryBookPickup` and `Bookcase`.
* **Alchemy**: `AlchemySession` holds the brewing rules with no Unity dependencies. `AlchemyStation` connects it to the satchel and drives the cauldron, fire and mortar visuals. `AlchemyView` is the bench UI.
* **Spells**: `SpellBook` stores glyphs, spells and slots and resolves inscriptions. `SpellCaster` readies the slotted spell's `ISpellEffect` component. Effects derive from `SpellEffect` (aiming, services) and live on the player: `ConjureSpell`, `LevitateSpell`, `UnmakeSpell`, `GustSpell`, `BloomSpell`, `WispSpell`.
* **Home building tools**: `ConjureSpell` implements `IBuildPalette` (selected piece, colour, paintbrush, undo history) for `CatalogueView`. `Paintable` tints a piece's main surfaces with property blocks from `HomePalette`; the colour is saved on the `PieceRecord`. `HomeService.Comfort` sums `BuildPieceDefinition.Comfort`; `CompanionSpawner` gives the morning bonus on `IDayCycle.NewDay`.
* **Home**: `HomePlot` snaps pieces to the grid (floors and roofs to cells, walls to edges, furniture free). `HomeService` places, removes, moves and saves pieces, seeds the starter hut and handles expansion. `PlacedPiece` ties a scene object to its save record; `Movable` lets Levitate lift it.
* **Storybooks**: `StoryBookDefinition` holds a book's title, author, colour, hint and pages; `StoryBookContent` (editor) writes the six stories. `BookCollection` (`IBookCollection`) records which are found and saves their ids. `StoryBookPickup` collects a book and raises `BookOpened`; `Bookcase` sits on the bookshelf prefab and raises `BookcaseOpened`. `BookView` reads a book two pages at a time; `BookcaseView` lists them, and a book opened from it returns to it on close. `HomeService` gives existing saves a bookshelf once (`HomeRecord.BookcaseGiven`).
* **Companions**: `CompanionRoster` holds friendship and grants rewards. `CompanionSpawner` creates residents at home.
* **World**: `MovingPlatform`, `BouncePad`, `Updraft`, `HiddenPath`, `BloomSpot`, `Campfire`, `Bobbing`.
* **Settings**: `GameSettings` (`IGameSettings`) keeps look sensitivity, invert Y and volumes in PlayerPrefs, per machine rather than per slot.
* **Witch**: `WitchProfile` (`IWitchProfile`) holds the witch's name, saved as `SaveData.WitchName`. The title screen names a new slot before it loads (`SetPendingName`, taken by the slot as it reads its save) and the hearth renames through `RenameRequested` and `NameView`; both use `NameForm`. `Personalise` fills `{name}` in dialogue bodies and HUD messages, so content lines can use the token.
* **Saves and flow**: `SaveService` has three slots (slot one keeps the original file name). Saving is off while the title screen is up. `GameFlow` reloads the scene to switch slot or return to the title.
* **Input devices**: `UnityInputReader` also implements `IControlScheme`, tracking whether the last input was a gamepad; views focus their first button for gamepad navigation and the HUD swaps its prompts.
* **Web**: `Assets/WebGLTemplates/WitchCraft` is the page around the web build: a themed loading screen, full-window canvas and `autoSyncPersistentDataPath` so browser saves persist.
* **Sky**: `DayCycle` (`IDayCycle`) moves the sun and moon and drives ambient light, fog, sky exposure, reflections and fireflies; time is saved. `WeatherSystem` (`IWeather`) rolls weather and drives rain particles and sound; the drops collide with the Ground and Environment layers and die where they hit, so roofs keep the rain out.
* **Art**: `ArtSet` (Resources) maps slot keys to optional prefabs. `ArtSwap` on each placeholder shows the slot's prefab (in play and, unsaved, in the editor), hides the placeholder renderers and strips the art's colliders; a missing prefab keeps the placeholder. The builders add slots with `WitchCraftBuildKit.ArtSlot` and `SyncArtSet` lists them. `CharacterAnimator` and `CatCompanion` drive an art Animator's parameters when present (`AnimatorParameters` skips missing ones). For the witch that's Velocity, IsGrounded, IsFlying and Jump, plus SpellReady while a spell is readied and a Cast trigger with a `CastStyle` (Point, Push, Call, Sweep, chosen per spell) from `ISpellCasterState.SpellCast`. Local-only setup tools under `Editor/Art` turn packs into art: `CasualCatSetup` (Sable), `EnchantedRealmSetup` (the island, ground surfaces and scenery kits) and `StellarWitchSetup` (the witch: a two-layer Animator Controller with Synty Base Locomotion on the base layer and the Human Spellcasting clips on an upper-body layer, her pack's toon materials moved onto URP Simple Lit in place, her wand in her hand; her hair and cloth sway with UnityChanSpringBone, the `com.unity.springbone` git package, using the 42 spring bones the model ships with). Roof pieces keep a shell (gable ends and ceiling) under their art, which only replaces the slope. The island's ground is one mesh with the `WitchCraft/SplatGround` shader (`Assets/Shaders`): grass blended with forest floor, meadow, moss and earth by a control map, like a terrain's splat map. `WorldSceneBuilder.PaintGround` paints that map (`Assets/Textures/Generated/IslandControl.png`, one channel per layer) as soft, wobbly blobs; textures are projected from above in world space. The art setup gives the same material the packs' ground textures (the `surface:island` slot). Hills are generated bell meshes (`WitchCraftBuildKit.HillMesh`) that rise from level ground with no seam, wear the same splat material (so the control map paints moss and earth across them) and collide with their exact surface, not a convex hull. Floating isles hang over jagged, faceted rock (`RockyUnderside`, seeded per isle) with a few loose crags beneath, on the `surface:rock` slot. The sky comes from the `sky:day`, `sky:dusk` and `sky:night` slots when they hold Polyverse Skies (BOXOPHOBIC) materials, filled by `PolyverseSkySetup` (presets Sky 04 and 01, and for the day a copy of Sky 02 with its neon horizon softened to a pale gold glow, saved in `ThirdParty/AssetStore/BOXOPHOBIC/WitchCraft`): `DayCycle` blends day to dusk to night by its darkness, greys the colours under cloud and sets `PolyverseSunDir`/`PolyverseMoonDir` from the lights. The working sky starts as a copy of the night preset, since a blend can't turn a material's stars or clouds on or off. With no sky art the plain skybox darkens as before. The spire's steps are `MiniIsle`s (a grass disc over a seeded `RockyUnderside`), the gliding one on a parent that carries the `MovingPlatform`. Roof art is a kit built by `EnchantedRealmSetup.RoofKit`: the pack's concave slope fitted 2.04 m wide (a shade over the 2 m cell, so neighbours overlap with no seam), a `SM_Bld_Roof_End_Concave` verge on each side and a `SM_Bld_Roof_Cap_Straight_01` ridge cap. `RoofTrim` on each roof piece hides a verge where another roof continues the row and, of two slopes back to back, keeps the shared ridge cap on only one. Named places are `World.Location` markers (a radius, floor and ceiling; the smallest containing one wins), placed by `WorldSceneBuilder.BuildLocations`; the HUD names a new one bottom left after she has been there 0.75 s, and wandering into the open and back doesn't repeat it. Signpost words carry `FitText`, which shrinks them to 1 m wide, inside the 1.2 m cloth of the signpost kit (the pack's flag widened 1.7 times by `EnchantedRealmSetup.SignpostKit`). The alchemy bench's awning is centred on its shelf with its eaves resting on the shelf's shoulder claws. The starter hut is three bays by two, and `HomeService.WidenHut` gives older saves the east bay once (`HomeRecord.HutWidened`), or just moves the bed clear of the walls if they have built on that spot or changed the east wall. The witch's art is scaled to a 1.2 m head height (`StellarWitchSetup.TargetHeadHeight`), on a 1.36 m capsule, with the camera's target, distance and zoom range shrunk by the same proportion so she fills the same share of the screen. `Scenery` holds art-only spots (flowers, tufts, leaf litter, shrubs, pebbles, far mountains) that collide with nothing and never look like a gatherable; scenic mushrooms use a recoloured, glow-free copy of the forest atlas (`EnchantedRealmSetup.MutedMushrooms`), so only Glowcaps glow.
* **Audio**: `AudioDirector` (`IAudioService`) generates clips with `SoundSynth`, plays music, ambience and broom wind, and turns events into sounds.
* **Tutorial**: `TutorialGuide` (`ITutorialGuide`) runs Sable's guided steps, sets the HUD objective and places a beacon. Progress is saved.
* **Debugging**: `FeelTuner` is a backquote-toggled panel of live sliders for movement, broom and camera values. `PlaytestScenario` is the automated playtest.
* **UI**: `UIRoot` builds a code-driven uGUI overlay via `UIFactory` and routes menu keys. The CanvasScaler expands the reference canvas at 1920 × 1080 so fixed panels fit at different aspect ratios. `UITheme` owns palette, type and spacing, plus the shared nine-sliced sprites and font slots in `Resources/UI`. Alegreya and Alegreya Sans ship with their OFL licences and fall back to the built-in font when unavailable. The HUD and spellbook use the same `SpellDefinition.Icon` sprite. Spell tiles keep their four positions even when a slot is empty. Buttons, sliders and name fields have a separate focus ring. View fades use unscaled time, with outgoing controls disabled as soon as the view closes. Visual direction and the screen list are in [UIDesign.md](UIDesign.md).

## Layers

| Layer | Use |
| ----- | --- |
| Ground (3) | Terrain, platforms. Walkable and the broom's ground reference |
| Environment (6) | Buildings, furniture, trees, crates. Walkable and blocks the camera |
| Interactable (7) | Trigger volumes for things you can interact with |
| Player (8) | The witch |
| Ignore Raycast (2) | Ghost previews and levitated objects, so aim rays pass through |

## Content pipeline

`Assets/Editor` holds the builders, run from the **Witch Craft** menu or in batch mode:

* `ContentBuilder` writes items, glyphs, spells, recipes, build pieces, companions and the `GameDatabase`, and builds the building, furniture and companion prefabs from primitives.
* `WorldSceneBuilder` generates the whole island scene, the witch, the cat and the camera.
* `Playtest` and `Scripts/Debugging/PlaytestScenario` run the automated playtest.

To add an item, spell, recipe, build piece or companion, add it in `ContentBuilder` and rebuild.

## Quests

`CompanionDefinition.Quests` is an ordered list of `QuestStep`s, and `RevealBook` hides a companion until that book is read (`CompanionRecruit` parks them 500 m below the world, so their art stays ready). A step is ready when everything it names is true: `Needs` items in the satchel, `Piece` built at home, `Goal` marked. `IQuestLog` (`Companions/QuestLog`) holds each companion's step and the marked goals, and saves them in `SaveData.Quests`, `QuestGoals` and `FollowedQuest`; older saves load with no progress, and residents have nothing left to do. A companion with no quests still uses `RecruitGift`. World pieces: `QuestPickup` (shows only during its step), `QuestMoveGoal` (a `Movable` that marks a goal once set down clear of its spot; its X and Z are frozen so only Levitate shifts it), `NoFlyZone` (blocks and ends broom flight within a radius) and `TrialCourse` and `TrialLift` (checkpoints landed on, and a lantern at the foot that lifts her back on request, so a fall never traps her). More world pieces: `QuestReachGoal` (marks a goal on landing near it, and can light something that stays lit), `GustGoal` (a trigger Rigidbody only `GustSpell`'s push moves; blown far enough it marks its goal), `NightPath` (renderers, colliders and lights only at night) and `TideStone` (on a `MovingPlatform`; stops bearing weight below the surface, and `FallRecovery` returns her from the sea because moving platforms are never remembered as safe). `NoFlyZone` has an optional floor, so a trial over somewhere flyable only bans the broom above it. Build steps check `IHomeService.HasBuilt`, which ignores pieces flagged `Starter`. The playtest's `CompanionChains` walks every chain with real hops and real spell casts. `BouncePad` launches with `fullArc`, so letting go of jump no longer cuts a mushroom's throw short. The HUD follows the companion last spoken to, and `JournalView` (J, keyboard only for now) lists everyone being earned.
