Shader "XCity/IndustrialPlume"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _XCityNight;

            struct appdata
            {
                float4 center : POSITION;
                float2 uv : TEXCOORD0;
                float2 offset : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 view = UnityObjectToViewPos(v.center);
                view.xy += v.offset;
                o.position = mul(UNITY_MATRIX_P, float4(view, 1.0));
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float distortion = sin(i.uv.x * 8.0 + i.uv.y * 5.0) * sin(i.uv.y * 7.0);
                float shape = saturate(1.04 - dot(i.uv, i.uv) - distortion * 0.14);
                return fixed4(i.color.rgb * lerp(1.0, 0.53, saturate(_XCityNight)), i.color.a * shape * shape);
            }
            ENDCG
        }
    }
}
