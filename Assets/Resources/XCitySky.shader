Shader "XCity/Sky"
{
    Properties
    {
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _XCitySkyHorizon;
            fixed4 _XCitySkyZenith;
            fixed4 _XCitySkyGlow;
            float4 _XCitySunDir;
            float _XCityNight;
            float _XCityQuality;
            float _XCityTime;
            float _XCitySkyCloud;
            float _XCityCloudScale;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            inline float SkyHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            inline float SkyNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = SkyHash(i);
                float b = SkyHash(i + float2(1.0, 0.0));
                float c = SkyHash(i + float2(0.0, 1.0));
                float d = SkyHash(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float night = saturate(_XCityNight);

                // Rich multi-mood sky gradient: crisp noon blue, deep indigo-violet night.
                float zenithCurve = h > 0.0001 ? pow(h, 0.52) : 0.0;
                fixed3 nightZenith = lerp(_XCitySkyZenith.rgb, fixed3(0.05, 0.06, 0.16), 0.45);
                fixed3 nightHorizon = lerp(_XCitySkyHorizon.rgb, fixed3(0.11, 0.11, 0.24), 0.35);
                fixed3 zenithCol = lerp(_XCitySkyZenith.rgb, nightZenith, night);
                fixed3 horizonCol = lerp(_XCitySkyHorizon.rgb, nightHorizon, night);
                fixed3 col = lerp(horizonCol, zenithCol, zenithCurve);

                // Seamless below-horizon fade.
                col = lerp(col, horizonCol * 0.72, saturate(-d.y * 4.5));

                // Quality 0 (Low): gradient only.
                if (_XCityQuality < 0.5)
                {
                    return fixed4(col, 1.0);
                }

                float t = _XCityTime;
                float3 sunDir = normalize(_XCitySunDir.xyz + float3(0.0, 1e-5, 0.0)); // never normalize zero
                float sunDot = saturate(dot(d, sunDir));
                float sunAbove = smoothstep(-0.14, 0.08, sunDir.y);

                // Sunrise / sunset warm peach-orange to rose-pink band around sun azimuth.
                float twilight = smoothstep(-0.16, 0.05, sunDir.y) * (1.0 - smoothstep(0.12, 0.46, sunDir.y));
                float horizonBand = exp(-h * 5.0);
                float sunAz = sunDot * sunDot;
                fixed3 sunsetCol = lerp(fixed3(0.92, 0.45, 0.54), fixed3(1.0, 0.56, 0.30), saturate(sunAz * 0.85 + (1.0 - h) * 0.3));
                col = lerp(col, sunsetCol, saturate(twilight * horizonBand * (0.42 + 0.48 * sunAz) * (1.0 - _XCitySkyCloud)));

                // Soft sun halo & disc (daytime / twilight).
                float s2 = sunDot * sunDot;
                float s4 = s2 * s2;
                float s16 = (s4 * s4) * (s4 * s4);
                float s32 = s16 * s16;
                float bandMask = smoothstep(0.0, 0.08, h) * (1.0 - smoothstep(0.12, 0.60, h));
                float sunHalo = saturate((s4 * (0.35 + 0.65 * bandMask) + s32 * smoothstep(0.0, 0.04, h) * 0.72) * _XCitySkyGlow.a * sunAbove);
                col = lerp(col, _XCitySkyGlow.rgb, sunHalo);

                float sunDisc = smoothstep(0.9985, 0.9996, sunDot) * smoothstep(0.0, 0.03, h) * sunAbove * (1.0 - night);
                fixed3 sunDiscCol = lerp(fixed3(1.0, 0.97, 0.88), fixed3(1.0, 0.74, 0.46), twilight);
                col += sunDiscCol * (sunDisc * 1.15 * (1.0 - _XCitySkyCloud));

                // Nighttime soft moon halo/disc + twinkling stars + subtle horizon city glow (Quality 1+).
                if (night > 0.05)
                {
                    float3 moonDir = normalize(float3(-sunDir.x, max(0.32, abs(sunDir.y) + 0.24), -sunDir.z));
                    float moonDot = saturate(dot(d, moonDir));
                    float m2 = moonDot * moonDot;
                    float m8 = (m2 * m2) * (m2 * m2);
                    float m32 = (m8 * m8) * (m8 * m8);
                    float moonHalo = (m8 * 0.14 + m32 * 0.42) * smoothstep(0.0, 0.12, h) * night;
                    float moonDisc = smoothstep(0.9990, 0.9996, moonDot) * smoothstep(0.02, 0.10, h) * night;
                    col += (fixed3(0.68, 0.78, 0.96) * moonHalo + fixed3(0.92, 0.95, 1.0) * (moonDisc * 0.95))
                        * (1.0 - _XCitySkyCloud);

                    float cityBand = exp(-h * 11.5) * smoothstep(-0.06, 0.02, d.y);
                    col += fixed3(0.94, 0.62, 0.34) * (cityBand * night * 0.18);

                    if (night > 0.12 && h > 0.10 && _XCitySkyCloud < 0.95)
                    {
                        float2 starUv = float2(atan2(d.x, d.z) * 38.0, asin(h) * 76.0);
                        float2 cellId = floor(starUv);
                        float2 cellF = frac(starUv) - 0.5;
                        float rnd = SkyHash(cellId);

                        if (rnd > 0.972)
                        {
                            float2 jitter = (float2(SkyHash(cellId + 17.3), SkyHash(cellId + 41.9)) - 0.5) * 0.55;
                            float starPoint = smoothstep(0.24, 0.04, length(cellF - jitter));
                            float twinkle = 0.68 + 0.32 * sin(t * (1.8 + frac(rnd * 37.0) * 2.4) + rnd * 62.8);
                            fixed3 starTint = lerp(fixed3(0.76, 0.86, 1.0), fixed3(1.0, 0.92, 0.80), frac(rnd * 19.0));
                            col += starTint * (starPoint * twinkle * smoothstep(0.10, 0.36, h) * night * 0.72 * (1.0 - _XCitySkyCloud));
                        }
                    }
                }

                // Stylized soft drifting clouds (Quality 2: 2 noise octaves, Quality 3: 3 octaves + silver lining).
                if ((_XCityQuality >= 1.5 || _XCitySkyCloud > 0.005) && d.y > 0.015)
                {
                    float cloudAlt = _XCityCloudScale > 0.001 ? _XCityCloudScale : 1.0;
                    float2 domeUv = d.xz / (d.y + 0.25 * cloudAlt);
                    float2 wind = float2(t * 0.016, t * 0.008);

                    float n1 = SkyNoise(domeUv * 0.80 + wind);
                    float cloudFbm = n1;
                    if (_XCityQuality >= 1.5)
                        cloudFbm = n1 * 0.68 + SkyNoise(domeUv * 1.85 - wind * 0.60 + float2(4.7, 9.2)) * 0.32;

                    if (_XCityQuality >= 2.5)
                    {
                        float n3 = SkyNoise(domeUv * 3.85 + wind * 1.25 + float2(13.1, 2.9));
                        cloudFbm = cloudFbm * 0.84 + n3 * 0.16;
                    }

                    float horizonFade = smoothstep(0.015, 0.22, d.y) * (1.0 - smoothstep(0.80, 0.99, d.y) * 0.35);
                    float cloudMask = smoothstep(0.50 - 0.26 * _XCitySkyCloud, 0.78 - 0.20 * _XCitySkyCloud, cloudFbm) * horizonFade;

                    fixed3 cloudDay = lerp(fixed3(0.78, 0.84, 0.92), fixed3(0.99, 0.98, 0.96), smoothstep(0.54, 0.82, cloudFbm));
                    fixed3 cloudSunset = lerp(fixed3(0.80, 0.48, 0.56), fixed3(1.0, 0.76, 0.52), saturate(sunDot * 0.8 + 0.25));
                    fixed3 cloudNight = fixed3(0.17, 0.20, 0.32);

                    fixed3 cloudCol = lerp(cloudDay, cloudSunset, twilight * 0.85);
                    cloudCol = lerp(cloudCol, cloudNight, night);

                    if (_XCityQuality >= 2.5)
                    {
                        float rim = s4 * (1.0 - cloudMask * 0.5) * sunAbove * (1.0 - night);
                        cloudCol += _XCitySkyGlow.rgb * (rim * 0.45);
                    }

                    cloudCol = lerp(cloudCol, lerp(fixed3(0.59, 0.64, 0.68), fixed3(0.12, 0.15, 0.20), night), _XCitySkyCloud);
                    float density = lerp(0.54, 0.28, night) + _XCitySkyCloud * 0.33;
                    if (_XCityQuality < 1.5) density *= smoothstep(0.0, 0.45, _XCitySkyCloud);
                    col = lerp(col, cloudCol, saturate(cloudMask * density));
                }

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
