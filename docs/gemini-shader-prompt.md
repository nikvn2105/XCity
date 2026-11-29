# Prompt cho Gemini: làm đẹp shader nước và trời (XCity)

Dán toàn bộ file này vào Gemini. Gemini trả về **2 file shader hoàn chỉnh**, anh gửi lại cho Claude để kiểm tra rồi gộp.

---

Bạn là chuyên gia shader Unity. Hãy viết lại 2 shader dưới đây của game thành phố XCity cho **đẹp hơn**, phong cách game xây thành phố stylized (tham khảo cảm giác Cities: Skylines 2 / Townscaper nhìn từ trên cao), nhưng vẫn chạy mượt trên **iPhone 11 (A13)**.

## Ràng buộc bắt buộc
- Unity 2022.3, **Built-in Render Pipeline**, CG/HLSL, `#pragma target 3.0`. Không URP/HDRP, không Shader Graph.
- **Không thêm texture mới**, không thêm script C#. Chỉ dùng noise thủ tục.
- Giữ nguyên tên shader (`XCity/Water`, `XCity/Sky`), tên Properties, và **mọi biến global** đang dùng: `_XCityQuality` (0 Thấp, 1 Trung bình, 2 Cao, 3 Rất cao), `_XCityNight` (0..1), `_XCityTime`, `_XCitySunDir`, `_XCitySkyHorizon`, `_XCitySkyZenith`, `_XCitySkyGlow`, `_XCityWaterShallow`, `_XCityShoreTex`, `_XCityFreshWater`.
- Nước: giữ cách đọc dữ liệu đỉnh: `color.r` = gần bờ (1 ở mép nước), `color.g` = độ dốc ghềnh, `color.b/color.a` = **hướng dòng chảy** (x,z) mã hóa `*2-1`, bằng 0 ở hồ/biển. `_XCityFreshWater = 1` là sông/hồ, `0` là biển. Normal đỉnh là mặt nghiêng của ghềnh.
- Giữ 4 mức chất lượng: mức 0 phải cực rẻ (màu phẳng), mức 1 rẻ, mức 2–3 đẹp nhất. Giữ đổ bóng (`SHADOW_COORDS`), fog, ban đêm.
- Mức 2 ở 1170×2532: tối đa khoảng 60 lệnh ALU fragment cho nước; không vòng lặp lớn.

## Muốn đẹp hơn ở đâu
**Nước**
1. Sông chảy rõ theo hướng `color.b/a`: gợn kéo dài theo dòng, bọt trắng ở ghềnh, chậm ở đoạn phẳng. Hồ phẳng lặng, phản chiếu trời.
2. Màu nước theo độ sâu: trong xanh ngọc ở mép, xanh đậm giữa dòng; biển xa hơi xám xanh.
3. Phản chiếu trời kiểu Fresnel dùng `_XCitySkyHorizon/_XCitySkyZenith`, ánh nắng lấp lánh (specular) theo `_XCitySunDir`.
4. Ban đêm: nước tối, có ánh trăng lấp lánh nhẹ.

**Trời**
1. Gradient đẹp hơn theo giờ: bình minh/hoàng hôn cam hồng quanh mặt trời, trưa xanh trong, đêm xanh tím có sao lấp lánh.
2. Mây stylized mềm trôi chậm (noise thủ tục), mức 0–1 tắt mây.
3. Quầng mặt trời/mặt trăng mềm.

## Đầu ra
- Trả về 2 file hoàn chỉnh: `XCityWater.shader`, `XCitySky.shader`, mỗi file trong một khối code.
- Liệt kê ngắn mỗi mức chất lượng làm gì và ước lượng chi phí.

## Shader hiện tại

### XCityWater.shader
```hlsl
Shader "XCity/Water"
{
    Properties
    {
        _Color ("Color", Color) = (0.14, 0.34, 0.48, 1)
        [HideInInspector] _XCityFreshWater ("Fresh water mesh", Float) = 0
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
            fixed4 _XCitySkyHorizon;
            fixed4 _XCitySkyZenith;
            sampler2D _XCityShoreTex;
            float _XCityQuality;
            float _XCityFreshWater;
            float _XCityTime;
            float _XCityNight;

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

            // Cheap procedural hash/value noise for organic shoreline foam & night-light shimmer (no extra textures).
            inline float WaterHash(float2 p)
            {
                float h = dot(p, float2(127.1, 311.7));
                return frac(sin(h) * 43758.5453);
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
                o.freshData = v.color; // R: shore proximity. G: river grade for rapids. BA: downstream direction.
                float ndotl = saturate(dot(worldNormal, _WorldSpaceLightPos0.xyz));
                fixed3 ambient = ShadeSH9(float4(worldNormal, 1.0));
                o.vertexLit = ambient + _LightColor0.rgb * ndotl;

                UNITY_TRANSFER_FOG(o, o.pos);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 deepCol = _Color.rgb;
                float night = saturate(_XCityNight);

                // Low (0): ultra-fast flat path, no texture sample, no wave math.
                if (_XCityQuality < 0.5)
                {
                    fixed3 col = deepCol * lerp(1.0, 0.62, night) * i.vertexLit;
                    UNITY_APPLY_FOG(i.fogCoord, col);
                    return fixed4(col, 1.0);
                }

                float2 shoreUv = i.worldPos.xz * (1.0 / 2048.0);
                float shore;
                if (_XCityFreshWater > 0.5)
                    shore = i.freshData.x;
                else
                    shore = tex2D(_XCityShoreTex, shoreUv).r;
                float shoreFoamScale = lerp(1.0, 0.35, _XCityFreshWater);
                float rapids = i.freshData.y * _XCityFreshWater;
                // River current: direction from the mesh (zero on lakes and sea); slow on flat reaches, fast on rapids.
                float2 flow = (i.freshData.zw * 2.0 - 1.0) * _XCityFreshWater;
                float flowing = saturate(length(flow) * 4.0 - 2.0);
                float2 flowDir = flow * rsqrt(max(dot(flow, flow), 0.0001));
                float flowSpeed = lerp(0.45, 1.6, rapids);
                float flowT = max(_Time.y, _XCityTime) * flowSpeed;
                float2 flowAcross = float2(flowDir.y, -flowDir.x);
                fixed3 shallowCol = _XCityWaterShallow.rgb;

                // Medium (1): smooth shallow-to-deep ramp, soft shore edge, cheap Fresnel sky tint, no wave trig.
                if (_XCityQuality < 1.5)
                {
                    float shallowMask = smoothstep(0.05, 0.90, shore);
                    fixed3 baseCol = lerp(deepCol, shallowCol, shallowMask);
                    float softFoam = smoothstep(0.87, 0.985, shore) * (1.0 - night * 0.60);
                    baseCol = lerp(baseCol, fixed3(0.86, 0.92, 0.94), softFoam * 0.45 * shoreFoamScale);
                    baseCol = lerp(baseCol, fixed3(0.83, 0.91, 0.93), rapids * 0.13);
                    float2 medUv = float2(dot(i.worldPos.xz, flowAcross) * 1.1, dot(i.worldPos.xz, flowDir) * 0.3 - flowT);
                    float medStreak = smoothstep(0.55, 0.9, WaterNoise(medUv)) * flowing * (1.0 - night * 0.6);
                    baseCol = lerp(baseCol, fixed3(0.80, 0.89, 0.92), medStreak * lerp(0.10, 0.22, rapids));

                    float shadowMed = SHADOW_ATTENUATION(i);
                    fixed3 litMed = baseCol * lerp(1.0, 0.65, night) * (i.vertexLit * lerp(0.75, 1.0, shadowMed));

                    float3 viewDirMed = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                    float fresMed = pow(max(1.0 - saturate(viewDirMed.y), 0.0001), 4.0);
                    fixed3 skyMed = lerp(_XCitySkyZenith.rgb, _XCitySkyHorizon.rgb, 0.68);
                    litMed = lerp(litMed, skyMed, fresMed * lerp(0.38, 0.24, night));

                    UNITY_APPLY_FOG(i.fogCoord, litMed);
                    return fixed4(litMed, 1.0);
                }

                // High (2) & Ultra (3): CS2-style stylized aerial water.
                float t = max(_Time.y, _XCityTime);
                float3 viewVec = _WorldSpaceCameraPos.xyz - i.worldPos;
                float camDist = length(viewVec);
                float3 viewDir = viewVec / max(camDist, 0.0001);
                float waveFade = 1.0 - smoothstep(65.0, 240.0, camDist);
                float detailFade = 1.0 - smoothstep(35.0, 150.0, camDist);

                float2 xz = i.worldPos.xz - flowDir * flowT * flowing;

                // 2 gentle non-collinear wave layers at High (smooth organic motion, zero grid tiling).
                float warp = sin(xz.x * 0.14 - xz.y * 0.11 + t * 0.45) * 0.55;
                float p1 = xz.x * 0.56 + xz.y * 0.34 + warp + t * 1.15;
                float p2 = xz.x * -0.44 + xz.y * 0.78 - warp * 0.7 - t * 0.92;

                float dHx = cos(p1) * 0.022 + cos(p2) * -0.017;
                float dHz = cos(p1) * 0.013 + cos(p2) * 0.028;
                float waveH = sin(p1) * 0.56 + sin(p2) * 0.44;

                // Ultra (3): subtle micro-ripple layer for crisp sunlight & night-light sparkles.
                if (_XCityQuality >= 2.5)
                {
                    float p3 = xz.x * 1.48 - xz.y * 1.24 + t * 1.85;
                    dHx += cos(p3) * 0.016 * detailFade;
                    dHz += cos(p3) * -0.014 * detailFade;
                    waveH = waveH * 0.80 + sin(p3) * 0.20 * detailFade;
                }

                // Calm slightly near very shallow shoreline.
                float calmShore = lerp(1.0, 0.65, smoothstep(0.65, 0.98, shore));
                float3 up = lerp(float3(0.0, 1.0, 0.0), i.surfaceNormal, _XCityFreshWater);
                float3 n = normalize(up + float3(dHx * waveFade * calmShore, 0.0, dHz * waveFade * calmShore));

                // Smooth 3-stop depth color transition (deep -> mid teal -> shallow).
                float midMask = smoothstep(0.04, 0.52, shore);
                float shallowMask = smoothstep(0.42, 0.94, shore);
                fixed3 midCol = lerp(deepCol, shallowCol, 0.42) + fixed3(0.0, 0.02, 0.02);
                fixed3 albedo = lerp(deepCol, midCol, midMask);
                albedo = lerp(albedo, shallowCol, shallowMask);

                // Subtle sunlit crest lift during daytime; calm darker slate tone at night.
                float dayFactor = 1.0 - night;
                float crest = smoothstep(0.35, 0.95, waveH) * waveFade * dayFactor;
                albedo += fixed3(0.045, 0.075, 0.085) * crest;
                albedo = lerp(albedo, albedo * fixed3(0.46, 0.52, 0.64), night);

                // Soft organic shoreline foam (primary edge + delicate lapping secondary ripple).
                float foamNoise = WaterNoise(xz * 0.42 + float2(t * 0.14, -t * 0.11));
                float edgeFoam = smoothstep(0.84, 0.965, shore + (foamNoise - 0.5) * 0.09 + waveH * 0.022 * waveFade);
                float lapWave = sin(shore * 26.0 - t * 2.0 + foamNoise * 3.14);
                float lapBand = smoothstep(0.60, 0.84, shore) * (1.0 - smoothstep(0.84, 0.95, shore));
                float lapFoam = smoothstep(0.45, 0.92, lapWave) * lapBand * 0.36 * waveFade;
                float foamMask = saturate(edgeFoam * 0.68 + lapFoam) * (1.0 - night * 0.62);
                foamMask *= shoreFoamScale;
                if (flowing > 0.001)
                {
                    float2 wp = i.worldPos.xz;
                    float2 streakUv = float2(dot(wp, flowAcross) * 1.3, dot(wp, flowDir) * 0.34 - flowT);
                    float streak = smoothstep(0.5, 0.88, WaterNoise(streakUv));
                    float strength = lerp(0.07, 0.29, rapids) * lerp(0.6, 1.0, waveFade);
                    foamMask = saturate(foamMask + streak * flowing * strength * (1.0 - night * 0.62));
                }
                fixed3 foamCol = lerp(fixed3(0.88, 0.94, 0.96), fixed3(0.48, 0.56, 0.68), night);
                albedo = lerp(albedo, foamCol, foamMask);

                // Lighting with Built-in directional shadows + spherical harmonics ambient.
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndotl = saturate(dot(n, lightDir));
                float shadow = SHADOW_ATTENUATION(i);
                fixed3 ambient = ShadeSH9(float4(n, 1.0));
                fixed3 lit = albedo * (ambient + _LightColor0.rgb * (ndotl * lerp(0.55, 1.0, shadow)));

                // Grazing-angle Fresnel sky reflection using reflected sky elevation.
                float ndotv = saturate(dot(n, viewDir));
                float fresnel = 0.03 + 0.97 * pow(max(1.0 - ndotv, 0.0001), 4.0);
                float3 reflDir = reflect(-viewDir, n);
                float skyGrad = saturate(reflDir.y * 1.35);
                fixed3 skyReflect = lerp(_XCitySkyHorizon.rgb, _XCitySkyZenith.rgb, skyGrad);
                float reflStrength = fresnel * lerp(0.54, 0.34, night) * (1.0 - foamMask * 0.72);
                lit = lerp(lit, skyReflect, saturate(reflStrength));

                // Daytime sun sparkle (soft sheen + crisp glints, masked by shadows & foam).
                float3 halfVec = normalize(lightDir + viewDir);
                float ndoth = saturate(dot(n, halfVec));
                float softSheen = pow(max(ndoth, 0.0001), 28.0) * 0.08;
                float sparklePow = _XCityQuality >= 2.5 ? 160.0 : 88.0;
                float sunSparkle = pow(max(ndoth, 0.0001), sparklePow) * (_XCityQuality >= 2.5 ? 0.42 : 0.28);
                lit += _LightColor0.rgb * ((softSheen + sunSparkle) * waveFade * dayFactor * shadow * (1.0 - foamMask));

                // Nighttime warm coastal/river city-light reflection shimmer.
                if (night > 0.01)
                {
                    float coastGlow = smoothstep(0.16, 0.86, shore) * (1.0 - foamMask * 0.6);
                    float shimmer = WaterNoise(xz * 0.55 + n.xz * 4.5 + float2(0.0, t * 0.32));
                    float glint = smoothstep(0.58, 0.94, shimmer) * waveFade;
                    fixed3 cityWarm = lerp(fixed3(0.95, 0.68, 0.36), fixed3(1.0, 0.86, 0.62), glint);
                    float nightRefl = (coastGlow * 0.14 + coastGlow * glint * 0.30 + fresnel * glint * 0.10) * night;
                    lit += cityWarm * nightRefl;
                }

                // Far horizon atmospheric blend + Built-in fog.
                float farBlend = smoothstep(3100.0, 4650.0, camDist);
                lit = lerp(lit, _XCitySkyHorizon.rgb, farBlend);

                UNITY_APPLY_FOG(i.fogCoord, lit);
                return fixed4(lit, 1.0);
            }
            ENDCG
        }
    }
}
```

### XCitySky.shader
```hlsl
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
                float h = dot(p, float2(127.1, 311.7));
                return frac(sin(h) * 43758.5453);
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

                // Smooth horizon -> zenith sky gradient.
                float zenithCurve = h > 0.0001 ? pow(h, 0.54) : 0.0;
                fixed3 col = lerp(_XCitySkyHorizon.rgb, _XCitySkyZenith.rgb, zenithCurve);

                // Subtle below-horizon darkening so there is no hard seam at y = 0.
                float below = saturate(-d.y * 4.5);
                col = lerp(col, _XCitySkyHorizon.rgb * 0.72, below);

                // Low (0): fast gradient-only path.
                if (_XCityQuality < 0.5)
                {
                    return fixed4(col, 1.0);
                }

                float t = max(_Time.y, _XCityTime);
                float3 sunDir = normalize(_XCitySunDir.xyz);
                float sunDot = saturate(dot(d, sunDir));
                float safeSunDot = max(sunDot, 0.0001);
                float sunAbove = smoothstep(-0.12, 0.08, sunDir.y);

                // Warm sunrise / sunset orange-pink atmospheric belt when sun is low.
                float twilight = smoothstep(-0.16, 0.06, sunDir.y) * (1.0 - smoothstep(0.14, 0.46, sunDir.y));
                float horizonBand = exp(-h * 5.2);
                float sunAzimuth = pow(safeSunDot, 2.2);
                fixed3 sunsetWarm = lerp(fixed3(0.92, 0.44, 0.50), fixed3(1.0, 0.54, 0.28), saturate(sunAzimuth * 0.85 + (1.0 - h) * 0.35));
                col = lerp(col, sunsetWarm, saturate(twilight * horizonBand * (0.42 + 0.44 * sunAzimuth)));

                // Sun atmospheric halo + stylized glowing sun disc.
                float bandMask = smoothstep(0.0, 0.08, h) * (1.0 - smoothstep(0.12, 0.62, h));
                float broadHalo = pow(safeSunDot, 4.5) * (0.35 + 0.65 * bandMask);
                float tightHalo = pow(safeSunDot, 36.0) * smoothstep(0.0, 0.04, h) * 0.72;
                float sunGlowMask = saturate((broadHalo + tightHalo) * _XCitySkyGlow.a * sunAbove);
                col = lerp(col, _XCitySkyGlow.rgb, sunGlowMask);

                float sunDisc = smoothstep(0.9986, 0.9996, sunDot) * smoothstep(0.0, 0.03, h) * sunAbove * (1.0 - night);
                fixed3 discCol = lerp(fixed3(1.0, 0.96, 0.86), fixed3(1.0, 0.74, 0.46), twilight);
                col += discCol * (sunDisc * 1.15);

                // Nighttime soft city light-pollution glow hugging the horizon (Medium+).
                if (night > 0.05)
                {
                    float cityBand = exp(-h * 11.5) * smoothstep(-0.08, 0.02, d.y);
                    float azimuthVar = 0.78 + 0.22 * sin(atan2(d.x, d.z) * 3.0 + 0.8);
                    fixed3 cityGlowCol = fixed3(0.96, 0.62, 0.32);
                    col += cityGlowCol * (cityBand * azimuthVar * night * 0.24);
                }

                // Nighttime gently twinkling pinpoint stars (Medium+).
                if (night > 0.12 && h > 0.10)
                {
                    float2 starUv = float2(atan2(d.x, d.z) * 38.0, asin(h) * 76.0);
                    float2 cellId = floor(starUv);
                    float2 cellF = frac(starUv) - 0.5;
                    float rnd = SkyHash(cellId);

                    if (rnd > 0.972)
                    {
                        float2 jitter = (float2(SkyHash(cellId + 17.3), SkyHash(cellId + 41.9)) - 0.5) * 0.55;
                        float dist = length(cellF - jitter);
                        float starPoint = smoothstep(0.24, 0.04, dist);
                        float twinkle = 0.68 + 0.32 * sin(t * (1.8 + frac(rnd * 37.0) * 2.6) + rnd * 62.8);
                        float elevFade = smoothstep(0.10, 0.38, h);
                        fixed3 starTint = lerp(fixed3(0.76, 0.86, 1.0), fixed3(1.0, 0.92, 0.78), frac(rnd * 19.0));
                        col += starTint * (starPoint * twinkle * elevFade * night * 0.72);
                    }
                }

                // Procedural wispy drifting clouds (High: 2 noise layers, Ultra: 3 noise layers).
                if (_XCityQuality >= 1.5 && d.y > 0.015)
                {
                    // Perspective sky-dome projection so clouds thin & recede smoothly toward the horizon.
                    float2 domeUv = d.xz / (d.y + 0.24);
                    float2 wind = float2(t * 0.018, t * 0.009);

                    float n1 = SkyNoise(domeUv * 0.85 + wind);
                    float n2 = SkyNoise(domeUv * 1.95 - wind * 0.65 + float2(4.7, 9.2));
                    float cloudFbm = n1 * 0.66 + n2 * 0.34;

                    if (_XCityQuality >= 2.5)
                    {
                        float n3 = SkyNoise(domeUv * 4.10 + wind * 1.35 + float2(13.1, 2.9));
                        cloudFbm = cloudFbm * 0.82 + n3 * 0.18;
                    }

                    float horizonFade = smoothstep(0.015, 0.22, d.y) * (1.0 - smoothstep(0.78, 0.99, d.y) * 0.35);
                    float cloudMask = smoothstep(0.50, 0.80, cloudFbm) * horizonFade;

                    // Stylized CS2 cloud shading: soft ivory in daytime, warm coral-gold at sunset, muted slate at night.
                    fixed3 cloudDay = lerp(fixed3(0.76, 0.82, 0.89), fixed3(0.98, 0.97, 0.95), smoothstep(0.54, 0.82, cloudFbm));
                    fixed3 cloudSunset = lerp(fixed3(0.78, 0.46, 0.52), fixed3(1.0, 0.74, 0.50), saturate(sunDot * 0.8 + 0.25));
                    fixed3 cloudNight = fixed3(0.18, 0.22, 0.32);

                    fixed3 cloudCol = lerp(cloudDay, cloudSunset, twilight * 0.85);
                    cloudCol = lerp(cloudCol, cloudNight, night);

                    // Subtle silver-lining rim around sun at Ultra.
                    if (_XCityQuality >= 2.5)
                    {
                        float rim = pow(safeSunDot, 8.0) * (1.0 - cloudMask * 0.55) * sunAbove * (1.0 - night);
                        cloudCol += _XCitySkyGlow.rgb * (rim * 0.45);
                    }

                    float cloudOpacity = cloudMask * lerp(0.52, 0.28, night);
                    col = lerp(col, cloudCol, saturate(cloudOpacity));
                }

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
```
