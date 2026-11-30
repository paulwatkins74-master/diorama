using UnityEngine;

namespace MatronsRise.DrowCave
{
    /// <summary>
    /// One dial for the whole cave: how bright the fungus glows, how fast it breathes,
    /// and how much it sways. Drives the GlowFungus and CaveRock shaders through global values
    /// and is read by every FungusGlowLight.
    /// </summary>
    [ExecuteAlways]
    public class CaveAmbience : MonoBehaviour
    {
        [Range(0f, 3f)] public float glowBrightness = 1f;
        [Range(0f, 3f)] public float pulseSpeed = 1f;
        [Range(0f, 3f)] public float swayStrength = 1f;
        [Range(0f, 3f)] public float lichenBrightness = 1f;

        public static float GlowScale = 1f;
        public static float PulseSpeedScale = 1f;

        static readonly int IdSet = Shader.PropertyToID("_DrowGlobalsSet");
        static readonly int IdGlow = Shader.PropertyToID("_DrowGlowScale");
        static readonly int IdPulse = Shader.PropertyToID("_DrowPulseScale");
        static readonly int IdSway = Shader.PropertyToID("_DrowSwayScale");
        static readonly int IdLichen = Shader.PropertyToID("_DrowLichenScale");

        void OnEnable() => Push();
        void OnValidate() => Push();
        void Update() => Push();

        void OnDisable()
        {
            Shader.SetGlobalFloat(IdSet, 0f);
            GlowScale = 1f;
            PulseSpeedScale = 1f;
        }

        void Push()
        {
            GlowScale = glowBrightness;
            PulseSpeedScale = pulseSpeed;
            Shader.SetGlobalFloat(IdSet, 1f);
            Shader.SetGlobalFloat(IdGlow, glowBrightness);
            Shader.SetGlobalFloat(IdPulse, pulseSpeed);
            Shader.SetGlobalFloat(IdSway, swayStrength);
            Shader.SetGlobalFloat(IdLichen, lichenBrightness);
        }
    }
}
