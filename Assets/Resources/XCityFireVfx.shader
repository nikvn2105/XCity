Shader "XCity/FireVfx"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 10
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha [_DstBlend]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 position : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Facade panes use a separate UV range from soot and particle sprites.
                half pane = step(2.0, i.uv.x);
                half2 edge = min(i.uv - half2(2, 0), half2(3, 1) - i.uv);
                half glass = saturate(min(edge.x, edge.y) * 16.0);
                fixed4 sprite = tex2D(_MainTex, i.uv);
                return fixed4(i.color.rgb * lerp(sprite.r, 1.0, pane),
                    i.color.a * lerp(sprite.a, glass, pane));
            }
            ENDCG
        }
    }
}
