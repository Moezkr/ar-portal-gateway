// AR Portal world shader (Built-in RP, mobile friendly).
// - Stencil masked so the virtual world is only visible through the door (Comp 3 = Equal)
//   and becomes full 360 when the player is inside (Comp 6 = NotEqual). Comp 8 = Always (frame / props).
// - Balanced lighting (sun + hemisphere ambient driven by EnvironmentProfiles), real-time shadows,
//   normal maps, extra point/spot lights (ForwardAdd), procedural rock detail + top cover,
//   gentle foliage wind, distance fog, gradient sky with optional stars for the sky dome.
Shader "ARPortal/PortalStencilStandard"
{
    Properties
    {
        _Color ("Main Color", Color) = (1,1,1,1)
        _MainTex ("Base (RGB) Trans (A)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff (0=Opaque)", Range(0, 1)) = 0.0
        _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _HasBump ("Use Normal Map", Float) = 0
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        [Toggle] _Unlit ("Unlit (For Skybox)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Int) = 2

        _DetailStrength ("Procedural Detail Strength", Range(0, 1)) = 0
        _DetailScale ("Procedural Detail Scale", Float) = 0.35
        _TopColor ("Top Cover Color", Color) = (1,1,1,1)
        _TopAmount ("Top Cover Amount", Range(0, 1)) = 0
        _Wind ("Foliage Wind", Range(0, 1)) = 0

        _SkyMode ("Gradient Sky Mode", Float) = 0
        _SkyStars ("Sky Stars", Float) = 0
        _SkyZenith ("Sky Zenith", Color) = (0.20,0.45,0.85,1)
        _SkyHorizon ("Sky Horizon", Color) = (0.75,0.85,0.95,1)
        _SkyGround ("Sky Ground", Color) = (0.35,0.33,0.30,1)

        _FogAmount ("Fog Amount", Range(0, 1)) = 1

        [IntRange] _StencilRef ("Stencil Ref", Range(0, 255)) = 1
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comparison (3=Equal, 6=NotEqual, 8=Always)", Int) = 3
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_ST;
    fixed4 _Color;
    float _Cutoff;
    sampler2D _EmissionMap;
    float4 _EmissionMap_ST;
    fixed4 _EmissionColor;
    sampler2D _BumpMap;
    float _BumpScale;
    float _HasBump;
    float _Unlit;
    float _Smoothness;
    float _Metallic;

    float _DetailStrength;
    float _DetailScale;
    fixed4 _TopColor;
    float _TopAmount;
    float _Wind;

    float _SkyMode;
    float _SkyStars;
    fixed4 _SkyZenith;
    fixed4 _SkyHorizon;
    fixed4 _SkyGround;
    float _FogAmount;

    // Globals driven by EnvironmentProfiles.cs
    sampler2D _PortalNoiseTex;
    float4 _PortalAmbientSky;
    float4 _PortalAmbientGround;
    float4 _PortalFogColor;
    float4 _PortalFogParams;   // x = density, y = start distance, z = max fog
    float4 _PortalSunDir;      // xyz = direction TO the sun (world)
    float4 _PortalSunColor;    // rgb = sun glow color used for the sky disk
    float _PortalExposure;

    struct appdataPortal
    {
        float4 vertex : POSITION;
        float3 normal : NORMAL;
        float4 tangent : TANGENT;
        float2 uv : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    float3 WindWorldPos(float4 vertex)
    {
        float3 wp = mul(unity_ObjectToWorld, vertex).xyz;
        if (_Wind > 0.001)
        {
            float pivotY = unity_ObjectToWorld._m13;
            float h = saturate((wp.y - pivotY) * 0.6);
            float t = _Time.y * 1.7 + wp.x * 0.55 + wp.z * 0.43;
            float sway = (sin(t) * 0.65 + sin(t * 2.31 + 1.3) * 0.35) * _Wind * 0.045 * h * h;
            wp.x += sway;
            wp.z += sway * 0.6;
        }
        return wp;
    }

    float FogFactor(float3 worldPos)
    {
        float d = distance(worldPos, _WorldSpaceCameraPos);
        float dd = max(0.0, d - _PortalFogParams.y) * _PortalFogParams.x;
        float f = 1.0 - exp2(-dd * dd);
        return saturate(min(f, _PortalFogParams.z) * _FogAmount);
    }

    float3 ApplyFog(float3 col, float3 worldPos)
    {
        return lerp(col, _PortalFogColor.rgb, FogFactor(worldPos));
    }

    float SampleTriplanarNoise(float3 wp, float3 n, float scale)
    {
        float3 w = pow(abs(n), 4.0);
        w /= max(dot(w, 1.0), 1e-4);
        float a = tex2D(_PortalNoiseTex, wp.zy * scale).r;
        float b = tex2D(_PortalNoiseTex, wp.xz * scale).r;
        float c = tex2D(_PortalNoiseTex, wp.xy * scale).r;
        float coarse = tex2D(_PortalNoiseTex, wp.xz * scale * 0.21 + 0.37).g;
        return (a * w.x + b * w.y + c * w.z) * 0.7 + coarse * 0.3;
    }

    // Albedo with alpha test + procedural detail + top cover
    fixed4 SurfaceAlbedo(float2 uv, float3 worldPos, float3 n)
    {
        fixed4 tex = tex2D(_MainTex, uv);
        fixed4 col = tex * _Color;
        if (_Cutoff > 0.01)
        {
            clip(tex.a * max(_Color.a, 0.5) - _Cutoff);
        }
        if (_DetailStrength > 0.001)
        {
            float nz = SampleTriplanarNoise(worldPos, n, _DetailScale);
            col.rgb *= lerp(1.0, lerp(0.62, 1.22, nz), _DetailStrength);
            col.rgb *= lerp(1.0, 0.86 + 0.14 * saturate(n.y + 0.4), _DetailStrength);
        }
        if (_TopAmount > 0.001)
        {
            float nz2 = tex2D(_PortalNoiseTex, worldPos.xz * 0.45).b;
            float topMask = saturate((n.y - (0.92 - _TopAmount * 0.75) + (nz2 - 0.5) * 0.35) * 5.0);
            col.rgb = lerp(col.rgb, _TopColor.rgb * lerp(0.88, 1.08, nz2), topMask);
        }
        return col;
    }

    float3 SurfaceNormal(float2 uv, float3 worldNormal, float3 worldTangent, float3 worldBinormal, fixed facing)
    {
        float3 n = normalize(worldNormal);
        if (_HasBump > 0.5)
        {
            float3 tn = UnpackNormal(tex2D(_BumpMap, uv));
            tn.xy *= _BumpScale;
            n = normalize(tn.x * worldTangent + tn.y * worldBinormal + tn.z * n);
        }
        return n * ((facing > 0) ? 1.0 : -1.0);
    }
    ENDCG

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }
            Cull [_Cull]

            Stencil
            {
                Ref [_StencilRef]
                Comp [_StencilComp]
                Pass Keep
            }

            CGPROGRAM
            #pragma vertex vertPortal
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodynlightmap nodirlightmap novertexlight noshadowmask
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float2 uvEm : TEXCOORD3;
                float3 worldTangent : TEXCOORD5;
                float3 worldBinormal : TEXCOORD6;
                UNITY_LIGHTING_COORDS(4, 7)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vertPortal(appdataPortal v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 wp = WindWorldPos(v.vertex);
                v.vertex = mul(unity_WorldToObject, float4(wp, 1.0));
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uvEm = TRANSFORM_TEX(v.uv, _EmissionMap);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                o.worldBinormal = cross(o.worldNormal, o.worldTangent) * (v.tangent.w * unity_WorldTransformParams.w);
                o.worldPos = wp;
                UNITY_TRANSFER_LIGHTING(o, v.uv);
                return o;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                // ---------- Gradient sky dome (+ optional stars) ----------
                if (_SkyMode > 0.5)
                {
                    float3 dir = normalize(i.worldPos - _WorldSpaceCameraPos);
                    float up = dir.y;
                    float3 sky = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, pow(saturate(up), 0.55));
                    sky = lerp(sky, _SkyGround.rgb, saturate(-up * 4.0));
                    float sunDot = saturate(dot(dir, normalize(_PortalSunDir.xyz)));
                    sky += _PortalSunColor.rgb * (pow(sunDot, 900.0) * 3.0 + pow(sunDot, 24.0) * 0.30 + pow(sunDot, 4.0) * 0.08);
                    if (_SkyStars > 0.5)
                    {
                        float3 cell = floor(dir * 260.0);
                        float h = Hash31(cell);
                        float star = step(0.9965, h) * (0.4 + 0.6 * Hash31(cell + 7.1));
                        float twinkle = 0.75 + 0.25 * sin(_Time.y * (1.5 + h * 4.0) + h * 40.0);
                        sky += star * twinkle * saturate(up * 3.0 + 1.0);
                        float neb = tex2D(_PortalNoiseTex, dir.xz * 0.8 + dir.y * 0.3).g;
                        sky += float3(0.25, 0.12, 0.45) * pow(neb, 3.0) * 0.35;
                    }
                    float haze = 1.0 - saturate(abs(up) * 6.0);
                    sky = lerp(sky, _PortalFogColor.rgb, haze * 0.35 * _FogAmount);
                    return fixed4(sky, 1.0);
                }

                float3 n = SurfaceNormal(i.uv, i.worldNormal, i.worldTangent, i.worldBinormal, facing);
                fixed4 col = SurfaceAlbedo(i.uv, i.worldPos, n);

                if (_Unlit > 0.5)
                {
                    return fixed4(ApplyFog(col.rgb, i.worldPos), 1.0);
                }

                // ---------- Lighting ----------
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float ndotl = dot(n, L);
                float diff = saturate(ndotl);
                if (_Cutoff > 0.01)
                {
                    diff = saturate(ndotl * 0.6 + 0.4); // foliage wrap lighting
                }
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float shadow = lerp(0.35, 1.0, atten);

                float3 ambient = lerp(_PortalAmbientGround.rgb, _PortalAmbientSky.rgb, n.y * 0.5 + 0.5);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 H = normalize(L + V);
                float specPow = exp2(_Smoothness * 9.0 + 1.0);
                float spec = pow(saturate(dot(n, H)), specPow) * _Smoothness * 0.18 * diff * shadow;
                float rim = pow(1.0 - saturate(dot(n, V)), 4.0) * 0.12;

                float3 lit = col.rgb * (_LightColor0.rgb * diff * shadow + ambient + ambient * rim) + _LightColor0.rgb * spec;
                fixed3 emission = tex2D(_EmissionMap, i.uvEm).rgb * _EmissionColor.rgb;
                lit += emission;
                lit *= (_PortalExposure > 0.001) ? _PortalExposure : 1.0;

                // soft highlight roll-off so bright albedo never clips to flat white
                lit = lit / (1.0 + max(0.0, max(lit.r, max(lit.g, lit.b)) - 0.85) * 0.9);

                return fixed4(ApplyFog(lit, i.worldPos), 1.0);
            }
            ENDCG
        }

        // Extra real-time point / spot lights (lamps, neon, sci-fi panels)
        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode" = "ForwardAdd" }
            Blend One One
            ZWrite Off
            Cull [_Cull]

            Stencil
            {
                Ref [_StencilRef]
                Comp [_StencilComp]
                Pass Keep
            }

            CGPROGRAM
            #pragma vertex vertPortal
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float2 uvEm : TEXCOORD3;
                float3 worldTangent : TEXCOORD5;
                float3 worldBinormal : TEXCOORD6;
                UNITY_LIGHTING_COORDS(4, 7)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vertPortal(appdataPortal v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 wp = WindWorldPos(v.vertex);
                v.vertex = mul(unity_WorldToObject, float4(wp, 1.0));
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uvEm = TRANSFORM_TEX(v.uv, _EmissionMap);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                o.worldBinormal = cross(o.worldNormal, o.worldTangent) * (v.tangent.w * unity_WorldTransformParams.w);
                o.worldPos = wp;
                UNITY_TRANSFER_LIGHTING(o, v.uv);
                return o;
            }

            fixed4 fragAdd(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                if (_SkyMode > 0.5 || _Unlit > 0.5) return fixed4(0, 0, 0, 0);
                float3 n = SurfaceNormal(i.uv, i.worldNormal, i.worldTangent, i.worldBinormal, facing);
                fixed4 col = SurfaceAlbedo(i.uv, i.worldPos, n);
                float3 L = normalize(UnityWorldSpaceLightDir(i.worldPos));
                float diff = saturate(dot(n, L));
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(n, H)), exp2(_Smoothness * 9.0 + 1.0)) * _Smoothness * 0.25;
                float3 lit = (col.rgb * diff + spec * diff) * _LightColor0.rgb * atten;
                lit *= (_PortalExposure > 0.001) ? _PortalExposure : 1.0;
                lit *= 1.0 - FogFactor(i.worldPos);
                return fixed4(lit, 0);
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma target 3.0

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fShadow vertShadow(appdata_base v)
            {
                v2fShadow o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                if (_SkyMode > 0.5 || _Unlit > 0.5) discard;
                if (_Cutoff > 0.01)
                {
                    fixed a = tex2D(_MainTex, i.uv).a * max(_Color.a, 0.5);
                    clip(a - _Cutoff);
                }
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    FallBack Off
}
