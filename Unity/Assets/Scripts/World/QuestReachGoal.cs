using Character.Interfaces;
using Companions.Interfaces;
using DependencyInjection;
using Events.Interfaces;
using UnityEngine;

namespace World
{
	// Somewhere a quest wants the witch to set foot, reached by the spell it asks for. Landing here marks the goal, and
	// what it lights stays lit on later visits.
	public class QuestReachGoal : MonoBehaviour
	{
		[SerializeField] private string goal;

		[SerializeField] private float radius = 2.5f;

		[SerializeField] private float heightTolerance = 1f;

		[SerializeField] private string reachedMessage;

		[SerializeField] private GameObject lit;

		private IQuestLog quests;

		private IEventBusSender eventBus;

		private IObserverTarget witch;

		public string Goal => goal;

		private void Awake()
		{
			eventBus = ServiceLocator.Get<IEventBusSender>();
			eventBus.ActiveTargetChanged += SetWitch;
		}

		private void Start()
		{
			quests = ServiceLocator.Get<IQuestLog>();
		}

		private void OnDestroy()
		{
			eventBus.ActiveTargetChanged -= SetWitch;
		}

		private void SetWitch(IObserverTarget target) => witch = target;

		private void Update()
		{
			if (quests == null)
				return;

			if (lit != null && lit.activeSelf != quests.HasGoal(goal))
				lit.SetActive(quests.HasGoal(goal));

			if (witch == null || quests.HasGoal(goal) || !witch.Movement.IsGrounded)
				return;

			var offset = witch.Transform.position - transform.position;

			if (Mathf.Abs(offset.y) > heightTolerance || new Vector2(offset.x, offset.z).magnitude > radius)
				return;

			quests.MarkGoal(goal);
			eventBus.Notify(reachedMessage);
		}
	}
}
