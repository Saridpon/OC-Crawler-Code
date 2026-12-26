Shader "OC/LockedSkill"
{
    Properties { [PerRendererData] _MainTex ("Icon", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex,i.uv);
                fixed luma = dot(c.rgb, fixed3(.299,.587,.114)) * .82;
                return fixed4(luma,luma,luma,c.a);
            }
            ENDCG
        }
    }
}
