Shader "Hidden/MariSole/Bonding Blueprint Ink"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _BlueprintMvp;
            float4 _BlueprintTint;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; half light : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = mul(_BlueprintMvp, float4(input.positionOS, 1));
                float3 normal = normalize(TransformObjectToWorldNormal(input.normalOS));
                output.light = 0.66h + 0.34h * abs(dot(normal, normalize(float3(-0.38, 0.8, 0.45))));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(_BlueprintTint.rgb * input.light, 1);
            }
            ENDHLSL
        }
    }
}
