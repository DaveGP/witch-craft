using DependencyInjection;
using Sky.Interfaces;
using UnityEngine;

namespace World
{
	// Stars to stand on: there and solid only at night.
	public class NightPath : MonoBehaviour
	{
		private IDayCycle dayCycle;

		private Renderer[] renderers;

		private Collider[] colliders;

		private Light[] lights;

		private bool shown = true;

		private void Start()
		{
			dayCycle = ServiceLocator.Get<IDayCycle>();
			renderers = GetComponentsInChildren<Renderer>();
			colliders = GetComponentsInChildren<Collider>();
			lights = GetComponentsInChildren<Light>();
		}

		private void Update()
		{
			var night = dayCycle != null && dayCycle.IsNight;

			if (night == shown)
				return;

			shown = night;

			foreach (var renderer in renderers)
				renderer.enabled = night;

			foreach (var collider in colliders)
				collider.enabled = night;

			foreach (var light in lights)
				light.enabled = night;
		}
	}
}
