Shader "XCity/Glow"
{
    Properties
    {
        _XCityFade ("LOD Fade", Range(0, 1)) = 1
    }
    // Night light pools under street lamps: additive, strength = vertex alpha x _XCityNight x _XCityFade (0 by day).
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Blend One One
        Cull Off
        Offset -2, -2
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _XCityNight;
            float _XCityStreetlight;
            float _XCityFade;
            float _XCityWetness;
            float _XCityInfoView;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 surface : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                if (v.surface.y > 0.5)
                {
                    float wet = _XCityWetness * (1.0 - _XCityInfoView);
                    if (wet < 0.001) o.pos = float4(0.0, 0.0, 0.0, 1.0);
                    o.color.a *= wet;
                }
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float nightGlow = max(saturate(_XCityNight), saturate(_XCityStreetlight));
                float k = i.color.a * i.color.a * nightGlow * saturate(_XCityFade) * 0.95;
                return fixed4(i.color.rgb * k, 1);
            }
            ENDCG
        }
    }
}
