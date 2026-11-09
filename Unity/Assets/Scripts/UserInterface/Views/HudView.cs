using System.Collections.Generic;
using System.Linq;
using Character.Interfaces;
using Character.Input.Interfaces;
using Companions.Interfaces;
using Companions.Interfaces;
using Data.Enums;
using Data.ScriptableObjects;
using DependencyInjection;
using Events.Interfaces;
using GameState.Interfaces;
using Home.Interfaces;
using Identity.Interfaces;
using Interaction.Interfaces;
using Items.Interfaces;
using Potions.Interfaces;
using Sky.Interfaces;
using Spells.Interfaces;
using UnityEngine;
using UnityEngine.UI;
using World;

namespace UserInterface.Views
{
	// Always-on overlay: interaction prompt, toasts, spell hotbar, broom charge, active potions and the name of each
	// new place she arrives in.
	public class HudView : MonoBehaviour
	{
		private const float ToastLifetime = 4.5f;

		private const int MaxToasts = 5;

		// How long she must be somewhere before it's announced, so skirting an edge doesn't flicker names
		private const float LocationDwell = 0.75f;

		private const float LocationFadeIn = 0.4f;

		private const float LocationHold = 3f;

		private const float LocationFadeOut = 1.2f;

		private IEventBus eventBus;

		private IInputModeService inputModeService;

		private ISpellBook spellBook;

		private IPotionEffects potionEffects;

		private IInventory inventory;

		private ICompanionRoster roster;

		private IControlScheme controlScheme;

		private Text help;

		private IInteractable focus;

		private IObserverTarget target;

		private RectTransform root;

		private Text prompt;

		private Image promptBacking;

		private Text status;

		private Text crosshair;

		private Text potions;

		private Text homeInfo;

		private GameObject objectivePanel;

		private Text objective;

		private RectTransform toastList;

		private GameObject broomPanel;

		private Image broomFill;

		private readonly List<(Image icon, Text fallback, Image ready)> slots = new();

		private readonly List<(Text text, CanvasGroup group, float born)> toasts = new();

		private IQuestLog quests;

		private GameObject questPanel;

		private Text questHeading;

		private Text questLine;

		private Text locationLabel;

		private Image locationRule;

		private Location location;

		private Location pendingLocation;

		private Location announced;

		private float pendingSince;

		private float announcedAt = -100f;

		/// <summary>
		/// The quest line showing, or empty when none is, for the playtest.
		/// </summary>
		public string ShownQuest => questPanel != null && questPanel.activeSelf ? questLine.text : "";

		/// <summary>
		/// The place name showing in the corner, or empty when none is, for the playtest.
		/// </summary>
		public string ShownLocation => locationLabel != null && locationLabel.color.a > 0.05f ? locationLabel.text : "";

		public void Build(RectTransform parent)
		{
			eventBus = ServiceLocator.Get<IEventBus>();
			inputModeService = ServiceLocator.Get<IInputModeService>();
			spellBook = ServiceLocator.Get<ISpellBook>();
			potionEffects = ServiceLocator.Get<IPotionEffects>();
			inventory = ServiceLocator.Get<IInventory>();
			roster = ServiceLocator.Get<ICompanionRoster>();
			quests = ServiceLocator.Get<IQuestLog>();
			controlScheme = ServiceLocator.Get<IControlScheme>();

			root = parent;

			BuildPrompt();
			BuildHotbar();
			BuildToasts();
			BuildBroom();
			BuildCorners();
			BuildLocation();
			BuildQuest();

			eventBus.ActiveTargetChanged += SetTarget;
			eventBus.InteractionFocusChanged += SetFocus;
			eventBus.Notified += Toast;
			eventBus.ItemCollected += Collected;
			eventBus.SpellSlotsChanged += RefreshSlots;
			eventBus.SpellLearned += SpellLearned;
			eventBus.ObjectiveChanged += SetObjective;

			if (controlScheme != null)
				controlScheme.Changed += RefreshPrompts;

			SetFocus(null);
			RefreshSlots();
			RefreshPrompts();
		}

		// The event bus and control scheme outlive the scene, so let go of them when the scene reloads
		private void OnDestroy()
		{
			if (eventBus != null)
			{
				eventBus.ActiveTargetChanged -= SetTarget;
				eventBus.InteractionFocusChanged -= SetFocus;
				eventBus.Notified -= Toast;
				eventBus.ItemCollected -= Collected;
				eventBus.SpellSlotsChanged -= RefreshSlots;
				eventBus.SpellLearned -= SpellLearned;
				eventBus.ObjectiveChanged -= SetObjective;
			}

			if (controlScheme != null)
				controlScheme.Changed -= RefreshPrompts;
		}

		private void SetTarget(IObserverTarget value) => target = value;

		private void SpellLearned(SpellDefinition spell) => RefreshSlots();

		private void BuildPrompt()
		{
			promptBacking = UIFactory.Surface(root, UITheme.Surface.Plaque, UITheme.HudBacking, "Prompt");
			promptBacking.raycastTarget = false;
			UIFactory.Place(promptBacking.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-140, 186), new Vector2(140, 242));
			prompt = UIFactory.Label(promptBacking.transform, "", UITheme.Body, UIFactory.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
			UIFactory.Fill(prompt.rectTransform, UITheme.TinyGap);
			prompt.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);
			promptBacking.gameObject.SetActive(false);

			status = UIFactory.Label(root, "", 20, UIFactory.Accent, TextAnchor.MiddleCenter);
			UIFactory.Place(status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-600, 120), new Vector2(600, 150));
			status.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -1);

			crosshair = UIFactory.Label(root, "◦", 34, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);
			UIFactory.Place(crosshair.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-20, -20), new Vector2(20, 20));
		}

		private void BuildHotbar()
		{
			var bar = UIFactory.Rect("Hotbar", root);
			UIFactory.Place(bar, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-276, 89), new Vector2(-30, 141));
			UIFactory.Horizontal(bar.gameObject, UITheme.RowGap);

			for (var i = 0; i < ISpellBook.SlotCount; i++)
			{
				var slot = UIFactory.Rect($"Slot{i + 1}", bar);
				UIFactory.Layout(slot.gameObject, preferredWidth: 52, preferredHeight: 52);
				var icon = UIFactory.Image(slot, Color.white, "SpellIcon");
				icon.raycastTarget = false;
				icon.preserveAspect = true;
				UIFactory.Fill(icon.rectTransform);

				var fallback = UIFactory.Label(slot, "", UITheme.Meta, UITheme.Linen, TextAnchor.MiddleCenter, FontStyle.Bold);
				UIFactory.Fill(fallback.rectTransform);

				var ready = UIFactory.Image(slot, UITheme.Gold, "Readied");
				ready.raycastTarget = false;
				UIFactory.Place(ready.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-3, -6), new Vector2(3, 0));
				ready.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
				slots.Add((icon, fallback, ready));
			}
		}

		private void BuildToasts()
		{
			toastList = UIFactory.Rect("Toasts", root);
			UIFactory.Place(toastList, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-400, -260), new Vector2(400, -30));

			var group = UIFactory.Vertical(toastList.gameObject, 6f);
			group.childAlignment = TextAnchor.UpperCenter;
		}

		private void BuildBroom()
		{
			var panel = UIFactory.Surface(root, UITheme.Surface.Plaque, UITheme.HudBacking, "Broom");
			UIFactory.Place(panel.rectTransform, Vector2.zero, Vector2.zero, new Vector2(30, 30), new Vector2(300, 90));
			UIFactory.Vertical(panel.gameObject, 4f, 10);

			UIFactory.Label(panel.transform, "Broom magic", 16, UIFactory.TextMuted);
			broomFill = UIFactory.Bar(panel.transform, UITheme.Track, UITheme.SkyMagic);

			broomPanel = panel.gameObject;
		}

		private void BuildCorners()
		{
			potions = UIFactory.Label(root, "", 20, UIFactory.Text);
			UIFactory.Place(potions.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30, -300), new Vector2(420, -30));
			potions.gameObject.AddComponent<Shadow>();

			var homePlaque = UIFactory.Surface(root, UITheme.Surface.Plaque, UITheme.HudBacking, "HomeInfo");
			homePlaque.raycastTarget = false;
			UIFactory.Place(homePlaque.rectTransform, Vector2.one, Vector2.one, new Vector2(-395, -102), new Vector2(-30, -30));
			homeInfo = UIFactory.Label(homePlaque.transform, "", UITheme.Control, UITheme.Linen, TextAnchor.MiddleRight);
			UIFactory.Fill(homeInfo.rectTransform, UITheme.RowGap);
			homeInfo.gameObject.AddComponent<Shadow>();

			var panel = UIFactory.Surface(root, UITheme.Surface.Plaque, UITheme.HudBacking, "Objective");
			UIFactory.Place(panel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-520, -230), new Vector2(-30, -130));

			var accent = UIFactory.Image(panel.transform, UIFactory.Accent, "Accent");
			UIFactory.Place(accent.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(5, 0));

			var heading = UIFactory.Label(panel.transform, "SABLE SUGGESTS", 14, UIFactory.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
			UIFactory.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20, -30), new Vector2(-16, -10));

			objective = UIFactory.Label(panel.transform, "", 20, UIFactory.Text);
			UIFactory.Place(objective.rectTransform, Vector2.zero, Vector2.one, new Vector2(20, 10), new Vector2(-16, -32));

			objectivePanel = panel.gameObject;
			objectivePanel.SetActive(false);

			help = UIFactory.Label(root, "", 16, UIFactory.TextMuted, TextAnchor.LowerRight);
			UIFactory.Place(help.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-640, 24), new Vector2(-30, 80));
			help.gameObject.AddComponent<Shadow>();
		}

		// Under the objective, with a line on what the companion being earned wants next
		private void BuildQuest()
		{
			var panel = UIFactory.Surface(root, UITheme.Surface.Plaque, UITheme.HudBacking, "Quest");
			UIFactory.Place(panel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-520, -230), new Vector2(-30, -130));

			var accent = UIFactory.Image(panel.transform, UIFactory.Accent, "Accent");
			UIFactory.Place(accent.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(5, 0));

			questHeading = UIFactory.Label(panel.transform, "", 14, UIFactory.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
			UIFactory.Place(questHeading.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20, -30), new Vector2(-16, -10));

			questLine = UIFactory.Label(panel.transform, "", 20, UIFactory.Text);
			UIFactory.Place(questLine.rectTransform, Vector2.zero, Vector2.one, new Vector2(20, 10), new Vector2(-16, -32));

			questPanel = panel.gameObject;
			questPanel.SetActive(false);
		}

		private void UpdateQuest()
		{
			var companion = quests.Followed;

			if (questPanel.activeSelf != (companion != null))
				questPanel.SetActive(companion != null);

			if (companion == null)
				return;

			questHeading.text = $"{companion.DisplayName.ToUpperInvariant()}  ·  J FOR JOURNAL";
			questLine.text = quests.NextStep(companion);

			// Below the objective when there is one, in its place when not
			var rect = questPanel.GetComponent<RectTransform>();
			var drop = objectivePanel.activeSelf ? -110f : 0f;
			rect.offsetMin = new Vector2(-520, -230 + drop);
			rect.offsetMax = new Vector2(-30, -130 + drop);
		}

		// Bottom left, above the broom's charge
		private void BuildLocation()
		{
			locationLabel = UIFactory.Label(root, "", 34, UIFactory.Text, TextAnchor.LowerLeft, FontStyle.Bold);
			UIFactory.Place(locationLabel.rectTransform, Vector2.zero, Vector2.zero, new Vector2(34, 118), new Vector2(760, 172));
			locationLabel.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);

			locationRule = UIFactory.Image(root, UIFactory.Accent, "LocationRule");
			locationRule.rectTransform.pivot = new Vector2(0f, 0.5f);
			UIFactory.Place(locationRule.rectTransform, Vector2.zero, Vector2.zero, new Vector2(36, 110), new Vector2(236, 113));

			SetLocationAlpha(0f);
		}

		private void UpdateLocation()
		{
			var position = target.Transform.position;
			var here = Location.At(position);

			// Stay put until she's clearly left, unless she's stepped into somewhere smaller within it
			if (location != null && location.Contains(position, 1.2f) && (here == null || here.Radius >= location.Radius))
				here = location;

			if (here == location)
				pendingLocation = null;
			else if (here != pendingLocation)
			{
				pendingLocation = here;
				pendingSince = Time.unscaledTime;
			}
			else if (Time.unscaledTime - pendingSince >= LocationDwell)
			{
				location = here;
				pendingLocation = null;

				// Wandering out into the open and back again isn't a new arrival
				if (location != null && location != announced)
				{
					announced = location;
					announcedAt = Time.unscaledTime;
					locationLabel.text = location.DisplayName;
				}
			}

			var age = Time.unscaledTime - announcedAt;
			var alpha = age < LocationFadeIn ? age / LocationFadeIn : 1f - Mathf.Clamp01((age - LocationFadeIn - LocationHold) / LocationFadeOut);
			SetLocationAlpha(Mathf.Clamp01(alpha));
		}

		private void SetLocationAlpha(float alpha)
		{
			locationLabel.color = new Color(UIFactory.Text.r, UIFactory.Text.g, UIFactory.Text.b, alpha);
			locationRule.color = new Color(UIFactory.Accent.r, UIFactory.Accent.g, UIFactory.Accent.b, alpha);
			locationRule.rectTransform.sizeDelta = new Vector2(200f * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, alpha * 1.5f)), 3f);
		}

		private static string Clock()
		{
			var dayCycle = ServiceLocator.Get<IDayCycle>();

			if (dayCycle == null)
				return "";

			// Shown in ten minute steps so the clock ticks calmly rather than racing
			var minutes = Mathf.FloorToInt(dayCycle.Hour * 6f) * 10;

			var weather = ServiceLocator.Get<IWeather>();

			var sky = weather?.Current switch
			{
				Data.Enums.WeatherKind.Rain => "  ·  Rain",
				Data.Enums.WeatherKind.Cloudy => "  ·  Cloudy",
				_ => ""
			};

			return $"Day {dayCycle.Day}  ·  {minutes / 60:00}:{minutes % 60:00}  ·  {dayCycle.PeriodName}{sky}";
		}

		private string HomeSummary()
		{
			var home = ServiceLocator.Get<IHomeService>();

			var witch = ServiceLocator.Get<IWitchProfile>();
			var owner = witch != null && witch.HasName ? $"{witch.Name}'s home" : "Home";

			return home != null ? $"{owner} level {home.Level}  ·  Comfort {home.Comfort}  ·  {roster.Residents.Count} companions" : "";
		}

		private void SetObjective(string text)
		{
			objective.text = text;
			objectivePanel.SetActive(!string.IsNullOrEmpty(text));
		}

		/// <summary>
		/// What the interact prompt says right now, for the playtest.
		/// </summary>
		public string PromptText => prompt.text;

		/// <summary>
		/// What the interact prompt is offering, for the playtest.
		/// </summary>
		public IInteractable Focus => focus;

		private void SetFocus(IInteractable interactable)
		{
			focus = interactable;

			UpdatePrompt();
		}

		// Redrawn every frame: what the interact key does can change without the focus changing (a moonpetal opening at dusk, a
		// recruit's gift now in the satchel), and something just gathered must never stay on screen
		private void UpdatePrompt()
		{
			if (focus is Object destroyed && destroyed == null || focus is { CanInteract: false })
				focus = null;

			var button = Gamepad ? "(X)" : "[R]";
			var text = focus != null ? $"<color=#{UIFactory.Hex(UIFactory.Accent)}>{button}</color> · {focus.Prompt}" : "";

			if (prompt.text == text)
				return;

			prompt.text = text;
			promptBacking.gameObject.SetActive(text.Length > 0);
			promptBacking.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(prompt.preferredWidth + 32, 140, 760), 56);
		}

		private bool Gamepad => controlScheme != null && controlScheme.UsingGamepad;

		private void RefreshPrompts()
		{
			help.text = Gamepad
				? "Left stick move · A jump · X interact · Y broom · D-pad ready spell 1/2 · RT cast\nView satchel · Right stick click spellbook · Start menu"
				: "WASD move · Q/E turn · Space jump · Shift sprint · R interact · F broom\n1-4 ready spell · Click cast · Tab satchel · B spellbook · J journal · Esc menu";

			SetFocus(focus);
		}

		private void Collected(ItemDefinition item, int amount)
		{
			Toast($"<color=#{UIFactory.Hex(item.Color)}>+{amount} {item.DisplayName}</color>  ({inventory.Count(item)})");
		}

		private void Toast(string message)
		{
			message = ServiceLocator.Get<IWitchProfile>()?.Personalise(message) ?? message;

			if (toasts.Count >= MaxToasts)
				RemoveToast(0);

			var back = UIFactory.Surface(toastList, UITheme.Surface.Plaque, UITheme.HudBacking, "Toast");
			UIFactory.Horizontal(back.gameObject, 0f, 10);
			back.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

			var text = UIFactory.Label(back.transform, message, 21, UIFactory.Text, TextAnchor.MiddleCenter);
			UIFactory.Layout(text.gameObject, preferredWidth: Mathf.Min(760, message.Length * 11 + 20));

			var group = back.gameObject.AddComponent<CanvasGroup>();
			group.alpha = 0;
			group.blocksRaycasts = false;
			toasts.Add((text, group, Time.unscaledTime));
		}

		private void RemoveToast(int index)
		{
			Destroy(toasts[index].text.transform.parent.gameObject);
			toasts.RemoveAt(index);
		}

		private void RefreshSlots()
		{
			for (var i = 0; i < slots.Count; i++)
			{
				var spell = spellBook.GetSlot(i);

				var readied = target?.Spells?.ActiveSpell == spell && spell != null;

				var slot = slots[i];
				slot.icon.sprite = spell != null ? spell.Icon : null;
				slot.icon.enabled = slot.icon.sprite != null;
				slot.fallback.text = spell == null ? "·" : slot.icon.enabled ? "" : spell.DisplayName;
				slot.ready.enabled = readied;
			}
		}

		private void Update()
		{
			var gameplay = inputModeService.Mode == InputMode.Gameplay;

			root.gameObject.SetActive(gameplay);

			for (var i = toasts.Count - 1; i >= 0; i--)
			{
				var age = Time.unscaledTime - toasts[i].born;

				if (age > ToastLifetime)
				{
					RemoveToast(i);
					continue;
				}

				toasts[i].group.alpha = Mathf.Min(Mathf.Clamp01(age / 0.15f), Mathf.Clamp01((ToastLifetime - age) * 2f));
			}

			if (target == null)
				return;

			status.text = target.Spells.Status;

			UpdateLocation();

			if (Time.frameCount % 15 == 0)
				UpdateQuest();

			crosshair.enabled = target.Spells.ActiveSpell != null && target.Spells.IsAiming;

			broomPanel.SetActive(target.Broom.IsMounted || target.Broom.Charge01 < 0.999f);
			broomFill.fillAmount = target.Broom.Charge01;
			broomFill.color = potionEffects.IsActive(PotionEffect.Skyward) ? UIFactory.Accent : UITheme.SkyMagic;

			potions.text = string.Join("\n", potionEffects.Active.Select(pair => $"{pair.Key}  {Mathf.CeilToInt(pair.Value)}s"));

			UpdatePrompt();

			homeInfo.text = $"{Clock()}\n<size=17><color=#{UIFactory.Hex(UIFactory.TextMuted)}>{HomeSummary()}</color></size>";

			if (Time.frameCount % 10 == 0)
				RefreshSlots();
		}
	}
}
