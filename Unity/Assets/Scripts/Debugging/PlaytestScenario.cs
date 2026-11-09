#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Alchemy;
using Alchemy.Interfaces;
using Audio;
using Audio.Interfaces;
using Character;
using Character.Animation;
using Character.Movement.Interfaces;
using Companions;
using Companions.Interfaces;
using Data.Enums;
using Data.ScriptableObjects;
using DependencyInjection;
using Events.Interfaces;
using Home;
using Home.Interfaces;
using Items.Interfaces;
using Potions.Interfaces;
using Spells.Interfaces;
using Sky.Interfaces;
using Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UserInterface;
using Tutorial.Interfaces;


namespace Debugging
{
	// Automated smoke test, started by WitchCraftEditor.Playtest with -witchcraftPlaytest. Drives the game through
	// real keyboard events and service calls, checks the core loops work and captures screenshots to Logs/Playtest.
	public class PlaytestScenario : MonoBehaviour
	{
		private const string Flag = "-witchcraftPlaytest";

		private readonly StringBuilder report = new();

		private readonly List<string> errors = new();

		private int failures;

		private Keyboard keyboard;

		private string folder;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Launch()
		{
			if (!Environment.GetCommandLineArgs().Contains(Flag))
				return;

			new GameObject("Playtest").AddComponent<PlaytestScenario>();
		}

		private void Awake()
		{
			folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "Playtest"));
			Directory.CreateDirectory(folder);

			Application.logMessageReceived += Capture;

			// There is no focused Game view in batch mode, so let device input through regardless
			InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
			InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
			Application.runInBackground = true;

			keyboard = InputSystem.AddDevice<Keyboard>("PlaytestKeyboard");
		}

		private void Capture(string message, string stack, LogType type)
		{
			// The editor's own search indexer sometimes throws in batch mode; that isn't the game
			if (stack.Contains("UnityEditor.Search"))
				return;

			if (type is LogType.Error or LogType.Exception or LogType.Assert)
				errors.Add($"{type}: {message}\n{stack}");
		}

		private IEnumerator Start()
		{
			yield return Run(Scenario());
		}

		private IEnumerator Run(IEnumerator scenario)
		{
			while (true)
			{
				object current;

				try
				{
					if (!scenario.MoveNext())
						break;

					current = scenario.Current;
				}
				catch (Exception exception)
				{
					Fail($"Scenario threw: {exception}");
					break;
				}

				yield return current;
			}

			Finish();
		}

		private IEnumerator Scenario()
		{
			yield return new WaitForSeconds(1.5f);

			// Title screen first: start the empty slot
			var inputMode = ServiceLocator.Get<GameState.Interfaces.IInputModeService>();
			Check("The title screen opens first", inputMode.Mode == InputMode.Menu);
			Shot("00_title");

			// Slot one specifically: the others would load a different world
			var startButton = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.FirstOrDefault(button => button.isActiveAndEnabled && button.transform.parent.name == "Slot1" && button.GetComponentInChildren<UnityEngine.UI.Text>().text == "Start");

			Check("An empty slot offers Start", startButton != null);
			startButton?.onClick.Invoke();
			yield return new WaitForSeconds(0.5f);

			// A new witch is named first; the suggestion is already filled in, and stray spaces and markup are tidied
			var naming = FindAnyObjectByType<UserInterface.Views.TitleView>().Naming;
			Check($"Starting a new slot asks for a name, with a suggestion ready (\"{naming?.Field.text}\")", naming != null && naming.Field.text.Length > 0 && naming.Confirm.interactable);
			Shot("00b_name");

			naming?.Field.SetTextWithoutNotify(" <i>Marigold</i>");
			naming?.Submit();
			yield return new WaitForSeconds(1.5f);

			Check("Starting a slot goes into play", inputMode.Mode == InputMode.Gameplay);

			var player = FindAnyObjectByType<PlayerCharacter>();
			var movement = player.GetComponent<IMovementController>();
			var broom = player.GetComponent<IBroomController>();
			var caster = player.GetComponent<ISpellCaster>();

			var inventory = ServiceLocator.Get<IInventory>();
			var spellBook = ServiceLocator.Get<ISpellBook>();
			var recipeBook = ServiceLocator.Get<IRecipeBook>();
			var home = ServiceLocator.Get<IHomeService>();
			var roster = ServiceLocator.Get<ICompanionRoster>();
			var potions = ServiceLocator.Get<IPotionEffects>();
			var database = ServiceLocator.Get<GameDatabase>();
			var eventBus = ServiceLocator.Get<IEventBusSender>();

			Check("Services resolved", inventory != null && spellBook != null && recipeBook != null && home != null && roster != null);
			Check("Player is grounded at spawn", movement.IsGrounded);
			Check("Starter home was built", FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).Length >= 20);
			Check("Started with two recipes", recipeBook.Known.Count == 2);
			Check("Started with three glyphs", spellBook.KnownGlyphs.Count == 3);
			Check("Bramble can't be found until her storybook is read", !ServiceLocator.Get<IQuestLog>().IsRevealed(database.FindCompanion("bramble"))
				&& FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).First(found => found.name.StartsWith("Bramble")).transform.position.y < -100f);

			// The island's ground is one surface, its grounds blended by a control map: nothing layered on top to flicker
			var islandMaterial = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Select(renderer => renderer.sharedMaterial)
				.FirstOrDefault(material => material != null && material.shader.name == "WitchCraft/SplatGround");
			var control = islandMaterial != null && islandMaterial.HasProperty("_Control") ? islandMaterial.GetTexture("_Control") : null;
			Check($"The island's ground blends its textures by a control map ({islandMaterial?.shader.name}, map {(control != null ? $"{control.width}px" : "missing")})",
				islandMaterial != null && islandMaterial.shader.name == "WitchCraft/SplatGround" && control != null && GameObject.Find("GroundPatches") == null);

			// The art swap layer: every slot listed, and assigning a prefab swaps the look but not the collision
			var artSet = Art.ArtSwap.Set;
			var artKeys = artSet != null ? artSet.Entries.Select(entry => entry.Key).ToList() : new List<string>();
			Check($"The Art Set lists every slot ({artKeys.Count})",
				new[] { "witch", "cat", "broom", "piece:bed", "piece:wall_timber", "companion:pip", "companion:nova", "tree:pine", "tree:palm", "rock:boulder", "prop:crate", "gather:Lavender", "gather:GiantClam" }.All(artKeys.Contains));

			var crateEntry = artSet.Find("prop:crate");
			var crateArtBefore = crateEntry.Prefab;
			crateEntry.Prefab = database.FindBuildPiece("lamp").Prefab;
			artSet.NotifyChanged();
			yield return null;

			var crateSwap = FindObjectsByType<Art.ArtSwap>(FindObjectsSortMode.None).First(swap => swap.Key == "prop:crate");
			var crateRenderer = crateSwap.GetComponent<Renderer>();
			var crateArt = crateSwap.transform.Cast<Transform>().FirstOrDefault(child => child.name.StartsWith("Art ("));

			Check("Assigning art shows it and hides the placeholder, keeping the placeholder's collider",
				crateSwap.HasArt && crateArt != null && !crateRenderer.enabled && crateSwap.GetComponent<Collider>().enabled && crateArt.GetComponentsInChildren<Collider>().Length == 0);

			crateEntry.Prefab = null;
			artSet.NotifyChanged();
			yield return null;

			Check("Clearing the art brings the placeholder back", !crateSwap.HasArt && crateRenderer.enabled);

			crateEntry.Prefab = crateArtBefore;
			artSet.NotifyChanged();
			yield return null;

			// The enchanted realm's art, when the Synty packs are on this machine
			var swaps = FindObjectsByType<Art.ArtSwap>(FindObjectsSortMode.None);
			var surfaces = FindObjectsByType<Art.ArtMaterialSwap>(FindObjectsSortMode.None);
			var lanterns = swaps.Where(swap => swap.Key == "scatter:lantern").ToList();

			Check($"Art-only spots and surface slots exist ({lanterns.Count} lanterns, {surfaces.Length} surfaces)", lanterns.Count > 5 && surfaces.Any(surface => surface.Key == "surface:grass"));

			if (lanterns.Any(lantern => lantern.HasArt))
			{
				var dressed = new[] { "tree:pine", "tree:broadleaf", "rock:boulder", "prop:shrine", "prop:bounce-mushroom", "prop:alchemy-bench", "prop:hearth", "piece:wall_timber", "piece:bed", "gather:Lavender" };
				var bare = dressed.Where(key => !swaps.Any(swap => swap.Key == key && swap.HasArt)).ToList();
				Check($"The enchanted realm dresses trees, rocks, shrines, the bench, the hut and herbs (bare: {string.Join(", ", bare)})", bare.Count == 0);
				Check("The meadow is painted with the realm's grass", surfaces.First(surface => surface.Key == "surface:grass").HasArt);
			}
			else
			{
				report.AppendLine("NOTE  No Synty packs on this machine; the island keeps its placeholder looks");
			}

			var audio = ServiceLocator.Get<IAudioService>();
			Check("Audio generated its sounds and music", audio != null && audio.Clip(Sound.Music) != null && audio.Clip(Sound.Music).length > 30f);

			var tutorial = ServiceLocator.Get<ITutorialGuide>();
			Check("The tutorial starts on a new game", tutorial != null && tutorial.IsActive);

			Shot("01_spawn");

			// Walk forward with real key presses
			var start = player.transform.position;
			Hold(Key.W);
			yield return new WaitForSeconds(1.2f);
			Release();
			yield return new WaitForSeconds(0.3f);

			var walked = Vector3.Distance(Flat(start), Flat(player.transform.position));
			Check($"Walking with W moves the witch ({walked:0.0}m)", walked > 3f);

			// Jump
			var groundY = player.transform.position.y;
			var peak = 0f;
			Hold(Key.Space);

			for (var t = 0f; t < 0.6f; t += Time.deltaTime)
			{
				peak = Mathf.Max(peak, player.transform.position.y - groundY);
				yield return null;
			}

			Release();
			Check($"Holding Space jumps high ({peak:0.00}m)", peak > 1.4f);
			yield return new WaitForSeconds(1f);

			// A quick tap should give a shorter hop than a held jump
			var tapPeak = 0f;
			groundY = player.transform.position.y;
			Tap(Key.Space);

			for (var t = 0f; t < 0.6f; t += Time.deltaTime)
			{
				tapPeak = Mathf.Max(tapPeak, player.transform.position.y - groundY);
				yield return null;
			}

			Check($"Tapping Space gives a shorter hop ({tapPeak:0.00}m)", tapPeak > 0.3f && tapPeak < peak);
			yield return new WaitForSeconds(0.6f);

			// Spellbook: discover Conjure and Levitate by inscribing glyphs
			var conjure = spellBook.Inscribe(new[] { database.FindGlyph("terra"), database.FindGlyph("forma") });
			Check("Terra + Forma discovers Conjure", conjure.Spell != null && conjure.Spell.Id == "conjure" && conjure.IsNew);

			var levitate = spellBook.Inscribe(new[] { database.FindGlyph("forma"), database.FindGlyph("aer") });
			Check("Forma + Aer discovers Levitate (order free)", levitate.Spell != null && levitate.Spell.Id == "levitate");

			var miss = spellBook.Inscribe(new[] { database.FindGlyph("aer"), database.FindGlyph("terra"), database.FindGlyph("forma") });
			Check($"A wrong combination fizzles with a hint: \"{miss.Message}\"", miss.Spell == null);

			Tap(Key.Digit1);
			yield return Until(() => caster.ActiveSpell?.Id == "conjure");
			Check("Key 1 readies Conjure", caster.ActiveSpell != null && caster.ActiveSpell.Id == "conjure");

			Shot("02_conjure_ready");

			// Build a floor and a wall on the plot through the home service
			var timberBefore = inventory.Count(database.FindItem("timber"));
			var floor = database.FindBuildPiece("floor_timber");

			if (home.TrySnap(floor, new Vector3(5f, 0.05f, 5f), 0, out var floorPosition, out var floorRotation) && inventory.RemoveAll(floor.Cost))
				home.Place(floor, floorPosition, floorRotation);

			Check("Conjuring a floor spends timber", inventory.Count(database.FindItem("timber")) == timberBefore - 2);
			Check("A slot can't be built on twice", !home.TrySnap(floor, new Vector3(5.2f, 0.05f, 4.8f), 0, out _, out _));
			Check("Building outside the plot is refused", !home.TrySnap(floor, new Vector3(30f, 0f, 30f), 0, out _, out _));

			// Levitate a crate: lift it, move the witch, set it down
			Tap(Key.Digit2);
			yield return Until(() => caster.ActiveSpell?.Id == "levitate");
			Check($"Key 2 readies Levitate (readied: {caster.ActiveSpell?.Id ?? "none"}, slot 2 holds {spellBook.GetSlot(1)?.Id ?? "nothing"})", caster.ActiveSpell != null && caster.ActiveSpell.Id == "levitate");

			var crate = FindObjectsByType<Movable>(FindObjectsSortMode.None).FirstOrDefault(movable => movable.GetComponent<PlacedPiece>() == null);
			Check("There is a crate to levitate", crate != null);

			// Brew a Swiftness Brew from the starting satchel, minding the fire
			var station = FindAnyObjectByType<AlchemyStation>();
			movement.Teleport(station.transform.position + station.transform.forward * 2.2f);
			yield return new WaitForSeconds(0.5f);

			station.Interact(player.gameObject);
			yield return new WaitForSeconds(1.2f);

			Check("Bench takes input focus", ServiceLocator.Get<GameState.Interfaces.IInputModeService>().Mode == InputMode.Station);

			var water = database.FindItem("spring_water");
			var nettle = database.FindItem("nettle");
			var lavender = database.FindItem("lavender");

			Check("Pour Spring Water", station.Pour(water));
			Check("Add a Nettle", station.AddWhole(nettle));
			Check("Add a second Nettle", station.AddWhole(nettle));

			yield return BoilTurn(station);

			Check("Lavender into the mortar", station.PlaceInMortar(lavender));

			for (var i = 0; i < 5; i++)
				station.Grind();

			Shot("03_alchemy");

			Check("Ground lavender into the cauldron", station.Session.AddFromMortar());

			yield return BoilTurn(station);

			var swiftness = database.FindItem("swiftness_brew");
			var brew = station.Bottle();

			Check($"Following the recipe brews a perfect Swiftness Brew (quality {brew.Quality}, {brew.Bottles} bottles)", brew.Output == swiftness && brew.Quality == 3);

			// A sloppy brew should come out worse
			inventory.Add(water, 1);
			station.Pour(water);
			var sludge = station.Bottle();
			Check($"Bottling straight away ruins the brew ({sludge.Output?.DisplayName})", sludge.Quality == 0 && sludge.Output == database.FailedBrew);

			Tap(Key.Escape);
			yield return new WaitForSeconds(1.2f);
			Check("Escape leaves the bench", ServiceLocator.Get<GameState.Interfaces.IInputModeService>().Mode == InputMode.Gameplay);

			Check("Drinking a Swiftness Brew works", potions.Drink(swiftness) && potions.IsActive(PotionEffect.Swiftness));

			// Broom flight
			movement.Teleport(new Vector3(0f, 0.2f, -14f));
			yield return new WaitForSeconds(0.5f);

			Tap(Key.F);
			yield return new WaitForSeconds(0.3f);
			Check("F mounts the broom", broom.IsMounted);

			var flyStart = player.transform.position;
			Hold(Key.Space, Key.W);
			yield return new WaitForSeconds(1.5f);

			Shot("04_broom");

			var cat = FindAnyObjectByType<CatCompanion>();
			Check($"Sable loafs on the broom seat ({cat.Activity}{RigNote(cat)})", cat.Activity == "Ride" && (cat.RigState == null || cat.RigState.Contains("Catloaf")));

			Release();
			var climbed = player.transform.position.y - flyStart.y;
			Check($"Holding Space climbs on the broom ({climbed:0.0}m)", climbed > 2f);
			Check("Flying drains the broom", broom.Charge01 < 1f);

			yield return new WaitForSeconds(2.5f);
			var ceilingHeight = player.transform.position.y;
			Check($"The broom keeps under its hover ceiling over open ground ({ceilingHeight:0.0}m)", ceilingHeight < 9.5f);

			// Flying level under the ceiling, the broom holds its height: no steady sink
			movement.Teleport(new Vector3(-3f, 4f, -15f));
			yield return new WaitForSeconds(0.3f);
			var levelStart = player.transform.position.y;
			Hold(Key.W);
			yield return new WaitForSeconds(1.5f);
			Release();
			var levelDrift = player.transform.position.y - levelStart;
			Check($"Flying level holds its height ({levelDrift:+0.00;-0.00}m over 1.5 s)", Mathf.Abs(levelDrift) < 0.4f);

			// Climbing eases into the hover ceiling instead of stopping dead, with a hint the first time
			var notes = new List<string>();
			void Noted(string message) => notes.Add(message);
			var bus = ServiceLocator.Get<IEventBus>();
			bus.Notified += Noted;

			// From low down, with the broom topped up so the rest of the flying checks have charge
			player.GetComponent<Character.Movement.BroomController>().Recharge(100f);
			movement.Teleport(new Vector3(-3f, 2f, -15f));
			yield return new WaitForSeconds(0.3f);

			var groundBelow = Physics.Raycast(player.transform.position, Vector3.down, out var groundHit, 50f, LayerMask.GetMask("Ground", "Environment"), QueryTriggerInteraction.Ignore) ? groundHit.point.y : 0f;
			var climbSpeedLow = 0f;
			var climbSpeedNear = float.MaxValue;
			var climbPeak = 0f;
			var lastY = player.transform.position.y;

			Hold(Key.Space);

			for (var t = 0f; t < 3f; t += Time.deltaTime)
			{
				yield return null;

				var y = player.transform.position.y;
				var rise = (y - lastY) / Mathf.Max(Time.deltaTime, 0.0001f);
				var altitude = y - groundBelow;
				lastY = y;
				climbPeak = Mathf.Max(climbPeak, altitude);

				if (altitude < 4f)
					climbSpeedLow = Mathf.Max(climbSpeedLow, rise);
				else if (altitude > 6.4f && altitude < 6.9f && rise > 0f)
					climbSpeedNear = Mathf.Min(climbSpeedNear, rise);
			}

			Release();
			bus.Notified -= Noted;
			player.GetComponent<Character.Movement.BroomController>().Recharge(100f);

			Check($"Climbing slows into the ceiling and stops there ({climbSpeedLow:0.0} m/s low down, {(climbSpeedNear == float.MaxValue ? 0f : climbSpeedNear):0.0} m/s near it, peak {climbPeak:0.00}m)",
				climbSpeedLow > 4f && climbSpeedNear < climbSpeedLow * 0.5f && climbPeak > 6.3f && climbPeak < 7.3f);
			Check($"Reaching it shows a hint, once a session (shown: {Character.Movement.BroomController.CeilingHinted}, again here: {notes.Count(note => note.Contains("thins"))})",
				Character.Movement.BroomController.CeilingHinted && notes.Count(note => note.Contains("thins")) <= 1);

			// Out over the sea she cruises above the waves instead of sinking towards them
			movement.Teleport(new Vector3(25f, 4f, 88f));
			yield return new WaitForSeconds(0.3f);
			var seaStart = player.transform.position.y;
			Hold(Key.W);
			yield return new WaitForSeconds(1.5f);
			Release();
			var seaDrift = player.transform.position.y - seaStart;
			Check($"Over the sea the broom holds its height ({seaDrift:+0.00;-0.00}m over 1.5 s)", broom.IsMounted && Mathf.Abs(seaDrift) < 0.5f);

			movement.Teleport(flyStart + Vector3.up * 3f);
			yield return new WaitForSeconds(0.5f);

			Tap(Key.F);
			yield return new WaitForSeconds(2f);
			Check("F again dismounts", !broom.IsMounted);
			Check($"Sable hops down off the broom ({cat.Activity}, {Vector3.Distance(cat.transform.position, player.transform.position):0.0}m from the witch)",
				cat.transform.parent == null && !cat.IsHopping && Vector3.Distance(cat.transform.position, player.transform.position) < 5f);

			// Menus
			Tap(Key.B);
			yield return new WaitForSeconds(0.5f);
			Shot("05_spellbook");
			Check("B opens the spellbook", ServiceLocator.Get<GameState.Interfaces.IInputModeService>().Mode == InputMode.Menu);
			Tap(Key.B);
			yield return new WaitForSeconds(0.3f);

			Tap(Key.Tab);
			yield return new WaitForSeconds(0.5f);
			Shot("06_satchel");
			Tap(Key.Tab);
			yield return new WaitForSeconds(0.3f);

			// Settings from the pause menu, and back out to play
			Tap(Key.Escape);
			yield return new WaitForSeconds(0.4f);

			var settingsButton = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.FirstOrDefault(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text == "Settings");

			Check("The pause menu has Settings", settingsButton != null);
			settingsButton?.onClick.Invoke();
			yield return new WaitForSeconds(0.5f);

			Check("Settings opens", FindAnyObjectByType<UserInterface.Views.SettingsView>().IsOpen);
			Shot("06b_settings");

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.4f);
			Check("Escape from settings returns to the pause menu", FindAnyObjectByType<UserInterface.Views.PauseView>().IsOpen);

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.4f);
			Check("Escape again returns to play", inputMode.Mode == InputMode.Gameplay);

			yield return CatScenario(player, movement);

			// Companions: gift Pip what they ask for and they move in
			var pip = database.FindCompanion("pip");
			inventory.Add(database.FindItem("glowcap"), 3);

			var recruit = FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).FirstOrDefault(found => found.name.StartsWith("Pip"));
			movement.Teleport(recruit.transform.position + Vector3.right * 1.5f);

			var hissed = false;

			for (var t = 0f; t < 2f && !hissed; t += Time.deltaTime)
			{
				hissed = cat.Activity == "ThreatLong";
				yield return null;
			}

			Check($"Sable hisses at Pip, whom she hasn't met ({cat.Activity}{RigNote(cat)})", hissed);
			yield return new WaitForSeconds(0.5f);

			recruit.Interact(player.gameObject);
			yield return new WaitForSeconds(0.5f);
			Shot("07_dialogue");

			yield return Choose("Pip", "Give Pip three Glowcaps");
			Check("The Glowcaps are handed over", inventory.Count(database.FindItem("glowcap")) == 0);

			var planter = database.FindBuildPiece("planter");
			Check("The hut's own planters don't count", home.Has(planter) && !ServiceLocator.Get<IQuestLog>().IsMet(ServiceLocator.Get<IQuestLog>().Current(pip)));
			yield return Choose("Pip", "Goodbye");

			home.Place(planter, new Vector3(-7f, 0f, 5f), Quaternion.identity);
			Check("Conjuring a planter of her own meets the step", ServiceLocator.Get<IQuestLog>().IsMet(ServiceLocator.Get<IQuestLog>().Current(pip)));

			recruit.Interact(player.gameObject);
			yield return new WaitForSeconds(0.4f);
			yield return Choose("Pip", "Tell Pip about the planter");

			Check("Pip moved in", roster.IsResident(pip));
			Check("A resident Pip appears at home", FindObjectsByType<CompanionResident>(FindObjectsSortMode.None).Length == 1);

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.3f);

			// Friendship rewards
			roster.AddFriendship(pip, 5);
			Check("Pip's friendship reward teaches Glimmer Draught", recipeBook.Knows(database.FindRecipe("glimmer")));

			// Home expansion needs materials and a companion
			inventory.Add(database.FindItem("timber"), 20);
			inventory.Add(database.FindItem("stone"), 20);
			inventory.Add(database.FindItem("crystal"), 5);
			Check("Home expands to level 2", home.Expand() && home.Level == 2);

			yield return new WaitForSeconds(0.6f);
			Check("Doing everything Sable suggests finishes the tutorial", !tutorial.IsActive);

			// Comfort, paint, the catalogue, coloured building and undo
			Check($"The starter hut is cosy (comfort {home.Comfort})", home.Comfort >= 15);

			var wall = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).First(piece => piece.Definition.Id == "wall_timber");
			home.Paint(wall, 6);
			Check("Painting a wall changes and saves its colour", wall.Record.Colour == 6 && wall.GetComponent<Paintable>().Colour == 6);

			Tap(Key.Digit1);
			yield return new WaitForSeconds(0.3f);

			if (caster.ActiveSpell == null || caster.ActiveSpell.Id != "conjure")
			{
				Tap(Key.Digit1);
				yield return new WaitForSeconds(0.3f);
			}

			Check("Conjure is readied for building", caster.ActiveSpell != null && caster.ActiveSpell.Id == "conjure");

			caster.AltCast();
			yield return new WaitForSeconds(0.5f);
			Check("Right-click opens the build catalogue", FindAnyObjectByType<UserInterface.Views.CatalogueView>().IsOpen);
			Shot("17_catalogue");

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.4f);

			var conjureSpell = player.GetComponent<Spells.Effects.ConjureSpell>();
			conjureSpell.Select(database.FindBuildPiece("floor_timber"));
			conjureSpell.SetColour(5);

			// Aim straight down at an empty cell of the plot
			var aim = new GameObject("BuildAim").transform;
			aim.position = new Vector3(-7f, 9f, 7f);
			aim.LookAt(new Vector3(-7f, 0f, 7f));
			movement.Teleport(new Vector3(-7f, 0.2f, 3f));
			eventBus.SetCameraOverride(aim);
			yield return new WaitForSeconds(1.2f);

			var piecesBefore = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).Length;
			var timber = database.FindItem("timber");
			var timberBeforeBuild = inventory.Count(timber);

			caster.Cast();
			yield return new WaitForSeconds(0.3f);

			var built = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None);
			var newest = built.FirstOrDefault(piece => piece.Definition.Id == "floor_timber" && Vector3.Distance(piece.transform.position, new Vector3(-7f, 0f, 7f)) < 2f);

			Check($"Conjure places a coloured floor where it aims ({built.Length - piecesBefore} new)", built.Length == piecesBefore + 1 && newest != null && newest.Record.Colour == 5);
			Shot("18_painted_build");

			caster.Undo();
			yield return new WaitForSeconds(0.3f);

			Check("Z undoes it and refunds the timber", FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).Length == piecesBefore && inventory.Count(timber) == timberBeforeBuild);

			eventBus.SetCameraOverride(null);
			Destroy(aim.gameObject);

			// The sky spire's final jump: from the last step onto the summit, as a player would
			var spireCentre = new Vector3(50f, 0f, -8f);
			movement.Teleport(spireCentre + new Vector3(0f, 20.8f, -7f));
			yield return new WaitForSeconds(0.6f);

			// Face the camera (and so forward on W) at the summit
			var cameraController = FindAnyObjectByType<global::Camera.CameraController>();
			typeof(global::Camera.CameraController).GetField("yaw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(cameraController, 0f);
			yield return null;

			Hold(Key.W);
			yield return new WaitForSeconds(0.08f);
			Hold(Key.W, Key.Space);
			yield return new WaitForSeconds(0.5f);
			Hold(Key.W);
			yield return new WaitForSeconds(0.4f);
			Release();
			yield return new WaitForSeconds(0.8f);

			var onSummit = player.transform.position;
			var fromCentre = Vector2.Distance(new Vector2(onSummit.x, onSummit.z), new Vector2(spireCentre.x, spireCentre.z));
			Check($"The last spire jump lands on the summit (height {onSummit.y:0.0}, {fromCentre:0.0}m from centre)", onSummit.y > 21.3f && onSummit.y < 22.5f && fromCentre < 4.5f && movement.IsGrounded);

			// New lands: glyphs, spells and companions beyond the sea
			Check($"Nine glyphs and nine spells exist ({database.Glyphs.Count}, {database.Spells.Count})", database.Glyphs.Count == 9 && database.Spells.Count == 9);

			var recruits = FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).Select(found => found.name).ToList();
			Check("Tilly waits on Tidewater and Nova on Starfall Ridge", recruits.Any(found => found.StartsWith("Tilly")) && recruits.Any(found => found.StartsWith("Nova")));

			foreach (var glyphId in new[] { "aqua", "astra", "motus", "vita" })
				spellBook.LearnGlyph(database.FindGlyph(glyphId));

			var bubbleSpell = spellBook.Inscribe(new[] { database.FindGlyph("aqua"), database.FindGlyph("aer") }).Spell;
			var blinkSpell = spellBook.Inscribe(new[] { database.FindGlyph("motus"), database.FindGlyph("astra") }).Spell;
			var rainSpell = spellBook.Inscribe(new[] { database.FindGlyph("vita"), database.FindGlyph("aqua") }).Spell;
			Check("Aqua + Aer, Astra + Motus and Aqua + Vita discover Bubble, Blink and Rain Call",
				bubbleSpell?.Id == "bubble" && blinkSpell?.Id == "blink" && rainSpell?.Id == "rain_call");

			spellBook.Equip(bubbleSpell, 2);
			spellBook.Equip(blinkSpell, 3);
			spellBook.Equip(rainSpell, 0);

			movement.Teleport(new Vector3(-12f, 0.3f, -26f));
			yield return new WaitForSeconds(0.8f);

			Tap(Key.Digit3);
			yield return Until(() => caster.ActiveSpell?.Id == "bubble");
			Check("Key 3 readies Bubble", caster.ActiveSpell?.Id == "bubble");

			var floatStart = player.transform.position.y;
			caster.Cast();
			var floatPeak = 0f;

			for (var t = 0f; t < 2.6f; t += Time.deltaTime)
			{
				floatPeak = Mathf.Max(floatPeak, player.transform.position.y - floatStart);
				yield return null;
			}

			Check($"Bubble floats the witch upwards ({floatPeak:0.0}m)", floatPeak > 7f);
			yield return new WaitForSeconds(2.5f);

			Tap(Key.Digit4);
			yield return Until(() => caster.ActiveSpell?.Id == "blink");
			Check("Key 4 readies Blink", caster.ActiveSpell?.Id == "blink");

			typeof(global::Camera.CameraController).GetField("yaw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(cameraController, 180f);
			yield return null;

			var blinkStart = player.transform.position;
			var blocker = Physics.SphereCast(blinkStart + Vector3.up * 1.04f, 0.3f, cameraController.Forward, out var blockHit, 7f, LayerMask.GetMask("Ground", "Environment"), QueryTriggerInteraction.Ignore)
				? $"{blockHit.collider.name} at {blockHit.distance:0.0}m" : "nothing";
			caster.Cast();
			yield return new WaitForSeconds(0.2f);
			var blinked = Vector3.Distance(Flat(blinkStart), Flat(player.transform.position));
			Check($"Blink steps the witch forward ({blinked:0.0}m; in the way: {blocker}; grounded {movement.IsGrounded})", blinked > 5f && blinked < 8f);

			Tap(Key.Digit1);
			yield return Until(() => caster.ActiveSpell?.Id == "rain_call");
			Check("Key 1 now readies Rain Call", caster.ActiveSpell?.Id == "rain_call");

			var weatherService = ServiceLocator.Get<IWeather>();
			weatherService.SetWeather(WeatherKind.Clear);
			caster.Cast();
			Check("Rain Call brings the rain", weatherService.Current == WeatherKind.Rain);
			weatherService.SetWeather(WeatherKind.Clear);

			// Seafoam Draught: walk out onto the sea
			var seafoam = database.FindItem("seafoam_draught");
			inventory.Add(seafoam, 1);
			Check("Drinking Seafoam Draught works", potions.Drink(seafoam) && potions.IsActive(PotionEffect.Tidewalk));
			yield return null;

			movement.Teleport(new Vector3(0f, 0.3f, -100f));
			yield return new WaitForSeconds(1.5f);
			Check($"With Seafoam the sea holds the witch up (height {player.transform.position.y:0.0})", player.transform.position.y > -1f && movement.IsGrounded);

			potions.Clear();
			movement.Teleport(new Vector3(0f, 0.3f, -14f));
			yield return new WaitForSeconds(0.8f);

			yield return View("19_tidewater", new Vector3(-28f, 20f, 92f), new Vector3(10f, 0f, 145f));
			yield return View("20_starfall", new Vector3(-12f, 54f, 130f), new Vector3(19f, 49f, 156f));

			// A new morning makes residents fonder, more so with comfort and their favourite piece about
			var friendshipBefore = roster.Friendship(pip);
			ServiceLocator.Get<IDayCycle>().SkipTo(6.5f);
			yield return null;
			var gained = roster.Friendship(pip) - friendshipBefore;
			Check($"Each morning Pip grows fonder (+{gained}, with comfort and their favourite planter)", gained >= 3);

			// Scenic shots
			movement.Teleport(new Vector3(0f, 0.2f, -9f));
			yield return new WaitForSeconds(1.5f);

			yield return View("08_home", new Vector3(9f, 6f, -14f), new Vector3(0f, 1.5f, 0f));
			yield return View("08b_alchemy_bench", new Vector3(-6.5f, 2.6f, -9.5f), new Vector3(-6.5f, 1f, -5.5f));
			yield return View("08b2_alchemy_side", new Vector3(-11.5f, 2.4f, -3.5f), new Vector3(-6.3f, 1.3f, -4.6f));
			yield return HutChecks();
			yield return View("08c_hearth", new Vector3(9f, 3.5f, -9f), new Vector3(5.5f, 0.5f, -5f));
			yield return View("09_island", new Vector3(-30f, 45f, -75f), new Vector3(10f, 0f, 0f));
			yield return View("10_spire", new Vector3(28f, 16f, -24f), new Vector3(50f, 12f, -6f));
			yield return View("10b_spire_steps", new Vector3(40f, 13f, -20f), new Vector3(55f, 10f, -6f));

			var log = GameObject.Find("FallenLog").transform;
			yield return View("13b_fallen_log", log.position + new Vector3(2.5f, 1.2f, 2.5f), log.position);

			var sign = GameObject.Find("Signpost").transform;
			yield return View("13c_signpost", sign.position - sign.forward * 3.5f + Vector3.up * 1.7f, sign.position + Vector3.up * 1.4f);
			var signWidth = sign.GetComponentInChildren<TextMesh>().GetComponent<MeshRenderer>().bounds.size.x;
			Check($"The signpost's words fit its banner ({signWidth:0.00} m on 1.2 m of cloth)", signWidth > 0.5f && signWidth <= 1.05f);
			yield return View("11_pond", new Vector3(-24f, 9f, -6f), new Vector3(-41f, 2f, 13f));
			yield return View("12_cave", new Vector3(20f, 3.5f, -46f), new Vector3(38f, 1.5f, -46f));
			yield return View("12b_cave_inside", new Vector3(28f, 2.2f, -46f), new Vector3(40f, 1.8f, -46f));
			yield return View("12c_cave_mound", new Vector3(14f, 14f, -62f), new Vector3(36f, 2f, -46f));
			yield return View("13_forest", new Vector3(14f, 6f, 22f), new Vector3(32f, 2f, 38f));
			yield return View("14_sky_isle", new Vector3(30f, 40f, 0f), new Vector3(44f, 34f, 14f));
			yield return View("14b_sky_isle_underside", new Vector3(26f, 24f, -6f), new Vector3(44f, 31f, 14f));
			yield return View("14c_hills", new Vector3(-8f, 9f, -78f), new Vector3(0f, 2f, -50f));

			// Hills are smooth bells of the island's own ground, walked on exactly as they look
			var hillParts = GameObject.Find("Hills").GetComponentsInChildren<MeshCollider>();
			Check($"Hills are smooth ground, not hulls ({hillParts.Length} hills)",
				hillParts.Length >= 6 && hillParts.All(hill => !hill.convex && hill.GetComponent<Renderer>().sharedMaterial.shader.name == "WitchCraft/SplatGround"));

			// Arriving somewhere new names it in the corner, briefly
			var hud = FindFirstObjectByType<UserInterface.Views.HudView>();
			movement.Teleport(new Vector3(30f, 0.5f, 30f));
			yield return Until(() => hud.ShownLocation == "The Forest", 3f);
			Shot("13d_location");
			Check($"Arriving in the forest names it (\"{hud.ShownLocation}\")", hud.ShownLocation == "The Forest");
			yield return new WaitForSecondsRealtime(5f);
			Check($"The name fades after a few seconds (\"{hud.ShownLocation}\")", hud.ShownLocation == "");

			// Day, night and weather
			var dayCycle = ServiceLocator.Get<IDayCycle>();
			var weather = ServiceLocator.Get<IWeather>();

			Check("Day cycle and weather are running", dayCycle != null && weather != null);

			var startHour = dayCycle.Hour;
			yield return new WaitForSeconds(1f);
			Check($"Time passes ({startHour:0.00} to {dayCycle.Hour:0.00})", dayCycle.Hour > startHour);

			var moonpetal = FindObjectsByType<Gatherable>(FindObjectsSortMode.None).First(found => found.name == "Moonpetal");
			Check($"By day, moonpetals are closed (\"{moonpetal.Prompt}\")", moonpetal.Prompt.Contains("opens at night"));

			// The backdrop: Polyverse skies blended through the day, when the Art Set has them
			var skyArt = artSet.Find("sky:night")?.Material;
			Check($"The sky is {(skyArt != null ? "the Polyverse sky" : "the plain skybox")} ({RenderSettings.skybox?.shader.name})",
				RenderSettings.skybox != null && (skyArt == null || RenderSettings.skybox.shader == skyArt.shader));

			dayCycle.SkipTo(19.4f);
			yield return View("14d_dusk", new Vector3(-30f, 30f, -75f), new Vector3(10f, 12f, 0f));

			var day = dayCycle.Day;
			dayCycle.SkipTo(22f);
			yield return new WaitForSeconds(1f);

			Check("Skipping to 22:00 makes it night", dayCycle.IsNight && dayCycle.Darkness > 0.9f);
			Check($"At night, moonpetals open (\"{moonpetal.Prompt}\")", !moonpetal.Prompt.Contains("opens at night"));

			var pipResident = FindObjectsByType<CompanionResident>(FindObjectsSortMode.None).First();
			Check("Pip sleeps at night", pipResident.IsAsleep);

			movement.Teleport(new Vector3(0f, 0.2f, -9f));
			yield return View("15_night", new Vector3(9f, 6f, -14f), new Vector3(0f, 1.5f, 0f));
			yield return View("15b_night_sky", new Vector3(-30f, 30f, -75f), new Vector3(10f, 22f, 0f));

			// At night by home, Sable takes herself off to her Cat Bed
			for (var t = 0f; t < 14f && !cat.IsInBed; t += Time.deltaTime)
				yield return null;

			yield return new WaitForSeconds(4f);
			Check($"At night near home Sable sleeps in her Cat Bed ({cat.Activity}{RigNote(cat)})", cat.IsInBed && cat.IsAsleep);
			yield return FrameCat(cat, 1.5f, true);
			Shot("26_cat_bed");
			EndFrame();

			// Sleep in the starter bed through the dialogue, as a player would
			var bed = FindAnyObjectByType<Bed>();
			bed.Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);

			var sleep = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.FirstOrDefault(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith("Sleep"));

			Check("The bed offers to sleep until morning", sleep != null);
			sleep?.onClick.Invoke();
			yield return new WaitForSeconds(0.5f);

			Check($"Sleeping wakes you next morning (day {dayCycle.Day}, {dayCycle.Hour:0.0}h)", dayCycle.Day == day + 1 && dayCycle.Hour >= 7f && dayCycle.Hour < 8f);

			weather.SetWeather(WeatherKind.Rain);
			yield return new WaitForSeconds(9f);
			Check("Rain sets in", weather.IsRaining);

			// The hut's roof keeps the rain out: no drops below the roof inside its footprint
			var roofs = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).Where(piece => piece.Definition.Snap == BuildSnap.Roof).ToList();
			var roofArea = roofs.Select(piece => piece.GetComponentInChildren<Collider>().bounds).Aggregate((all, next) => { all.Encapsulate(next); return all; });
			var drops = new ParticleSystem.Particle[3000];
			var rainSystem = GameObject.Find("Rain").GetComponent<ParticleSystem>();
			var sheltered = 0;
			var near = 0;

			for (var sample = 0; sample < 20; sample++)
			{
				var count = rainSystem.GetParticles(drops);

				for (var i = 0; i < count; i++)
				{
					var drop = drops[i].position;
					var inside = drop.x > roofArea.min.x + 0.4f && drop.x < roofArea.max.x - 0.4f && drop.z > roofArea.min.z + 0.4f && drop.z < roofArea.max.z - 0.4f;

					if (inside && drop.y < roofArea.min.y - 0.2f && drop.y > roofArea.min.y - 3f)
						sheltered++;
					else if (!inside && drop.y < 2.5f && Vector3.Distance(drop, roofArea.center) < 12f)
						near++;
				}

				yield return new WaitForSeconds(0.1f);
			}

			Check($"Under the hut's roof it stays dry ({sheltered} drops inside, {near} falling nearby)", roofs.Count > 0 && sheltered == 0 && near > 0);
			yield return View("16b_roof", new Vector3(-6f, 4.5f, -6f), new Vector3(0f, 2.8f, 2f));

			// The hut's roof cells make one roof: verges only on its two gable ends, one ridge cap per pair
			int Shown(string part) => roofs.Sum(roof => roof.GetComponentsInChildren<Transform>().Count(child => child.name == part));
			var verges = Shown("VergeLeft") + Shown("VergeRight");
			var ridges = Shown("RidgeShared");
			var trimmed = roofs.Any(roof => roof.GetComponentsInChildren<Transform>(true).Any(child => child.name == "VergeLeft"));
			Check($"The roof is trimmed where it's open ({verges} verges, {ridges} ridge caps{(trimmed ? "" : ", no roof art")})", !trimmed || (verges == 4 && ridges == roofs.Count / 2));
			yield return View("16_rain", new Vector3(9f, 6f, -14f), new Vector3(0f, 1.5f, 0f));

			weather.SetWeather(WeatherKind.Clear);

			yield return Storybooks(inputMode, player, movement);

			yield return BrambleQuest(player, movement);

			yield return WitchName(inputMode, player);

			yield return WitchArt(player);

			yield return GatherPrompt(player);

			yield return CompanionChains(player, movement);

			yield return OldHutSave();

			report.AppendLine($"Inventory: {string.Join(", ", inventory.Items.Select(stack => stack.ToString()))}");
		}

		// The interact prompt names what the interact key will do: a herb in reach beats Sable at the witch's feet, and once it's
		// gathered the prompt changes straight away
		private IEnumerator GatherPrompt(PlayerCharacter player)
		{
			var hud = FindAnyObjectByType<UserInterface.Views.HudView>();
			var movement = player.GetComponent<IMovementController>();
			var cat = FindAnyObjectByType<CatCompanion>();
			var respawn = typeof(Gatherable).GetField("respawnSeconds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			var herb = FindObjectsByType<Gatherable>(FindObjectsSortMode.None)
				.Where(gatherable => gatherable.CanInteract && !gatherable.Prompt.Contains("opens at night") && (float)respawn.GetValue(gatherable) > 0f)
				.OrderBy(gatherable => Vector3.Distance(gatherable.transform.position, player.transform.position))
				.FirstOrDefault();

			if (herb == null)
			{
				report.AppendLine("NOTE  No gatherable to test the prompt with");
				yield break;
			}

			movement.Teleport(herb.transform.position - player.transform.forward * 1.1f + Vector3.up * 0.2f);
			yield return new WaitForSeconds(0.3f);

			// Sable right where the witch is looking, closer than the herb
			cat.transform.position = player.transform.position + player.transform.forward * 0.9f;
			yield return new WaitForFixedUpdate();
			yield return null;

			var before = hud.PromptText;
			Check($"With a herb in reach, the prompt offers it, not Sable (\"{before}\")", ReferenceEquals(hud.Focus, herb) && before.Contains(herb.Prompt));

			Tap(Key.R);
			yield return new WaitForSeconds(0.3f);

			// A neighbouring herb of the same kind may take its place; this one must be gone from the prompt
			var after = hud.PromptText;
			Check($"Gathering it updates the prompt straight away (now \"{after}\")", !herb.CanInteract && !ReferenceEquals(hud.Focus, herb));
		}

		// The Stellar Witch art (on machines with the packs): locomotion from Synty, and the Human Spellcasting
		// clips on the upper body while a spell is readied and for each cast
		private IEnumerator WitchArt(PlayerCharacter player)
		{
			var swap = player.GetComponentsInChildren<Art.ArtSwap>().FirstOrDefault(art => art.Key == "witch");
			var rig = swap != null ? swap.ArtAnimator : null;

			if (rig == null || rig.runtimeAnimatorController == null || rig.parameters.All(parameter => parameter.name != "CastStyle"))
			{
				report.AppendLine("NOTE  The witch has no rigged art on this machine; animation checks skipped");
				yield break;
			}

			var movement = player.GetComponent<IMovementController>();
			var caster = player.GetComponent<ISpellCaster>();

			Check($"The witch's art is a humanoid rig with the casting layer ({rig.layerCount} layers)", rig.isHuman && rig.layerCount == 2);

			var head = rig.GetBoneTransform(HumanBodyBones.Head);
			var headHeight = head.position.y - player.transform.position.y;
			Check($"She is witch-sized (head {headHeight:0.00}m up)", headHeight > 1.05f && headHeight < 1.35f);

			var untextured = swap.Art.GetComponentsInChildren<Renderer>().SelectMany(renderer => renderer.sharedMaterials)
				.Where(material => material != null && (!material.HasProperty("_BaseMap") || material.GetTexture("_BaseMap") == null))
				.Select(material => material.name).Distinct().ToList();
			Check($"Her materials keep their textures ({string.Join(", ", untextured)})", untextured.Count == 0);

			movement.Teleport(new Vector3(-3f, 0.2f, -15f));

			// Spells put away: standing idle
			if (caster.ActiveSpell != null)
				caster.SelectSlot(caster.ActiveSlot);

			yield return new WaitForSeconds(1.5f);
			Check("Standing still she idles", rig.GetCurrentAnimatorStateInfo(0).IsName("Locomotion") && rig.GetCurrentAnimatorStateInfo(1).IsName("Empty"));
			yield return FrameWitch(player, 3.2f);
			Shot("27_witch_idle");

			caster.SelectSlot(0);
			yield return new WaitForSeconds(1.2f);
			var ready = rig.GetCurrentAnimatorStateInfo(1);
			Check($"Readying a spell raises her casting hand ({caster.ActiveSpell?.Id})", ready.IsName("Ready") || ready.IsName("ReadyIdle"));

			// Bubble is called down from the sky; everything else she points or pushes
			caster.Cast();
			yield return new WaitForSeconds(0.25f);
			var cast = rig.GetCurrentAnimatorStateInfo(1);
			var expected = $"Cast{(int)CharacterAnimator.CastStyleFor(caster.ActiveSpell.Effect)}";
			Check($"Casting plays a cast ({expected})", cast.IsName(expected));
			Shot("28_witch_cast");
			EndFrame();

			caster.SelectSlot(caster.ActiveSlot);

			// Her hair and cloth sway (UnityChanSpringBone, when installed): a hair bone swings as she sets off
			var springBones = swap.Art.GetComponentsInChildren<MonoBehaviour>().Where(component => component != null && component.GetType().Name == "SpringBone").ToList();
			var hairBone = springBones.Select(bone => bone.transform).FirstOrDefault(bone => bone.name.ToLowerInvariant().Contains("hair")) ?? springBones.FirstOrDefault()?.transform;
			var hairRest = hairBone != null ? hairBone.localRotation : Quaternion.identity;
			var hairSwing = 0f;

			// Footsteps come from her feet landing, not a timer
			var animator = player.GetComponentInChildren<CharacterAnimator>();
			var steps = new List<float>();
			void Stepped() => steps.Add(Time.time);
			animator.FootPlanted += Stepped;

			Hold(Key.W);

			for (var t = 0f; t < 1.2f; t += Time.deltaTime)
			{
				if (hairBone != null)
					hairSwing = Mathf.Max(hairSwing, Quaternion.Angle(hairRest, hairBone.localRotation));

				yield return null;
			}

			yield return new WaitForSeconds(0.8f);
			animator.FootPlanted -= Stepped;

			// Running at 5.5 m/s is about three steps a second; ignore the first half second of setting off
			var cadence = steps.Count(time => time > steps.FirstOrDefault() + 0.5f) / Mathf.Max(0.01f, (steps.LastOrDefault() - steps.FirstOrDefault() - 0.5f));
			Check($"Her footsteps fall as her feet land ({steps.Count} steps, {cadence:0.0} a second; timed steps off: {ServiceLocator.Get<IAudioService>().FootstepsFromAnimation})",
				steps.Count >= 4 && cadence > 1.5f && cadence < 6f && ServiceLocator.Get<IAudioService>().FootstepsFromAnimation);

			if (springBones.Count > 0)
				Check($"Her hair sways as she runs ({springBones.Count} spring bones; {hairBone.name} swung {hairSwing:0.0}°)", hairSwing > 2f);
			else
				report.AppendLine("NOTE  UnityChanSpringBone isn't installed; her hair doesn't sway");

			var running = rig.GetCurrentAnimatorStateInfo(0);
			Check($"Running uses the locomotion blend (speed {rig.GetFloat("Velocity"):0.0})", running.IsName("Locomotion") && rig.GetFloat("Velocity") > 4f);
			yield return FrameWitch(player, 3.5f);
			Shot("29_witch_run");
			Release();
			EndFrame();

			movement.Teleport(new Vector3(-3f, 0.2f, -15f));
			yield return new WaitForSeconds(0.5f);

			// On the broom she sits on the stick, whatever pose the clip has
			var broom = player.GetComponentsInChildren<Transform>(true).First(part => part.name == "Broom");
			var hips = rig.GetBoneTransform(HumanBodyBones.Hips);

			Tap(Key.F);
			yield return Until(() => player.GetComponent<IBroomController>().IsMounted);
			yield return new WaitForSeconds(1.5f);

			// Measured from the stick she's drawn on, to the tops of her thighs, with the other reference heights for comparison
			var stick = broom.GetComponentsInChildren<Renderer>().First(part => part.name == "Handle").bounds.center.y;
			var seat = animator.SeatHeight.Value - stick;
			report.AppendLine($"NOTE  Broom ride heights above the stick: thighs {seat:0.00}, hips bone {hips.position.y - stick:0.00}, body {rig.bodyPosition.y - stick:0.00}, feet {Mathf.Min(rig.GetBoneTransform(HumanBodyBones.LeftFoot).position.y, rig.GetBoneTransform(HumanBodyBones.RightFoot).position.y) - stick:0.00}");
			Check($"On the broom she sits on the stick (tops of her thighs {seat:0.00}m above it; riding {rig.GetCurrentAnimatorClipInfo(0).FirstOrDefault().clip?.name})", Mathf.Abs(seat - CharacterAnimator.SeatClearance) < 0.06f);
			yield return FrameWitch(player, 3f);
			Shot("30_witch_broom");
			yield return FrameSpot(player.transform.position + player.transform.right * 2.6f + Vector3.up * 1.0f, player.transform.position + Vector3.up * 0.9f);
			Shot("30b_witch_broom_side");
			EndFrame();

			Tap(Key.F);
			yield return Until(() => !player.GetComponent<IBroomController>().IsMounted);
			yield return new WaitForSeconds(1f);
		}

		// Earning Bramble from start to finish: her book, then each thing she asks for, with the climb jumped for real
		private bool landed;

		// A run and a double jump towards a target, as a player would, from one stone's middle (or from where she
		// stands), once any moving target is in reach. Optionally something she casts in mid air, too
		private IEnumerator Hop(Vector3? from, Func<Vector3> target, Func<bool> ready = null, Action inAir = null)
		{
			var player = FindAnyObjectByType<PlayerCharacter>();
			var movement = player.GetComponent<IMovementController>();

			if (from.HasValue)
			{
				movement.Teleport(from.Value + Vector3.up * 0.15f);
				yield return new WaitForSeconds(0.5f);
			}

			if (ready != null)
				yield return Until(ready, 8f);

			Aim(target() - player.transform.position);
			yield return null;

			Hold(Key.W);
			yield return new WaitForSeconds(0.2f);
			Hold(Key.W, Key.Space);
			yield return new WaitForSeconds(0.28f);
			Hold(Key.W);
			yield return new WaitForSeconds(0.04f);
			Hold(Key.W, Key.Space);
			yield return new WaitForSeconds(0.2f);
			Hold(Key.W);

			inAir?.Invoke();

			var settled = false;

			for (var t = 0f; t < 1.2f && !settled; t += Time.deltaTime)
			{
				var aim = target();
				var across = Vector2.Distance(new Vector2(player.transform.position.x, player.transform.position.z), new Vector2(aim.x, aim.z));

				// Off with the key once over the target, to stop on it
				if (across < 0.8f)
					Release();

				// Landed on it: a player would move on, and on a stone the tide takes, must
				settled = movement.IsGrounded && across < 1.4f && Mathf.Abs(player.transform.position.y - aim.y) < 0.5f;

				yield return null;
			}

			Release();
			yield return new WaitForSeconds(settled ? 0.1f : 0.5f);

			var position = player.transform.position;
			var end = target();
			landed = movement.IsGrounded && Mathf.Abs(position.y - end.y) < 0.5f && Vector2.Distance(new Vector2(position.x, position.z), new Vector2(end.x, end.z)) < 2.2f;
		}

		// Turns the view, and so the way W walks, to face a direction
		private static void Aim(Vector3 heading)
		{
			var cameraController = FindAnyObjectByType<global::Camera.CameraController>();
			var yawField = typeof(global::Camera.CameraController).GetField("yaw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			yawField.SetValue(cameraController, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg);
		}

		private IEnumerator BrambleQuest(PlayerCharacter player, IMovementController movement)
		{
			var database = ServiceLocator.Get<GameDatabase>();
			var quests = ServiceLocator.Get<IQuestLog>();
			var inventory = ServiceLocator.Get<IInventory>();
			var potions = ServiceLocator.Get<IPotionEffects>();
			var home = ServiceLocator.Get<IHomeService>();
			var roster = ServiceLocator.Get<ICompanionRoster>();
			var bramble = database.FindCompanion("bramble");
			var recruit = FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).First(found => found.name.StartsWith("Bramble"));
			var hud = FindFirstObjectByType<UserInterface.Views.HudView>();

			IEnumerator Choose(string label)
			{
				var option = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
					.FirstOrDefault(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith(label));

				Check($"Bramble's dialogue offers \"{label}\"", option != null);
				option?.onClick.Invoke();
				yield return new WaitForSeconds(0.4f);
			}

			IEnumerator Talk()
			{
				recruit.Interact(player.gameObject);
				yield return new WaitForSeconds(0.4f);
			}

			ServiceLocator.Get<Books.Interfaces.IBookCollection>().Collect(database.FindBook("eye_of_newt"));
			yield return new WaitForSeconds(0.5f);

			Check($"Her book reveals Bramble ({recruit.transform.position.y:0.0} m up)", quests.IsRevealed(bramble) && recruit.transform.position.y > -5f);
			Check($"The HUD says where to find her (\"{hud.ShownQuest}\")", hud.ShownQuest.Contains("Find Bramble") || quests.Followed != bramble);

			movement.Teleport(recruit.transform.position + Vector3.back * 2f);
			yield return new WaitForSeconds(0.5f);
			yield return View("30_burrow", recruit.transform.position + new Vector3(-3f, 2.5f, -5f), recruit.transform.position + new Vector3(3f, 0.5f, 2f));

			yield return Talk();
			Shot("30b_bramble_meets");
			Check("Meeting her starts the first step", quests.HasStarted(bramble) && quests.StepIndex(bramble) == 0);
			Check("She can't take anything yet", !quests.IsMet(quests.Current(bramble)));
			yield return Choose("Goodbye");

			var spectacles = FindObjectsByType<QuestPickup>(FindObjectsSortMode.None).First(found => found.name == "Spectacles");
			Check("The spectacles can be picked up", spectacles.CanInteract);
			yield return View("31_spectacles", spectacles.transform.position + new Vector3(1.2f, 1f, -1.5f), spectacles.transform.position);
			spectacles.Interact(player.gameObject);
			Check("They go in the satchel", inventory.Count(database.FindItem("brambles_spectacles")) == 1 && !spectacles.CanInteract);

			yield return Talk();
			yield return Choose("Give Bramble the spectacles");
			Check("Handing them in takes them", inventory.Count(database.FindItem("brambles_spectacles")) == 0 && quests.StepIndex(bramble) == 1);
			yield return Choose("Goodbye");

			var rug = database.FindBuildPiece("rug");

			Check($"The hut's own rug doesn't count (it has one: {home.Has(rug)})", home.Has(rug) && !quests.IsMet(quests.Current(bramble)));
			home.Place(rug, new Vector3(4f, 0f, -6f), Quaternion.identity);

			Check("Building the rug meets the rug step", quests.IsMet(quests.Current(bramble)));
			yield return Talk();
			yield return Choose("Tell Bramble about the rug");
			yield return Choose("Goodbye");

			var boulder = FindFirstObjectByType<World.QuestMoveGoal>();
			var movable = boulder.GetComponent<Movable>();
			var aimedAt = Physics.Raycast(boulder.transform.position + Vector3.up * 3f, Vector3.down, out var aimHit, 4f, Utilities.LayerUtility.AimMask, QueryTriggerInteraction.Ignore)
				? aimHit.collider.GetComponentInParent<Movable>() : null;
			Check("Levitate can aim at the boulder", aimedAt == movable);
			Check("The boulder step waits for the boulder", !quests.IsMet(quests.Current(bramble)));

			movable.BeginLevitate(Color.white);
			boulder.transform.position += new Vector3(-1f, 1f, 3.2f);
			yield return null;
			movable.EndLevitate();
			yield return Until(() => quests.HasGoal(boulder.Goal));
			Check("Moving the boulder clears the burrow", quests.IsMet(quests.Current(bramble)));

			yield return Talk();
			yield return Choose("Tell Bramble the door's clear");
			yield return Choose("Goodbye");

			var tonic = database.FindItem("leaping_tonic");
			if (inventory.Count(tonic) > 0)
				inventory.Remove(tonic, inventory.Count(tonic));

			Check("The tonic step waits for a tonic", !quests.IsMet(quests.Current(bramble)));
			inventory.Add(tonic, 2);
			yield return Talk();
			yield return Choose("Give Bramble a Leaping Tonic");
			Check("She takes just the one", inventory.Count(tonic) == 1 && quests.StepIndex(bramble) == 4);
			yield return Choose("Goodbye");

			Tap(Key.J);
			yield return new WaitForSeconds(0.4f);
			Shot("32_journal");
			Tap(Key.J);
			yield return new WaitForSeconds(0.4f);
			Shot("32b_quest_tracker");

			// The Old Oak
			var oak = GameObject.Find("OldOak").transform;
			var course = oak.GetComponent<World.TrialCourse>();
			var cameraController = FindAnyObjectByType<global::Camera.CameraController>();
			var yawField = typeof(global::Camera.CameraController).GetField("yaw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			yield return View("33_old_oak", oak.position + new Vector3(-10f, 20f, -11f), oak.position + Vector3.up * 14f);

			movement.Teleport(oak.position + Vector3.back * 7f + Vector3.up * 0.3f);
			yield return new WaitForSeconds(0.6f);

			// Q and E turn the view by key, but turn the piece instead while Conjure is readied
			var lookYaw = (float)yawField.GetValue(cameraController);
			Hold(Key.E);
			yield return new WaitForSecondsRealtime(0.4f);
			Release();
			yield return null;
			var turnedRight = Mathf.DeltaAngle(lookYaw, (float)yawField.GetValue(cameraController));
			Hold(Key.Q);
			yield return new WaitForSecondsRealtime(0.4f);
			Release();
			yield return null;
			Check($"E turns the view right and Q back ({turnedRight:0} degrees)", turnedRight > 10f && Mathf.Abs(Mathf.DeltaAngle(lookYaw, (float)yawField.GetValue(cameraController))) < turnedRight);

			var broom = player.GetComponent<IBroomController>();
			broom.Toggle();
			Check($"No flying at the Old Oak (mounted: {broom.IsMounted})", !broom.IsMounted);

			// Dropped onto the mushroom at the foot, as if walking off it: it must throw her up to the first branch
			var mushroom = oak.GetComponentsInChildren<World.BouncePad>().First();
			var firstBranch = GameObject.Find("Shelf0").transform.position;
			movement.Teleport(mushroom.transform.position + Vector3.up * 3f);

			var apex = 0f;

			for (var t = 0f; t < 1.6f; t += Time.deltaTime)
			{
				apex = Mathf.Max(apex, player.transform.position.y);
				yield return null;
			}

			Check($"The mushroom throws her level with the first branch (apex {apex:0.0}, branch {firstBranch.y:0.0})", apex >= firstBranch.y);

			Vector3 Shelf(int index) => GameObject.Find($"Shelf{index}").transform.position;

			potions.Clear();

			foreach (var (from, to) in new[] { (0, 1), (1, 2), (2, 3) })
			{
				yield return Hop(Shelf(from), () => Shelf(to));
				Check($"Branch {from} to {to} can be jumped", landed);
			}

			Check($"The first lantern is remembered (reached {course.Reached})", course.Reached == 0);

			// Onto the gliding branch at its near end, a ride across, and off at its far end
			var glider = GameObject.Find("GlidingBranch").transform;
			var gliderTop = glider.GetComponentInChildren<Renderer>().sharedMaterial;
			var stillGrass = Art.ArtSwap.Set.Find("surface:grass")?.Material;
			Check($"The gliding branch's grass isn't the world-space kind ({gliderTop.name})", gliderTop != stillGrass);

			var shelfThree = Shelf(3);
			var shelfSix = Shelf(6);

			float FlatTo(Vector3 point) => Vector2.Distance(new Vector2(glider.position.x, glider.position.z), new Vector2(point.x, point.z));

			// It lingers at each end of its glide, so that's when a player would jump
			yield return Hop(shelfThree, () => glider.position, () => FlatTo(shelfThree) < 4.9f);
			Check($"Branch 3 to the gliding branch can be jumped (at {player.transform.position - glider.position})", landed);
			Shot("33b_gliding_branch");

			yield return Hop(null, () => shelfSix, () => FlatTo(shelfSix) < 4.9f);
			Check($"The gliding branch to branch 6 can be jumped (at {player.transform.position - shelfSix})", landed);

			yield return Hop(Shelf(6), () => Shelf(7));
			Check($"The big gap can't be jumped without a tonic (at {player.transform.position.y:0.0})", !landed);

			movement.Teleport(Shelf(6) + Vector3.up * 0.15f);
			yield return new WaitForSeconds(0.5f);
			Check($"The second lantern is remembered (reached {course.Reached})", course.Reached == 1);

			// Falling doesn't trap her: she stays on the ground, can walk off, and the lantern at the foot lifts her if she wants
			var lift = oak.GetComponentInChildren<World.TrialLift>();
			movement.Teleport(lift.transform.position + Vector3.back * 1.5f + Vector3.up * 0.4f);
			yield return new WaitForSeconds(1.5f);
			Check($"A fall leaves her on the ground, free to leave (at {player.transform.position.y - oak.position.y:0.0})", player.transform.position.y - oak.position.y < 1f && movement.IsGrounded);
			Check("The lantern at the foot offers a lift", lift.CanInteract);
			yield return View("33c_wind_lift", lift.transform.position + new Vector3(2f, 2f, -3.5f), lift.transform.position + Vector3.up);
			lift.Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);
			Check($"It lifts her to the last lantern (at {player.transform.position.y:0.0})", Mathf.Abs(player.transform.position.y - Shelf(6).y) < 1f);

			Check("Drinking the tonic", potions.Drink(tonic));
			yield return Hop(Shelf(6), () => Shelf(7));
			Check($"With the tonic the big gap can be jumped (at {player.transform.position.y:0.0})", landed);

			yield return Hop(Shelf(7), () => Shelf(8));
			Check("The next branch can be jumped", landed);

			var nest = GameObject.Find("OakNest").transform.position;
			yield return Hop(Shelf(8), () => nest + Vector3.up * 0.2f);
			Check($"The last jump reaches the nest (at {player.transform.position.y:0.0})", landed);
			Shot("34_nest");

			potions.Clear();

			var acorn = FindObjectsByType<QuestPickup>(FindObjectsSortMode.None).First(found => found.name == "Acorn");
			Check("The acorn is in the nest", acorn.CanInteract);
			yield return View("34b_acorn", acorn.transform.position + new Vector3(2f, 1.5f, -2f), acorn.transform.position);
			acorn.Interact(player.gameObject);

			movement.Teleport(recruit.transform.position + Vector3.back * 2f);
			yield return new WaitForSeconds(0.5f);

			Check("Bramble isn't living with you until it's all done", !roster.IsResident(bramble));
			yield return Talk();
			yield return Choose("Give Bramble the acorn");
			Check("The acorn earns her: she moves in", roster.IsResident(bramble) && quests.Current(bramble) == null);
			yield return Choose("See you at home!");
			Check("A resident Bramble appears at home", FindObjectsByType<CompanionResident>(FindObjectsSortMode.None).Any(found => found.name.StartsWith("Bramble")));
		}

		private IEnumerator Choose(string who, string label)
		{
			var option = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.FirstOrDefault(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith(label));

			Check($"{who}'s dialogue offers \"{label}\"", option != null);
			option?.onClick.Invoke();
			yield return new WaitForSeconds(0.4f);
		}

		// The other companions' quest chains, walked through as a player would: the world's pieces really reached and
		// the spells really cast, with what a chain merely asks you to bring handed to her
		private IEnumerator CompanionChains(PlayerCharacter player, IMovementController movement)
		{
			var database = ServiceLocator.Get<GameDatabase>();
			var quests = ServiceLocator.Get<IQuestLog>();
			var inventory = ServiceLocator.Get<IInventory>();
			var potions = ServiceLocator.Get<IPotionEffects>();
			var home = ServiceLocator.Get<IHomeService>();
			var roster = ServiceLocator.Get<ICompanionRoster>();
			var books = ServiceLocator.Get<Books.Interfaces.IBookCollection>();
			var dayCycle = ServiceLocator.Get<Sky.Interfaces.IDayCycle>();
			var broom = player.GetComponent<IBroomController>();

			potions.Clear();

			Vector3 At(string name) => GameObject.Find(name).transform.position;

			T Pickup<T>(string name) where T : Component => FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(found => found.name == name);

			IEnumerator Meet(string id, string bookId, string title)
			{
				var companion = database.FindCompanion(id);
				var recruit = FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).First(found => found.Companion == companion);

				// Earlier checks have already read some of the books
				if (!books.Has(database.FindBook(bookId)))
					Check($"{companion.DisplayName} can't be found until {title} is read", !quests.IsRevealed(companion) && recruit.transform.position.y < -100f);

				books.Collect(database.FindBook(bookId));
				yield return new WaitForSeconds(0.4f);
				Check($"{title} reveals {companion.DisplayName}", quests.IsRevealed(companion) && recruit.transform.position.y > -100f);
				Check($"{title} says where to look, on its last page", database.FindBook(bookId).Pages.Last().Contains(companion.DisplayName));

				Talk(id);
				yield return new WaitForSeconds(0.4f);
				Check($"Meeting {companion.DisplayName} starts their chain, and nothing's ready yet", quests.HasStarted(companion) && quests.StepIndex(companion) == 0 && !quests.IsMet(quests.Current(companion)));
				yield return Choose(companion.DisplayName, "Goodbye");
			}

			void Talk(string id)
			{
				var companion = database.FindCompanion(id);
				var recruit = FindObjectsByType<CompanionRecruit>(FindObjectsSortMode.None).First(found => found.Companion == companion);

				movement.Teleport(recruit.transform.position + Vector3.back * 1.6f + Vector3.up * 0.2f);
				recruit.Interact(player.gameObject);
			}

			IEnumerator Report(string id, string label, bool final = false)
			{
				var companion = database.FindCompanion(id);

				Check($"{companion.DisplayName}: the step is ready for \"{label}\"", quests.IsMet(quests.Current(companion)));
				Talk(id);
				yield return new WaitForSeconds(0.5f);
				yield return Choose(companion.DisplayName, label);

				if (final)
				{
					Check($"{companion.DisplayName} moves in at the end of the chain", roster.IsResident(companion) && quests.Current(companion) == null);
					yield return Choose(companion.DisplayName, "See you at home!");
				}
				else
					yield return Choose(companion.DisplayName, "Goodbye");
			}

			void Pick(string name)
			{
				var pickup = Pickup<QuestPickup>(name);
				Check($"{name} can be picked up at its step", pickup.CanInteract);
				pickup.Interact(player.gameObject);
			}

			void Build(string id, Vector3 position, string who)
			{
				var piece = database.FindBuildPiece(id);
				Check($"{who} waits for a {piece.DisplayName} of her own", !quests.IsMet(quests.Current(database.Companions.First(found => found.DisplayName == who))));
				home.Place(piece, position, Quaternion.identity);
			}

			// --- Ember ---
			yield return Meet("ember", "lantern_hill", "The Lantern Under the Hill");
			Build("lamp", new Vector3(-7f, 0f, 3f), "Ember");
			yield return Report("ember", "Tell Ember about the lamp");

			inventory.Add(database.FindItem("glimmer_draught"), 1);
			yield return Report("ember", "Give Ember a Glimmer Draught");

			var chimney = GameObject.Find("EmbersChimney").transform;
			var chimneyCourse = chimney.GetComponent<World.TrialCourse>();
			yield return View("40_chimney", chimney.position + new Vector3(7f, 7f, 24f), chimney.position + Vector3.up * 5f);

			// She can walk in through the doorway from the open meadow to the north
			movement.Teleport(chimney.position + new Vector3(0f, 0.3f, 15f));
			yield return new WaitForSeconds(0.5f);
			Aim(Vector3.back);
			Hold(Key.W);
			yield return new WaitForSeconds(2.6f);
			Release();
			yield return new WaitForSeconds(0.3f);
			var walkedIn = Vector2.Distance(new Vector2(player.transform.position.x, player.transform.position.z), new Vector2(chimney.position.x, chimney.position.z));
			Check($"The Chimney's doorway can be walked through ({walkedIn:0.0} m from its centre)", walkedIn < 7f);
			Shot("40b_chimney_inside");

			broom.Toggle();
			Check($"No flying in the Chimney (mounted: {broom.IsMounted})", !broom.IsMounted);

			yield return Hop(chimney.position + new Vector3(0.5f, 0.1f, 0.5f), () => At("ChimneyLedge0"));
			Check("The first ledge can be reached from the floor", landed);
			yield return Hop(At("ChimneyLedge0"), () => At("ChimneyLedge1"));
			Check("Ledge 0 to 1 can be jumped", landed);
			yield return Hop(At("ChimneyLedge1"), () => At("ChimneyLedge2"));
			Check("Ledge 1 to 2 can be jumped", landed);

			yield return Hop(At("ChimneyLedge2"), () => At("ChimneyStone3"));
			Check($"Without a light the way stops at ledge 2 (at {player.transform.position.y:0.0})", !landed && !quests.HasGoal(ContentBuilderGoals.EmberHiddenWay));

			var wisp = player.GetComponent<Spells.Effects.WispSpell>();
			movement.Teleport(At("ChimneyLedge2") + Vector3.up * 0.15f);
			yield return new WaitForSeconds(0.3f);
			wisp.Cast();
			yield return new WaitForSeconds(1f);
			Shot("40c_chimney_wisp");

			foreach (var (from, to) in new[] { ("ChimneyLedge2", "ChimneyStone3"), ("ChimneyStone3", "ChimneyStone4"), ("ChimneyStone4", "ChimneyStone5"), ("ChimneyStone5", "ChimneyLedge6") })
			{
				yield return Hop(At(from), () => At(to));
				Check($"By Wisp light, {from} to {to} can be jumped", landed);
			}

			yield return new WaitForSeconds(0.3f);
			Check($"Landing past the hidden stones finds the way (lantern {chimneyCourse.Reached})", quests.HasGoal(ContentBuilderGoals.EmberHiddenWay) && chimneyCourse.Reached == 0);
			wisp.Cast();

			var chimneyLift = FindObjectsByType<World.TrialLift>(FindObjectsSortMode.None).OrderBy(found => Vector3.Distance(found.transform.position, chimney.position)).First();
			Check("The Chimney's lift offers to carry her up", chimneyLift.CanInteract);
			movement.Teleport(chimneyLift.transform.position + Vector3.up * 0.3f);
			yield return new WaitForSeconds(0.5f);
			chimneyLift.Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);
			Check($"It carries her to the last light (at {player.transform.position.y:0.0})", Mathf.Abs(player.transform.position.y - At("ChimneyLedge6").y) < 1f);

			yield return Report("ember", "Tell Ember you found the way");

			foreach (var (from, to) in new[] { ("ChimneyLedge6", "ChimneyLedge7"), ("ChimneyLedge12", "ChimneyLedge13"), ("ChimneyLedge13", "ChimneyTop") })
			{
				yield return Hop(At(from), () => At(to));
				Check($"{from} to {to} can be jumped", landed);
			}

			Shot("40d_chimney_top");
			yield return View("40e_chimney_lantern", At("EmbersLantern") + new Vector3(1.8f, 1.4f, -1.6f), At("EmbersLantern"));
			Pick("EmbersLantern");
			yield return Report("ember", "Give Ember her lantern", true);

			// --- Hoot ---
			yield return Meet("hoot", "counted_stars", "The Owl Who Counted Stars");
			yield return View("41_thundercloud", At("Thundercloud") + new Vector3(4.5f, 1f, -6f), At("Thundercloud") + Vector3.down * 1.5f);

			movement.Teleport(At("StarChartPage") + Vector3.up * 0.2f);
			yield return new WaitForSeconds(0.4f);
			yield return View("41b_chart_page", At("StarChartPage") + new Vector3(1.5f, 1.2f, -1.5f), At("StarChartPage"));
			Pick("StarChartPage");
			yield return Report("hoot", "Give Hoot the star chart");

			Build("owl_perch", new Vector3(-5f, 0f, 5f), "Hoot");
			yield return View("41c_perch", new Vector3(-3f, 2.2f, 2f), new Vector3(-5f, 1f, 5f));
			yield return Report("hoot", "Tell Hoot about the perch");

			var cloud = FindAnyObjectByType<World.GustGoal>();
			var gust = player.GetComponent<Spells.Effects.GustSpell>();
			var stand = new Vector3(cloud.transform.position.x + 2.5f, GameObject.Find("Hoot (Recruit)").transform.position.y - 1.3f, cloud.transform.position.z - 1f);
			movement.Teleport(stand + Vector3.up * 0.2f);
			yield return new WaitForSeconds(0.6f);
			Aim(cloud.transform.position - player.transform.position);
			yield return null;
			gust.Cast();
			yield return Until(() => quests.HasGoal(ContentBuilderGoals.HootThundercloud), 4f);
			Check($"A real Gust blows the thundercloud off (moved to {cloud.transform.position})", quests.HasGoal(ContentBuilderGoals.HootThundercloud));
			yield return Report("hoot", "Tell Hoot the cloud has gone");

			inventory.Add(database.FindItem("swiftness_brew"), 1);
			yield return Report("hoot", "Give Hoot a Swiftness Brew");

			var isle = GameObject.Find("OwlsStair").transform;
			yield return View("41d_owls_stair", isle.position + new Vector3(-13f, 11f, -13f), isle.position + Vector3.up * 7f);

			movement.Teleport(isle.position + new Vector3(2.5f, 0.3f, 2.5f));
			yield return new WaitForSeconds(0.5f);
			broom.Toggle();
			Check($"The broom still rides on the isle's surface, below the stair's wind (mounted: {broom.IsMounted})", broom.IsMounted);
			if (broom.IsMounted)
				broom.Toggle();

			yield return Hop(isle.position + new Vector3(4.4f, 0.1f, -1f), () => At("StairStone0"));
			Check("The stair's first stone can be reached from the isle", landed);

			movement.Teleport(At("StairStone1") + Vector3.up * 0.2f);
			yield return new WaitForSeconds(0.3f);
			broom.Toggle();
			Check($"No flying up on the stair (mounted: {broom.IsMounted})", !broom.IsMounted);

			yield return Hop(At("StairStone1"), () => At("StairStone2"));
			Check("Stair stone 1 to 2 can be jumped", landed);

			// Onto the gliding stone at its near end, a ride across, and off at its far end
			var stairGlider = GameObject.Find("StairGlider").transform;
			var stoneFour = At("StairStone4");
			var stoneSeven = At("StairStone7");

			float GliderTo(Vector3 point) => Vector2.Distance(new Vector2(stairGlider.position.x, stairGlider.position.z), new Vector2(point.x, point.z));

			yield return Hop(stoneFour, () => stairGlider.position, () => GliderTo(stoneFour) < 4.6f);
			Check($"Stair stone 4 to the glider can be jumped (at {player.transform.position - stairGlider.position})", landed);
			yield return Hop(null, () => stoneSeven, () => GliderTo(stoneSeven) < 4.6f);
			Check($"The glider to stair stone 7 can be jumped (at {player.transform.position - stoneSeven})", landed);

			Check("A lantern is remembered on the way up", isle.GetComponent<World.TrialCourse>().Reached >= 0);

			yield return Hop(At("StairStone8"), () => At("StairStone9"));
			Check("Stair stone 8 to the top can be jumped", landed);
			Shot("41e_stair_top");
			Pick("StarLens");
			yield return Report("hoot", "Give Hoot the star lens", true);

			// --- Tilly ---
			yield return Meet("tilly", "bubble_witch", "Bubble Witch");
			movement.Teleport(At("TillysShell") + Vector3.up * 0.2f);
			yield return new WaitForSeconds(0.3f);
			yield return View("42_tilly_shell", At("TillysShell") + new Vector3(-2f, 1.4f, 1.5f), At("TillysShell"));
			Pick("TillysShell");
			yield return Report("tilly", "Give Tilly her shell");

			Build("washtub", new Vector3(-3f, 0f, 5f), "Tilly");
			yield return View("42b_washtub", new Vector3(-1.5f, 2f, 3f), new Vector3(-3f, 0.4f, 5f));
			yield return Report("tilly", "Tell Tilly about the washtub");

			var rock = At("LighthouseLamp");
			var groundBy = new Vector3(rock.x + 3.2f, 0.4f, rock.z);
			yield return View("42c_lighthouse", rock + new Vector3(12f, -4f, -12f), rock + Vector3.down * 3f);

			movement.Teleport(groundBy);
			yield return new WaitForSeconds(0.5f);
			broom.Toggle();
			Check($"No flying up to the lighthouse (mounted: {broom.IsMounted})", !broom.IsMounted);

			// A jump alone doesn't get her up there
			Hold(Key.Space);
			yield return new WaitForSeconds(0.3f);
			Release();
			yield return new WaitForSeconds(1.2f);
			Check("The lighthouse rock can't be jumped", !quests.HasGoal(ContentBuilderGoals.TillyLamp));

			var bubble = player.GetComponent<Spells.Effects.BubbleSpell>();
			movement.Teleport(groundBy);
			yield return new WaitForSeconds(0.5f);
			bubble.Cast();
			yield return new WaitForSeconds(2f);

			// Up past the top, then steer over it and let go. The lamp's base is part of the rock, so she lands beside it
			Aim(rock - player.transform.position);
			Hold(Key.W);
			yield return Until(() => Vector2.Distance(new Vector2(player.transform.position.x, player.transform.position.z), new Vector2(rock.x, rock.z)) < 1.4f, 2.5f);
			Release();
			yield return Until(() => quests.HasGoal(ContentBuilderGoals.TillyLamp), 4f);
			Check($"A real Bubble carries her up to relight the lamp (at {player.transform.position - rock})", quests.HasGoal(ContentBuilderGoals.TillyLamp));
			yield return View("42d_lamp_lit", rock + new Vector3(3f, 1.5f, -3f), rock + Vector3.up * 0.8f);
			yield return Report("tilly", "Tell Tilly the lamp is lit");

			inventory.Add(database.FindItem("skyward_draught"), 1);
			yield return Report("tilly", "Give Tilly a Skyward Draught");

			World.TideStone Stone(int index) => GameObject.Find($"TideStone{index}").GetComponent<World.TideStone>();

			var shore = At("ShoreMark");
			yield return View("42e_tide_stones", shore + new Vector3(-8f, 6f, -14f), shore + new Vector3(-14f, 0f, 0f));

			// Left standing, a stone goes under and the sea carries her back
			movement.Teleport(shore + Vector3.up * 0.3f);
			yield return new WaitForSeconds(0.8f);
			yield return Until(() => Stone(0).IsAfloat && Stone(0).transform.position.y > 0.2f, 8f);
			movement.Teleport(Stone(0).transform.position + Vector3.up * 0.3f);
			yield return Until(() => !Stone(0).IsAfloat, 8f);
			Check("The tide takes a stone from under her", !Stone(0).IsAfloat);
			yield return Until(() => player.transform.position.y > -1f && movement.IsGrounded && Vector3.Distance(player.transform.position, shore) < 4f, 8f);
			Check($"The sea gives her back at the shore (at {player.transform.position - shore})", Vector3.Distance(player.transform.position, shore) < 4f);

			// Then hop them all, one after another, as they come up
			movement.Teleport(shore + Vector3.up * 0.3f);
			yield return new WaitForSeconds(0.8f);
			var tideCourse = GameObject.Find("TideStones").GetComponent<World.TrialCourse>();
			Check("The shore is remembered", tideCourse.Reached == 0);

			for (var i = 0; i < 7; i++)
			{
				var index = i;
				yield return Hop(null, () => Stone(index).transform.position, () =>
				{
					var stone = Stone(index);
					var rising = stone.GetComponent<World.MovingPlatform>().Velocity.y > 0.05f;

					return stone.IsAfloat && (rising && stone.transform.position.y > -0.5f || stone.transform.position.y > 0.25f);
				});
				Check($"Tide stone {i} can be hopped to", landed);
			}

			var islet = At("TideBell");
			yield return Hop(null, () => islet);
			Check("The last hop reaches the bell's rock", landed);
			Shot("42f_tide_bell");
			Pick("TideBell");

			var tideLift = FindObjectsByType<World.TrialLift>(FindObjectsSortMode.None).OrderBy(found => Vector3.Distance(found.transform.position, islet)).First();
			Check("A light on the rock offers the way back", tideLift.CanInteract);
			tideLift.Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);
			Check("It carries her back to the shore", Vector3.Distance(player.transform.position, shore) < 3f);
			yield return Report("tilly", "Give Tilly the bell", true);

			// --- Nova ---
			dayCycle.SkipTo(10f);
			yield return new WaitForSeconds(0.3f);
			yield return Meet("nova", "phoenix_claw", "The Claw of the Phoenix");

			if (inventory.Count(database.FindItem("stardust")) < 4)
				inventory.Add(database.FindItem("stardust"), 4 - inventory.Count(database.FindItem("stardust")));

			yield return Report("nova", "Give Nova the stardust");

			Build("telescope", new Vector3(-7f, 0f, 1f), "Nova");
			yield return Report("nova", "Tell Nova about the telescope");

			var nook = At("CometNookGoal");
			var astra = At("Shrine_Astra");
			var edge = astra + (nook - astra).normalized * 3.6f;
			var blink = player.GetComponent<Spells.Effects.BlinkSpell>();

			yield return Hop(edge, () => nook);
			Check("The Comet Nook can't be jumped to", !quests.HasGoal(ContentBuilderGoals.NovaComet));

			yield return Hop(edge, () => nook, null, blink.Cast);
			yield return Until(() => quests.HasGoal(ContentBuilderGoals.NovaComet), 2f);
			Check($"A real Blink crosses to the Comet Nook (at {player.transform.position - nook})", quests.HasGoal(ContentBuilderGoals.NovaComet));
			Shot("43_comet_nook");
			yield return Report("nova", "Tell Nova you reached the Nook");

			var starlight = database.Recipes.First(recipe => recipe.Id == "starlight");
			var scroll = FindObjectsByType<RecipeScroll>(FindObjectsSortMode.None).FirstOrDefault(found => found.name == "Scroll_starlight");
			Check("Nova's recipe scroll lies on the ridge", scroll != null);
			Check("Her recipe uses things the island grows", starlight.Output != null && starlight.Steps.Count >= 4);
			inventory.Add(database.FindItem("starlight_cordial"), 1);
			yield return Report("nova", "Give Nova a Starlight Cordial");

			var firstStar = GameObject.Find("StarStep0");
			var starCollider = firstStar.GetComponentInChildren<Collider>(true);
			yield return new WaitForSeconds(0.2f);
			Check("By day the constellation isn't there", !starCollider.enabled);

			dayCycle.SkipTo(22f);
			yield return new WaitForSeconds(0.4f);
			Check("At night its stars can be stood on", starCollider.enabled);
			yield return View("43b_constellation", firstStar.transform.parent.position + new Vector3(-13f, 9f, -14f), firstStar.transform.parent.position + Vector3.up * 7f);

			yield return Hop(firstStar.transform.parent.position + new Vector3(-1f, 0.1f, 2f), () => At("StarStep0"));
			Check("The first star can be reached from the ridge", landed);

			foreach (var (from, to) in new[] { (0, 1), (7, 8) })
			{
				yield return Hop(At($"StarStep{from}"), () => At($"StarStep{to}"));
				Check($"Star {from} to {to} can be jumped", landed);
			}

			Pick("FallenStar");
			Shot("43c_fallen_star");
			yield return Report("nova", "Give Nova the fallen star", true);

			Check($"Everyone has moved in ({roster.Residents.Count} residents)", database.Companions.All(roster.IsResident));
			dayCycle.SkipTo(9f);
			Tap(Key.Escape);
			yield return new WaitForSeconds(0.3f);
		}

		private static class ContentBuilderGoals
		{
			public const string EmberHiddenWay = "ember_hidden_way";

			public const string HootThundercloud = "hoot_thundercloud";

			public const string TillyLamp = "tilly_lamp";

			public const string NovaComet = "nova_comet";
		}

		private IEnumerator FrameWitch(PlayerCharacter player, float distance)
		{
			var target = player.transform.position + Vector3.up * 1f;
			var offset = (player.transform.forward + player.transform.right * 0.6f).normalized * distance + Vector3.up * 0.6f;

			EndFrame();

			frame = new GameObject("View_Witch").transform;
			frame.position = target + offset;
			frame.LookAt(target);

			ServiceLocator.Get<IEventBusSender>().SetCameraOverride(frame);

			yield return new WaitForSeconds(0.3f);
		}

		// The name given on the title screen is saved, shown on the HUD, filled into dialogue, and can be changed at the hearth
		private IEnumerator WitchName(GameState.Interfaces.IInputModeService inputMode, PlayerCharacter player)
		{
			var witch = ServiceLocator.Get<Identity.Interfaces.IWitchProfile>();
			Check($"The witch is called what she was named, tidied (\"{witch.Name}\")", witch.Name == "Marigold");
			Check("Dialogue fills in her name", witch.Personalise("\"Morning, {name}.\"") == "\"Morning, Marigold.\"");

			var hud = FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None).Any(text => text.isActiveAndEnabled && text.text.Contains("Marigold's home"));
			Check("The HUD shows whose home it is", hud);

			var saves = ServiceLocator.Get<Persistence.Interfaces.ISaveService>();
			saves.Save();
			Check($"The slot remembers her name (\"{saves.Describe(saves.CurrentSlot).WitchName}\")", saves.Describe(saves.CurrentSlot).WitchName == "Marigold");

			FindAnyObjectByType<Hearth>().Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);

			var rename = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.FirstOrDefault(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text == "Change my name");
			Check("The hearth offers to change your name", rename != null);
			rename?.onClick.Invoke();
			yield return new WaitForSeconds(0.3f);

			var nameView = FindAnyObjectByType<UserInterface.Views.NameView>();
			Check($"Changing your name starts from the current one (\"{nameView.Form?.Field.text}\")", nameView.IsOpen && nameView.Form.Field.text == "Marigold");
			Shot("20_rename");

			nameView.Form.Field.SetTextWithoutNotify("Hazel");
			nameView.Form.Submit();
			yield return new WaitForSeconds(0.3f);
			Check("Renaming takes effect and returns to play", witch.Name == "Hazel" && !nameView.IsOpen && inputMode.Mode == InputMode.Gameplay);
		}

		// Find a storybook, read it, then read it again from the bookcase at home
		private IEnumerator Storybooks(GameState.Interfaces.IInputModeService inputMode, PlayerCharacter player, IMovementController movement)
		{
			var books = ServiceLocator.Get<Books.Interfaces.IBookCollection>();
			var pickups = FindObjectsByType<StoryBookPickup>(FindObjectsSortMode.None);

			var floating = pickups.Where(pickup => !Physics.Raycast(pickup.transform.position + Vector3.up * 0.5f, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore)).Select(pickup => pickup.name).ToList();
			Check($"Six storybooks stand on solid ground around the world ({pickups.Length}; floating: {string.Join(", ", floating)})", pickups.Length == 6 && books.AllBooks.Count == 6 && floating.Count == 0);

			var shrines = FindObjectsByType<GlyphShrine>(FindObjectsSortMode.None);
			var besideShrines = pickups.Where(pickup => shrines.Any(shrine => Vector3.Distance(shrine.transform.position, pickup.transform.position) < 12f)).Select(pickup => pickup.name).ToList();
			Check($"No storybook sits beside a glyph shrine ({string.Join(", ", besideShrines)})", besideShrines.Count == 0);

			var bookcases = FindObjectsByType<Bookcase>(FindObjectsSortMode.None);
			Check($"The home has a bookcase ({bookcases.Length})", bookcases.Length >= 1);
			Check($"Before any are found, the bookcase holds no storybooks ({bookcases[0].ShownCount})", bookcases[0].ShownCount == 0);

			var database = ServiceLocator.Get<GameDatabase>();
			Check("The bookshelf can be built from home level 1", database.FindBuildPiece("bookshelf").RequiredHomeLevel == 1);

			// The starter hut is flagged, and unmaking it gives back half its cost
			var home = ServiceLocator.Get<IHomeService>();
			var placed = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None);
			var starterWall = placed.FirstOrDefault(piece => piece.Record.Starter && piece.Definition.Cost.Any(stack => stack.Amount >= 2));
			var starterCost = starterWall != null ? starterWall.Definition.Cost.Sum(stack => stack.Amount) : 0;
			var starterRefund = starterWall != null ? home.Refund(starterWall).Sum(stack => stack.Amount) : 0;
			Check($"Starter pieces are flagged ({placed.Count(piece => piece.Record.Starter)} of {placed.Length}) and Unmake returns half ({starterRefund} of {starterCost})",
				starterWall != null && bookcases.All(bookcase => bookcase.GetComponent<PlacedPiece>().Record.Starter) && starterRefund == starterWall.Definition.Cost.Sum(stack => stack.Amount / 2));

			var bubbleWitch = pickups.First(pickup => pickup.name.EndsWith("bubble_witch"));
			movement.Teleport(bubbleWitch.transform.position + Vector3.up * 0.2f);
			yield return View("17_storybook", bubbleWitch.transform.position + bubbleWitch.transform.forward * 3f + Vector3.up * 1.6f, bubbleWitch.transform.position + Vector3.up * 1f);

			bubbleWitch.Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);

			var reader = FindAnyObjectByType<UserInterface.Views.BookView>();
			Check("Picking up a storybook opens it to read", reader.IsOpen && reader.Book != null && reader.Book.Id == "bubble_witch" && books.Count == 1);
			Check("The book is taken from where it floated", !bubbleWitch.CanInteract && bubbleWitch.transform.Find("Book") is { gameObject: { activeSelf: false } });

			// And it now stands on the bookcase at home, in its own slot
			var bubbleIndex = books.AllBooks.ToList().FindIndex(storyBook => storyBook.Id == "bubble_witch");
			Check($"The book appears on the bookcase at home ({bookcases[0].ShownCount} shown)", bookcases[0].ShownCount == 1 && bookcases[0].Shows(bubbleIndex));

			Tap(Key.D);
			yield return new WaitForSeconds(0.3f);
			Check("D turns the page", reader.Spread == 1);
			Shot("18_book_pages");

			// Every page of every book fits on the page, and each page is numbered at its foot
			var overflowing = new List<string>();
			var misnumbered = new List<string>();

			foreach (var storyBook in books.AllBooks)
			{
				reader.Show(storyBook);

				for (var spread = 0; spread < reader.SpreadCount; spread++)
				{
					Canvas.ForceUpdateCanvases();

					if (reader.Overflowing)
						overflowing.Add($"{storyBook.Id} spread {spread + 1}");

					var (leftPage, rightPage) = reader.PageNumbers;
					var expectedRight = spread * 2 + 2 <= storyBook.Pages.Count ? $"{spread * 2 + 2}" : "";

					if (leftPage != $"{spread * 2 + 1}" || rightPage != expectedRight)
						misnumbered.Add($"{storyBook.Id} spread {spread + 1}: {leftPage}|{rightPage}");

					reader.Turn(1);
				}
			}

			Check($"Every storybook page fits ({books.AllBooks.Sum(storyBook => storyBook.Pages.Count)} pages; too long: {string.Join(", ", overflowing)})", overflowing.Count == 0);
			Check($"Every page carries its own number ({string.Join(", ", misnumbered)})", misnumbered.Count == 0);

			// A book with an odd number of pages ends on a left page
			var odd = books.AllBooks.FirstOrDefault(storyBook => storyBook.Pages.Count % 2 == 1);

			if (odd != null)
			{
				reader.Show(odd);
				reader.Turn(reader.SpreadCount);
				yield return new WaitForSeconds(0.3f);
				Shot("18c_book_last_page");
			}

			reader.Show(books.AllBooks.First(storyBook => storyBook.Id == "phoenix_claw"));
			yield return new WaitForSeconds(0.3f);
			Shot("18b_book_title");

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.3f);
			Check("Escape closes the book", !reader.IsOpen && inputMode.Mode == InputMode.Gameplay);

			var shelf3D = bookcases[0].transform;
			yield return View("19a_bookcase_books", shelf3D.position + shelf3D.forward * 2.2f + Vector3.up * 1.9f, shelf3D.position + Vector3.up * 1.7f);

			bookcases[0].Interact(player.gameObject);
			yield return new WaitForSeconds(0.3f);

			var shelf = FindAnyObjectByType<UserInterface.Views.BookcaseView>();
			Check("The bookcase lists the storybooks", shelf.IsOpen);
			Shot("19_bookcase");

			var read = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
				.Where(button => button.isActiveAndEnabled && button.GetComponentInChildren<UnityEngine.UI.Text>().text == "Read").ToList();
			Check($"Only found books can be read again ({read.Count})", read.Count == 1);

			read.FirstOrDefault()?.onClick.Invoke();
			yield return new WaitForSeconds(0.3f);
			Check("Read opens the book from the bookcase, at the start", reader.IsOpen && reader.Spread == 0 && !shelf.IsOpen);

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.3f);
			Check("Closing it goes back to the bookcase", shelf.IsOpen && !reader.IsOpen);

			Tap(Key.Escape);
			yield return new WaitForSeconds(0.3f);
			Check("Escape again returns to play", inputMode.Mode == InputMode.Gameplay);
		}

		// Sable: the art's scale, facing and materials, then sitting, grooming, pets, sleep and hopping up and down a ledge
		private IEnumerator CatScenario(PlayerCharacter player, IMovementController movement)
		{
			var cat = FindAnyObjectByType<CatCompanion>();
			var swap = cat.GetComponent<Art.ArtSwap>();
			var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

			if (swap.HasArt)
			{
				var profile = swap.Art.GetComponentInChildren<Art.CatRigProfile>();
				var roles = (Art.CatRigProfile.Role[])Enum.GetValues(typeof(Art.CatRigProfile.Role));
				Check($"Sable's art has a rig profile covering every behaviour ({profile?.States.Count} states)", profile != null && roles.All(profile.Has));

				var bones = swap.Art.GetComponentsInChildren<Transform>(true);
				var head = bones.FirstOrDefault(bone => bone.name == "head");
				var tailBase = bones.FirstOrDefault(bone => bone.name == "tail01");

				if (head != null && tailBase != null && profile != null)
				{
					// Standing head height in the world, from the measured idle pose and the art's scale
					var headHeight = profile.HeadHeight * swap.Art.transform.lossyScale.y;
					var facing = Vector3.Dot(Flat(head.position - tailBase.position).normalized, Flat(cat.transform.forward).normalized);
					Check($"Sable's art is cat-sized (head {headHeight:0.00}m up) and faces forward ({facing:0.00})", headHeight > 0.25f && headHeight < 0.4f && facing > 0.7f);
				}

				var shaders = swap.Art.GetComponentsInChildren<Renderer>().SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Select(material => material.shader.name).Distinct().ToList();
				Check($"Sable's materials render in URP ({string.Join(", ", shaders)})", shaders.Count > 0 && shaders.All(shader => shader.StartsWith("Universal Render Pipeline")));
			}
			else
			{
				report.AppendLine("NOTE  Sable has no art on this machine; behaviour checks use the placeholder");
			}

			// Somewhere open, away from home and the creatures
			movement.Teleport(new Vector3(-3f, 0.2f, -15f));

			// Following at the witch's pace she walks (trots), rather than gliding in a held leap
			yield return new WaitForSeconds(3f);

			var gaits = new HashSet<string>();

			// At the witch's ordinary pace: no Swiftness Brew left over from the brewing checks
			ServiceLocator.Get<IPotionEffects>()?.Clear();

			Hold(Key.W);

			for (var t = 0f; t < 2.5f; t += Time.deltaTime)
			{
				// Once she's up and alongside: catching up from further back still bounds, as it should
				if (t > 1.2f && cat.Activity == "Walk" && cat.RigState != null && Vector3.Distance(cat.transform.position, player.transform.position) < 4.5f)
					gaits.Add(cat.RigState);

				yield return null;
			}

			Release();

			// Back where the rest of the cat checks expect her
			movement.Teleport(new Vector3(-3f, 0.2f, -15f));

			if (cat.RigState != null)
				Check($"Following at the witch's pace, Sable walks ({string.Join(", ", gaits)})", gaits.Count > 0 && gaits.All(gait => gait.Contains("Walk")));

			// She may have a long way to come; give her time to arrive and settle
			for (var t = 0f; t < 10f && (cat.Activity is not ("Sit" or "Groom" or "Scratch") || Vector3.Distance(cat.transform.position, player.transform.position) > 4f); t += Time.deltaTime)
				yield return null;

			Check($"When the witch stops, Sable sits ({cat.Activity}{RigNote(cat)}, {Vector3.Distance(cat.transform.position, player.transform.position):0.0}m from the witch)", cat.Activity is "Sit" or "Groom" or "Scratch" && Vector3.Distance(cat.transform.position, player.transform.position) < 4f);
			yield return FrameCat(cat, 1.4f);
			Shot("21_cat_sit");

			cat.GetType().GetMethod("Act", flags).Invoke(cat, new object[] { Art.CatRigProfile.Role.Groom, 3f });
			yield return new WaitForSeconds(1f);
			Check($"Sitting, she grooms ({cat.Activity}{RigNote(cat)})", cat.Activity == "Groom" && (cat.RigState == null || cat.RigState.Contains("Grooming")));
			Shot("22_cat_groom");
			yield return new WaitForSeconds(2.5f);

			cat.Interact(player.gameObject);
			yield return new WaitForSeconds(1.5f);
			Check($"A pet gets a roll over ({cat.Activity}{RigNote(cat)})", cat.Activity == "RollOver" && (cat.RigState == null || cat.RigState.Contains("Rollingover")));
			Shot("24_cat_roll");

			cat.Interact(player.gameObject);
			cat.Interact(player.gameObject);
			cat.Interact(player.gameObject);
			yield return new WaitForSeconds(0.5f);
			Check($"Too many pets and she's had enough ({cat.Activity}{RigNote(cat)})", cat.Activity == "ThreatShort");
			yield return new WaitForSeconds(3f);

			// Skip ahead through the loaf and lying down to sleep
			cat.GetType().GetField("idleTime", flags).SetValue(cat, 60f);
			yield return new WaitForSeconds(2f);
			Check($"Left long enough, Sable falls asleep ({cat.Activity}{RigNote(cat)})", cat.IsAsleep && (cat.RigState == null || cat.RigState.Contains("Sleep")));
			Shot("23_cat_sleep");

			cat.Interact(player.gameObject);
			yield return new WaitForSeconds(0.6f);
			Check($"A pet while she sleeps gets a sleepy blink and she sleeps on ({cat.Activity}{RigNote(cat)})", cat.Activity == "SleepBlink" && cat.IsAsleep);
			yield return new WaitForSeconds(2.5f);

			EndFrame();

			// A ledge: the witch climbs onto a block and Sable hops up after her, then down again
			var groundY = Physics.Raycast(new Vector3(-3f, 20f, -21f), Vector3.down, out var groundHit, 40f, LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore) ? groundHit.point.y : 0f;
			var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
			block.name = "PlaytestLedge";
			block.layer = LayerMask.NameToLayer("Ground");
			block.transform.position = new Vector3(-3f, groundY + 0.6f, -21f);
			block.transform.localScale = new Vector3(5f, 1.2f, 5f);
			Physics.SyncTransforms();

			// The camera settles on the ledge first, as the hop itself is over in a moment
			yield return FrameSpot(new Vector3(4f, groundY + 2.2f, -17f), new Vector3(-3f, groundY + 1f, -19f));

			movement.Teleport(new Vector3(-3f, groundY + 1.4f, -21f));

			var hopped = false;

			for (var t = 0f; t < 4f && !hopped; t += Time.deltaTime)
			{
				hopped = cat.IsHopping;
				yield return null;
			}

			yield return new WaitForSeconds(0.2f);
			Shot("25_cat_hop");
			EndFrame();
			yield return new WaitForSeconds(1.5f);

			Check($"Sable hops up the ledge after the witch (height {cat.transform.position.y - groundY:0.0}m)", hopped && cat.transform.position.y - groundY > 1f);

			movement.Teleport(new Vector3(-3f, groundY + 0.2f, -15f));

			var hoppedDown = false;

			for (var t = 0f; t < 4f && !hoppedDown; t += Time.deltaTime)
			{
				hoppedDown = cat.IsHopping;
				yield return null;
			}

			yield return new WaitForSeconds(1.5f);
			Check($"...and hops back down (height {cat.transform.position.y - groundY:0.0}m)", hoppedDown && cat.transform.position.y - groundY < 0.5f);

			Destroy(block);
		}

		private static string RigNote(CatCompanion cat) => cat.RigState != null ? $", {cat.RigState}" : "";

		private Transform frame;

		// Points the camera at the cat from beside and in front, and waits for it to arrive
		private IEnumerator FrameCat(CatCompanion cat, float distance, bool fromAbove = false)
		{
			var target = cat.transform.position + Vector3.up * 0.2f;

			// From the side away from the witch, so she isn't in the way
			var away = Flat(cat.transform.position - FindAnyObjectByType<PlayerCharacter>().transform.position);
			away = away.sqrMagnitude > 0.01f ? away.normalized : cat.transform.forward;

			var offset = fromAbove
				? (cat.transform.forward * 0.5f + Vector3.up).normalized * distance
				: (away + cat.transform.forward * 0.7f).normalized * distance + Vector3.up * distance * 0.35f;

			yield return FrameSpot(target + offset, target);
		}

		private IEnumerator FrameSpot(Vector3 position, Vector3 lookAt)
		{
			EndFrame();

			frame = new GameObject("View_Cat").transform;
			frame.position = position;
			frame.LookAt(lookAt);

			ServiceLocator.Get<IEventBusSender>().SetCameraOverride(frame);

			yield return new WaitForSeconds(1.2f);
		}

		private void EndFrame()
		{
			if (frame == null)
				return;

			ServiceLocator.Get<IEventBusSender>().SetCameraOverride(null);
			Destroy(frame.gameObject);
			frame = null;
		}

		private IEnumerator BoilTurn(AlchemyStation station)
		{
			Check("Turn the hourglass", station.Session.StartTurn());

			// Work the bellows like a player would: pump whenever the fire drops below the middle of the band
			while (station.Session.IsBoiling)
			{
				if (station.Session.Heat < (AlchemySession.MinBoilHeat + AlchemySession.MaxBoilHeat) * 0.5f)
					station.Session.PumpBellows();

				yield return new WaitForSeconds(0.35f);
			}
		}

		// The starter bed fits the witch and the hut, and she can walk to it from the door
		private IEnumerator HutChecks()
		{
			var bedPiece = FindAnyObjectByType<Bed>();
			var bedArt = bedPiece.GetComponentsInChildren<Renderer>().Where(renderer => renderer.enabled && renderer is MeshRenderer).Select(renderer => renderer.bounds).Aggregate((all, next) => { all.Encapsulate(next); return all; });
			var bedLength = Mathf.Max(bedArt.size.x, bedArt.size.z);
			var capsule = FindAnyObjectByType<Character.PlayerCharacter>().GetComponent<CapsuleCollider>().height;

			Check($"The bed is longer than the witch is tall ({bedLength:0.00} m for {capsule:0.00} m)", bedLength >= capsule * 1.25f);
			Check($"The bed stands inside the hut's walls ({bedArt.min.x:0.00} to {bedArt.max.x:0.00}, {bedArt.min.z:0.00} to {bedArt.max.z:0.00})",
				bedArt.min.x > -1.9f && bedArt.max.x < 3.95f && bedArt.min.z > -1.9f && bedArt.max.z < 1.9f);

			var blocked = new[] { new Vector3(-1f, 0f, -1.4f), new Vector3(-0.5f, 0f, -0.6f), new Vector3(0.6f, 0f, -0.4f), new Vector3(1.5f, 0f, -0.4f) }
				.Where(point => Physics.CheckCapsule(point + Vector3.up * 0.5f, point + Vector3.up * 1.1f, 0.25f, 1 << 6, QueryTriggerInteraction.Ignore))
				.ToList();

			Check($"There's a clear way from the door to the bed ({blocked.Count} of the route blocked)", blocked.Count == 0);

			// The roof lifted off to see the room
			var roofRenderers = FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None)
				.Where(piece => piece.Definition.Snap == BuildSnap.Roof)
				.SelectMany(piece => piece.GetComponentsInChildren<Renderer>())
				.Where(renderer => renderer.enabled)
				.ToList();

			roofRenderers.ForEach(renderer => renderer.enabled = false);
			yield return View("08d_hut_plan", new Vector3(1f, 7.5f, -3.5f), new Vector3(1f, 0f, 0f));
			roofRenderers.ForEach(renderer => renderer.enabled = true);

			yield return View("08e_hut_bed", new Vector3(-0.4f, 1.4f, -1.2f), new Vector3(3f, 0.6f, 0f));
		}

		// A save from before the east bay gets the bay, and a save with something built there keeps its shape, once
		private IEnumerator OldHutSave()
		{
			var service = FindAnyObjectByType<HomeService>();
			var current = new Data.Save.SaveData();
			service.Write(current);

			var json = JsonUtility.ToJson(current);

			Data.Save.SaveData Old()
			{
				var old = JsonUtility.FromJson<Data.Save.SaveData>(json);
				var home = old.Home;

				home.HutWidened = false;
				home.Pieces.RemoveAll(piece => piece.Starter && piece.Position.x > 2.5f && piece.Position.x < 3.5f);

				foreach (var piece in home.Pieces.Where(piece => piece.Starter && piece.Id == "wall_timber" && Mathf.Approximately(piece.Position.x, 4f)))
					piece.Position.x = 2f;

				home.Pieces.Add(new Data.Save.PieceRecord { Id = "bed", Position = new Vector3(-1.2f, 0.2f, 1f), Yaw = 90f, Starter = true });

				return old;
			}

			int Count(string id, float x) => FindObjectsByType<PlacedPiece>(FindObjectsSortMode.None).Count(piece => piece.Definition.Id == id && Mathf.Abs(piece.transform.position.x - x) < 0.1f);

			service.Read(Old());
			yield return null;
			yield return null;

			Check($"An old save's hut gains the east bay ({Count("floor_timber", 3f)} floors, {Count("roof_thatch", 3f)} roofs, {Count("wall_timber", 4f)} end walls, bed at x {FindAnyObjectByType<Bed>().transform.position.x:0.00})",
				Count("floor_timber", 3f) == 2 && Count("roof_thatch", 3f) == 2 && Count("wall_timber", 4f) == 2 && Mathf.Abs(FindAnyObjectByType<Bed>().transform.position.x - HomeService.BedOffset.x) < 0.01f);

			var builtOn = Old();
			builtOn.Home.Pieces.Add(new Data.Save.PieceRecord { Id = "floor_timber", Position = new Vector3(3f, 0f, 3f - 2f), Yaw = 0f });
			service.Read(builtOn);
			yield return null;
			yield return null;

			Check($"An old save with something built there keeps its hut, with the bed clear of the wall (bed at x {FindAnyObjectByType<Bed>().transform.position.x:0.00})",
				Count("wall_timber", 2f) == 2 && Count("wall_timber", 4f) == 0 && Mathf.Abs(FindAnyObjectByType<Bed>().transform.position.x + 0.95f) < 0.01f);

			service.Read(JsonUtility.FromJson<Data.Save.SaveData>(json));
			yield return null;
		}

		private IEnumerator View(string name, Vector3 position, Vector3 lookAt)
		{
			var viewpoint = new GameObject($"View_{name}").transform;
			viewpoint.position = position;
			viewpoint.LookAt(lookAt);

			var eventBus = ServiceLocator.Get<IEventBusSender>();
			eventBus.SetCameraOverride(viewpoint);

			yield return new WaitForSeconds(1.2f);

			Shot(name);

			eventBus.SetCameraOverride(null);
			Destroy(viewpoint.gameObject);
		}

		private void Hold(params Key[] keys)
		{
			// Queued events are picked up by the next frame's input update, as real presses are
			InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
		}

		private void Release()
		{
			InputSystem.QueueStateEvent(keyboard, new KeyboardState());
		}

		private void Tap(Key key)
		{
			StartCoroutine(TapRoutine(key));
		}

		// Held for a tenth of a second, like a quick real press, and across at least two physics steps: a tap of a few
		// frames could fall inside one slow frame and be gone before the game read it
		// Waits for something the game does in response to input, up to a real-time limit. A fixed wait in game time can
		// run out inside one slow frame, before the physics step that acts on a key press has happened
		private static IEnumerator Until(Func<bool> done, float seconds = 1.5f)
		{
			var giveUp = Time.realtimeSinceStartup + seconds;

			while (!done() && Time.realtimeSinceStartup < giveUp)
				yield return null;
		}

		private IEnumerator TapRoutine(Key key)
		{
			Hold(key);
			yield return new WaitForSecondsRealtime(0.1f);
			yield return new WaitForFixedUpdate();
			yield return new WaitForFixedUpdate();
			yield return null;
			Release();
		}

		private void Shot(string name)
		{
			var camera = UnityEngine.Camera.main;

			if (camera == null)
				return;

			const int width = 1600;
			const int height = 900;

			// Overlay canvases don't render into a camera target, so borrow the camera for one frame
			var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(canvas => canvas.renderMode == RenderMode.ScreenSpaceOverlay).ToList();

			foreach (var canvas in canvases)
			{
				canvas.renderMode = RenderMode.ScreenSpaceCamera;
				canvas.worldCamera = camera;
				canvas.planeDistance = 0.5f;
			}

			Canvas.ForceUpdateCanvases();

			var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
			var previous = camera.targetTexture;

			camera.targetTexture = target;
			camera.Render();

			RenderTexture.active = target;
			var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
			texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
			texture.Apply();

			File.WriteAllBytes(Path.Combine(folder, $"{name}.png"), texture.EncodeToPNG());

			camera.targetTexture = previous;
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(target);
			Destroy(texture);

			foreach (var canvas in canvases)
				canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		}

		private static Vector3 Flat(Vector3 value) => new(value.x, 0f, value.z);

		private void Check(string description, bool passed)
		{
			report.AppendLine($"{(passed ? "PASS" : "FAIL")}  {description}");

			if (!passed)
				failures++;
		}

		private void Fail(string description)
		{
			report.AppendLine($"FAIL  {description}");
			failures++;
		}

		private void Finish()
		{
			Application.logMessageReceived -= Capture;

			report.AppendLine();
			report.AppendLine($"Errors logged during play: {errors.Count}");

			foreach (var error in errors.Distinct().Take(20))
				report.AppendLine(error);

			var summary = $"Playtest finished: {failures} failed checks, {errors.Count} errors.";
			report.Insert(0, summary + "\n\n");

			File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());

			Debug.Log($"{summary}\n{report}");

			UnityEditor.EditorSettings.enterPlayModeOptionsEnabled = UnityEditor.SessionState.GetBool("WitchCraft.Playtest.OptionsEnabled", false);
			UnityEditor.EditorSettings.enterPlayModeOptions = (UnityEditor.EnterPlayModeOptions)UnityEditor.SessionState.GetInt("WitchCraft.Playtest.Options", 0);

			UnityEditor.EditorApplication.Exit(failures == 0 && errors.Count == 0 ? 0 : 1);
		}
	}
}
#endif
