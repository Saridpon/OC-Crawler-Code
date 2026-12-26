Shader "OC/Descent Lit Sprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Ambient ("Ambient", Range(0,1)) = 0.56
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            struct Attributes { COMMON_2D_INPUTS half4 color : COLOR; UNITY_SKINNED_VERTEX_INPUTS };
            struct Varyings { COMMON_2D_OUTPUTS half4 color : COLOR; float3 world : TEXCOORD3; };
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Ambient;
                float4 _Lamp[8];
                float4 _Energy[8];
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings o = CommonUnlitVertex(input);
                o.world = TransformObjectToWorld(input.positionOS);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                half4 c = CommonUnlitFragment(input, input.color);
                float3 lightSum = 0;
                [unroll] for(int i=0;i<8;i++)
                {
                    float3 delta = _Lamp[i].xyz - input.world;
                    float f = saturate(1-dot(delta,delta)*_Lamp[i].w);
                    lightSum += _Energy[i].rgb * f*f;
                }
                float edge = saturate(1.5*(abs(ddx(c.a))+abs(ddy(c.a))));
                float head = saturate(input.world.y+1.3);
                c.rgb = c.rgb * (_Ambient*float3(.92,.87,1.1) + head*.13 + lightSum)
                      + lightSum*(.028 + .38*edge)*input.color.rgb;
                return c;
            }
            ENDHLSL
        }
    }
}
