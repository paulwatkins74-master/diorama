// Bioluminescent fungus for URP.
// Animated entirely on the GPU: the glow breathes in slow waves that climb the stem into the cap,
// and the whole mushroom sways gently. Each mushroom gets its own timing from its world position.
// Mesh vertex colours: r = glow mask, g = sway weight (0 at the root), b = per-part random, a = cap (1) vs stem (0).
Shader "MatronsRise/GlowFungus"
{
    Properties
    {
        _DetailMap ("Surface Detail (mottling)", 2D) = "white" {}
        _StemColor ("Stem Color", Color) = (0.20, 0.17, 0.24, 1)
        _CapColor ("Cap Color", Color) = (0.24, 0.12, 0.38, 1)
        [HDR] _GlowColor ("Glow Color", Color) = (0.30, 0.80, 1.0, 1)
        [HDR] _GlowColor2 ("Glow Color 2", Color) = (0.75, 0.35, 1.0, 1)
        _GlowIntensity ("Glow Intensity", Range(0, 30)) = 6
        _RimGlow ("Cap Rim Glow", Range(0, 4)) = 0.9
        _CapTranslucency ("Cap Inner Glow", Range(0, 2)) = 0.35
        _PulseSpeed ("Pulse Speed", Float) = 0.9
        _PulseMin ("Pulse Minimum", Range(0, 1)) = 0.35
        _WaveFrequency ("Glow Wave Up Stem (per metre)", Float) = 1.4
        _Desync ("Spot Desync", Range(0, 1)) = 0.35
        _SwayAmount ("Sway Amount (metres)", Float) = 0.05
        _SwaySpeed ("Sway Speed", Float) = 0.55
        _Smoothness ("Cap Smoothness", Range(0, 1)) = 0.62
        _StemSmoothness ("Stem Smoothness", Range(0, 1)) = 0.32
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _DetailMap_ST;
                half4 _StemColor, _CapColor, _GlowColor, _GlowColor2;
                half _GlowIntensity, _RimGlow, _CapTranslucency;
                float _PulseSpeed, _PulseMin, _WaveFrequency, _Desync;
                float _SwayAmount, _SwaySpeed;
                half _Smoothness, _StemSmoothness;
            CBUFFER_END

            float _DrowGlobalsSet, _DrowGlowScale, _DrowPulseScale, _DrowSwayScale;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half4  color      : TEXCOORD3;
                float  heightOS   : TEXCOORD4;
                float  phase      : TEXCOORD5;
                half   fogFactor  : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Must match CaveNoise.PhaseFromPosition in C#.
            float PhaseFromPosition(float3 p)
            {
                return frac(p.x * 0.1731 + p.z * 0.2937) * 6.2831853;
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 root = TransformObjectToWorld(float3(0, 0, 0));
                float phase = PhaseFromPosition(root);
                float swayScale = _DrowGlobalsSet > 0.5 ? _DrowSwayScale : 1.0;

                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y * _SwaySpeed;
                float g = v.color.g * v.color.g;
                float3 sway = float3(
                    sin(t + phase) + 0.35 * sin(t * 2.7 + phase * 3.1 + v.color.b * 4.0),
                    0,
                    sin(t * 0.83 + phase * 1.7 + 1.3) + 0.35 * sin(t * 2.3 + phase * 2.3 + v.color.b * 5.0));
                posWS += sway * _SwayAmount * swayScale * g;

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv * _DetailMap_ST.xy + _DetailMap_ST.zw;
                o.color = v.color;
                o.heightOS = v.positionOS.y;
                o.phase = phase;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(face, true, false) ? n : -n;
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);

                half4 d = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv);
                half cap = i.color.a;
                half3 albedo = lerp(_StemColor.rgb, _CapColor.rgb, cap) * (0.55 + 0.9 * d.rgb);

                float glowScale = _DrowGlobalsSet > 0.5 ? _DrowGlowScale : 1.0;
                float pulseScale = _DrowGlobalsSet > 0.5 ? _DrowPulseScale : 1.0;

                float wave = sin(_Time.y * _PulseSpeed * pulseScale + i.phase
                                 - i.heightOS * _WaveFrequency
                                 + i.color.b * 6.2831 * _Desync);
                float pulse = lerp(_PulseMin, 1.0, smoothstep(-0.9, 0.9, wave));

                half3 glowCol = lerp(_GlowColor.rgb, _GlowColor2.rgb, saturate(i.color.b * 1.3 - 0.15));
                half spots = i.color.r * (0.7 + 0.6 * d.a);
                half rim = pow(1.0 - saturate(dot(n, V)), 3.0) * cap * _RimGlow;
                half inner = cap * _CapTranslucency * (0.6 + 0.4 * d.r);

                half3 emission = glowCol * (spots * _GlowIntensity + rim + inner) * pulse * glowScale;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = V;
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = i.fogFactor;
                inputData.bakedGI = SampleSH(n);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                s.specular = half3(0, 0, 0);
                s.smoothness = lerp(_StemSmoothness, _Smoothness, cap) * (0.7 + 0.3 * d.g);
                s.normalTS = half3(0, 0, 1);
                s.occlusion = lerp(0.55, 1.0, saturate(i.color.g * 2.0 + cap));
                s.emission = emission;
                s.alpha = 1;

                half4 color = UniversalFragmentPBR(inputData, s);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
    }

    FallBack "Universal Render Pipeline/Lit"
}
