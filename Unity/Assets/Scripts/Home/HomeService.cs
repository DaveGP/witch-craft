using System.Collections.Generic;
using System.Linq;
using Data.Enums;
using Data.Save;
using Data.ScriptableObjects;
using DependencyInjection;
using Events.Interfaces;
using Companions.Interfaces;
using Items.Interfaces;
using Persistence.Interfaces;
using UnityEngine;
using Utilities;


namespace Home
{
	using Interfaces;

	// Owns everything built on the home plot: spawns it from the save, tracks placement and expansion.
	public class HomeService : MonoBehaviour, IHomeService, ISaveParticipant
	{
		public int Level => record.Level;

		public HomePlot Plot => plot;

		public int Comfort => pieces.Where(piece => piece != null).Sum(piece => piece.Definition.Comfort);

		public bool Has(BuildPieceDefinition piece) => pieces.Any(placed => placed != null && placed.Definition == piece);

		public bool HasBuilt(BuildPieceDefinition piece) => pieces.Any(placed => placed != null && placed.Definition == piece && placed.Record is { Starter: false });

		public IReadOnlyList<PlacedPiece> Pieces => pieces;

		public HomeLevel NextLevel => Level < database.HomeLevels.Count ? database.HomeLevels[Level] : null;

		[SerializeField] private HomePlot plot;

		[Tooltip("Pieces built for a brand new game: a little starter hut")]
		[SerializeField] private List<StarterPiece> starterPieces = new();

		private readonly List<PlacedPiece> pieces = new();

		private GameDatabase database;

		private IEventBusSender eventBus;

		private IInventory inventory;

		private ICompanionRoster roster;

		private ISaveService saveService;

		private HomeRecord record = new();

		private void Awake()
		{
			database = ServiceLocator.Get<GameDatabase>();
			eventBus = ServiceLocator.Get<IEventBusSender>();
			inventory = ServiceLocator.Get<IInventory>();
			roster = ServiceLocator.Get<ICompanionRoster>();
			saveService = ServiceLocator.Get<ISaveService>();

			if (plot == null)
				Debug.LogError($"{nameof(plot)} is null");

			if (saveService == null)
				Debug.LogError($"{nameof(saveService)} is null");

			ServiceLocator.Register<IHomeService>(this);
		}

		private void Start()
		{
			// Registering reads the save, which builds the home
			saveService.Register(this);
		}

		private void OnDestroy()
		{
			saveService?.Unregister(this);

			ServiceLocator.Unregister<IHomeService>(this);
		}

		public bool CanExpand(out string reason)
		{
			var next = NextLevel;

			if (next == null)
			{
				reason = "Your home is as grand as it can be.";
				return false;
			}

			if (roster.Residents.Count < next.RequiredCompanions)
			{
				reason = $"Needs {next.RequiredCompanions} companions living with you (you have {roster.Residents.Count}).";
				return false;
			}

			if (!inventory.Has(next.Cost))
			{
				reason = $"Needs {string.Join(", ", next.Cost.Select(stack => stack.ToString()))}.";
				return false;
			}

			reason = "";
			return true;
		}

		public bool Expand()
		{
			if (!CanExpand(out var reason))
			{
				eventBus.Notify(reason);
				return false;
			}

			inventory.RemoveAll(NextLevel.Cost);

			record.Level++;

			ApplyLevel();

			FxUtility.Burst(plot.transform.position + Vector3.up, new Color(1f, 0.85f, 0.5f), 120, 10f, 0.3f);

			eventBus.ChangeHomeLevel(Level);
			eventBus.Notify($"Your home plot grows! New pieces to build are in your Conjure spell.");

			return true;
		}

		public bool TrySnap(BuildPieceDefinition piece, Vector3 point, int rotationSteps, out Vector3 position, out Quaternion rotation)
		{
			if (!plot.Snap(piece.Snap, point, rotationSteps, out position, out rotation))
				return false;

			if (piece.Snap == BuildSnap.Free)
				return true;

			var snappedPosition = position;
			var snappedRotation = rotation;

			// One structural piece per slot: same kind of snap, same place, and for walls the same edge
			return !pieces.Any(placed =>
				placed != null
				&& placed.Definition.Snap == piece.Snap
				&& (placed.transform.position - snappedPosition).sqrMagnitude < 0.05f
				&& (piece.Snap != BuildSnap.Wall || Quaternion.Angle(placed.transform.rotation, snappedRotation) < 1f || Quaternion.Angle(placed.transform.rotation, snappedRotation) > 179f));
		}

		public PlacedPiece Place(BuildPieceDefinition piece, Vector3 position, Quaternion rotation, int colour = 0)
		{
			var pieceRecord = new PieceRecord { Id = piece.Id, Position = position, Yaw = rotation.eulerAngles.y, Colour = HomePalette.Clamp(colour) };

			record.Pieces.Add(pieceRecord);

			FxUtility.Burst(position + Vector3.up * 0.5f, new Color(0.8f, 0.6f, 1f), 30, 3f);

			eventBus.PlacePiece(position);

			return Spawn(piece, pieceRecord);
		}

		public void Remove(PlacedPiece piece, bool refund)
		{
			if (piece == null)
				return;

			if (refund)
				foreach (var stack in Refund(piece))
					inventory.Add(stack.Item, stack.Amount);

			record.Pieces.Remove(piece.Record);
			pieces.Remove(piece);

			FxUtility.Burst(piece.transform.position + Vector3.up * 0.5f, new Color(0.5f, 0.4f, 0.7f), 30, 3f);

			eventBus.RemovePiece(piece.transform.position);

			Destroy(piece.gameObject);
		}

		// Starter pieces were a gift, so unmaking them returns half (rounded down) rather than a free pile of materials
		public IReadOnlyList<ItemStack> Refund(PlacedPiece piece)
		{
			if (!piece.Record.Starter)
				return piece.Definition.Cost;

			return piece.Definition.Cost
				.Select(stack => new ItemStack(stack.Item, stack.Amount / 2))
				.Where(stack => stack.Amount > 0)
				.ToList();
		}

		public void Paint(PlacedPiece piece, int colour)
		{
			if (piece == null)
				return;

			piece.Record.Colour = HomePalette.Clamp(colour);

			piece.GetComponent<Paintable>()?.Paint(piece.Record.Colour);

			var shade = HomePalette.Entries[piece.Record.Colour].Colour;

			FxUtility.Burst(piece.transform.position + Vector3.up * 0.8f, shade, 24, 2f, 0.2f);

			eventBus.PlacePiece(piece.transform.position);
		}

		public void NotifyMoved(PlacedPiece piece)
		{
			if (piece == null)
				return;

			piece.Record.Position = piece.transform.position;
			piece.Record.Yaw = piece.transform.eulerAngles.y;
		}

		private PlacedPiece Spawn(BuildPieceDefinition piece, PieceRecord pieceRecord)
		{
			var instance = Instantiate(piece.Prefab, pieceRecord.Position, Quaternion.Euler(0f, pieceRecord.Yaw, 0f), transform);

			instance.name = piece.DisplayName;

			var placed = instance.GetComponent<PlacedPiece>() ?? instance.AddComponent<PlacedPiece>();

			placed.Initialise(piece, pieceRecord);

			instance.GetComponent<Paintable>()?.Paint(pieceRecord.Colour);

			if (piece.Category == BuildCategory.Furniture && instance.GetComponent<Movable>() == null)
				instance.AddComponent<Movable>();

			pieces.Add(placed);

			return placed;
		}

		private void ApplyLevel()
		{
			var level = database.HomeLevels.ElementAtOrDefault(Level - 1);

			plot.SetCells(level?.PlotCells ?? 8);
		}

		public void Read(SaveData data)
		{
			foreach (var piece in pieces.Where(piece => piece != null))
				Destroy(piece.gameObject);

			pieces.Clear();

			record = data.Home;

			if (!record.Seeded)
				SeedStarterHome();

			GiveBookcase();

			MarkStarters();

			WidenHut();

			foreach (var pieceRecord in record.Pieces)
			{
				var definition = database.FindBuildPiece(pieceRecord.Id);

				if (definition != null)
					Spawn(definition, pieceRecord);
			}

			ApplyLevel();
		}

		// The storybooks need a bookcase to live on: new homes start with one, older saves get one added once
		private void GiveBookcase()
		{
			if (record.BookcaseGiven)
				return;

			record.BookcaseGiven = true;

			if (record.Pieces.Any(piece => piece.Id == "bookshelf"))
				return;

			var bookshelf = database.FindBuildPiece("bookshelf");

			if (bookshelf == null)
				return;

			record.Pieces.Add(new PieceRecord { Id = bookshelf.Id, Position = plot.transform.position + BookcaseOffset, Yaw = 90f, Starter = true });
		}

		// Older saves didn't flag the starter hut: flag pieces still standing exactly where the hut put them
		private void MarkStarters()
		{
			if (record.StartersMarked)
				return;

			record.StartersMarked = true;

			var given = starterPieces
				.Where(starter => starter.Piece != null)
				.Select(starter => (starter.Piece.Id, Position: plot.transform.position + starter.Offset))
				.Append(("bookshelf", plot.transform.position + BookcaseOffset));

			foreach (var (id, position) in given)
			{
				var match = record.Pieces.FirstOrDefault(piece => !piece.Starter && piece.Id == id && Vector3.Distance(piece.Position, position) < 0.05f);

				if (match != null)
					match.Starter = true;
			}
		}

		// Where the starter hut's bed stands, its head against the east wall
		public static readonly Vector3 BedOffset = new(2.95f, 0.2f, 0f);

		public const float BedYaw = 270f;

		// The bed outgrew the original two-bay hut. Older saves get the third bay, unless they've built on that spot or
		// changed the east wall, in which case the bed just moves clear of the walls of the hut they have
		private void WidenHut()
		{
			if (record.HutWidened)
				return;

			record.HutWidened = true;

			var origin = plot.transform.position;

			PieceRecord Starter(string id, Vector3 offset) =>
				record.Pieces.FirstOrDefault(piece => piece.Starter && piece.Id == id && Vector3.Distance(piece.Position, origin + offset) < 0.05f);

			var bed = Starter("bed", new Vector3(-1.2f, 0.2f, 1f));
			var southEast = Starter("wall_timber", new Vector3(2f, 0f, -1f));
			var northEast = Starter("wall_timber", new Vector3(2f, 0f, 1f));

			var bayFree = !record.Pieces.Any(piece =>
			{
				var offset = piece.Position - origin;

				return offset.x > 2.1f && offset.x < 4.1f && Mathf.Abs(offset.z) < 2.1f;
			});

			if (southEast == null || northEast == null || !bayFree)
			{
				if (bed != null)
					bed.Position = origin + new Vector3(-0.95f, 0.2f, 1f);

				return;
			}

			southEast.Position = origin + new Vector3(4f, 0f, -1f);
			northEast.Position = origin + new Vector3(4f, 0f, 1f);

			void Add(string id, Vector3 offset, float yaw) =>
				record.Pieces.Add(new PieceRecord { Id = id, Position = origin + offset, Yaw = yaw, Starter = true });

			Add("floor_timber", new Vector3(3f, 0f, -1f), 0f);
			Add("floor_timber", new Vector3(3f, 0f, 1f), 0f);
			Add("wall_timber", new Vector3(3f, 0f, 2f), 0f);
			Add("wall_timber", new Vector3(3f, 0f, -2f), 0f);
			Add("roof_thatch", new Vector3(3f, 2.5f, -1f), 0f);
			Add("roof_thatch", new Vector3(3f, 2.5f, 1f), 180f);

			if (bed != null)
			{
				bed.Position = origin + BedOffset;
				bed.Yaw = BedYaw;
			}
		}

		// Against the hut's west wall, between the bed and the lamp
		private static readonly Vector3 BookcaseOffset = new(-1.72f, 0.2f, -0.55f);

		private void SeedStarterHome()
		{
			record.Seeded = true;
			record.HutWidened = true;

			foreach (var starter in starterPieces.Where(starter => starter.Piece != null))
				record.Pieces.Add(new PieceRecord
				{
					Id = starter.Piece.Id,
					Position = plot.transform.position + starter.Offset,
					Yaw = starter.Yaw,
					Starter = true
				});
		}

		public void Write(SaveData data)
		{
			data.Home = record;
		}

		[System.Serializable]
		public class StarterPiece
		{
			public BuildPieceDefinition Piece;

			public Vector3 Offset;

			public float Yaw;
		}
	}
}
