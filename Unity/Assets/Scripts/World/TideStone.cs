using UnityEngine;

namespace World
{
	// A stepping stone the tide takes: once its top slips under the surface it stops bearing weight, until it comes up
	// again. A MovingPlatform does the rising and sinking.
	[RequireComponent(typeof(MovingPlatform))]
	public class TideStone : MonoBehaviour
	{
		[SerializeField] private float surface = -0.6f;

		private Collider[] colliders;

		public bool IsAfloat => transform.position.y > surface;

		private void Awake()
		{
			colliders = GetComponentsInChildren<Collider>();
		}

		private void FixedUpdate()
		{
			foreach (var collider in colliders)
				collider.enabled = IsAfloat;
		}
	}
}
