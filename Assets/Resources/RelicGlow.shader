Shader "OC/Relic Glow"
{
    Properties { _Glow ("Light",Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Glow;
            CBUFFER_END
            float4 vert(float3 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            half4 frag() : SV_Target { return _Glow; }
            ENDHLSL
        }
    }
}
