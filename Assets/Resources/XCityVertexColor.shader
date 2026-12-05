Shader "XCity/VertexColor"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _XCityFade ("LOD Fade", Range(0, 1)) = 1
        _XCityFadeInvert ("LOD Fade Invert", Float) = 0
        [HideInInspector] _XCitySrcBlend ("Source blend", Float) = 1
        [HideInInspector] _XCityDstBlend ("Destination blend", Float) = 0
        [HideInInspector] _XCityZWrite ("Depth write", Float) = 1
        [HideInInspector] _XCityOpacity ("Opacity", Range(0, 1)) = 1
        [HideInInspector] _XCityInvalidPlacement ("Invalid placement", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Blend [_XCitySrcBlend] [_XCityDstBlend]
        ZWrite [_XCityZWrite]
        CGPROGRAM
        #pragma surface surf Lambert vertex:vert addshadow keepalpha
        #pragma target 3.0
        #pragma multi_compile_local _ XCITY_ARCHITECTURE
        #pragma multi_compile_local _ XCITY_BACKDROP
        fixed4 _Color;
        float _XCityFade;
        float _XCityFadeInvert;
        float _XCityOpacity;
        float _XCityInvalidPlacement;
        float _XCityTime;
        float _XCityNight;
        float _XCityInfoView;
        float _XCityQuality;
        float _XCityWetness;
        fixed4 _XCitySkyHorizon;
        #if defined(XCITY_BACKDROP)
        fixed4 _XCityWaterDeep;
        fixed4 _XCityWaterShallow;
        #endif

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
            float3 worldNormal;
            float4 screenPos;
            #if defined(XCITY_ARCHITECTURE)
            float surfaceType;
            #elif defined(XCITY_BACKDROP)
            // Reuse the ordinary surface interpolator. An extra TEXCOORD exceeds the
            // ForwardBase interpolator limit on the mobile shader target.
            float4 backdropData;
            #else
            float wetSurface;
            float naturalGround;
            float grassCoverage;
            #endif
        };

        // Screen-space 4x4 Bayer threshold in [0.5/16 .. 15.5/16] for ordered LOD crossfade dither.
        inline float Bayer4x4(float4 screenPos)
        {
            float2 pixel = floor(fmod(max((screenPos.xy / max(screenPos.w, 0.0001)) * _ScreenParams.xy, 0.0), 4.0));
            float2 p0 = fmod(pixel, 2.0);
            float2 p1 = floor(pixel * 0.5);
            float b0 = p0.x * 2.0 + p0.y * 3.0 - 4.0 * p0.x * p0.y;
            float b1 = p1.x * 2.0 + p1.y * 3.0 - 4.0 * p1.x * p1.y;
            return (4.0 * b0 + b1 + 0.5) * (1.0 / 16.0);
        }

        // Sin-less procedural hash (fast on Apple A13 Metal, no trig ALU).
        inline float Hash21(float2 p)
        {
            p = frac(p * float2(0.1031, 0.1030));
            p += dot(p, p.yx + 33.33);
            return frac((p.x + p.y) * p.x);
        }

        inline float ValueNoise2D(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1.0, 0.0));
            float c = Hash21(i + float2(0.0, 1.0));
            float d = Hash21(i + float2(1.0, 1.0));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        void vert(inout appdata_full v, out Input data)
        {
            UNITY_INITIALIZE_OUTPUT(Input, data);
            #if defined(XCITY_ARCHITECTURE)
            data.surfaceType = v.texcoord1.x;
            #elif defined(XCITY_BACKDROP)
            data.backdropData = float4(v.texcoord2.xyz, v.color.a);
            v.color.a = 1.0;
            #else
            data.wetSurface = v.texcoord1.y;
            data.naturalGround = step(4.5, v.texcoord1.x);
            data.grassCoverage = v.color.a * data.naturalGround;
            // Terrain uses vertex alpha for grass coverage. Restore opaque terrain before sway and emission.
            v.color.a = lerp(v.color.a, 1.0, data.naturalGround);
            #endif
            float a = v.color.a;
            if (a > 0.05 && a < 0.995)
            {
                float sway = 1.0 - a;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float phase = wp.x * 0.45 + wp.z * 0.37;
                float gust = sin(_XCityTime * 2.2 + phase) * 0.12 + sin(_XCityTime * 3.9 + phase * 1.7) * 0.045;
                float3 worldOffset = float3(gust * sway, -abs(gust) * 0.16 * sway, gust * 0.65 * sway);
                v.vertex.xyz += mul((float3x3)unity_WorldToObject, worldOffset);
            }
        }

        #if !defined(XCITY_ARCHITECTURE)
        fixed3 NaturalGround(Input surface, fixed3 albedo, float coverage)
        {
            float2 pos = surface.worldPos.xz;
            float2 diagonal = float2(pos.x * 0.8 - pos.y * 0.6, pos.x * 0.6 + pos.y * 0.8);
            float warp = ValueNoise2D(diagonal * 0.022 + 41.7) - 0.5;
            float broad = ValueNoise2D(diagonal * 0.029 + float2(warp, -warp) * 1.7);
            float local = ValueNoise2D(diagonal * 0.095 + float2(-warp, warp) * 2.6 + 17.2);
            float shade = smoothstep(0.27, 0.78, broad * 0.70 + local * 0.30);
            fixed3 groundVariation = lerp(fixed3(0.79, 0.87, 0.90), fixed3(1.03, 1.04, 0.96), shade);
            fixed3 grass = lerp(fixed3(0.32, 0.44, 0.24), fixed3(0.46, 0.54, 0.30), shade);
            // Replace only the grass contribution of the blended vertex tint.
            fixed3 grassBase = fixed3(99.0 / 255.0, 125.0 / 255.0, 69.0 / 255.0);
            return albedo * groundVariation
                + (grass - grassBase * groundVariation) * coverage * _Color.rgb;
        }

        fixed3 TerrainFinish(Input surface, fixed3 albedo)
        {
            // Quality 0 (Low): all new terrain effects strictly OFF.
            if (_XCityQuality < 0.5) return albedo;

            // Only affect static terrain (a >= 0.995), never lights (a < 0.025) or swaying trees (0.05..0.995).
            float isTerrain = step(0.995, surface.color.a);

            // Detect grass strictly by dominant green channel (leaves asphalt, sidewalks, white/yellow lane paint untouched).
            float greenExcess = albedo.g - max(albedo.r, albedo.b);
            float grassMask = smoothstep(0.035, 0.11, greenExcess) * isTerrain * (1.0 - _XCityInfoView);
            if (grassMask < 0.001) return albedo;

            float3 pos = surface.worldPos;
            float3 n = normalize(surface.worldNormal);

            // Non-grid-aligned rotated coordinates so blotches never repeat on 1-unit map tiles.
            float2 rotMacro = float2(pos.x * 0.80 - pos.z * 0.60, pos.x * 0.60 + pos.z * 0.80) * 0.085;
            float macroN = ValueNoise2D(rotMacro);

            // Quality 1 (Medium): 1 macro meadow blotch layer + basic slope earth/rock transition.
            float grassVar = (macroN - 0.5) * 0.16;
            fixed3 warmPatch = albedo * fixed3(1.10, 1.04, 0.84);
            fixed3 deepPatch = albedo * fixed3(0.84, 0.96, 0.88);
            fixed3 grassCol = lerp(deepPatch, warmPatch, smoothstep(0.28, 0.74, macroN));
            grassCol = lerp(albedo, grassCol, 0.58) * (1.0 + grassVar * 0.35);

            // Quality 2–3 (High / Ultra): 2nd fine organic grass layer (rotated differently to break any pattern).
            if (_XCityQuality >= 1.5)
            {
                float2 rotMicro = float2(pos.x * 0.39 + pos.z * 0.92, -pos.x * 0.92 + pos.z * 0.39) * 0.41;
                float microN = ValueNoise2D(rotMicro);
                float tuft = (microN - 0.5) * 0.14;
                grassCol *= (1.0 + tuft);

                // Ultra (3): subtle sun-dappled meadow tint contrast.
                if (_XCityQuality >= 2.5)
                {
                    float sunDapple = smoothstep(0.58, 0.86, macroN * 0.65 + microN * 0.35);
                    grassCol = lerp(grassCol, grassCol * fixed3(1.08, 1.05, 0.90), sunDapple * 0.35);
                }
            }

            // Slope detection from worldNormal.y -> warm earth on gentle slopes, cool slate rock on steep cliffs.
            float slope = 1.0 - saturate(n.y);
            float earthMask = smoothstep(0.08, 0.28, slope);
            float rockMask = smoothstep(0.24, 0.52, slope);

            fixed3 earthCol = fixed3(0.47, 0.39, 0.29);
            fixed3 rockCol = fixed3(0.43, 0.44, 0.46);

            // Quality 2–3: subtle horizontal geological strata bands along height on slopes.
            if (_XCityQuality >= 1.5 && earthMask > 0.01)
            {
                float strata = sin(pos.y * 5.2 + macroN * 2.6) * 0.5 + 0.5;
                float bandShade = lerp(0.88, 1.10, strata);
                earthCol *= bandShade;
                rockCol *= lerp(0.86, 1.12, strata);
            }

            fixed3 finalTerrain = lerp(grassCol, earthCol, earthMask * 0.78);
            finalTerrain = lerp(finalTerrain, rockCol, rockMask * 0.88);

            return lerp(albedo, finalTerrain, grassMask);
        }
        #endif

        #if defined(XCITY_ARCHITECTURE)
        // Let grout and roof seams disappear when a course projects to less than a pixel.
        float Joint(float coordinate, float footprint, float halfWidth)
        {
            float distanceToJoint = abs(frac(coordinate + 0.5) - 0.5);
            float edge = max(footprint, 0.006);
            return (1.0 - smoothstep(halfWidth, halfWidth + edge, distanceToJoint))
                * (1.0 - smoothstep(0.12, 0.55, footprint));
        }

        fixed3 BuildingFinish(Input surface, fixed3 albedo)
        {
            float3 position = surface.worldPos;
            float3 normal = normalize(surface.worldNormal);

            // Contact AO near lot pads (y = 0.14), inner corners, and setback junctions.
            float hAboveGround = max(0.0, position.y - 0.14);
            float2 tileLocal = frac(position.xz * 0.25) * 4.0 - 2.0;
            float wallMask = 1.0 - saturate(abs(normal.y));
            float baseAOStrength = _XCityQuality >= 0.5 ? 0.34 : 0.30;
            float groundAO = 1.0
                - baseAOStrength * (1.0 - smoothstep(0.0, 0.30, hAboveGround))
                - 0.12 * (1.0 - smoothstep(0.0, 1.35, hAboveGround));
            float outward = dot(normal.xz, tileLocal);
            float innerCornerAO = lerp(0.78, 1.0, smoothstep(-0.30, 0.95, outward));
            float footprintDist = max(abs(tileLocal.x), abs(tileLocal.y));
            float lotContactAO = 1.0 - 0.24 * (1.0 - smoothstep(0.85, 1.62, footprintDist))
                * (1.0 - smoothstep(0.02, 0.18, hAboveGround));
            float podiumCreaseAO = 1.0 - 0.16 * (1.0 - smoothstep(0.60, 1.25, footprintDist))
                * smoothstep(0.20, 0.60, hAboveGround) * (1.0 - smoothstep(3.8, 4.6, hAboveGround));

            // Quality 1+: gentle directional wall-facing grounding so elevated hillside buildings also feel anchored.
            float hillWallShade = 1.0;
            if (_XCityQuality >= 0.5)
            {
                float hemi = saturate(normal.y * 0.5 + 0.5);
                hillWallShade = lerp(0.92, 1.0, hemi);
            }

            albedo *= lerp(lotContactAO * podiumCreaseAO, groundAO * innerCornerAO * hillWallShade, wallMask);

            float wallU = abs(normal.x) > abs(normal.z) ? position.z : position.x;
            float row = position.y * 7.8;
            float course = wallU * 4.4 + fmod(floor(row), 2.0) * 0.5;
            float2 roofUV = position.xz * 4.6;
            float slopeZ = step(abs(normal.x), abs(normal.z));
            float roofRow = lerp(roofUV.x, roofUV.y, slopeZ);
            float roofColumn = lerp(roofUV.y, roofUV.x, slopeZ);
            float rowFootprint = fwidth(row);
            float columnFootprint = fwidth(wallU) * 4.4;
            float panelFootprint = fwidth(wallU) * 2.0;
            float roofFootprint = max(fwidth(roofUV.x), fwidth(roofUV.y));

            if (surface.surfaceType < 0.5) return albedo;
            if (surface.surfaceType < 1.5)
            {
                float mortar = max(Joint(row, rowFootprint, 0.032), Joint(course, columnFootprint, 0.023));
                float variation = frac(floor(course) * 0.381 + floor(row) * 0.617) - 0.5;
                float detail = 1.0 - smoothstep(0.18, 0.55, max(rowFootprint, columnFootprint));
                return albedo * (1.0 + variation * 0.11 * detail - mortar * 0.085);
            }
            if (surface.surfaceType < 2.5)
            {
                float seam = Joint(roofRow, roofFootprint, 0.035);
                float join = Joint(roofColumn * 0.5 + floor(roofRow) * 0.5, roofFootprint * 0.5, 0.018);
                float tile = frac(roofRow);
                fixed3 roofCol = albedo * (1.0 - max(seam, join) * 0.21 + tile * 0.055 *
                    (1.0 - smoothstep(0.12, 0.55, roofFootprint)));

                // Quality 2–3: subtle per-building roof color variation (consistent per 4-unit lot).
                if (_XCityQuality >= 1.5)
                {
                    float2 lotId = floor(position.xz * 0.25);
                    float rHash = Hash21(lotId + 7.13);
                    float rTemp = Hash21(lotId * 1.37 + 19.7);
                    fixed3 roofTint = lerp(fixed3(0.93, 0.96, 1.03), fixed3(1.06, 0.98, 0.92), rTemp);
                    roofCol *= roofTint * lerp(0.92, 1.07, rHash);
                }
                return roofCol;
            }

            float3 view = normalize(_WorldSpaceCameraPos.xyz - position);
            float facing = 1.0 - saturate(dot(normal, view));
            float horizon = saturate(reflect(-view, normal).y * 1.45 + 0.48);
            fixed3 reflectedSky = lerp(fixed3(0.22, 0.29, 0.32), fixed3(0.58, 0.70, 0.77), horizon);
            if (surface.surfaceType < 3.5)
                return lerp(albedo, reflectedSky, 0.19 + 0.49 * facing * facing);

            float seamPanel = Joint(wallU * 2.0, panelFootprint, 0.025);
            return lerp(albedo, reflectedSky, 0.17 + 0.32 * facing * facing) * (1.0 - seamPanel * 0.16);
        }
        #endif

        void surf(Input IN, inout SurfaceOutput output)
        {
            if (_XCityFade < 0.9999)
            {
                float threshold = Bayer4x4(IN.screenPos);
                if (_XCityFadeInvert > 0.5) threshold = 1.0 - threshold;
                clip(_XCityFade - threshold);
            }

            fixed3 albedo = IN.color.rgb * _Color.rgb;
            #if defined(XCITY_ARCHITECTURE)
            albedo = BuildingFinish(IN, albedo);
            // Info views: pale grey buildings so the overlay colours read clearly.
            albedo = lerp(albedo, fixed3(0.80, 0.82, 0.85), _XCityInfoView * 0.85);
            #else
            #if defined(XCITY_BACKDROP)
            if (IN.backdropData.x < 0.5 && distance(_WorldSpaceCameraPos.xyz, IN.worldPos) < 1350)
                albedo = NaturalGround(IN, albedo, IN.backdropData.w);
            #else
            albedo = IN.naturalGround > 0.5 ? NaturalGround(IN, albedo, IN.grassCoverage) : TerrainFinish(IN, albedo);
            #endif
            #endif

            fixed3 emission = fixed3(0, 0, 0);
            if (IN.color.a < 0.005)
            {
                emission = IN.color.rgb * lerp(0.12, 1.35, _XCityNight);
            }
            else if (IN.color.a < 0.025)
            {
                emission = IN.color.rgb * 1.45;
            }
            #if !defined(XCITY_ARCHITECTURE) && !defined(XCITY_BACKDROP)
            if (_XCityQuality >= 0.5 && IN.wetSurface > 0.5 && _XCityWetness > 0.001 && _XCityInfoView < 0.5)
            {
                float low = min(albedo.r, min(albedo.g, albedo.b));
                float high = max(albedo.r, max(albedo.g, albedo.b));
                float wet = _XCityWetness * (1.0 - smoothstep(0.09, 0.15, high - low))
                    * (1.0 - smoothstep(0.68, 0.78, high));
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
                float fresnel = 1.0 - saturate(dot(normalize(IN.worldNormal), viewDir));
                albedo *= 1.0 - wet * 0.28;
                emission += _XCitySkyHorizon.rgb * (wet * (0.045 + fresnel * fresnel * 0.28));
            }
            #endif
            #if defined(XCITY_ARCHITECTURE)
            if (_XCityNight > 0.01 && IN.surfaceType > 2.5 && IN.surfaceType < 3.5)
            {
                float3 room = floor(IN.worldPos * float3(1.55, 1.28, 1.55));
                float h = frac(sin(dot(room, float3(12.9898, 78.233, 37.719))) * 43758.5453);

                if (_XCityQuality < 0.5)
                {
                    float lit = step(0.30, h) * smoothstep(0.05 + h * 0.35, 0.50 + h * 0.35, _XCityNight);
                    fixed3 winColor = lerp(fixed3(1.0, 0.78, 0.44), fixed3(0.76, 0.91, 1.0), step(0.78, h));
                    emission += winColor * (lit * 0.96);
                }
                else
                {
                    // Static per-building & per-room hash (no time dependency -> zero flickering).
                    float bldgSeed = Hash21(floor(IN.worldPos.xz * 0.25) + 3.7);
                    float roomTint = Hash21(room.xz + room.y * 13.7);
                    float threshold = lerp(0.28, 0.52, bldgSeed);
                    float lit = step(threshold, h) * smoothstep(0.04 + h * 0.32, 0.46 + h * 0.32, _XCityNight);

                    // Diverse window palette: warm amber (homes), soft warm-white, cool blue-white (offices).
                    fixed3 warmAmber = fixed3(1.0, 0.71, 0.34);
                    fixed3 softWhite = fixed3(1.0, 0.90, 0.72);
                    fixed3 coolWhite = fixed3(0.72, 0.89, 1.0);
                    fixed3 winColor = lerp(warmAmber, softWhite, smoothstep(0.25, 0.62, roomTint));
                    winColor = lerp(winColor, coolWhite, step(0.76, frac(roomTint + bldgSeed * 0.45)));

                    float intensity = lerp(0.68, 1.14, frac(h * 11.3));
                    emission += winColor * (lit * intensity);
                }
            }
            #endif

            #if defined(XCITY_BACKDROP) && !defined(XCITY_ARCHITECTURE)
            if (IN.backdropData.x > 0.001)
            {
                // The coarse skirt shares this pass with land. Match the flat water pass at
                // Low and keep only its depth and horizon colours at higher graphics levels.
                float shore = saturate(IN.backdropData.y / IN.backdropData.x);
                float fresh = saturate(IN.backdropData.z / IN.backdropData.x);
                float night = saturate(_XCityNight);
                float upLight = saturate(_WorldSpaceLightPos0.y);
                fixed3 lit = ShadeSH9(float4(0, 1, 0, 1)) + _LightColor0.rgb * upLight;
                fixed3 water;
                if (_XCityQuality < 0.5)
                {
                    float rim = smoothstep(0.75, 1, shore) * (1 - fresh);
                    water = lerp(_XCityWaterDeep.rgb, _XCityWaterShallow.rgb, rim * 0.75) * lerp(1, 0.54, night);
                }
                else
                {
                    fixed3 deep = lerp(_XCityWaterDeep.rgb, fixed3(0.18, 0.27, 0.35), (1 - fresh) * (1 - shore) * 0.42);
                    water = lerp(deep, _XCityWaterShallow.rgb, smoothstep(0.06, 0.92, shore));
                    water *= lerp(1, 0.50, night);
                }
                float weight = smoothstep(0.4, 0.95, IN.backdropData.x);
                emission = lerp(emission, water * lit, weight);
                albedo *= 1 - weight;
            }
            #endif
            output.Albedo = lerp(albedo, fixed3(1, 0.075, 0.065), _XCityInvalidPlacement * 0.82);
            output.Emission = emission * (1.0 - _XCityInvalidPlacement);
            output.Alpha = _XCityOpacity;
        }
        ENDCG
    }
}
