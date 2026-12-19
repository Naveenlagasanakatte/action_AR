Shader "LightWars/Enemies/DronePBRInstanced"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.35, 0.38, 0.42, 1)
        _Metallic ("Metallic", Range(0, 1)) = 0.75
        _Roughness ("Roughness", Range(0.05, 1)) = 0.32
        _AOStrength ("Baked AO Strength", Range(0, 1)) = 0.6
        [HDR] _EmissionColor ("Status Emission", Color) = (0.1, 1.4, 3.0, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../ARDepthOcclusion.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Metallic;
                half _Roughness;
                half _AOStrength;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float eyeDepth : TEXCOORD2;
                float localY : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                OUT.eyeDepth = -posInputs.positionVS.z;
                OUT.localY = IN.positionOS.y;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;
                LightWarsApplyAROcclusionClip(screenUV, IN.eyeDepth);

                Light mainLight = GetMainLight();
                half3 N = normalize(IN.normalWS);
                half ndotl = saturate(dot(N, mainLight.direction));
                half ao = lerp(1.0, saturate(IN.localY + 0.6), _AOStrength);
                half3 diffuse = _BaseColor.rgb * (1.0 - _Metallic * 0.5) * (ndotl * mainLight.color + half3(0.18, 0.19, 0.21)) * ao;
                half3 col = diffuse + _EmissionColor.rgb * 0.35;
                col = LightWarsApplyCameraGrain(col, screenUV, _Time.y);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
