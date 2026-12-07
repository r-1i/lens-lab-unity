Shader "LensLab/Ray Traced Glass"
{
    Properties
    {
        _LensImage ("Lens Image", 2D) = "black" {}
        _LensRect ("Lens XZ Bounds", Vector) = (0, 0, 1, 1)
        _LensHeight ("Optical Plane Height", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_LensImage);
            SAMPLER(sampler_LensImage);
            CBUFFER_START(UnityPerMaterial)
                float4 _LensRect;
                float _LensHeight;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 towardCamera = GetWorldSpaceNormalizeViewDir(input.positionWS);
                clip(towardCamera.y - 0.0001);
                float t = (_LensHeight - input.positionWS.y) / towardCamera.y;
                float2 pointOnLens = input.positionWS.xz + towardCamera.xz * t;
                float2 uv = (pointOnLens - _LensRect.xy) / _LensRect.zw;
                clip(min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)));
                return SAMPLE_TEXTURE2D(_LensImage, sampler_LensImage, uv);
            }
            ENDHLSL
        }
    }
}
