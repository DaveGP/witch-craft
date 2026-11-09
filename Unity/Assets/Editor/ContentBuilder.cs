using System.Collections.Generic;
using System.Linq;
using Data.Enums;
using Data.ScriptableObjects;
using Home;
using Interaction;
using UnityEditor;
using UnityEngine;
using World;
using static WitchCraftEditor.WitchCraftBuildKit;


namespace WitchCraftEditor
{
	// Generates every data asset and prefab: items, glyphs, spells, recipes, build pieces, furniture and companions,
	// then gathers them into the GameDatabase in Resources. Safe to re-run: existing assets are updated in place.
	public static class ContentBuilder
	{
		private const string DataFolder = "Assets/Data";

		private const string PrefabFolder = "Assets/Prefabs";

		public const string DatabasePath = "Assets/Resources/GameDatabase.asset";

		public const string CharacterStatsPath = DataFolder + "/CharacterStats.asset";

		public const string BroomStatsPath = DataFolder + "/BroomStats.asset";

		private static readonly Dictionary<string, ItemDefinition> items = new();

		private static readonly Dictionary<string, GlyphDefinition> glyphs = new();

		private static readonly Dictionary<string, RecipeDefinition> recipes = new();

		public static ItemDefinition Item(string id) => items[id];

		public static GlyphDefinition Glyph(string id) => glyphs[id];

		public static RecipeDefinition Recipe(string id) => recipes[id];

		public static GameDatabase Database { get; private set; }

		[MenuItem("Witch Craft/Build Content")]
		public static void Build()
		{
			ClearCache();
			items.Clear();
			glyphs.Clear();
			recipes.Clear();

			Database = LoadOrCreate<GameDatabase>(DatabasePath);

			BuildStats();
			BuildItems();
			BuildGlyphs();
			BuildSpells();
			BuildRecipes();
			BuildMaterials();
			BuildPieces();
			BuildCompanions();
			BuildHomeLevels();
			BuildNewGame();
			StoryBookContent.Build(Database);

			// The books are built after the companions they lead to
			Database.FindCompanion("bramble").RevealBook = Database.FindBook("eye_of_newt");
			EditorUtility.SetDirty(Database.FindCompanion("bramble"));

			foreach (var (companion, book) in new[] { ("ember", "lantern_hill"), ("hoot", "counted_stars"), ("tilly", "bubble_witch"), ("nova", "phoenix_claw") })
			{
				Database.FindCompanion(companion).RevealBook = Database.FindBook(book);
				EditorUtility.SetDirty(Database.FindCompanion(companion));
			}

			EditorUtility.SetDirty(Database);
			AssetDatabase.SaveAssets();

			SyncArtSet();

			Debug.Log($"ContentBuilder: {Database.Items.Count} items, {Database.Glyphs.Count} glyphs, {Database.Spells.Count} spells, " +
			          $"{Database.Recipes.Count} recipes, {Database.BuildPieces.Count} build pieces, {Database.Companions.Count} companions.");
		}

		private static void BuildStats()
		{
			var character = LoadOrCreate<CharacterStats>(CharacterStatsPath);
			EditorUtility.SetDirty(character);

			var broom = LoadOrCreate<BroomStats>(BroomStatsPath);
			EditorUtility.SetDirty(broom);
		}

		#region Items

		private static void BuildItems()
		{
			Database.Items.Clear();

			AddItem("spring_water", "Spring Water", ItemCategory.Base, new Color(0.55f, 0.8f, 1f), "Cold, clear water from the spring by the pond. A brewing base.");
			AddItem("moon_dew", "Moon Dew", ItemCategory.Base, new Color(0.78f, 0.72f, 1f), "Dew shaken from the silverbells on the southern hills. A brewing base.");

			AddItem("lavender", "Lavender", ItemCategory.Ingredient, new Color(0.72f, 0.55f, 0.95f), "Calming and fragrant. Grows in the forest clearings.");
			AddItem("nettle", "Nettle", ItemCategory.Ingredient, new Color(0.35f, 0.65f, 0.3f), "Stings a little. Gets the blood moving.");
			AddItem("glowcap", "Glowcap", ItemCategory.Ingredient, new Color(0.35f, 1f, 0.85f), "A softly luminous mushroom from shady places.");
			AddItem("wild_berry", "Wild Berry", ItemCategory.Ingredient, new Color(0.9f, 0.22f, 0.38f), "Tart little berries. Everybody's favourite snack.");
			AddItem("moonpetal", "Moonpetal", ItemCategory.Ingredient, new Color(0.92f, 0.92f, 1f), "A pale flower that only grows in high, quiet places.");
			AddItem("feather_down", "Feather Down", ItemCategory.Ingredient, new Color(1f, 0.97f, 0.9f), "Impossibly light. Drifts about the sky islands.");
			AddItem("ember_moss", "Ember Moss", ItemCategory.Ingredient, new Color(1f, 0.45f, 0.2f), "Warm to the touch. Clings to the walls of the crystal cave.");

			AddItem("kelp", "Kelp", ItemCategory.Ingredient, new Color(0.3f, 0.58f, 0.38f), "Ribbons of sea kelp from Tidewater's shallows.");
			AddItem("stardust", "Stardust", ItemCategory.Ingredient, new Color(1f, 0.93f, 0.65f), "Glittering dust that settles on Starfall Ridge after dark.");

			AddItem("timber", "Timber", ItemCategory.Material, new Color(0.62f, 0.43f, 0.26f), "Fallen branches and logs. Builds walls, floors and furniture.");
			AddItem("stone", "Stone", ItemCategory.Material, new Color(0.62f, 0.62f, 0.66f), "Smooth grey stone from the hills.");
			AddItem("reed", "Reed", ItemCategory.Material, new Color(0.8f, 0.72f, 0.42f), "Pond reeds, good for thatch and weaving.");
			AddItem("clay", "Clay", ItemCategory.Material, new Color(0.78f, 0.46f, 0.35f), "Sticky red clay from the pond bank.");
			AddItem("seashell", "Seashell", ItemCategory.Material, new Color(0.98f, 0.82f, 0.78f), "Pearly pink shells from Tidewater's beach.");
			AddItem("pearl", "Pearl", ItemCategory.Material, new Color(0.95f, 0.95f, 1f), "A rare pearl from one of Tidewater's giant clams.");
			AddItem("brambles_spectacles", "Bramble's Spectacles", ItemCategory.Keepsake, new Color(0.8f, 0.72f, 0.45f), "Small round spectacles, slightly bent. They smell of hedge.");
			AddItem("winter_acorn", "Bramble's Winter Acorn", ItemCategory.Keepsake, new Color(0.72f, 0.5f, 0.26f), "The last of a very old winter store, from the nest atop the Old Oak.");
			AddItem("embers_lantern", "Ember's Lantern", ItemCategory.Keepsake, new Color(1f, 0.6f, 0.25f), "An old brass lantern, warm to the touch though nothing is lit inside.");
			AddItem("star_chart_page", "A Page of Star Chart", ItemCategory.Keepsake, new Color(0.45f, 0.5f, 0.85f), "Ink stars on salt-stained paper, in very careful owlish handwriting.");
			AddItem("star_lens", "Hoot's Star Lens", ItemCategory.Keepsake, new Color(0.75f, 0.85f, 1f), "A lens as big as a saucer. Everything through it is further away and more interesting.");
			AddItem("tillys_shell", "Tilly's Shell", ItemCategory.Keepsake, new Color(0.95f, 0.75f, 0.7f), "A pink shell, worn smooth. Hold it to your ear and it sounds a bit like someone laughing.");
			AddItem("tide_bell", "Pearl's Tide Bell", ItemCategory.Keepsake, new Color(0.85f, 0.75f, 0.45f), "A little bell gone green with the sea. It only rings when the tide turns.");
			AddItem("fallen_star", "A Fallen Star", ItemCategory.Keepsake, new Color(1f, 0.9f, 0.55f), "Smaller than you would think, and it hums.");

			AddItem("crystal", "Crystal", ItemCategory.Material, new Color(0.6f, 0.9f, 1f), "Humming crystal from the cave. Makes glass and lamps.");

			AddPotion("swiftness_brew", "Swiftness Brew", new Color(0.4f, 0.85f, 1f), PotionEffect.Swiftness, 60f, "Your feet feel feather light. Run faster for a minute.");
			AddPotion("leaping_tonic", "Leaping Tonic", new Color(0.5f, 1f, 0.4f), PotionEffect.Leaping, 60f, "Springy! Jump higher, with an extra air jump.");
			AddPotion("featherfall_elixir", "Featherfall Elixir", new Color(1f, 0.95f, 0.8f), PotionEffect.Featherfall, 60f, "You drift down like a dandelion seed.");
			AddPotion("glimmer_draught", "Glimmer Draught", new Color(0.55f, 1f, 0.9f), PotionEffect.Glimmer, 90f, "You glow softly, and hidden paths shimmer into being.");
			AddPotion("skyward_draught", "Skyward Draught", new Color(0.65f, 0.7f, 1f), PotionEffect.Skyward, 30f, "Your broom will not tire for a while.");
			AddPotion("seafoam_draught", "Seafoam Draught", new Color(0.55f, 0.85f, 0.85f), PotionEffect.Tidewalk, 90f, "The sea holds you up like an old friend. Walk on water for a while.");
			AddPotion("starlight_cordial", "Starlight Cordial", new Color(1f, 0.9f, 0.6f), PotionEffect.Glimmer, 90f, "Bottled starlight. You shine a little, and hidden paths shimmer into being.");
			AddPotion("murky_sludge", "Murky Sludge", new Color(0.42f, 0.42f, 0.36f), PotionEffect.None, 0f, "A failed brew. It smells like regret.");
		}

		private static void AddItem(string id, string name, ItemCategory category, Color colour, string description)
		{
			var item = LoadOrCreate<ItemDefinition>($"{DataFolder}/Items/{id}.asset");

			item.Id = id;
			item.DisplayName = name;
			item.Category = category;
			item.Color = colour;
			item.Description = description;

			EditorUtility.SetDirty(item);

			items[id] = item;
			Database.Items.Add(item);
		}

		private static void AddPotion(string id, string name, Color colour, PotionEffect effect, float duration, string description)
		{
			AddItem(id, name, ItemCategory.Potion, colour, description);

			items[id].PotionEffect = effect;
			items[id].PotionDuration = duration;
		}

		#endregion

		#region Magic

		private static void BuildGlyphs()
		{
			Database.Glyphs.Clear();

			AddGlyph("forma", "Forma", "□", new Color(0.95f, 0.75f, 0.45f), "The glyph of shape and structure.");
			AddGlyph("terra", "Terra", "▼", new Color(0.65f, 0.5f, 0.3f), "The glyph of earth and stone.");
			AddGlyph("aer", "Aer", "▲", new Color(0.65f, 0.85f, 1f), "The glyph of air and lightness.");
			AddGlyph("motus", "Motus", "►", new Color(0.55f, 0.95f, 0.9f), "The glyph of motion.");
			AddGlyph("vita", "Vita", "♣", new Color(0.45f, 0.9f, 0.45f), "The glyph of life and growth.");
			AddGlyph("lux", "Lux", "☼", new Color(1f, 0.92f, 0.5f), "The glyph of light.");
			AddGlyph("nihil", "Nihil", "○", new Color(0.55f, 0.45f, 0.75f), "The glyph of emptiness and undoing.");
			AddGlyph("aqua", "Aqua", "≈", new Color(0.45f, 0.75f, 0.95f), "The glyph of water and tides.");
			AddGlyph("astra", "Astra", "♦", new Color(1f, 0.9f, 0.55f), "The glyph of the stars.");
		}

		private static void AddGlyph(string id, string name, string rune, Color colour, string description)
		{
			var glyph = LoadOrCreate<GlyphDefinition>($"{DataFolder}/Glyphs/{id}.asset");

			glyph.Id = id;
			glyph.DisplayName = name;
			glyph.Rune = rune;
			glyph.Color = colour;
			glyph.Description = description;

			EditorUtility.SetDirty(glyph);

			glyphs[id] = glyph;
			Database.Glyphs.Add(glyph);
		}

		private static void BuildSpells()
		{
			Database.Spells.Clear();

			AddSpell("conjure", "Conjure", SpellEffectType.Conjure, new Color(1f, 0.75f, 0.4f), new[] { "terra", "forma" },
				"Shape materials into floors, walls, roofs and furniture on your home plot.",
				"Earth, given a shape, becomes a home.");

			AddSpell("levitate", "Levitate", SpellEffectType.Levitate, new Color(0.78f, 0.62f, 1f), new[] { "aer", "forma" },
				"Lift furniture and crates, and set them down wherever you like.",
				"A shape made as light as air.");

			AddSpell("unmake", "Unmake", SpellEffectType.Unmake, new Color(0.62f, 0.5f, 0.85f), new[] { "nihil", "forma" },
				"Unravel something you built and get its materials back.",
				"Pour emptiness into a shape and the shape lets go.");

			AddSpell("gust", "Gust", SpellEffectType.Gust, new Color(0.7f, 0.95f, 1f), new[] { "aer", "motus" },
				"Ride a burst of wind: a long leap, an air dash, or a burst of broom speed.",
				"Air that refuses to sit still.");

			AddSpell("bloom", "Bloom", SpellEffectType.Bloom, new Color(0.5f, 1f, 0.5f), new[] { "vita", "terra" },
				"Make enchanted soil burst into growth. Vines to climb, herbs to harvest.",
				"Life sown into the earth.");

			AddSpell("bubble", "Bubble", SpellEffectType.Bubble, new Color(0.65f, 0.9f, 1f), new[] { "aqua", "aer" },
				"Float upwards in a bubble for a few seconds, steering as you rise. Once per landing.",
				"Water wrapped around a breath of air.");

			AddSpell("rain_call", "Rain Call", SpellEffectType.RainCall, new Color(0.5f, 0.72f, 0.95f), new[] { "aqua", "vita" },
				"Call a gentle shower (or send one away). Herbs regrow twice as fast in the rain.",
				"The water that every living thing waits for.");

			AddSpell("blink", "Blink", SpellEffectType.Blink, new Color(1f, 0.93f, 0.62f), new[] { "astra", "motus" },
				"Vanish and reappear a few steps ahead, once per jump.",
				"How a star crosses the sky in the blink of an eye.");

			AddSpell("wisp", "Wisp", SpellEffectType.Wisp, new Color(1f, 0.95f, 0.6f), new[] { "lux", "vita" },
				"Call a little living light that reveals hidden paths.",
				"A light that is alive.");
		}

		private static void AddSpell(string id, string name, SpellEffectType effect, Color colour, string[] glyphIds, string description, string hint)
		{
			var spell = LoadOrCreate<SpellDefinition>($"{DataFolder}/Spells/{id}.asset");

			spell.Id = id;
			spell.DisplayName = name;
			spell.Effect = effect;
			spell.Color = colour;
			if (spell.Icon == null)
				spell.Icon = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/UI/Spells/{id}.png");
			spell.Glyphs = glyphIds.Select(glyphId => glyphs[glyphId]).ToList();
			spell.Description = description;
			spell.Hint = hint;

			EditorUtility.SetDirty(spell);

			Database.Spells.Add(spell);
		}

		private static void BuildRecipes()
		{
			Database.Recipes.Clear();

			AddRecipe("swiftness", "Swiftness Brew", "swiftness_brew", "For errands that simply cannot wait.",
				Pour("spring_water"), Whole("nettle", 2), Boil(1), Ground("lavender"), Boil(1), Bottle());

			AddRecipe("leaping", "Leaping Tonic", "leaping_tonic", "Grandmother swore by it for reaching the top shelf.",
				Pour("spring_water"), Ground("glowcap"), Boil(2), Whole("wild_berry"), Bottle());

			AddRecipe("featherfall", "Featherfall Elixir", "featherfall_elixir", "Scribbled on a page found high above the world.",
				Pour("moon_dew"), Whole("feather_down", 2), Ground("lavender"), Boil(1), Bottle());

			AddRecipe("glimmer", "Glimmer Draught", "glimmer_draught", "Pip's family secret. Makes you sparkle.",
				Pour("moon_dew"), Ground("glowcap", 2), Boil(1), Whole("moonpetal"), Boil(1), Bottle());

			AddRecipe("skyward", "Skyward Draught", "skyward_draught", "Hoot's recipe for tireless wings and tireless brooms.",
				Pour("spring_water"), Whole("moonpetal"), Ground("feather_down"), Whole("ember_moss"), Boil(3), Bottle());

			AddRecipe("seafoam", "Seafoam Draught", "seafoam_draught", "Tilly's grandmother's recipe, for visiting friends across the water.",
				Pour("spring_water"), Whole("kelp", 2), Boil(2), Ground("glowcap"), Bottle());

			AddRecipe("starlight", "Starlight Cordial", "starlight_cordial", "Nova's recipe, in glittery handwriting that won't stay still.",
				Pour("moon_dew"), Ground("stardust", 2), Boil(1), Whole("moonpetal"), Bottle());

			Database.FailedBrew = items["murky_sludge"];
		}

		private static AlchemyStep Pour(string id) => new(AlchemyStepType.PourBase, items[id]);

		private static AlchemyStep Whole(string id, int amount = 1) => new(AlchemyStepType.AddWhole, items[id], amount);

		private static AlchemyStep Ground(string id, int amount = 1) => new(AlchemyStepType.AddGround, items[id], amount);

		private static AlchemyStep Boil(int turns) => new(AlchemyStepType.Boil, null, turns);

		private static AlchemyStep Bottle() => new(AlchemyStepType.Bottle, null);

		private static void AddRecipe(string id, string name, string output, string flavour, params AlchemyStep[] steps)
		{
			var recipe = LoadOrCreate<RecipeDefinition>($"{DataFolder}/Recipes/{id}.asset");

			recipe.Id = id;
			recipe.DisplayName = name;
			recipe.Output = items[output];
			recipe.Flavour = flavour;
			recipe.Steps = steps.ToList();

			EditorUtility.SetDirty(recipe);

			recipes[id] = recipe;
			Database.Recipes.Add(recipe);
		}

		private static void BuildMaterials()
		{
			Database.ParticleMaterial = Particle("Particle", SoftDot());
			Database.GhostMaterial = Unlit("Ghost", new Color(0.6f, 1f, 0.7f, 0.45f), true);
			Database.GlowMaterial = Unlit("Glow", Color.white);
		}

		#endregion

		#region Build pieces

		private static Material Wood => Lit("Wood", new Color(0.6f, 0.42f, 0.27f));
		private static Material DarkWood => Lit("DarkWood", new Color(0.4f, 0.27f, 0.18f));
		private static Material Plaster => Lit("Plaster", new Color(0.95f, 0.9f, 0.8f));
		private static Material StoneMat => Lit("Stone", new Color(0.62f, 0.62f, 0.66f));
		private static Material Thatch => Lit("Thatch", new Color(0.85f, 0.7f, 0.4f));
		private static Material Slate => Lit("Slate", new Color(0.38f, 0.42f, 0.52f));
		private static Material Glass => Transparent("Glass", new Color(0.7f, 0.9f, 1f, 0.35f));
		private static Material Cloth(string name, Color colour) => Lit($"Cloth_{name}", colour, 0.05f);

		private static void BuildPieces()
		{
			Database.BuildPieces.Clear();

			Structure("floor_timber", "Timber Floor", BuildSnap.Floor, 1, Floor("TimberFloor", Wood), ("timber", 2));
			Structure("floor_stone", "Flagstone Floor", BuildSnap.Floor, 1, Floor("StoneFloor", StoneMat), ("stone", 2));
			Structure("wall_timber", "Timber Wall", BuildSnap.Wall, 1, Wall("TimberWall", Plaster, Wood), ("timber", 2));
			Structure("wall_window", "Window Wall", BuildSnap.Wall, 1, WindowWall("WindowWall", Plaster, Wood), ("timber", 2), ("crystal", 1));
			Structure("wall_door", "Doorway", BuildSnap.Wall, 1, DoorWall("Doorway", Plaster, Wood), ("timber", 2));
			Structure("fence", "Garden Fence", BuildSnap.Wall, 1, Fence(), ("timber", 1));
			Structure("roof_thatch", "Thatch Roof", BuildSnap.Roof, 1, Roof("ThatchRoof", Thatch), ("reed", 2), ("timber", 1));
			Structure("wall_stone", "Stone Wall", BuildSnap.Wall, 2, Wall("StoneWall", StoneMat, StoneMat), ("stone", 3));
			Structure("roof_slate", "Slate Roof", BuildSnap.Roof, 2, Roof("SlateRoof", Slate), ("stone", 2), ("timber", 1));
			Structure("stairs", "Stairs", BuildSnap.Floor, 2, Stairs(), ("timber", 4));

			Furniture("bed", "Cosy Bed", 1, Bed(), ("timber", 3), ("reed", 2));
			Furniture("table", "Table", 1, Table(), ("timber", 2));
			Furniture("chair", "Chair", 1, Chair(), ("timber", 1));
			Furniture("rug", "Woven Rug", 1, Rug(), ("reed", 2));
			Furniture("cat_bed", "Cat Bed", 1, CatBed(), ("timber", 1), ("reed", 1));
			Furniture("planter", "Herb Planter", 1, Planter(), ("clay", 2));
			Furniture("lamp", "Crystal Lamp", 1, Lamp(), ("crystal", 1), ("stone", 1));
			Furniture("bookshelf", "Bookshelf", 1, Bookshelf(), ("timber", 3));
			Furniture("potion_shelf", "Potion Shelf", 2, PotionShelf(), ("timber", 2), ("crystal", 1));
			Furniture("armchair", "Armchair", 2, Armchair(), ("timber", 2), ("reed", 3));
			Furniture("glowcap_lamp", "Glowcap Lamp", 3, GlowcapLamp(), ("crystal", 2), ("clay", 1));
			Furniture("shell_lamp", "Shell Lamp", 1, ShellLamp(), ("seashell", 3), ("pearl", 1));
			Furniture("telescope", "Telescope", 2, Telescope(), ("timber", 2), ("crystal", 2), ("stardust", 1));
			Furniture("owl_perch", "Owl Perch", 1, OwlPerch(), ("timber", 2), ("reed", 1));
			Furniture("washtub", "Seashell Washtub", 1, Washtub(), ("clay", 3), ("seashell", 2), ("pearl", 1));
		}

		private static void Structure(string id, string name, BuildSnap snap, int level, GameObject prefab, params (string item, int amount)[] cost)
			=> AddPiece(id, name, BuildCategory.Structure, snap, level, prefab, cost);

		private static void Furniture(string id, string name, int level, GameObject prefab, params (string item, int amount)[] cost)
			=> AddPiece(id, name, BuildCategory.Furniture, BuildSnap.Free, level, prefab, cost);

		// How cosy each piece makes the home
		private static readonly Dictionary<string, int> comfort = new()
		{
			{ "wall_window", 1 }, { "roof_thatch", 1 }, { "roof_slate", 1 },
			{ "bed", 3 }, { "table", 2 }, { "chair", 1 }, { "rug", 2 }, { "cat_bed", 2 }, { "planter", 2 },
			{ "lamp", 2 }, { "shell_lamp", 3 }, { "telescope", 3 }, { "bookshelf", 3 }, { "potion_shelf", 2 }, { "armchair", 4 }, { "glowcap_lamp", 4 }, { "owl_perch", 2 }, { "washtub", 3 },
		};

		private static readonly HashSet<string> paintableMaterials = new()
		{
			"Plaster", "Wood", "Stone", "Thatch", "Slate", "Clay", "Cloth_Plum", "Cloth_Rose", "Cloth_Moss",
		};

		// Main surfaces take paint; trims, glass, cushions and lights keep their own colour
		private static void AddPaintable(GameObject root)
		{
			var surfaces = root.GetComponentsInChildren<Renderer>(true)
				.Where(renderer => renderer.sharedMaterial != null && paintableMaterials.Contains(renderer.sharedMaterial.name))
				.ToArray();

			root.AddComponent<Paintable>().SetSurfaces(surfaces);
		}

		private static void AddPiece(string id, string name, BuildCategory category, BuildSnap snap, int level, GameObject prefab, (string item, int amount)[] cost)
		{
			var piece = LoadOrCreate<BuildPieceDefinition>($"{DataFolder}/BuildPieces/{id}.asset");

			piece.Id = id;
			piece.DisplayName = name;
			piece.Category = category;
			piece.Snap = snap;
			piece.RequiredHomeLevel = level;
			piece.Comfort = comfort.TryGetValue(id, out var cosiness) ? cosiness : 0;
			piece.Prefab = prefab;
			piece.Cost = cost.Select(entry => new ItemStack(items[entry.item], entry.amount)).ToList();

			// The planter's herbs stay visible over any art: they're the harvest. So do a roof's shell and the storybooks on a shelf
			ArtSlotOnPrefab(prefab, null, $"piece:{id}", name, snap == BuildSnap.Roof ? RoofShell : id == "bookshelf" ? StorybookShelf : "Growth");

			EditorUtility.SetDirty(piece);

			Database.BuildPieces.Add(piece);
		}

		private const string RoofShell = "Shell";

		private const string StorybookShelf = "Storybooks";

		private static GameObject Root(string name)
		{
			var root = new GameObject(name);
			root.layer = EnvironmentLayer;

			return root;
		}

		private static GameObject Save(GameObject root, string folder)
		{
			SetLayer(root, EnvironmentLayer);

			AddPaintable(root);

			return SavePrefab(root, $"{PrefabFolder}/{folder}/{root.name}.prefab");
		}

		private static GameObject Floor(string name, Material material)
		{
			var root = Root(name);

			Prim(PrimitiveType.Cube, "Boards", root.transform, new Vector3(0, 0.1f, 0), new Vector3(2f, 0.2f, 2f), material);

			for (var i = 0; i < 4; i++)
				Prim(PrimitiveType.Cube, "Seam", root.transform, new Vector3(-0.75f + i * 0.5f, 0.201f, 0), new Vector3(0.03f, 0.005f, 2f), DarkWood, false);

			return Save(root, "Building");
		}

		private static GameObject Wall(string name, Material face, Material trim)
		{
			var root = Root(name);

			Prim(PrimitiveType.Cube, "Wall", root.transform, new Vector3(0, 1.25f, 0), new Vector3(2f, 2.5f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Beam", root.transform, new Vector3(0, 2.4f, 0), new Vector3(2.04f, 0.2f, 0.24f), trim, false);
			Prim(PrimitiveType.Cube, "Sill", root.transform, new Vector3(0, 0.1f, 0), new Vector3(2.04f, 0.2f, 0.24f), trim, false);

			return Save(root, "Building");
		}

		private static GameObject WindowWall(string name, Material face, Material trim)
		{
			var root = Root(name);

			Prim(PrimitiveType.Cube, "Lower", root.transform, new Vector3(0, 0.45f, 0), new Vector3(2f, 0.9f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Upper", root.transform, new Vector3(0, 2.2f, 0), new Vector3(2f, 0.6f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Left", root.transform, new Vector3(-0.75f, 1.4f, 0), new Vector3(0.5f, 1.0f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Right", root.transform, new Vector3(0.75f, 1.4f, 0), new Vector3(0.5f, 1.0f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Pane", root.transform, new Vector3(0, 1.4f, 0), new Vector3(1f, 1f, 0.04f), Glass);
			Prim(PrimitiveType.Cube, "MullionV", root.transform, new Vector3(0, 1.4f, 0), new Vector3(0.06f, 1f, 0.08f), trim, false);
			Prim(PrimitiveType.Cube, "MullionH", root.transform, new Vector3(0, 1.4f, 0), new Vector3(1f, 0.06f, 0.08f), trim, false);
			Prim(PrimitiveType.Cube, "Beam", root.transform, new Vector3(0, 2.4f, 0), new Vector3(2.04f, 0.2f, 0.24f), trim, false);

			return Save(root, "Building");
		}

		private static GameObject DoorWall(string name, Material face, Material trim)
		{
			var root = Root(name);

			Prim(PrimitiveType.Cube, "Left", root.transform, new Vector3(-0.725f, 1.25f, 0), new Vector3(0.55f, 2.5f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Right", root.transform, new Vector3(0.725f, 1.25f, 0), new Vector3(0.55f, 2.5f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Lintel", root.transform, new Vector3(0, 2.25f, 0), new Vector3(0.9f, 0.5f, 0.2f), face);
			Prim(PrimitiveType.Cube, "Frame", root.transform, new Vector3(0, 2.0f, 0), new Vector3(1.0f, 0.08f, 0.26f), trim, false);
			Prim(PrimitiveType.Cube, "Beam", root.transform, new Vector3(0, 2.4f, 0), new Vector3(2.04f, 0.2f, 0.24f), trim, false);

			return Save(root, "Building");
		}

		private static GameObject Fence()
		{
			var root = Root("Fence");

			for (var i = 0; i < 3; i++)
				Prim(PrimitiveType.Cube, "Post", root.transform, new Vector3(-0.9f + i * 0.9f, 0.5f, 0), new Vector3(0.12f, 1f, 0.12f), Wood);

			Prim(PrimitiveType.Cube, "RailTop", root.transform, new Vector3(0, 0.8f, 0), new Vector3(2f, 0.08f, 0.06f), Wood, false);
			Prim(PrimitiveType.Cube, "RailLow", root.transform, new Vector3(0, 0.4f, 0), new Vector3(2f, 0.08f, 0.06f), Wood, false);

			return Save(root, "Building");
		}

		private static GameObject Roof(string name, Material material)
		{
			var root = Root(name);

			MeshObject("Slope", root.transform, Wedge(), Vector3.zero, Vector3.one, material, true);

			// Gable ends and ceiling, kept under roof art, which only replaces the slope. Timber, like the beams
			MeshObject(RoofShell, root.transform, WedgeShell(), Vector3.zero, Vector3.one, Wood);

			// Verges and a ridge cap on the art, where the neighbours leave the roof open
			root.AddComponent<RoofTrim>();

			return Save(root, "Building");
		}

		private static GameObject Stairs()
		{
			var root = Root("Stairs");

			const int steps = 8;

			for (var i = 0; i < steps; i++)
			{
				var height = (i + 1) * (2.5f / steps);

				Prim(PrimitiveType.Cube, $"Step{i}", root.transform, new Vector3(0, height * 0.5f, -1f + (i + 0.5f) * (2f / steps)), new Vector3(1.2f, height, 2f / steps), Wood);
			}

			return Save(root, "Building");
		}

		#endregion

		#region Furniture

		private static GameObject Bed()
		{
			var root = Root("Bed");
			var t = root.transform;

			// Long enough for the witch to lie down in, and the shape of the pack's double bed so its art fits at this
			// length. The head is at -z, as the art's is
			Prim(PrimitiveType.Cube, "Frame", t, new Vector3(0, 0.18f, 0), new Vector3(1.6f, 0.36f, 1.8f), Wood);
			Prim(PrimitiveType.Cube, "Mattress", t, new Vector3(0, 0.42f, 0.02f), new Vector3(1.5f, 0.16f, 1.68f), Cloth("Cream", new Color(0.97f, 0.93f, 0.85f)), false);
			Prim(PrimitiveType.Cube, "Quilt", t, new Vector3(0, 0.52f, 0.28f), new Vector3(1.53f, 0.06f, 1.14f), Cloth("Plum", new Color(0.55f, 0.32f, 0.6f)), false);
			Prim(PrimitiveType.Cube, "Pillow", t, new Vector3(0, 0.56f, -0.6f), new Vector3(1.1f, 0.14f, 0.35f), Cloth("White", Color.white), false);
			Prim(PrimitiveType.Cube, "Headboard", t, new Vector3(0, 0.55f, -0.87f), new Vector3(1.6f, 1.1f, 0.08f), Wood, false);

			root.AddComponent<Bed>();

			AddPaintable(root);

			var zone = Node("Interact", t, new Vector3(0, 0.6f, 0));
			Trigger(zone, 1.4f);

			SetLayer(root, EnvironmentLayer);
			zone.layer = Interactable;

			return SavePrefab(root, $"{PrefabFolder}/Furniture/{root.name}.prefab");
		}

		private static GameObject Table()
		{
			var root = Root("Table");
			var t = root.transform;

			Prim(PrimitiveType.Cube, "Top", t, new Vector3(0, 0.76f, 0), new Vector3(1.4f, 0.08f, 0.9f), Wood);

			foreach (var x in new[] { -0.62f, 0.62f })
			foreach (var z in new[] { -0.37f, 0.37f })
				Prim(PrimitiveType.Cube, "Leg", t, new Vector3(x, 0.36f, z), new Vector3(0.08f, 0.72f, 0.08f), DarkWood, false);

			Prim(PrimitiveType.Cylinder, "Candle", t, new Vector3(0.3f, 0.88f, 0.1f), new Vector3(0.06f, 0.08f, 0.06f), Cloth("Cream", new Color(0.97f, 0.93f, 0.85f)), false);
			Prim(PrimitiveType.Cylinder, "Mug", t, new Vector3(-0.3f, 0.86f, -0.1f), new Vector3(0.12f, 0.06f, 0.12f), Lit("Teal", new Color(0.3f, 0.6f, 0.6f)), false);

			return Save(root, "Furniture");
		}

		private static GameObject Chair()
		{
			var root = Root("Chair");
			var t = root.transform;

			Prim(PrimitiveType.Cube, "Seat", t, new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.06f, 0.5f), Wood);
			Prim(PrimitiveType.Cube, "Back", t, new Vector3(0, 0.78f, -0.22f), new Vector3(0.5f, 0.6f, 0.06f), Wood, false);

			foreach (var x in new[] { -0.2f, 0.2f })
			foreach (var z in new[] { -0.2f, 0.2f })
				Prim(PrimitiveType.Cube, "Leg", t, new Vector3(x, 0.21f, z), new Vector3(0.05f, 0.42f, 0.05f), DarkWood, false);

			return Save(root, "Furniture");
		}

		private static GameObject Rug()
		{
			var root = Root("Rug");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Rug", t, new Vector3(0, 0.01f, 0), new Vector3(2.2f, 0.01f, 1.6f), Cloth("Rose", new Color(0.8f, 0.45f, 0.5f)));
			Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0, 0.015f, 0), new Vector3(1.6f, 0.01f, 1.1f), Cloth("Gold", new Color(0.95f, 0.8f, 0.45f)), false);
			Prim(PrimitiveType.Cylinder, "Centre", t, new Vector3(0, 0.02f, 0), new Vector3(1.1f, 0.01f, 0.7f), Cloth("Rose", new Color(0.8f, 0.45f, 0.5f)), false);

			return Save(root, "Furniture");
		}

		private static GameObject CatBed()
		{
			var root = Root("CatBed");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Basket", t, new Vector3(0, 0.1f, 0), new Vector3(0.8f, 0.1f, 0.8f), Thatch);
			Prim(PrimitiveType.Cylinder, "Cushion", t, new Vector3(0, 0.2f, 0), new Vector3(0.62f, 0.04f, 0.62f), Cloth("Plum", new Color(0.55f, 0.32f, 0.6f)), false);

			return Save(root, "Furniture");
		}

		private static GameObject Planter()
		{
			var root = Root("Planter");
			var t = root.transform;

			var clay = Lit("Clay", new Color(0.78f, 0.46f, 0.35f));

			Prim(PrimitiveType.Cube, "Box", t, new Vector3(0, 0.25f, 0), new Vector3(1.3f, 0.5f, 0.6f), clay);
			Prim(PrimitiveType.Cube, "Soil", t, new Vector3(0, 0.49f, 0), new Vector3(1.18f, 0.04f, 0.48f), Lit("Soil", new Color(0.3f, 0.2f, 0.15f)), false);

			var glow = PointLight(t, new Vector3(0, 0.7f, 0), new Color(0.5f, 1f, 0.5f), 2.5f, 1.5f);

			var growth = Node("Growth", t, new Vector3(0, 0.5f, 0));

			var harvest = Node("Harvest", growth.transform);
			harvest.layer = Interactable;
			Trigger(harvest, 0.8f, new Vector3(0, 0.3f, 0));

			var visual = Node("Visual", harvest.transform);

			for (var i = 0; i < 4; i++)
			{
				var x = -0.45f + i * 0.3f;
				Prim(PrimitiveType.Cylinder, "Stem", visual.transform, new Vector3(x, 0.2f, 0), new Vector3(0.04f, 0.2f, 0.04f), Lit("Leaf", new Color(0.4f, 0.65f, 0.35f)), false);
				Prim(PrimitiveType.Sphere, "Bloom", visual.transform, new Vector3(x, 0.45f, 0), new Vector3(0.14f, 0.22f, 0.14f), Lit("LavenderBloom", new Color(0.72f, 0.55f, 0.95f)), false);
			}

			var gatherable = harvest.AddComponent<Gatherable>();
			Set(gatherable, "item", items["lavender"]);
			SetValue(gatherable, "amount", 2);
			SetValue(gatherable, "respawnSeconds", -1f);
			SetString(gatherable, "verb", "Harvest");
			Set(gatherable, "visual", visual);

			var spot = root.AddComponent<BloomSpot>();
			Set(spot, "growth", growth.transform);
			Set(spot, "soilGlow", glow);

			SetLayer(root, EnvironmentLayer);
			SetLayer(harvest, Interactable);

			AddPaintable(root);

			return SavePrefab(root, $"{PrefabFolder}/Furniture/{root.name}.prefab");
		}

		private static GameObject Lamp()
		{
			var root = Root("Lamp");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Base", t, new Vector3(0, 0.05f, 0), new Vector3(0.4f, 0.05f, 0.4f), StoneMat);
			Prim(PrimitiveType.Cylinder, "Post", t, new Vector3(0, 0.7f, 0), new Vector3(0.07f, 0.65f, 0.07f), DarkWood);
			Prim(PrimitiveType.Sphere, "Crystal", t, new Vector3(0, 1.45f, 0), new Vector3(0.22f, 0.3f, 0.22f), Lit("LampCrystal", new Color(0.7f, 0.95f, 1f), 0.8f, new Color(0.6f, 0.9f, 1f) * 2.5f), false);

			PointLight(t, new Vector3(0, 1.45f, 0), new Color(1f, 0.85f, 0.6f), 7f, 2f);

			return Save(root, "Furniture");
		}

		private static GameObject Bookshelf()
		{
			var root = Root("Bookshelf");
			var t = root.transform;

			Prim(PrimitiveType.Cube, "Back", t, new Vector3(0, 1f, -0.18f), new Vector3(1.2f, 2f, 0.04f), DarkWood);
			Prim(PrimitiveType.Cube, "SideL", t, new Vector3(-0.58f, 1f, 0), new Vector3(0.04f, 2f, 0.4f), Wood, false);
			Prim(PrimitiveType.Cube, "SideR", t, new Vector3(0.58f, 1f, 0), new Vector3(0.04f, 2f, 0.4f), Wood, false);

			var bookColours = new[] { new Color(0.7f, 0.25f, 0.3f), new Color(0.25f, 0.4f, 0.65f), new Color(0.35f, 0.55f, 0.35f), new Color(0.85f, 0.7f, 0.35f), new Color(0.5f, 0.3f, 0.55f) };

			var random = new System.Random(7);

			for (var shelf = 0; shelf < 4; shelf++)
			{
				var y = 0.04f + shelf * 0.5f;

				Prim(PrimitiveType.Cube, "Shelf", t, new Vector3(0, y, 0), new Vector3(1.16f, 0.04f, 0.38f), Wood, false);

				var x = -0.5f;

				while (x < 0.48f && shelf < 3)
				{
					var width = 0.06f + (float)random.NextDouble() * 0.05f;
					var height = 0.3f + (float)random.NextDouble() * 0.12f;
					var colour = bookColours[random.Next(bookColours.Length)];

					Prim(PrimitiveType.Cube, "Book", t, new Vector3(x + width / 2f, y + 0.02f + height / 2f, 0.02f), new Vector3(width, height, 0.26f), Lit($"Book{System.Array.IndexOf(bookColours, colour)}", colour), false);

					x += width + 0.01f;
				}
			}

			Prim(PrimitiveType.Cube, "Top", t, new Vector3(0, 2f, 0), new Vector3(1.24f, 0.05f, 0.42f), Wood);

			var body = root.AddComponent<BoxCollider>();
			body.center = new Vector3(0, 1f, 0);
			body.size = new Vector3(1.2f, 2f, 0.4f);

			// Every bookshelf holds the storybooks found so far, one spine each, standing on top
			var bookcase = root.AddComponent<Bookcase>();

			var storybooks = Node(StorybookShelf, t, new Vector3(0, 2.025f, 0));

			for (var i = 0; i < 6; i++)
				Prim(PrimitiveType.Cube, $"Storybook{i}", storybooks.transform, new Vector3(-0.3f + i * 0.12f, 0.17f, 0f), new Vector3(0.09f, 0.34f, 0.26f),
					Lit("StorybookSpine", Color.white, 0.2f), false, new Vector3(0, 0, i % 2 == 0 ? 0f : -4f));

			Set(bookcase, "storybooks", storybooks.transform);

			var zone = Node("Interact", t, new Vector3(0, 1f, 0.3f));
			Trigger(zone, 1f);

			SetLayer(root, EnvironmentLayer);
			zone.layer = Interactable;

			AddPaintable(root);

			return SavePrefab(root, $"{PrefabFolder}/Furniture/{root.name}.prefab");
		}

		private static GameObject PotionShelf()
		{
			var root = Root("PotionShelf");
			var t = root.transform;

			Prim(PrimitiveType.Cube, "Back", t, new Vector3(0, 1.1f, -0.12f), new Vector3(1.2f, 1.2f, 0.04f), DarkWood);

			var potionColours = items.Values.Where(item => item.Category == ItemCategory.Potion).Select(item => item.Color).ToArray();

			for (var shelf = 0; shelf < 3; shelf++)
			{
				var y = 0.6f + shelf * 0.4f;

				Prim(PrimitiveType.Cube, "Shelf", t, new Vector3(0, y, 0), new Vector3(1.2f, 0.04f, 0.26f), Wood, shelf == 0);

				for (var i = 0; i < 5; i++)
				{
					var colour = potionColours[(i + shelf * 2) % potionColours.Length];

					Prim(PrimitiveType.Cylinder, "Bottle", t, new Vector3(-0.45f + i * 0.22f, y + 0.12f, 0), new Vector3(0.1f, 0.1f, 0.1f),
						Lit($"PotionGlass{(i + shelf * 2) % potionColours.Length}", colour, 0.9f, colour * 0.8f), false);
				}
			}

			foreach (var x in new[] { -0.6f, 0.6f })
				Prim(PrimitiveType.Cube, "Leg", t, new Vector3(x, 0.85f, 0), new Vector3(0.05f, 1.7f, 0.26f), Wood, false);

			var body = root.AddComponent<BoxCollider>();
			body.center = new Vector3(0, 0.85f, 0);
			body.size = new Vector3(1.25f, 1.7f, 0.3f);

			return Save(root, "Furniture");
		}

		private static GameObject Armchair()
		{
			var root = Root("Armchair");
			var t = root.transform;

			var fabric = Cloth("Moss", new Color(0.45f, 0.6f, 0.4f));

			Prim(PrimitiveType.Cube, "Seat", t, new Vector3(0, 0.3f, 0.05f), new Vector3(0.9f, 0.35f, 0.8f), fabric);
			Prim(PrimitiveType.Cube, "Back", t, new Vector3(0, 0.75f, -0.35f), new Vector3(0.9f, 0.9f, 0.2f), fabric, false);
			Prim(PrimitiveType.Cube, "ArmL", t, new Vector3(-0.45f, 0.5f, 0.05f), new Vector3(0.18f, 0.45f, 0.8f), fabric, false);
			Prim(PrimitiveType.Cube, "ArmR", t, new Vector3(0.45f, 0.5f, 0.05f), new Vector3(0.18f, 0.45f, 0.8f), fabric, false);
			Prim(PrimitiveType.Cube, "Cushion", t, new Vector3(0, 0.5f, 0.1f), new Vector3(0.7f, 0.08f, 0.6f), Cloth("Cream", new Color(0.97f, 0.93f, 0.85f)), false);

			return Save(root, "Furniture");
		}

		private static GameObject ShellLamp()
		{
			var root = Root("ShellLamp");
			var t = root.transform;

			var shell = Lit("Seashell", new Color(0.98f, 0.82f, 0.78f), 0.6f);

			Prim(PrimitiveType.Cylinder, "Base", t, new Vector3(0, 0.06f, 0), new Vector3(0.45f, 0.06f, 0.45f), Wood);
			Prim(PrimitiveType.Cylinder, "Post", t, new Vector3(0, 0.45f, 0), new Vector3(0.06f, 0.4f, 0.06f), DarkWood, false);

			// A fan of shells around a glowing pearl
			for (var i = 0; i < 5; i++)
				Prim(PrimitiveType.Sphere, "Shell", t, new Vector3(0, 1.0f, 0) + Quaternion.Euler(0, 0, -60 + i * 30) * Vector3.up * 0.18f, new Vector3(0.26f, 0.32f, 0.08f), shell, false, new Vector3(0, 0, -60 + i * 30));

			Prim(PrimitiveType.Sphere, "Pearl", t, new Vector3(0, 0.98f, 0.04f), Vector3.one * 0.16f, Lit("PearlGlow", new Color(0.95f, 0.95f, 1f), 0.9f, new Color(0.9f, 0.9f, 1f) * 1.5f), false);

			PointLight(t, new Vector3(0, 1f, 0.2f), new Color(1f, 0.85f, 0.85f), 6f, 1.8f);

			return Save(root, "Furniture");
		}

		private static GameObject Telescope()
		{
			var root = Root("Telescope");
			var t = root.transform;

			foreach (var angle in new[] { 0f, 120f, 240f })
				Prim(PrimitiveType.Cylinder, "Leg", t, Quaternion.Euler(0, angle, 0) * new Vector3(0, 0.55f, 0.22f), new Vector3(0.05f, 0.58f, 0.05f), Wood, false,
					new Vector3(-20f, angle, 0));

			var brass = Lit("Brass", new Color(0.85f, 0.65f, 0.3f), 0.8f);

			Prim(PrimitiveType.Cylinder, "Tube", t, new Vector3(0, 1.2f, 0.1f), new Vector3(0.16f, 0.55f, 0.16f), brass, true, new Vector3(-55f, 0, 0));
			Prim(PrimitiveType.Cylinder, "Lens", t, new Vector3(0, 1.52f, 0.55f), new Vector3(0.2f, 0.04f, 0.2f), Lit("LensGlow", new Color(0.6f, 0.8f, 1f), 0.95f, new Color(0.4f, 0.6f, 1f) * 0.8f), false, new Vector3(-55f, 0, 0));

			return Save(root, "Furniture");
		}

		private static GameObject OwlPerch()
		{
			var root = Root("OwlPerch");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Foot", t, new Vector3(0, 0.05f, 0), new Vector3(0.7f, 0.05f, 0.7f), Wood);
			Prim(PrimitiveType.Cylinder, "Post", t, new Vector3(0, 0.95f, 0), new Vector3(0.12f, 0.9f, 0.12f), Wood);
			Prim(PrimitiveType.Cylinder, "Bar", t, new Vector3(0, 1.85f, 0), new Vector3(0.09f, 0.55f, 0.09f), Wood, false, new Vector3(0, 0, 90));

			foreach (var side in new[] { -0.55f, 0.55f })
				Prim(PrimitiveType.Sphere, "Knob", t, new Vector3(side, 1.85f, 0), Vector3.one * 0.14f, Cloth("Plum", new Color(0.55f, 0.32f, 0.6f)), false);

			AddPaintable(root);
			SetLayer(root, EnvironmentLayer);

			return SavePrefab(root, $"{PrefabFolder}/Furniture/{root.name}.prefab");
		}

		private static GameObject Washtub()
		{
			var root = Root("Washtub");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Tub", t, new Vector3(0, 0.28f, 0), new Vector3(1.3f, 0.28f, 1.3f), Lit("Clay", new Color(0.78f, 0.46f, 0.35f)));
			Prim(PrimitiveType.Cylinder, "Water", t, new Vector3(0, 0.56f, 0), new Vector3(1.14f, 0.01f, 1.14f), Lit("TubWater", new Color(0.55f, 0.85f, 0.9f), 0.9f), false);

			for (var i = 0; i < 6; i++)
			{
				var angle = i * 60f * Mathf.Deg2Rad;

				Prim(PrimitiveType.Sphere, "Shell", t, new Vector3(Mathf.Cos(angle) * 0.66f, 0.56f, Mathf.Sin(angle) * 0.66f), new Vector3(0.2f, 0.09f, 0.24f), Lit("TubShell", new Color(0.98f, 0.82f, 0.78f), 0.5f), false, new Vector3(0, i * 60f, 0));
			}

			AddPaintable(root);
			SetLayer(root, EnvironmentLayer);

			return SavePrefab(root, $"{PrefabFolder}/Furniture/{root.name}.prefab");
		}

		private static GameObject GlowcapLamp()
		{
			var root = Root("GlowcapLamp");
			var t = root.transform;

			Prim(PrimitiveType.Cylinder, "Stem", t, new Vector3(0, 0.45f, 0), new Vector3(0.18f, 0.45f, 0.18f), Lit("MushroomStem", new Color(0.95f, 0.92f, 0.82f)));
			Prim(PrimitiveType.Sphere, "Cap", t, new Vector3(0, 0.95f, 0), new Vector3(0.9f, 0.4f, 0.9f), Lit("GlowcapCap", new Color(0.35f, 1f, 0.85f), 0.5f, new Color(0.2f, 0.9f, 0.7f) * 2f), false);

			PointLight(t, new Vector3(0, 0.8f, 0), new Color(0.4f, 1f, 0.85f), 6f, 2f);

			return Save(root, "Furniture");
		}

		#endregion

		#region Companions

		private static void BuildCompanions()
		{
			Database.Companions.Clear();

			var pip = AddCompanion("pip", "Pip", "Frog", new Color(0.45f, 0.82f, 0.38f), Frog(),
				"\"Ribbit! Oh! A witch! I've always wanted to live somewhere with a roof. Ponds are so... damp.\"",
				"\"I'd hop right over to your house, if you'd have me. I'd just need a couple of things. Frogs are very particular.\"",
				("glowcap", 3),
				"\"Ribbit-ribbit! Wait for me, I'll catch up. Probably. Frogs are not fast walkers.\"",
				new[] { "\"Did you know lily pads are just pond plates?\"", "\"I counted the stars last night. I got to eleven and fell asleep.\"", "\"{name}! {name}! ...Nothing. I just like saying it.\"", "\"Sable keeps watching me. I don't think she wants to be friends. I think she wants a snack.\"" },
				new[] { "glowcap", "wild_berry", "moonpetal" });

			pip.FavouriteFurniture = Database.FindBuildPiece("planter");

			pip.Whereabouts = "by the lily pads at the pond, to the west";
			pip.Expectant = "\"Ooh! Ooh! Is it for me? Is it? Ribbit?\"";

			AddQuest(pip, "Bring Pip three Glowcaps (they glow in shady spots)",
				"\"Three Glowcaps would do it. They glow in shady places, and I can't sleep without a night-light. Don't tell the newts.\"",
				"Give Pip three Glowcaps",
				"\"Oh, they're perfect. Look at them. I've named this one Gerald.\"",
				item: "glowcap", amount: 3);

			AddQuest(pip, "Conjure a Herb Planter of your own at home (clay comes from the pond bank)",
				"\"One last thing. Your garden needs something a frog can sit in. Damp, but not pond damp. A Herb Planter that you made yourself, with your own spell. Then I'll come, I promise.\"",
				"Tell Pip about the planter",
				"\"A planter of my very own! Damp, but not too damp. You've thought of everything.\"",
				piece: "planter");

			AddReward(pip, 3, recipes["glimmer"], null, "\"Here, my family's secret: Glimmer Draught. Moon Dew, two ground Glowcaps, boil, a Moonpetal, boil again. You'll sparkle!\"");
			AddReward(pip, 9, null, null, "\"You're my best friend, {name}. Don't tell the newts.\"");

			var bramble = AddCompanion("bramble", "Bramble", "Hedgehog", new Color(0.62f, 0.45f, 0.3f), Hedgehog(),
				"\"Hm? Oh, hullo. Mind the prickles. I'm Bramble. I mostly forage and complain about weather. And write. You've read my book? Hardly anybody has.\"",
				"\"Your home has a garden, does it? I might be persuaded. But one thing at a time.\"",
				("wild_berry", 4),
				"\"Right then. Your home it is. I'll pack my things. Which is to say, I'll roll there.\"",
				new[] { "\"The lavender in your planters wants more sun. Or less. One of those.\"", "\"Nettles are misunderstood. Like me.\"", "\"Morning, {name}. Or afternoon. I don't keep track.\"", "\"I heard the owl up in the sky islands keeps recipes in his nest.\"" },
				new[] { "wild_berry", "lavender", "nettle" });

			bramble.FavouriteFurniture = Database.FindBuildPiece("rug");

			bramble.Whereabouts = "in the forest to the north east, by the blocked burrow";
			bramble.Expectant = "\"Back already? Well, go on then. What have you got?\"";

			AddQuest(bramble, "Find Bramble's spectacles, in the shade beyond the Old Oak",
				"\"I'd sign your copy, but I can't see the page. I took my spectacles off to sniff the mushrooms, somewhere past the far side of the Old Oak, the big one, where it's shady all day. Then I couldn't see where I'd put them. You see the problem.\"",
				"Give Bramble the spectacles",
				"\"Ah. So that's what you look like. Hm. And that's what the forest looks like. It's got much bigger.\"",
				item: "brambles_spectacles");

			AddQuest(bramble, "Conjure a Woven Rug at home (reeds grow by the pond)",
				"\"Now then, this home of yours. Hedgehogs don't do bare floorboards. Terrible on the feet. Conjure a rug, a proper woven one, and I'll think harder about it.\"",
				"Tell Bramble about the rug",
				"\"A rug! Rose-coloured, you say. Well. I've slept on worse. I've slept on nettles.\"",
				piece: "rug");

			AddQuest(bramble, "Clear the boulder from Bramble's burrow with Levitate (inscribe Aer + Forma)",
				"\"Trouble is, all my things are down my burrow, and a boulder's rolled across the door. I'm a hedgehog. I can't shift a boulder. But you've a spellbook, haven't you? Put Aer and Forma on a page together and you'll have Levitate. Lift the thing out of my way.\"",
				"Tell Bramble the door's clear",
				"\"Oh, well done. Look at that. There's my door. I'd forgotten it was green.\"",
				goal: BrambleBurrowGoal);

			AddQuest(bramble, "Brew a Leaping Tonic at your bench and bring Bramble one",
				"\"Moving house at my age, though. My knees. A Leaping Tonic's the only thing for them, and you've the recipe in your book: Spring Water, a ground Glowcap, two boils, a Wild Berry to finish. Brew it carefully. A good batch makes three, and I only want the one. You'll be wanting the others.\"",
				"Give Bramble a Leaping Tonic",
				"\"Mmf. Tastes of pond. Oh, but that's better. That's a good deal better.\"",
				item: "leaping_tonic");

			AddQuest(bramble, "Climb the Old Oak and fetch the acorn from its nest (drink a Leaping Tonic for the last big gap)",
				"\"One last thing. My winter store's in the nest at the very top of the Old Oak. I was a much younger hedgehog when I put it there. Your broom's no good in those branches, you'll have to climb. There's a mushroom at the foot to get you started. Near the top there's a gap no witch could jump, so drink a tonic before it. Bring me the acorn and I'm yours.\"",
				"Give Bramble the acorn",
				"\"You went all the way up there! And it's still good. Probably.\"",
				item: "winter_acorn");

			AddReward(bramble, 5, recipes["featherfall"], null, "\"Found this page in a hedge. Featherfall Elixir. Moon Dew, two Feather Down, ground Lavender, one boil.\"");

			var hoot = AddCompanion("hoot", "Hoot", "Owl", new Color(0.78f, 0.66f, 0.5f), Owl(),
				"\"Hoo. A visitor, all the way up here. You must be a determined sort of witch.\"",
				"\"I'd come down to live with you, I think. There are a few matters to settle first. Owls don't rush.\"",
				("swiftness_brew", 1),
				"\"Hoo hoo! Already I feel younger. I'll meet you at your hearth.\"",
				new[] { "\"From my perch, your home looks like a little lantern.\"", "\"Wisdom is mostly sitting still and listening. And snacks.\"", "\"Hoo. {name}. A good, sensible name. Almost owlish.\"", "\"The fox spirit in the crystal cave is lonely. Bring her something that glows.\"", "\"Far to the north, past the sea stacks, there's an island with a turtle who never hurries. A broom could hop the stacks.\"" },
				new[] { "moonpetal", "feather_down", "leaping_tonic" });

			hoot.Nocturnal = true;
			hoot.FavouriteFurniture = Database.FindBuildPiece("owl_perch");

			hoot.Whereabouts = "up on the sky island, in his nest on the stump";
			hoot.Expectant = "\"Hoo. You have the look of an owl with news.\"";

			AddQuest(hoot, "Find the page of Hoot's star chart, blown north to the last sea stack",
				"\"You've read my little book, then. There's a chapter missing. A page of my star chart blew off in the spring gales and I watched it go, north, over the sea stacks. It came down on the last of them. An owl remembers these things. An owl does not, however, fly over the sea at his age.\"",
				"Give Hoot the star chart",
				"\"The Great Ladle! I'd have sworn it had more handle than that. Hoo. Salt damage.\"",
				item: "star_chart_page");

			AddQuest(hoot, "Conjure an Owl Perch at home",
				"\"I can't be expected to live on a shelf, however well read it is. An owl wants a proper perch. Two timber and a bit of reed, conjured by your own hand, and put it somewhere with a view.\"",
				"Tell Hoot about the perch",
				"\"A perch. A real one. You have no idea how long I have been sitting on this stump.\"",
				piece: "owl_perch");

			AddQuest(hoot, "Blow the thundercloud off Hoot's nest with Gust (inscribe Aer + Motus; the Motus shrine is on the spire's summit)",
				"\"Now, this cloud. It rolled in a week ago and it will not move. It rains on nobody but me. Aer and Motus on one page make a Gust, if you've found the Motus glyph, up on the spire's summit, just below us. Stand beneath it, look at it, and give it a good shove.\"",
				"Tell Hoot the cloud has gone",
				"\"Sunshine! I'd forgotten I was this colour.\"",
				goal: HootThundercloudGoal);

			AddQuest(hoot, "Brew a Swiftness Brew and bring Hoot one",
				"\"My wings are stiff from all that damp. A Swiftness Brew would see me to your hearth in no time. Nettles, lavender, you know the one.\"",
				"Give Hoot a Swiftness Brew",
				"\"Hoo! Hoo hoo! That's the stuff. Oh, I can feel my feathers.\"",
				item: "swiftness_brew");

			AddQuest(hoot, "Climb the Owl's Stair above the isle for his star lens",
				"\"One last errand. My star lens is at the top of the stair, the stones you see hanging over the isle. They were built by owls, for owls, so the winds up there won't let a broom near them. One of them drifts about, so mind your timing. Fall, and you'll only land back here, and I shall try not to laugh.\"",
				"Give Hoot the star lens",
				"\"There she is. Now then, let's have a look at you. Hoo. Further away, and more interesting.\"",
				item: "star_lens");

			AddReward(hoot, 4, recipes["skyward"], null, "\"Take this: Skyward Draught. Spring Water, a Moonpetal, ground Feather Down, Ember Moss, and three long boils. Your broom will never tire.\"");

			var ember = AddCompanion("ember", "Ember", "Fox Spirit", new Color(1f, 0.55f, 0.25f), Fox(),
				"\"...You can see me? Most people only see a flicker. I am Ember.\"",
				"\"It's so dark down here. I think I could find my way out, with a little help.\"",
				("glimmer_draught", 1),
				"\"It's so bright! Thank you, witch. I will keep your hearth warm, always.\"",
				new[] { "\"Your hearth is the cosiest fire I've ever slept beside.\"", "\"When you're out late, {name}, I keep the fire bright so you can find your way back.\"", "\"Crystals hum if you listen closely. These ones hum in B flat.\"", "\"Pip asked if I was a very orange dog. I have decided to allow it.\"" },
				new[] { "ember_moss", "crystal", "glimmer_draught" });

			ember.FavouriteFurniture = Database.FindBuildPiece("lamp");

			ember.Whereabouts = "deep in the crystal cave, past the hills to the south east";
			ember.Expectant = "\"...You came back. People don't, usually.\"";

			AddQuest(ember, "Conjure a Crystal Lamp of your own at home",
				"\"You read my story. Then you know I've lost my lantern, and that I don't do well in the dark. Before I could ever leave here, I'd need to know there was a light waiting. Make a Crystal Lamp with your own spell. One crystal, one stone. They're just here, on the walls.\"",
				"Tell Ember about the lamp",
				"\"You left it lit? For me? ...Nobody has ever left a light on for me.\"",
				piece: "lamp");

			AddQuest(ember, "Brew a Glimmer Draught and bring Ember one (Pip shares the recipe once settled in at home)",
				"\"I need to see the way out, and to see it I need a little glimmer in me. The frog at the pond has the recipe. Pip gives it to friends, once they've moved in and had a morning to think about it.\"",
				"Give Ember a Glimmer Draught",
				"\"It's so bright! Oh. Oh, I can see all the way to the wall.\"",
				item: "glimmer_draught");

			AddQuest(ember, "Find the hidden way up Ember's Chimney, east of the cave, with a Wisp (inscribe Lux + Vita)",
				"\"My lantern's up the Chimney, the hollow rock on the far side of this hill. I dropped it running. Partway up the ledges simply stop, unless you bring your own light. Lux and Vita together make a Wisp. Lux is on the sky island and Vita on the pond's tall column. Call one and the stones will come.\"",
				"Tell Ember you found the way",
				"\"You saw them! They've been there all this time, and I never had the light to see them by.\"",
				goal: EmberHiddenWayGoal);

			AddQuest(ember, "Climb Ember's Chimney to the very top and bring back her lantern",
				"\"Then there's only the rest of the climb. It's further than it looks and darker than you'd like. The lantern's at the very top, where I sat and cried about it for rather a long time. If you fall, the post at the bottom will lift you to the last light you reached.\"",
				"Give Ember her lantern",
				"\"My lantern. It's gone out, of course. It doesn't matter. I know how to fix that.\"",
				item: "embers_lantern");

			var tilly = AddCompanion("tilly", "Tilly", "Turtle", new Color(0.4f, 0.68f, 0.55f), Turtle(),
				"\"Oh, hello dear. Slowly does it. I'm Tilly. I've been sunning myself on this beach since before the sea stacks were stacked.\"",
				"\"I've always fancied a garden to doze in. I'll make the trip, dear, if you'll do me a few small kindnesses first. It may take us a while.\"",
				("pearl", 3),
				"\"Off we go then. Don't wait up, I'll be there by supper. Possibly next supper.\"",
				new[] { "\"Hurrying is for crabs.\"", "\"{name}, dear, you do far too much. Sit down for a century or so.\"", "\"When the sea is calm you can walk on it, if you know the right brew.\"", "\"That little star sprite up on the ridge only comes out at night. Lovely girl. Terribly bright.\"" },
				new[] { "kelp", "seashell", "moonpetal" });

			tilly.FavouriteFurniture = Database.FindBuildPiece("shell_lamp");

			tilly.Whereabouts = "on the south beach of Tidewater Isle, across the sea stacks";
			tilly.Expectant = "\"There you are, dear. No hurry. Take your time. I do.\"";

			AddQuest(tilly, "Find Tilly's shell, out on the reef rocks east of Tidewater",
				"\"You've read about Pearl, then. Before I go anywhere I'd like my shell, the pink one she gave me. It washed out to the reef, on the stepping rocks to the east. I'd fetch it myself, but it would be next spring by the time I got there.\"",
				"Give Tilly her shell",
				"\"There. Listen to that. You can't hear it, dear, but I can.\"",
				item: "tillys_shell");

			AddQuest(tilly, "Conjure a Seashell Washtub at home (a pearl from a giant clam, shells and clay)",
				"\"A turtle can't live dry, you know. I'd want a proper washtub. Clay, a couple of shells, and a pearl from one of those great clams to keep the water sweet. Conjure me one, dear, and I'll start thinking about packing.\"",
				"Tell Tilly about the washtub",
				"\"With shells round the edge? Oh, you are a dear. I shall get in it and not get out.\"",
				piece: "washtub");

			AddQuest(tilly, "Bubble up the old lighthouse rock and relight Pearl's lamp (inscribe Aqua + Aer; the Aqua shrine is on the reef)",
				"\"One thing I've never been able to do. The lamp on the old lighthouse rock, up the beach, has been out since the storm. The sides are too steep for anyone, and the wind won't let a broom near. Pearl went up in a bubble. Aqua and Air, dear, on one page. Stand close, float up, steer yourself on top and light it for me.\"",
				"Tell Tilly the lamp is lit",
				"\"I saw it from here. I've been looking at that rock for a very long time, dear. Thank you. Now let's say no more about it.\"",
				goal: TillyLampGoal);

			AddQuest(tilly, "Brew a Skyward Draught and bring Tilly one (Hoot shares the recipe once settled in at home)",
				"\"Now then, the journey. I've thought about it, and I've decided not to walk. A Skyward Draught on the back of your broom ought to do. It's the owl's recipe, so you'll have to be friends with him. I can wait. I'm good at it.\"",
				"Give Tilly a Skyward Draught",
				"\"Goodness, that's strong. I can see my house from here, and I've not moved.\"",
				item: "skyward_draught");

			AddQuest(tilly, "Hop the tide stones west of the beach and fetch Pearl's bell (they sink, so keep moving)",
				"\"Last thing, and then I'm yours. Pearl's bell is on the rock off the west beach. You get there by the tide stones, which come up and go down, one after the other, and don't wait for anybody. Hurrying is for crabs, as a rule. This is the exception.\"",
				"Give Tilly the bell",
				"\"Oh, it still rings. There now. I'm ready, dear. I've been ready for ages, really.\"",
				item: "tide_bell");

			AddReward(tilly, 4, recipes["seafoam"], null, "\"Here's my grandmother's Seafoam Draught. Spring Water, two Kelp, boil twice, then a ground Glowcap. The sea will hold you up like a friend.\"");

			var nova = AddCompanion("nova", "Nova", "Star Sprite", new Color(1f, 0.88f, 0.55f), StarSprite(),
				"\"Twinkle! A visitor from all the way down there? Nobody visits!\"",
				"\"I'd love to come and live somewhere with people in it! But there's lots to do first. Lots and lots!\"",
				("stardust", 4),
				"\"Ooh, a real house, with a roof to sit on! I'll shine for you every night.\"",
				new[] { "\"I can see your house from here. It's the cosy little light.\"", "\"Stars don't walk. We sort of... skip.\"", "\"I wrote your name in the sky last night, {name}! Well, the first letter. Then I got distracted.\"", "\"Have you seen a telescope? I'd love to see the stars from the other side.\"" },
				new[] { "stardust", "crystal", "glimmer_draught" });

			nova.Nocturnal = true;
			nova.FavouriteFurniture = Database.FindBuildPiece("telescope");

			nova.Whereabouts = "high on Starfall Ridge, above Tidewater, best visited after dark";
			nova.Expectant = "\"Twinkle! You're back! Was it good? Is it now? Did you bring it?\"";

			AddQuest(nova, "Scoop up four pinches of stardust on Starfall Ridge, after dark",
				"\"You found the Phoenix story! I left it there for someone clever. My light's been fading, though, so first things first: four pinches of stardust. It only settles up here after dark.\"",
				"Give Nova the stardust",
				"\"Mmm. Oh, that's so much better. Am I glowing? I'm glowing.\"",
				item: "stardust", amount: 4);

			AddQuest(nova, "Conjure a Telescope at home (home level 2)",
				"\"I've looked at your house from the top. Now I want to look at the top from your house! Build a telescope, for the other side of the stars. You'll need a grown-up home for that, and a bit of stardust.\"",
				"Tell Nova about the telescope",
				"\"Which way up does it go? Don't tell me. I want to be surprised.\"",
				piece: "telescope");

			AddQuest(nova, "Blink across to the Comet Nook, beyond the Astra isle (inscribe Astra + Motus)",
				"\"Now try my favourite thing! Astra and Motus make a star's quick step, and the Comet Nook is just the place for it, that scrap of rock past the Astra isle. Run, jump, and step through the air. If you get there, shout. I'll hear.\"",
				"Tell Nova you reached the Nook",
				"\"I heard! Everybody heard! Well done, you! Stars don't walk, you know. We sort of... do that.\"",
				goal: NovaCometGoal);

			AddQuest(nova, "Brew a Starlight Cordial and bring Nova one (her recipe is the scroll by her isle's edge)",
				"\"I'll be leaving the sky, so I'll need something to remember it by. There's a scroll of mine over there with the Starlight Cordial on it. Moon Dew, ground stardust, a Moonpetal. Bring me a bottle and I'll keep it by the window.\"",
				"Give Nova a Starlight Cordial",
				"\"It tastes of the top of the sky! And a little of Tuesday.\"",
				item: "starlight_cordial");

			AddQuest(nova, "Climb the constellation over the ridge at night, and catch the fallen star at its tip",
				"\"Last one, and it's the best one. After dark, the stars over this ridge come low enough to stand on. Climb them, right to the tip of the Ladle, where a little star has fallen and got stuck. They go out at dawn, so don't dawdle. Bring it to me and I'll come home with you.\"",
				"Give Nova the fallen star",
				"\"You got it! It's all right, little one. Oh, she's fine. Ooh, a real house, with a roof to sit on!\"",
				item: "fallen_star");

			AddReward(nova, 5, null, null, "\"I wrote the rest of your name, {name}! It took all night. It's over the east, if you look up.\"");

			AddReward(ember, 6, null, null, "\"I keep your lantern lit now, friend. When you're out late, look for it. I will always be holding it up.\"");
		}

		public const string BrambleBurrowGoal = "bramble_burrow";

		public const string EmberHiddenWayGoal = "ember_hidden_way";

		public const string HootThundercloudGoal = "hoot_thundercloud";

		public const string TillyLampGoal = "tilly_lamp";

		public const string NovaCometGoal = "nova_comet";

		private static void AddQuest(CompanionDefinition companion, string objective, string ask, string offer, string thanks, string item = null, string piece = null, string goal = null, int amount = 1)
		{
			companion.Quests.Add(new QuestStep
			{
				Objective = objective,
				Ask = ask,
				Offer = offer,
				Thanks = thanks,
				Needs = item != null ? new ItemStack(items[item], amount) : new ItemStack(),
				Piece = piece != null ? Database.FindBuildPiece(piece) : null,
				Goal = goal ?? "",
			});

			EditorUtility.SetDirty(companion);
		}

		private static CompanionDefinition AddCompanion(string id, string name, string species, Color colour, GameObject prefab,
			string greeting, string plea, (string item, int amount) gift, string moveIn, string[] chat, string[] liked)
		{
			var companion = LoadOrCreate<CompanionDefinition>($"{DataFolder}/Companions/{id}.asset");

			companion.Id = id;
			companion.DisplayName = name;
			companion.Species = species;
			companion.Color = colour;
			companion.Prefab = prefab;
			companion.Nocturnal = false;

			ArtSlotOnPrefab(prefab, "Visual", $"companion:{id}", $"{name} the {species}");
			companion.Greeting = greeting;
			companion.Plea = plea;
			companion.RecruitGift = new ItemStack(items[gift.item], gift.amount);
			companion.MoveInLine = moveIn;
			companion.ChatLines = chat.ToList();
			companion.LikedGifts = liked.Select(itemId => items[itemId]).ToList();
			companion.Rewards = new List<FriendshipReward>();
			companion.Quests = new List<QuestStep>();
			companion.RevealBook = null;

			EditorUtility.SetDirty(companion);

			Database.Companions.Add(companion);

			return companion;
		}

		private static void AddReward(CompanionDefinition companion, int friendship, RecipeDefinition recipe, GlyphDefinition glyph, string line)
		{
			companion.Rewards.Add(new FriendshipReward { Friendship = friendship, Recipe = recipe, Glyph = glyph, Line = line });
		}

		private static GameObject CompanionRoot(string name, out Transform visual)
		{
			var root = new GameObject(name);
			root.layer = Interactable;

			Trigger(root, 0.9f, new Vector3(0, 0.5f, 0));

			visual = Node("Visual", root.transform).transform;

			return root;
		}

		private static GameObject SaveCompanion(GameObject root)
		{
			SetLayer(root, Interactable);

			return SavePrefab(root, $"{PrefabFolder}/Companions/{root.name}.prefab");
		}

		private static void Eyes(Transform parent, float y, float z, float spread, float size)
		{
			var white = Lit("EyeWhite", Color.white, 0.6f);
			var pupil = Lit("EyePupil", new Color(0.08f, 0.06f, 0.1f), 0.9f);

			foreach (var side in new[] { -1f, 1f })
			{
				Prim(PrimitiveType.Sphere, "Eye", parent, new Vector3(side * spread, y, z), Vector3.one * size, white, false);
				Prim(PrimitiveType.Sphere, "Pupil", parent, new Vector3(side * spread, y, z + size * 0.35f), Vector3.one * size * 0.55f, pupil, false);
			}
		}

		private static GameObject Frog()
		{
			var root = CompanionRoot("Frog", out var v);

			var green = Lit("FrogGreen", new Color(0.45f, 0.82f, 0.38f), 0.5f);

			Prim(PrimitiveType.Sphere, "Body", v, new Vector3(0, 0.25f, 0), new Vector3(0.6f, 0.42f, 0.6f), green, false);
			Prim(PrimitiveType.Sphere, "Belly", v, new Vector3(0, 0.22f, 0.12f), new Vector3(0.45f, 0.32f, 0.4f), Lit("FrogBelly", new Color(0.85f, 0.95f, 0.7f)), false);

			foreach (var side in new[] { -1f, 1f })
			{
				Prim(PrimitiveType.Sphere, "EyeBump", v, new Vector3(side * 0.16f, 0.46f, 0.12f), Vector3.one * 0.2f, green, false);
				Prim(PrimitiveType.Sphere, "Foot", v, new Vector3(side * 0.28f, 0.05f, 0.1f), new Vector3(0.22f, 0.08f, 0.3f), green, false);
			}

			Eyes(v, 0.5f, 0.17f, 0.16f, 0.13f);

			Prim(PrimitiveType.Cube, "Smile", v, new Vector3(0, 0.3f, 0.29f), new Vector3(0.2f, 0.02f, 0.02f), Lit("EyePupil", new Color(0.08f, 0.06f, 0.1f)), false);

			return SaveCompanion(root);
		}

		private static GameObject Hedgehog()
		{
			var root = CompanionRoot("Hedgehog", out var v);

			var brown = Lit("HedgehogSpines", new Color(0.42f, 0.3f, 0.22f));
			var face = Lit("HedgehogFace", new Color(0.88f, 0.75f, 0.58f));

			Prim(PrimitiveType.Sphere, "Body", v, new Vector3(0, 0.25f, 0), new Vector3(0.55f, 0.45f, 0.7f), brown, false);
			Prim(PrimitiveType.Sphere, "Face", v, new Vector3(0, 0.22f, 0.28f), new Vector3(0.32f, 0.3f, 0.32f), face, false);
			Prim(PrimitiveType.Sphere, "Nose", v, new Vector3(0, 0.22f, 0.45f), Vector3.one * 0.07f, Lit("EyePupil", new Color(0.08f, 0.06f, 0.1f)), false);

			var cone = Cone();

			for (var i = 0; i < 14; i++)
			{
				var angle = i / 14f * Mathf.PI * 2f;
				var direction = new Vector3(Mathf.Cos(angle) * 0.8f, 0.6f + Mathf.Sin(i * 1.7f) * 0.2f, Mathf.Sin(angle) * 0.9f - 0.2f).normalized;

				MeshObject("Spine", v, cone, new Vector3(0, 0.27f, -0.05f) + direction * 0.24f, new Vector3(0.12f, 0.28f, 0.12f), brown, false,
					Quaternion.FromToRotation(Vector3.up, direction).eulerAngles);
			}

			Eyes(v, 0.3f, 0.38f, 0.08f, 0.07f);

			return SaveCompanion(root);
		}

		private static GameObject Owl()
		{
			var root = CompanionRoot("Owl", out var v);

			var feathers = Lit("OwlFeathers", new Color(0.62f, 0.5f, 0.38f));
			var face = Lit("OwlFace", new Color(0.95f, 0.88f, 0.75f));

			Prim(PrimitiveType.Sphere, "Body", v, new Vector3(0, 0.4f, 0), new Vector3(0.55f, 0.75f, 0.5f), feathers, false);
			Prim(PrimitiveType.Sphere, "Face", v, new Vector3(0, 0.55f, 0.16f), new Vector3(0.42f, 0.3f, 0.2f), face, false);
			Prim(PrimitiveType.Sphere, "Belly", v, new Vector3(0, 0.3f, 0.15f), new Vector3(0.38f, 0.42f, 0.25f), face, false);

			var amber = Lit("OwlEye", new Color(1f, 0.75f, 0.2f), 0.8f);

			foreach (var side in new[] { -1f, 1f })
			{
				Prim(PrimitiveType.Sphere, "Eye", v, new Vector3(side * 0.1f, 0.58f, 0.25f), Vector3.one * 0.14f, amber, false);
				Prim(PrimitiveType.Sphere, "Pupil", v, new Vector3(side * 0.1f, 0.58f, 0.31f), Vector3.one * 0.07f, Lit("EyePupil", new Color(0.08f, 0.06f, 0.1f)), false);
				MeshObject("Tuft", v, Cone(), new Vector3(side * 0.16f, 0.72f, 0f), new Vector3(0.1f, 0.18f, 0.1f), feathers, false, new Vector3(0, 0, -side * 20f));
				Prim(PrimitiveType.Sphere, "Wing", v, new Vector3(side * 0.26f, 0.38f, -0.03f), new Vector3(0.12f, 0.5f, 0.35f), feathers, false);
			}

			MeshObject("Beak", v, Cone(), new Vector3(0, 0.52f, 0.27f), new Vector3(0.06f, 0.1f, 0.06f), amber, false, new Vector3(150f, 0, 0));

			return SaveCompanion(root);
		}

		private static GameObject Turtle()
		{
			var root = CompanionRoot("Turtle", out var v);

			var shell = Lit("TurtleShell", new Color(0.38f, 0.5f, 0.3f), 0.5f);
			var plates = Lit("TurtlePlates", new Color(0.55f, 0.65f, 0.35f), 0.5f);
			var skin = Lit("TurtleSkin", new Color(0.55f, 0.75f, 0.6f));

			Prim(PrimitiveType.Sphere, "Shell", v, new Vector3(0, 0.3f, 0), new Vector3(0.85f, 0.5f, 1f), shell, false);

			for (var i = 0; i < 6; i++)
			{
				var angle = i * 60f * Mathf.Deg2Rad;
				Prim(PrimitiveType.Sphere, "Plate", v, new Vector3(Mathf.Cos(angle) * 0.22f, 0.5f, Mathf.Sin(angle) * 0.26f), new Vector3(0.22f, 0.06f, 0.22f), plates, false);
			}

			Prim(PrimitiveType.Sphere, "Head", v, new Vector3(0, 0.3f, 0.58f), new Vector3(0.28f, 0.26f, 0.32f), skin, false);

			foreach (var side in new[] { -1f, 1f })
			{
				Prim(PrimitiveType.Sphere, "Flipper", v, new Vector3(side * 0.4f, 0.12f, 0.3f), new Vector3(0.3f, 0.08f, 0.18f), skin, false, new Vector3(0, side * 30f, 0));
				Prim(PrimitiveType.Sphere, "Flipper", v, new Vector3(side * 0.35f, 0.12f, -0.35f), new Vector3(0.22f, 0.07f, 0.15f), skin, false, new Vector3(0, -side * 30f, 0));
			}

			Eyes(v, 0.37f, 0.7f, 0.08f, 0.07f);

			return SaveCompanion(root);
		}

		private static GameObject StarSprite()
		{
			var root = CompanionRoot("StarSprite", out var v);

			var glow = Lit("StarGlow", new Color(1f, 0.92f, 0.6f), 0.6f, new Color(1f, 0.85f, 0.45f) * 2.5f);
			var wing = Transparent("StarWing", new Color(0.85f, 0.9f, 1f, 0.45f), 0.9f);

			// A five pointed star body around a round, smiling core
			for (var i = 0; i < 5; i++)
				Prim(PrimitiveType.Cube, "Point", v, new Vector3(0, 0.75f, 0) + Quaternion.Euler(0, 0, i * 72f) * Vector3.up * 0.22f, new Vector3(0.14f, 0.3f, 0.1f), glow, false, new Vector3(0, 0, i * 72f));

			Prim(PrimitiveType.Sphere, "Core", v, new Vector3(0, 0.75f, 0), Vector3.one * 0.34f, glow, false);

			foreach (var side in new[] { -1f, 1f })
				Prim(PrimitiveType.Sphere, "Wing", v, new Vector3(side * 0.28f, 0.85f, -0.12f), new Vector3(0.3f, 0.18f, 0.04f), wing, false, new Vector3(0, side * 25f, side * 20f));

			Eyes(v, 0.8f, 0.16f, 0.07f, 0.06f);

			PointLight(v, new Vector3(0, 0.75f, 0), new Color(1f, 0.88f, 0.55f), 6f, 2f);

			return SaveCompanion(root);
		}

		private static GameObject Fox()
		{
			var root = CompanionRoot("FoxSpirit", out var v);

			var fur = Lit("FoxFur", new Color(1f, 0.55f, 0.25f), 0.3f, new Color(1f, 0.35f, 0.1f) * 0.6f);
			var white = Lit("FoxWhite", new Color(1f, 0.96f, 0.9f), 0.3f, new Color(1f, 0.9f, 0.8f) * 0.3f);

			Prim(PrimitiveType.Sphere, "Body", v, new Vector3(0, 0.35f, -0.05f), new Vector3(0.4f, 0.4f, 0.7f), fur, false);
			Prim(PrimitiveType.Sphere, "Head", v, new Vector3(0, 0.62f, 0.32f), new Vector3(0.36f, 0.32f, 0.36f), fur, false);
			Prim(PrimitiveType.Sphere, "Snout", v, new Vector3(0, 0.56f, 0.5f), new Vector3(0.16f, 0.13f, 0.2f), white, false);
			Prim(PrimitiveType.Sphere, "Tail", v, new Vector3(0, 0.55f, -0.55f), new Vector3(0.32f, 0.32f, 0.6f), fur, false, new Vector3(-35f, 0, 0));
			Prim(PrimitiveType.Sphere, "TailTip", v, new Vector3(0, 0.78f, -0.8f), new Vector3(0.2f, 0.2f, 0.25f), white, false, new Vector3(-35f, 0, 0));

			foreach (var side in new[] { -1f, 1f })
			{
				MeshObject("Ear", v, Cone(), new Vector3(side * 0.11f, 0.78f, 0.3f), new Vector3(0.12f, 0.2f, 0.08f), fur, false, new Vector3(0, 0, -side * 12f));
				Prim(PrimitiveType.Cylinder, "Leg", v, new Vector3(side * 0.12f, 0.1f, 0.12f), new Vector3(0.08f, 0.12f, 0.08f), fur, false);
				Prim(PrimitiveType.Cylinder, "Leg", v, new Vector3(side * 0.12f, 0.1f, -0.25f), new Vector3(0.08f, 0.12f, 0.08f), fur, false);
			}

			Eyes(v, 0.67f, 0.46f, 0.09f, 0.06f);

			PointLight(v, new Vector3(0, 0.6f, 0), new Color(1f, 0.6f, 0.3f), 5f, 1.5f);

			return SaveCompanion(root);
		}

		#endregion

		private static void BuildHomeLevels()
		{
			Database.HomeLevels = new List<HomeLevel>
			{
				new() { PlotCells = 8, RequiredCompanions = 0 },
				new() { PlotCells = 12, RequiredCompanions = 1, Cost = Stacks(("timber", 12), ("stone", 10), ("crystal", 2)) },
				new() { PlotCells = 16, RequiredCompanions = 3, Cost = Stacks(("timber", 20), ("stone", 16), ("crystal", 6), ("clay", 6)) },
			};
		}

		private static void BuildNewGame()
		{
			Database.StartingItems = Stacks(("timber", 8), ("stone", 4), ("reed", 4), ("clay", 2), ("spring_water", 2), ("nettle", 2), ("lavender", 1));
			Database.StartingGlyphs = new List<GlyphDefinition> { glyphs["forma"], glyphs["terra"], glyphs["aer"] };
			Database.StartingRecipes = new List<RecipeDefinition> { recipes["swiftness"], recipes["leaping"] };
		}

		private static List<ItemStack> Stacks(params (string item, int amount)[] entries)
			=> entries.Select(entry => new ItemStack(items[entry.item], entry.amount)).ToList();
	}
}
