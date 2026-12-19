Shader "LightWars/Combat/ImpactDecal"
{
    Properties
    {
        [HDR] _DecalColor ("Glow Scorch Color", Color) = (1.5, 0.45, 0.1, 1)
        _Fade ("Fade", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-5" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../ARDepthOcclusion.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DecalColor;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 screenPos : TEXCOORD1; float eyeDepth : TEXCOORD2; };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.eyeDepth = -posInputs.positionVS.z;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;
                float occ = LightWarsGetOcclusionVisibility(screenUV, IN.eyeDepth);
                float d = length(IN.uv * 2.0 - 1.0);
                float ring = smoothstep(1.0, 0.3, d);
                return half4(_DecalColor.rgb * (1.0 - d * 0.6), ring * _Fade * occ);
            }
            ENDHLSL
        }
    }
}
