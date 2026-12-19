Shader "LightWars/UI/HolographicHud"
{
    Properties
    {
        [HDR] _MainColor ("Hologram Color", Color) = (0.15, 1.8, 2.2, 0.85)
        _ScanlineDensity ("Scanline Density", Float) = 180.0
        _ScanlineStrength ("Scanline Strength", Range(0, 0.6)) = 0.22
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "HolographicAdditive"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MainColor;
                float _ScanlineDensity;
                half _ScanlineStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float scan = 1.0 - _ScanlineStrength * (0.5 + 0.5 * sin(IN.uv.y * _ScanlineDensity + _Time.y * 8.0));
                return half4(_MainColor.rgb * scan, saturate(_MainColor.a * scan));
            }
            ENDHLSL
        }
    }
}
