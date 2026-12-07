Shader "XCity/Glow"
{
    Properties
    {
        _XCityFade ("LOD Fade", Range(0, 1)) = 1
        [HideInInspector] _XCityHeadlightBeam ("Headlight beam", Float) = 0
        [HideInInspector] _XCityRailSignal ("Rail signal", Float) = 0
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
            #pragma multi_compile_instancing
            #pragma require instancing : INSTANCING_ON
            #include "UnityCG.cginc"
            float _XCityNight;
            float _XCityStreetlight;
            float _XCityFade;
            float _XCityWetness;
            float _XCityInfoView;
            float _XCityHeadlightBeam;
            float _XCityRailSignal;
            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 surface : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; half wetGlint : TEXCOORD0; };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.wetGlint = 0;
                if (_XCityHeadlightBeam > 0.5 && _XCityWetness > 0.001)
                {
                    float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float grazing = 1.0 - saturate(normalize(UnityWorldSpaceViewDir(world)).y);
                    o.wetGlint = _XCityWetness * (1.0 - _XCityInfoView) * (0.35 + 0.65 * grazing * grazing);
                }
                if (v.surface.y > 0.5)
                {
                    float wet = _XCityWetness * (1.0 - _XCityInfoView);
                    if (wet < 0.001) o.pos = float4(0.0, 0.0, 0.0, 1.0);
                    float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float grazing = 1.0 - saturate(normalize(UnityWorldSpaceViewDir(world)).y);
                    o.color.a *= wet * (0.72 + 0.28 * grazing * grazing);
                }
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float nightGlow = max(saturate(_XCityNight), saturate(_XCityStreetlight));
                float k = i.color.a * i.color.a * nightGlow * saturate(_XCityFade) * 0.95;
                if (_XCityHeadlightBeam > 0.5) k = i.color.a * 0.42 + k * i.wetGlint * 1.8;
                if (_XCityRailSignal > 0.5) k = max(k, i.color.a * 0.75);
                return fixed4(i.color.rgb * k, 1);
            }
            ENDCG
        }
    }
}
