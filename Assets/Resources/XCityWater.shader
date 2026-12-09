Shader "XCity/Water"
{
    Properties
    {
        _Color ("Color", Color) = (0.14, 0.34, 0.48, 1)
        [HideInInspector] _XCityContourShore ("Interpolated shoreline", Float) = 0
        [HideInInspector] _XCityFreshWater ("Fresh water mesh", Float) = 0
        [HideInInspector] _XCityWaterTimePalette ("Use day/night water palette", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            fixed4 _Color;
            fixed4 _XCityWaterShallow;
            fixed4 _XCityWaterDeep;
            float _XCityWaterTimePalette;
            fixed4 _XCitySkyHorizon;
            fixed4 _XCitySkyZenith;
            float4 _XCitySunDir;
            sampler2D _XCityShoreTex;
            float _XCityWorldInvSize;
            float _XCityCoastalProfiles;
            float _XCityQuality;
            float _XCityFreshWater;
            float _XCityContourShore;
            float _XCityTime;
            float _XCityNight;
            float _XCityWaterRain;
            float _XCityLowMist;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                fixed3 vertexLit : COLOR0;
                UNITY_FOG_COORDS(1)
                SHADOW_COORDS(2)
                half3 surfaceNormal : TEXCOORD3;
                fixed4 freshData : TEXCOORD4;
            };

            inline float WaterHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            inline float WaterNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = WaterHash(i);
                float b = WaterHash(i + float2(1.0, 0.0));
                float c = WaterHash(i + float2(0.0, 1.0));
                float d = WaterHash(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldPos = worldPos;

                float3 worldNormal = UnityObjectToWorldNormal(v.normal);
                o.surfaceNormal = worldNormal;
                o.freshData = v.color; // R: shore proximity. G: river grade (rapids). BA: flow direction (*2-1).

                float ndotl = saturate(dot(worldNormal, _WorldSpaceLightPos0.xyz));
                fixed3 ambient = ShadeSH9(float4(worldNormal, 1.0));
                o.vertexLit = ambient + _LightColor0.rgb * ndotl;

                UNITY_TRANSFER_FOG(o, o.pos);
                TRANSFER_SHADOW(o);
                return o;
            }

            float RainRings(float3 worldPos, float t)
            {
                // One small expanding ripple per patch of fresh water, fading out with distance.
                float3 toCamera = _WorldSpaceCameraPos.xyz - worldPos;
                float fade = 1.0 - smoothstep(650.0, 5200.0, dot(toCamera, toCamera));
                float2 patchUv = worldPos.xz * 1.12;
                float2 cell = floor(patchUv);
                float seed = WaterHash(cell);
                float age = frac(t * (0.9 + seed * 0.8) + seed);
                float2 centre = 0.5 + (float2(seed, WaterHash(cell + 19.3)) - 0.5) * 0.30;
                float ring = 1.0 - smoothstep(0.025, 0.071, abs(length(frac(patchUv) - centre) - age * 0.36));
                return ring * (1.0 - age) * fade * _XCityWaterRain;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 deepCol = lerp(_Color.rgb, _XCityWaterDeep.rgb, _XCityWaterTimePalette);
                float night = saturate(_XCityNight);

                // Quality 0 (Low): ultra-fast flat path, zero texture sample, zero wave math.
                if (_XCityQuality < 0.5)
                {
                    float rim = smoothstep(.75, 1, i.freshData.x) * _XCityContourShore;
                    fixed3 col = lerp(deepCol, _XCityWaterShallow.rgb, rim * .75) * lerp(1.0, 0.54, night) * i.vertexLit;
                    UNITY_APPLY_FOG(i.fogCoord, col);
                    return fixed4(col, 1.0);
                }

                float isFresh = step(0.5, _XCityFreshWater);
                float worldInvSize = _XCityWorldInvSize > 0.0 ? _XCityWorldInvSize : (1.0 / 2048.0);
                float2 shoreUv = i.worldPos.xz * worldInvSize;
                float2 seaCoast = isFresh > 0.5 ? float2(0.0, 0.0) : tex2D(_XCityShoreTex, shoreUv).rg;
                seaCoast = lerp(seaCoast, i.freshData.xx, _XCityContourShore);
                float shore = isFresh > 0.5 ? i.freshData.x : seaCoast.x;
                float rapids = i.freshData.y * isFresh;

                // Flow vector from vertex color BA (*2-1); zero on lakes and sea.
                float2 flow = (i.freshData.zw * 2.0 - 1.0) * isFresh;
                float flowLenSq = dot(flow, flow);
                float flowing = saturate(sqrt(flowLenSq) * 4.0 - 2.0);
                float isLake = isFresh * (1.0 - flowing);
                float2 flowDir = flow * rsqrt(max(flowLenSq, 0.0001));
                float2 flowAcross = float2(flowDir.y, -flowDir.x);

                float t = _XCityTime;
                float flowSpeed = lerp(0.50, 1.85, rapids);
                float flowT = t * flowSpeed;

                // Depth color: clear turquoise near shore -> rich deep channel -> cool grey-blue far ocean.
                fixed3 shallowCol = _XCityWaterShallow.rgb;
                float shallowMask = smoothstep(0.06, 0.92, lerp(shore, seaCoast.y, _XCityCoastalProfiles * (1.0 - isFresh)));
                fixed3 seaDeep = lerp(deepCol, fixed3(0.18, 0.27, 0.35), (1.0 - isFresh) * (1.0 - shore) * 0.42);
                fixed3 albedo = lerp(seaDeep, shallowCol, shallowMask);

                // Quality 1 (Medium): cheap depth ramp, gentle rapids/current foam, fast Fresnel, no heavy waves.
                if (_XCityQuality < 1.5)
                {
                    float dayMed = 1.0 - night * 0.62;
                    float shoreWave = sin(shore * 22.0 - t * 2.1 + WaterNoise(i.worldPos.xz * 0.14) * 3.5);
                    float surfRibbon = smoothstep(0.76, 0.96, shore) * smoothstep(0.35, 0.92, shoreWave) * (1.0 - isFresh) * 0.32;
                    float edgeFoam = smoothstep(0.84, 0.985, shore) * lerp(0.52, 0.22, isFresh) + surfRibbon;
                    float riverCue = 0.5 + 0.5 * sin(dot(i.worldPos.xz, flowAcross) * 2.1 + sin(dot(i.worldPos.xz, flowDir) * 0.45 - flowT) * 1.4);
                    float medFoam = saturate(edgeFoam + rapids * 0.28 + smoothstep(0.62, 0.95, riverCue) * flowing * lerp(0.08, 0.24, rapids)) * dayMed;

                    albedo = lerp(albedo, fixed3(0.86, 0.93, 0.95), medFoam);
                    albedo *= lerp(fixed3(1.0, 1.0, 1.0), fixed3(0.42, 0.48, 0.60), night);

                    float shadowMed = SHADOW_ATTENUATION(i);
                    fixed3 litMed = albedo * (i.vertexLit * lerp(0.70, 1.0, shadowMed));

                    float3 viewDirMed = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                    float f1 = 1.0 - saturate(viewDirMed.y);
                    float f2 = f1 * f1;
                    float fresMed = f2 * f2;
                    fixed3 skyMed = lerp(_XCitySkyZenith.rgb, _XCitySkyHorizon.rgb, 0.70);
                    litMed = lerp(litMed, skyMed, fresMed * lerp(0.42, 0.28, night) * (1.0 + isLake * 0.25));

                    if (isFresh > 0.5 && _XCityWaterRain > 0.001)
                        litMed += RainRings(i.worldPos, t) * fixed3(0.055, 0.070, 0.080);
                    if (_XCityLowMist > 0.001)
                    {
                        float mistBand = 1.0 - smoothstep(-1.0, 14.0, i.worldPos.y);
                        float mistDist = smoothstep(14.0, 110.0, length(_WorldSpaceCameraPos.xyz - i.worldPos));
                        float heightFog = saturate(mistBand * mistDist * _XCityLowMist * 0.62);
                        litMed = lerp(litMed, _XCitySkyHorizon.rgb, heightFog);
                    }
                    UNITY_APPLY_FOG(i.fogCoord, litMed);
                    return fixed4(litMed, 1.0);
                }

                // Quality 2 (High) & Quality 3 (Ultra): stylized aerial water.
                float3 viewVec = _WorldSpaceCameraPos.xyz - i.worldPos;
                float camDist = length(viewVec);
                float3 viewDir = viewVec / max(camDist, 0.0001);
                float waveFade = 1.0 - smoothstep(65.0, 250.0, camDist);

                // Anisotropic coordinates on rivers (elongated along current), isotropic on sea/lakes.
                float2 wp = i.worldPos.xz;
                float2 riverCoord = float2(dot(wp, flowAcross) * 1.15, dot(wp, flowDir) * 0.36 - flowT);
                float2 seaCoord = wp * 0.55;
                float2 uv = lerp(seaCoord, riverCoord, flowing);

                // 2 lightweight directional wave layers.
                float p1 = uv.x * 1.05 + uv.y * 0.72 + t * lerp(1.10, 0.45, flowing);
                float p2 = uv.x * -0.82 + uv.y * 1.38 - t * lerp(0.88, 0.30, flowing);
                float s1 = sin(p1);
                float c1 = cos(p1);
                float s2 = sin(p2);
                float c2 = cos(p2);

                float waveAmp = lerp(0.024, 0.007, isLake) * lerp(1.0, 1.75, rapids) * waveFade;
                float dHx = (c1 * 1.05 - c2 * 0.82) * waveAmp;
                float dHz = (c1 * 0.72 + c2 * 1.38) * waveAmp;
                float waveH = s1 * 0.55 + s2 * 0.45;

                // Quality 3 (Ultra): add fine 3rd micro-ripple layer + procedural lacy foam detail.
                float extraNoise = 0.5;
                if (_XCityQuality >= 2.5)
                {
                    float detailFade = 1.0 - smoothstep(35.0, 155.0, camDist);
                    float p3 = uv.x * 2.35 - uv.y * 1.95 + t * 1.75;
                    dHx += cos(p3) * 0.015 * detailFade * lerp(1.0, 0.35, isLake);
                    dHz += cos(p3) * -0.013 * detailFade * lerp(1.0, 0.35, isLake);
                    waveH = waveH * 0.82 + sin(p3) * 0.18 * detailFade;
                    extraNoise = WaterNoise(uv * 1.45 + float2(0.0, -flowT * 0.35));
                }

                // Perturb rapids slope normal (freshwater) or flat up vector (sea).
                float calmEdge = lerp(1.0, 0.65, smoothstep(0.68, 0.98, shore) * (1.0 - rapids));
                float3 baseUp = lerp(float3(0.0, 1.0, 0.0), i.surfaceNormal, isFresh);
                float3 perturb = lerp(float3(dHx, 0.0, dHz),
                    float3(flowAcross.x * dHx + flowDir.x * dHz, 0.0, flowAcross.y * dHx + flowDir.y * dHz), flowing);
                float3 n = normalize(baseUp + perturb * calmEdge);

                // Daytime stylized crest brighten; deep calm indigo-slate at night.
                float dayFactor = 1.0 - night;
                albedo += fixed3(0.04, 0.07, 0.08) * (saturate(waveH) * waveFade * dayFactor * (1.0 - isLake * 0.65));
                albedo = lerp(albedo, albedo * fixed3(0.40, 0.46, 0.60), night);

                // Foam: soft sea/lake shore rim + animated river streaks + strong rapids whitewater.
                float shoreRim = smoothstep(0.84, 0.965, shore + waveH * 0.028 * waveFade + (extraNoise - 0.5) * 0.06);
                float lapRipple = smoothstep(0.55, 0.95, sin(shore * 24.0 - t * 2.0 + waveH * 1.8))
                                * smoothstep(0.62, 0.84, shore) * (1.0 - smoothstep(0.84, 0.95, shore)) * 0.32 * waveFade;
                float foamMask = (shoreRim * 0.68 + lapRipple) * lerp(1.0, 0.35, isFresh);

                float riverStreak = smoothstep(0.42, 0.92, s1 * 0.6 + s2 * 0.4 + (extraNoise - 0.5) * 0.35);
                float rapidsFoam = rapids * (0.28 + 0.52 * riverStreak) + flowing * riverStreak * 0.11 * waveFade;
                foamMask = saturate(foamMask + rapidsFoam) * (1.0 - night * 0.62);

                fixed3 foamCol = lerp(fixed3(0.90, 0.95, 0.97), fixed3(0.48, 0.56, 0.68), night);
                albedo = lerp(albedo, foamCol, foamMask);

                // Sun direction from _XCitySunDir (safe fallback to directional light) + Built-in shadows.
                float3 sunDir = dot(_XCitySunDir.xyz, _XCitySunDir.xyz) > 0.0001
                    ? normalize(_XCitySunDir.xyz)
                    : normalize(_WorldSpaceLightPos0.xyz);
                float ndotl = saturate(dot(n, sunDir));
                float shadow = SHADOW_ATTENUATION(i);
                fixed3 lit = albedo * (i.vertexLit * lerp(0.62, 1.0, shadow) * (0.86 + 0.24 * ndotl));

                // Fast Schlick Fresnel (no pow) reflecting _XCitySkyHorizon -> _XCitySkyZenith.
                float ndotv = saturate(dot(n, viewDir));
                float omv = 1.0 - ndotv;
                float omv2 = omv * omv;
                float fresnel = 0.04 + 0.96 * (omv2 * omv2);
                float skyElev = saturate(2.0 * ndotv * n.y - viewDir.y);
                fixed3 skyReflect = lerp(_XCitySkyHorizon.rgb, _XCitySkyZenith.rgb, saturate(skyElev * 1.3));
                float reflStrength = fresnel * (lerp(0.52, 0.34, night) + isLake * 0.16) * (1.0 - foamMask * 0.78);
                lit = lerp(lit, skyReflect, saturate(reflStrength));

                // Daytime sun specular sparkle (fast squaring, zero pow).
                float3 halfSun = normalize(sunDir + viewDir);
                float sp = saturate(dot(n, halfSun));
                float sp2 = sp * sp;
                float sp4 = sp2 * sp2;
                float sp8 = sp4 * sp4;
                float sp16 = sp8 * sp8;
                float sp32 = sp16 * sp16;
                float sp64 = sp32 * sp32;
                float sunSpec = (sp16 * 0.07 + sp64 * (_XCityQuality >= 2.5 ? sp2 * 0.48 : 0.34))
                              * waveFade * dayFactor * shadow * (1.0 - foamMask);
                lit += _LightColor0.rgb * sunSpec;

                // Nighttime soft moonlight shimmer across dark ripples.
                if (night > 0.02)
                {
                    float3 moonDir = normalize(float3(-sunDir.x, max(0.32, abs(sunDir.y) + 0.24), -sunDir.z));
                    float3 halfMoon = normalize(moonDir + viewDir);
                    float m = saturate(dot(n, halfMoon));
                    float m2 = m * m;
                    float m8 = (m2 * m2) * (m2 * m2);
                    float m16 = m8 * m8;
                    float m32 = m16 * m16;
                    fixed3 moonCol = fixed3(0.66, 0.78, 0.96);
                    lit += moonCol * ((m8 * 0.04 + m32 * 0.32) * waveFade * night * (1.0 - foamMask * 0.8));
                }

                // Far horizon atmospheric blend + Built-in fog.
                float farBlend = smoothstep(2900.0, 4600.0, camDist);
                lit = lerp(lit, _XCitySkyHorizon.rgb, farBlend);

                if (isFresh > 0.5 && _XCityWaterRain > 0.001)
                    lit += RainRings(i.worldPos, t) * fixed3(0.060, 0.078, 0.090);
                if (_XCityLowMist > 0.001)
                {
                    float mistBand = 1.0 - smoothstep(-1.0, 14.0, i.worldPos.y);
                    float mistDist = smoothstep(14.0, 110.0, camDist);
                    float heightFog = saturate(mistBand * mistDist * _XCityLowMist * 0.62);
                    lit = lerp(lit, _XCitySkyHorizon.rgb, heightFog);
                }
                UNITY_APPLY_FOG(i.fogCoord, lit);
                return fixed4(lit, 1.0);
            }
            ENDCG
        }
    }
}
