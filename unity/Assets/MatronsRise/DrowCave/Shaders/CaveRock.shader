// Cave rock for URP: world-space (triplanar) rock textures so there are no stretched seams,
// rock strata banding, damp glossy patches, baked crevice darkening, and faint glowing lichen.
Shader "MatronsRise/CaveRock"
{
    Properties
    {
        _BaseMap ("Rock Albedo (A = wetness)", 2D) = "grey" {}
        _NormalMap ("Rock Normal", 2D) = "bump" {}
        _MaskMap ("Mask (R lichen, G variation, B height)", 2D) = "grey" {}
        _Tiling ("Tiling (per metre)", Float) = 0.18
        _MacroTiling ("Macro Tiling (per metre)", Float) = 0.031
        _NormalStrength ("Normal Strength", Range(0, 3)) = 1.3
        _Tint ("Tint", Color) = (0.42, 0.40, 0.46, 1)
        _StrataTint ("Strata Tint", Color) = (0.30, 0.26, 0.30, 1)
        _StrataScale ("Strata Bands (per metre)", Float) = 0.7
        _StrataAmount ("Strata Amount", Range(0, 1)) = 0.45
        _Smoothness ("Dry Smoothness", Range(0, 1)) = 0.18
        _WetSmoothness ("Wet Smoothness", Range(0, 1)) = 0.78
        _WetAmount ("Wetness", Range(0, 1)) = 0.35
        _WetDarken ("Wet Darkening", Range(0, 1)) = 0.45
        _CavityStrength ("Crevice Darkening", Range(0, 2)) = 1.0
        _LichenColor ("Lichen Glow Color", Color) = (0.25, 0.85, 0.95, 1)
        _LichenColor2 ("Lichen Glow Color 2", Color) = (0.62, 0.30, 1.0, 1)
        _LichenIntensity ("Lichen Glow", Range(0, 8)) = 1.6
        _LichenCoverage ("Lichen Coverage", Range(0, 1)) = 0.35
        _FloorFlatten ("Flat-floor Smoothing", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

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

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _NormalMap_ST;
                float4 _MaskMap_ST;
                float _Tiling, _MacroTiling, _NormalStrength;
                half4 _Tint, _StrataTint;
                float _StrataScale, _StrataAmount;
                half _Smoothness, _WetSmoothness, _WetAmount, _WetDarken, _CavityStrength;
                half4 _LichenColor, _LichenColor2;
                half _LichenIntensity, _LichenCoverage, _FloorFlatten;
            CBUFFER_END

            float _DrowGlobalsSet, _DrowLichenScale, _DrowPulseScale;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;     // r = crevice/AO (1 open, 0 deep), g = lichen mask, b = wet mask
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half4  color      : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // Triplanar sample of a texture at one scale.
            half4 TriSample(TEXTURE2D_PARAM(tex, smp), float3 pos, float3 w, float scale)
            {
                half4 x = SAMPLE_TEXTURE2D(tex, smp, pos.zy * scale);
                half4 y = SAMPLE_TEXTURE2D(tex, smp, pos.xz * scale);
                half4 z = SAMPLE_TEXTURE2D(tex, smp, pos.xy * scale);
                return x * w.x + y * w.y + z * w.z;
            }

            // Triplanar normal with whiteout blend (Ben Golus' method). Returns world normal.
            float3 TriNormal(float3 pos, float3 n, float3 w, float scale, float strength)
            {
                half3 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, pos.zy * scale), strength);
                half3 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, pos.xz * scale), strength);
                half3 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, pos.xy * scale), strength);
                tx = half3(tx.xy + n.zy, abs(tx.z) * n.x);
                ty = half3(ty.xy + n.xz, abs(ty.z) * n.y);
                tz = half3(tz.xy + n.xy, abs(tz.z) * n.z);
                return normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS);
                float3 pos = i.positionWS;

                float3 w = pow(abs(n), 6.0);
                w /= (w.x + w.y + w.z + 1e-5);

                half4 detail = TriSample(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), pos, w, _Tiling);
                half4 macro  = TriSample(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), pos + 31.7, w, _MacroTiling);
                half4 maskD  = TriSample(TEXTURE2D_ARGS(_MaskMap, sampler_MaskMap), pos, w, _Tiling);
                half4 maskM  = TriSample(TEXTURE2D_ARGS(_MaskMap, sampler_MaskMap), pos + 31.7, w, _MacroTiling);

                // Flat floor: calm the bumps down so buildings sit on a believable, walkable surface.
                float upness = saturate(n.y);
                float flatten = _FloorFlatten * smoothstep(0.92, 0.995, upness);
                float nStrength = _NormalStrength * (1.0 - 0.55 * flatten);

                float3 nW = TriNormal(pos, n, w, _Tiling, nStrength);
                float3 nW2 = TriNormal(pos + 13.1, n, w, _MacroTiling * 2.7, nStrength * 0.6);
                nW = normalize(nW + nW2 - n);

                // Sedimentary bands that wander with the macro texture.
                float band = sin((pos.y + maskM.g * 5.0) * _StrataScale * 6.2831);
                band = smoothstep(0.2, 1.0, band) * _StrataAmount;

                half3 albedo = detail.rgb * (0.45 + 0.55 * macro.rgb / max(dot(macro.rgb, half3(0.333, 0.333, 0.333)), 0.05) * (0.6 + 0.8 * maskM.g)) * _Tint.rgb * 2.0;
                albedo = lerp(albedo, albedo * _StrataTint.rgb * 2.0, band);

                half cavity = lerp(1.0, i.color.r, saturate(_CavityStrength));
                cavity *= cavity;

                // Wet patches: texture alpha, macro variation, the baked wet mask, and up-facing surfaces.
                half wet = saturate(detail.a * 1.2 - 0.25 + (maskM.g - 0.5) * 1.6 + i.color.b * 0.9 - 0.45);
                wet = saturate(wet + _WetAmount - 0.35) * saturate(_WetAmount * 2.0);
                albedo *= lerp(1.0, 1.0 - _WetDarken, wet);
                half smooth = lerp(_Smoothness * detail.a, _WetSmoothness, wet);

                // Bioluminescent lichen hiding in crevices.
                half lichenScale = _DrowGlobalsSet > 0.5 ? _DrowLichenScale : 1.0;
                half pulseScale = _DrowGlobalsSet > 0.5 ? _DrowPulseScale : 1.0;
                half lichenNoise = saturate((maskM.r - (1.0 - _LichenCoverage)) * 4.0) * saturate(maskD.r * 1.5);
                half lichen = saturate(i.color.g * 1.4) * lichenNoise * (1.0 - i.color.r * 0.6);
                half breathe = 0.65 + 0.35 * sin(_Time.y * 0.6 * pulseScale + pos.x * 0.21 + pos.z * 0.17);
                half3 lichenCol = lerp(_LichenColor.rgb, _LichenColor2.rgb, maskM.g);
                half3 emission = lichenCol * lichen * _LichenIntensity * breathe * lichenScale;

                InputData inputData = (InputData)0;
                inputData.positionWS = pos;
                inputData.normalWS = nW;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pos);
                inputData.shadowCoord = TransformWorldToShadowCoord(pos);
                inputData.fogCoord = i.fogFactor;
                inputData.bakedGI = SampleSH(nW);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                s.specular = half3(0, 0, 0);
                s.smoothness = smooth;
                s.normalTS = half3(0, 0, 1);
                s.occlusion = cavity;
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
