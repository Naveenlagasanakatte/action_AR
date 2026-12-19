Shader "LightWars/Combat/ExplosionLayer"
{
    Properties
    {
        [HDR] _Color ("Explosion HDR Color", Color) = (3.0, 1.2, 0.25, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.85
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+5" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../ARDepthOcclusion.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Alpha;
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
                float mask = smoothstep(1.0, 0.0, d);
                return half4(_Color.rgb * mask * _Alpha * occ, mask * _Alpha * occ);
            }
            ENDHLSL
        }
    }
}
