Shader "XCity/WaterTint"
{
    // Polluted-water tint laid over the water surface: translucent, so the water shader's waves,
    // foam and reflections still show through. Depth-tested so banks and bridges hide it.
    Properties { _Opacity ("Opacity", Range(0, 1)) = 0.55 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _Opacity;
            float _XCityNight;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; UNITY_FOG_COORDS(0) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 col = i.color.rgb * lerp(1.0, 0.45, saturate(_XCityNight));
                UNITY_APPLY_FOG(i.fogCoord, col);
                return fixed4(col, _Opacity);
            }
            ENDCG
        }
    }
}
