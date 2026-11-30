Shader "XCity/VehicleInterior"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            float _XCityNight;

            struct VertexInput
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct FragmentInput
            {
                float4 clip : SV_POSITION;
                float3 position : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float3 cabinPosition : TEXCOORD2;
                fixed4 color : COLOR;
            };

            FragmentInput vert(VertexInput v)
            {
                FragmentInput o;
                o.clip = UnityObjectToClipPos(v.vertex);
                o.position = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.cabinPosition = v.vertex.xyz;
                o.color = v.color;
                return o;
            }

            fixed4 frag(FragmentInput i) : SV_Target
            {
                half night = saturate(_XCityNight);
                half3 normal = normalize(i.normal);
                half3 view = normalize(_WorldSpaceCameraPos.xyz - i.position);
                half3 key = normalize(_WorldSpaceLightPos0.xyz + half3(0.001h, 0.001h, 0.001h));
                half3 halfVector = normalize(key + view);
                half metal = 1.0h - smoothstep(0.67h, 0.79h, i.color.a);
                half instrument = 1.0h - step(0.17h, i.color.a);
                half mirror = step(0.42h, i.color.a) * (1.0h - step(0.46h, i.color.a));
                half daylight = 1.0h - night;
                half overhead = saturate(normal.y * 0.42h + 0.58h);
                half diffuse = saturate(dot(normal, key)) * (0.24h + 0.29h * daylight);
                half faceLight = saturate(dot(normal, view)) * (0.13h + 0.12h * daylight);
                half specular = pow(saturate(dot(normal, halfVector)), lerp(21.0h, 78.0h, metal));
                half rim = 1.0h - saturate(dot(normal, view));
                rim *= rim;

                // Filter the fine, object-space grain as it approaches pixel size.
                float3 grainPoint = i.cabinPosition * 2350.0;
                float filterWidth = max(length(ddx(grainPoint)), length(ddy(grainPoint)));
                half grain = (frac(sin(dot(floor(grainPoint), float3(2.61, 1.83, 3.12))) * 7153.16) - 0.5) *
                    saturate(1.20 - filterWidth) * (1.0h - metal);
                half3 material = i.color.rgb * (1.0h + grain * 0.13h);
                half3 cabin = material * (0.28h + 0.17h * daylight + 0.25h * overhead + diffuse + faceLight);
                cabin += specular * lerp(0.045h, 0.22h, metal) * (0.34h + 0.66h * daylight) * lerp(half3(1, 1, 1), _LightColor0.rgb, 0.27h);
                cabin += rim * lerp(0.009h, 0.030h, metal) * (0.35h + daylight * 0.65h);
                half mirrorGradient = saturate(0.55h + i.cabinPosition.y * 1.62h + normal.y * 0.55h);
                half3 mirrorColor = lerp(half3(0.12h, 0.17h, 0.20h), half3(0.37h, 0.48h, 0.54h), mirrorGradient);
                cabin = lerp(cabin, mirrorColor * (0.44h + daylight * 0.56h) + rim * 0.045h, mirror);
                cabin += instrument * material * lerp(0.25h, 0.75h, night);
                return fixed4(saturate(cabin), 1.0h);
            }
            ENDCG
        }
    }
    Fallback Off
}
