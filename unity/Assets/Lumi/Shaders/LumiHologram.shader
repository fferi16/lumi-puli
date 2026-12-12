// A figura felülete. _Hologram = 1: kék, csíkos, vibráló hologram; 0: valódi színek.
// A csúcsszín rgb-je a végleges szín, az alfája zsinóronként véletlen fázis.
// UV: u = mennyire lenghet ki (a zsinór vége 1), v = 0 matt, 0,5 fényes (szem, orr), 1 világít (csillag, fénypont).
// _Sway: a bunda lemaradása a testhez képest (világban, méter), w = csavarodás a függőleges tengely körül.
Shader "Lumi/Hologram"
{
    Properties
    {
        _Hologram ("Hologram", Range(0,1)) = 1
        _Solid ("Sötét arcelem (szem, száj)", Range(0,1)) = 0
        _HoloColor ("Hologram színe", Color) = (0.25, 0.75, 1, 1)
        _Opacity ("Alap átlátszatlanság", Range(0,1)) = 0.42
        _Lines ("Csíkok méterenként", Float) = 140
        _Glitch ("Vibrálás ereje", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _HoloColor;
        float _Hologram, _Solid, _Opacity, _Lines, _Glitch;
        CBUFFER_END
        float4 _Sway, _SwayCenter, _FurFlare;      // _FurFlare: a test közepe, w = mennyire repülnek kifelé a zsinórok
        float4x4 _FurRest, _FurTilt;        // a zsinór tőtől mért eltolása a világban állva; a test elfordulása ehhez képest

        struct A
        {
            float4 pos : POSITION; float3 n : NORMAL; float4 col : COLOR; float2 uv : TEXCOORD0; float2 off1 : TEXCOORD1; float2 off2 : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct V
        {
            float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float4 col : COLOR; float2 uv : TEXCOORD2;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float hash(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
        float lum0(float3 c) { return dot(c, float3(0.3, 0.6, 0.1)); }

        V vert(A i)
        {
            V o;
            UNITY_SETUP_INSTANCE_ID(i);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.ws = TransformObjectToWorld(i.pos.xyz);
            // a zsinórok vége lemarad a mozgástól, forduláskor csavarodik, állva finoman ring
            // bárhogy fordul a teste (szaltó, billegés), a zsinórok a tövüktől lefelé lógnak
            float3 offW = mul((float3x3)_FurRest, float3(-i.off1.x, i.off1.y, i.off2.x));
            o.ws += (offW - mul((float3x3)_FurTilt, offW)) * saturate(i.uv.x * 2.5);
            float3 away = o.ws - _FurFlare.xyz;
            o.ws += away / max(length(away), 0.05) * _FurFlare.w * i.uv.x;
            float w = i.uv.x * i.uv.x;
            float ph = i.col.a * 6.28318;
            float3 rel = o.ws - _SwayCenter.xyz;
            float3 d = _Sway.xyz * (0.75 + 0.5 * i.col.a) + float3(-rel.z, 0, rel.x) * _Sway.w;
            d.xz += 0.0035 * float2(sin(_Time.y * 1.7 + ph), cos(_Time.y * 1.3 + ph * 1.7));
            o.ws += d * w;
            o.ws.y += length(d.xz) * w * 0.3;          // kilengve a vége meg is emelkedik
            o.uv = i.uv;
            // ritka, rövid vízszintes elcsúszás egy-egy sávban
            float tick = floor(_Time.y * 14);
            float on = step(0.93, hash(tick));
            float band = step(0.7, hash(floor(o.ws.y * 25) + tick));
            o.ws.x += on * band * (hash(tick + 3) - 0.5) * 0.02 * _Glitch * _Hologram;
            o.cs = TransformWorldToHClip(o.ws);
            o.n = TransformObjectToWorldNormal(i.n);
            o.col = i.col;
            return o;
        }
        ENDHLSL

        // mélység-előírás: a hologramon át ne látszódjon Lumi saját hátsó fele
        Pass
        {
            Name "DepthFirst"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "Color"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n);
                float3 view = normalize(GetWorldSpaceViewDir(i.ws));
                float rim = pow(1 - saturate(dot(n, view)), 2.2);
                float light = 0.62 + 0.38 * saturate(dot(n, normalize(float3(-0.3, 0.9, 0.4))) * 0.5 + 0.5);
                float gloss = step(0.25, i.uv.y) * step(i.uv.y, 0.75), glow = step(0.75, i.uv.y);
                // a fekete bundán a peremfény rajzolja ki a zsinórokat
                float sheen = pow(saturate(dot(n, normalize(view + float3(-0.3, 0.9, 0.4)))), 14);
                float3 plush = i.col.rgb * (light + rim * 0.5) + (rim * float3(0.05, 0.055, 0.075) + sheen * 0.09) * (1 - gloss);

                float stripes = 0.5 + 0.5 * sin((i.ws.y - _Time.y * 0.03) * _Lines * 6.28318);
                float sweep = pow(saturate(sin(i.ws.y * 5 - _Time.y * 1.7)), 24);
                float flick = 0.95 + 0.05 * sin(_Time.y * 31) * sin(_Time.y * 17);
                float face = step(i.uv.x, 0.001) * step(0.05, lum0(i.col.rgb));
                float lum = dot(i.col.rgb, float3(0.3, 0.6, 0.1));
                float3 holo = _HoloColor.rgb * (0.25 + lum * 0.75) * light
                            + _HoloColor.rgb * (rim * 0.9 + sweep * 0.35);
                holo += face * i.col.rgb * 0.28;   // világosabb arc, átütő orca
                float a = saturate(_Opacity + face * 0.18 + rim * 0.5 + sweep * 0.15);
                a *= (0.74 + 0.26 * stripes) * flick;

                float3 c = lerp(plush, holo, _Hologram);
                a = lerp(1, a, _Hologram);
                float spec = pow(saturate(dot(reflect(-view, n), normalize(float3(0.3, 0.8, 0.4)))), 40);
                float solid = max(_Solid, max(gloss, glow)) * (1 - _Hologram);     // hologramként a szeme és a medál is áttetsző
                holo += glow * _HoloColor.rgb * 0.6;
                c = lerp(c, i.col.rgb * (0.75 + 0.25 * light) + spec * 0.5 * gloss, solid);
                c = lerp(c, i.col.rgb * 1.25, glow);
                a = lerp(a, 0.97, solid);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
