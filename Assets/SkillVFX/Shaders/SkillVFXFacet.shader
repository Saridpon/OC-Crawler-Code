Shader "OC/Skill VFX Facet"
{
    Properties
    {
        [HDR] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Shadow ("Shadow side brightness", Range(0,1)) = 0.35
        _Glow ("Glow", Range(0,4)) = 0
        _Metal ("Metal highlight", Range(0,3)) = 0
        _Rim ("Edge light", Range(0,3)) = 0.4
        [Enum(Alpha,10,Additive,1)] _DstBlend ("Blend", Float) = 10
        [Enum(Off,0,On,1)] _ZWrite ("Solid (depth write)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "PreviewType"="Mesh" }
        Blend SrcAlpha [_DstBlend], One OneMinusSrcAlpha
        ZWrite [_ZWrite]
        Cull Back
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; half4 color : COLOR; };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Shadow, _Glow, _Metal, _Rim, _DstBlend, _ZWrite;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceViewDir(world);
                o.color = input.color * _BaseColor;
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                // A fixed key light keeps the facets readable on every battle map.
                float3 n = normalize(input.normalWS);
                float3 v = normalize(input.viewWS);
                float3 l = normalize(float3(-.45,.8,-.6));
                half lit = lerp(_Shadow,1,saturate(dot(n,l)*.6+.4));
                half spec = pow(saturate(dot(n,normalize(l+v))),18) * _Metal;
                half rim = pow(1-saturate(dot(n,v)),3) * _Rim;
                half3 c = input.color.rgb * (lit + _Glow + rim) + spec;
                return half4(c, input.color.a);
            }
            ENDHLSL
        }
    }
}
