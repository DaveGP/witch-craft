using Companions.Interfaces;
using DependencyInjection;
using Events.Interfaces;
using UnityEngine;
using Utilities;

namespace World
{
	// Something only a Gust will shift, like a sulking thundercloud. It drifts where it's blown; blown far enough, it's
	// gone for good and the goal is met.
	[RequireComponent(typeof(Rigidbody))]
	public class GustGoal : MonoBehaviour
	{
		[SerializeField] private string goal;

		[SerializeField] private float clearDistance = 4f;

		[SerializeField] private string clearedMessage;

		private IQuestLog quests;

		private Vector3 origin;

		public string Goal => goal;

		private void Start()
		{
			quests = ServiceLocator.Get<IQuestLog>();
			origin = transform.position;
		}

		private void Update()
		{
			if (quests.HasGoal(goal))
			{
				gameObject.SetActive(false);
				return;
			}

			if (Vector3.Distance(transform.position, origin) < clearDistance)
				return;

			quests.MarkGoal(goal);

			FxUtility.Burst(transform.position, new Color(0.75f, 0.8f, 0.9f), 40, 4f, 0.25f);

			ServiceLocator.Get<IEventBusSender>()?.Notify(clearedMessage);
		}
	}
}
