// MASAR rain streaks (M4-1). Drawn on the particle system's stretched billboards: a thin, soft
// vertical line whose ends fade out, tinted by the particle colour, faded by the scene fog.
// Procedural, so no texture is needed.
Shader "Masar/Rain"
{
    Properties
    {
        _Color ("Tint", Color) = (0.72, 0.76, 0.82, 0.3)
        _AlongU ("Streak along u (stretched billboards)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _AlongU;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Unity stretches billboards along the texture's u axis; uv.x below is across the streak, uv.y along it
                float2 uv = _AlongU > 0.5 ? i.uv.yx : i.uv;
                float across = 1.0 - abs(uv.x * 2.0 - 1.0);
                float along = smoothstep(0.0, 0.25, uv.y) * smoothstep(1.0, 0.6, uv.y);
                half a = i.color.a * across * across * along;
                half3 c = MixFog(i.color.rgb, i.fog);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
