// Az elővarázsolt tárgyak: tömör, csúcsszínes, egyszerű fénnyel. _Glow: magától világít.
Shader "Lumi/Targy"
{
    Properties { _Glow ("Világít", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Glow;
            CBUFFER_END
            struct A { float4 p : POSITION; float3 n : NORMAL; float4 c : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float4 c : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.p.xyz);
                o.p = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.c = i.c;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 view = normalize(GetWorldSpaceViewDir(i.ws));
                float3 n = normalize(i.n);
                if (dot(n, view) < 0) n = -n;
                float3 sun = normalize(float3(-0.3, 0.9, 0.4));
                float light = 0.55 + 0.45 * saturate(dot(n, sun) * 0.5 + 0.5);
                float rim = pow(1 - saturate(dot(n, view)), 3);
                float spec = pow(saturate(dot(reflect(-view, n), sun)), 30);
                float3 c = i.c.rgb * light + float3(0.25, 0.75, 1) * rim * 0.18 + spec * 0.18;
                float pulse = 0.85 + 0.15 * sin(_Time.y * 3);
                c = lerp(c, i.c.rgb * (1.1 + 0.5 * rim) * pulse + 0.12, _Glow);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
