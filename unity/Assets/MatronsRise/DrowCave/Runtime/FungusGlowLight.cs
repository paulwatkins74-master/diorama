using UnityEngine;

namespace MatronsRise.DrowCave
{
    /// <summary>
    /// Makes a point light breathe in time with the glowing fungus it sits under.
    /// The phase is taken from the fungus root position, the same way the GlowFungus shader does it,
    /// so the light and the cap brighten together.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Light))]
    public class FungusGlowLight : MonoBehaviour
    {
        [Tooltip("The mushroom this light belongs to. Its position sets the pulse timing.")]
        public Transform fungusRoot;
        [Tooltip("Brightest intensity of the light.")]
        public float peakIntensity = 8f;
        [Range(0f, 1f)] public float pulseMin = 0.45f;
        public float pulseSpeed = 0.9f;
        [Tooltip("Small random flicker on top of the slow pulse.")]
        [Range(0f, 0.3f)] public float flicker = 0.06f;

        Light _light;

        void OnEnable() { _light = GetComponent<Light>(); }

        void Update()
        {
            if (_light == null) return;
            float t = CaveTime.Now;
            Vector3 root = fungusRoot ? fungusRoot.position : transform.position;
            float phase = CaveNoise.PhaseFromPosition(root);
            float wave = Mathf.Sin(t * pulseSpeed * CaveAmbience.PulseSpeedScale + phase);
            float k = Mathf.Lerp(pulseMin, 1f, Mathf.SmoothStep(0f, 1f, wave * 0.5f + 0.5f));
            float f = 1f + (Mathf.PerlinNoise(t * 3.1f, phase) - 0.5f) * 2f * flicker;
            _light.intensity = peakIntensity * k * f * CaveAmbience.GlowScale;
        }
    }

    /// <summary>Shared clock so lights match the shader's _Time in edit mode and play mode.</summary>
    public static class CaveTime
    {
        public static float Now
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) return (float)UnityEditor.EditorApplication.timeSinceStartup;
#endif
                return Time.timeSinceLevelLoad;
            }
        }
    }
}
