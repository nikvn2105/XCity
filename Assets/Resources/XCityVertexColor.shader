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
        [HideInInspector] _XCityZTest ("Depth test", Float) = 4
        [HideInInspector] _XCityOpacity ("Opacity", Range(0, 1)) = 1
        [HideInInspector] _XCityInvalidPlacement ("Invalid placement", Float) = 0
        [HideInInspector] _XCityGhostTint ("Ghost tint", Color) = (0,0,0,0)
        [HideInInspector] _InstanceStrobe ("Instance Strobe", Float) = 0
        [HideInInspector] _InstancePhase ("Instance Phase", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Blend [_XCitySrcBlend] [_XCityDstBlend]
        ZWrite [_XCityZWrite]
        ZTest [_XCityZTest]
        CGPROGRAM
        #pragma surface surf Lambert vertex:vert addshadow keepalpha
        #pragma target 3.0
        #pragma multi_compile_instancing
        #pragma multi_compile_local _ XCITY_ARCHITECTURE
        #pragma multi_compile_local _ XCITY_BACKDROP

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
            UNITY_DEFINE_INSTANCED_PROP(float, _InstanceStrobe)
            UNITY_DEFINE_INSTANCED_PROP(float, _InstancePhase)
        UNITY_INSTANCING_BUFFER_END(Props)

        float _XCityFade;
        float _XCityFadeInvert;
        float _XCityOpacity;
        float _XCityInvalidPlacement;
        fixed4 _XCityGhostTint;
        float _XCityTime;
        float _XCityNight;
        float _XCityInfoView;
        float _XCityQuality;
        float _XCityWetness;
        float _XCityLowMist;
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
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(Input, data);
            #if defined(XCITY_ARCHITECTURE)
            data.surfaceType = v.texcoord1.x;
            // Glazing (3) sits 2 cm proud of its wall. Pull it along the view ray (screen position
            // unchanged) by a fraction of its distance so depth precision never lets the wall win.
            if (abs(v.texcoord1.x - 3.0) < 0.5)
            {
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                wp = lerp(wp, _WorldSpaceCameraPos, 0.0005);
                v.vertex.xyz = mul(unity_WorldToObject, float4(wp, 1.0)).xyz;
            }
            #elif defined(XCITY_BACKDROP)
            data.backdropData = float4(v.texcoord2.xyz, v.color.a);
            v.color.a = 1.0;
            #else
            data.wetSurface = v.texcoord1.y;
            data.naturalGround = step(4.5, v.texcoord1.x);
            data.grassCoverage = v.color.a * data.naturalGround;
            // Terrain uses vertex alpha for grass coverage. Restore opaque terrain before sway and emission.
            v.color.a = lerp(v.color.a, 1.0, data.naturalGround);
            float strobePhase = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceStrobe);
            if (strobePhase > 0.5 && v.texcoord1.x > 0.5 && v.texcoord1.x < 2.5)
            {
                float isActive = 1.0 - step(0.5, abs(v.texcoord1.x - strobePhase));
                v.color.rgb *= lerp(0.22, 1.0, isActive);
                v.color.a = lerp(1.0, v.color.a, isActive);
            }
            float walkPhase = UNITY_ACCESS_INSTANCED_PROP(Props, _InstancePhase);
            if (walkPhase > 0.001)
            {
                float stride = sin(walkPhase);
                float swingZ = v.texcoord.x * stride;
                float bobMask = v.texcoord.y;
                v.vertex.z += swingZ;
                v.vertex.y += (abs(stride) * 0.055 + abs(swingZ) * 0.12) * bobMask;
            }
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
        fixed3 NaturalGround(Input surface, fixed3 albedo, float coverage, fixed3 tintRgb, float footprint)
        {
            float detailEnable = 1.0 - saturate(_XCityInfoView);
            float2 pos = surface.worldPos.xz;
            float3 n = normalize(surface.worldNormal);

            // Anti-aliased pixel-footprint fades so high-frequency grain is crisp up close with zero altitude shimmer.
            float midFade = (1.0 - smoothstep(0.65, 2.8, footprint)) * detailEnable;
            float fineFade = (1.0 - smoothstep(0.18, 0.75, footprint)) * detailEnable;

            // Non-grid-aligned macro meadow warp (seamless with distant backdrop).
            float2 diagonal = float2(pos.x * 0.8 - pos.y * 0.6, pos.x * 0.6 + pos.y * 0.8);
            float warp = ValueNoise2D(diagonal * 0.022 + 41.7) - 0.5;
            float broad = ValueNoise2D(diagonal * 0.029 + float2(warp, -warp) * 1.7);
            float local = ValueNoise2D(diagonal * 0.095 + float2(-warp, warp) * 2.6 + 17.2);
            float shade = smoothstep(0.24, 0.78, broad * 0.68 + local * 0.32);

            // Medium clump and anti-aliased high-frequency turf/sand/rock grain + 2-tap directional micro-relief.
            float2 rotMid = float2(pos.x * 0.39 + pos.y * 0.92, -pos.x * 0.92 + pos.y * 0.39);
            float2 rotFine = float2(pos.x * 0.71 - pos.y * 0.70, pos.x * 0.70 + pos.y * 0.71);
            float clumpN = midFade > 0.005 ? ValueNoise2D(rotMid * 0.52 + 11.3) : 0.5;
            float grainN = 0.5;
            float microN = 0.5;
            float relief = 0.0;
            if (fineFade > 0.005)
            {
                float2 gUV = rotFine * 3.2;
                grainN = ValueNoise2D(gUV);
                float grainShift = ValueNoise2D(gUV + float2(0.28, 0.22));
                relief = (grainN - grainShift) * fineFade;
                microN = ValueNoise2D(rotMid * 7.5 + 29.1);
            }

            // Grounded CS2-style natural meadow greens (avoiding neon yellow-green glare).
            fixed3 groundVariation = lerp(fixed3(0.84, 0.89, 0.91), fixed3(1.04, 1.03, 0.97), shade);
            fixed3 grass = lerp(fixed3(0.27, 0.37, 0.21), fixed3(0.41, 0.48, 0.27), shade);
            float turfMod = (clumpN - 0.5) * 0.16 * midFade
                + (grainN - 0.5) * 0.15 * fineFade
                + (microN - 0.5) * 0.11 * fineFade
                + relief * 0.26;
            grass *= (1.0 + turfMod);

            float soilSpeck = smoothstep(0.73, 0.93, clumpN * 0.45 + grainN * 0.35 + microN * 0.20) * fineFade;
            grass = lerp(grass, fixed3(0.36, 0.32, 0.23), soilSpeck * 0.24);

            if (_XCityQuality >= 2.5)
            {
                float sunDapple = smoothstep(0.58, 0.88, broad * 0.60 + clumpN * 0.40) * midFade;
                grass = lerp(grass, grass * fixed3(1.06, 1.04, 0.93), sunDapple * 0.24);
            }

            // Non-grass natural ground (sand, riverbank alluvium, soil, rock) gets crisp tactile grain + micro-relief.
            float sandRockMod = (clumpN - 0.5) * 0.12 * midFade
                + (grainN - 0.5) * 0.18 * fineFade
                + (microN - 0.5) * 0.14 * fineFade
                + relief * 0.30;
            fixed3 nonGrassScale = groundVariation * (1.0 + sandRockMod);

            // Replace only the grass contribution of the blended vertex tint (matched to TerrainChunkRendererV2.Grass).
            fixed3 grassBase = fixed3(92.0 / 255.0, 114.0 / 255.0, 66.0 / 255.0);
            fixed3 result = albedo * nonGrassScale
                + (grass - grassBase * nonGrassScale) * saturate(coverage) * tintRgb;

            // Slopes & cliffs above water: warm Vietnamese highland earth + stratified cool slate/granite rock.
            float aboveWater = smoothstep(-0.20, 0.35, surface.worldPos.y);
            float slope = 1.0 - saturate(n.y);
            float earthMask = smoothstep(0.08, 0.30, slope) * aboveWater * detailEnable;
            float rockMask = smoothstep(0.25, 0.52, slope) * aboveWater * detailEnable;
            if (earthMask > 0.005)
            {
                float strataN = ValueNoise2D(float2(surface.worldPos.y * 1.35 + broad * 1.8, (pos.x + pos.y) * 0.045));
                float strataShade = lerp(0.86, 1.12, strataN);
                float crevice = smoothstep(0.62, 0.92, 1.0 - grainN) * fineFade;

                fixed3 earthCol = fixed3(0.44, 0.35, 0.25) * strataShade
                    * (1.0 + (clumpN - 0.5) * 0.16 * midFade + relief * 0.28)
                    * (1.0 - crevice * 0.16);
                fixed3 rockCol = fixed3(0.39, 0.40, 0.42) * lerp(0.82, 1.14, strataN)
                    * (1.0 + (microN - 0.5) * 0.14 * fineFade + relief * 0.34)
                    * (1.0 - crevice * 0.24);

                result = lerp(result, earthCol * tintRgb, earthMask * 0.72);
                result = lerp(result, rockCol * tintRgb, rockMask * 0.86);
            }

            // Darkened damp shoreline transition band (< 0.9m above water level) for grounded riverbanks & beaches.
            float shoreBand = (1.0 - smoothstep(0.04, 0.90, surface.worldPos.y))
                * step(-0.15, surface.worldPos.y) * detailEnable;
            result *= lerp(fixed3(1.0, 1.0, 1.0), fixed3(0.76, 0.78, 0.75), shoreBand * 0.70);

            // Rain wetness deepens and enriches damp grass, earth, and sand smoothly.
            float rainWet = saturate(_XCityWetness) * detailEnable;
            result *= lerp(fixed3(1.0, 1.0, 1.0), fixed3(0.81, 0.85, 0.83), rainWet * 0.85);

            return result;
        }

        fixed3 TerrainFinish(Input surface, fixed3 albedo, float footprint)
        {
            // Only affect static terrain (a >= 0.995), never lights (a < 0.025) or swaying trees (0.05..0.995).
            float isTerrain = step(0.995, surface.color.a);
            float detailEnable = 1.0 - saturate(_XCityInfoView);

            // Detect grass strictly by dominant green channel (leaves asphalt, sidewalks, white/yellow lane paint untouched).
            float greenExcess = albedo.g - max(albedo.r, albedo.b);
            float grassMask = smoothstep(0.035, 0.11, greenExcess) * isTerrain * detailEnable;
            if (grassMask < 0.001) return albedo;

            float3 pos = surface.worldPos;
            float3 n = normalize(surface.worldNormal);

            float midFade = 1.0 - smoothstep(0.65, 2.8, footprint);
            float fineFade = 1.0 - smoothstep(0.18, 0.75, footprint);

            // Non-grid-aligned rotated coordinates so blotches never repeat on 1-unit map tiles.
            float2 rotMacro = float2(pos.x * 0.80 - pos.z * 0.60, pos.x * 0.60 + pos.z * 0.80) * 0.085;
            float macroN = ValueNoise2D(rotMacro);
            float2 rotMid = float2(pos.x * 0.39 + pos.z * 0.92, -pos.x * 0.92 + pos.z * 0.39);
            float clumpN = midFade > 0.005 ? ValueNoise2D(rotMid * 0.52 + 11.3) : 0.5;
            float2 rotFine = float2(pos.x * 0.71 - pos.z * 0.70, pos.x * 0.70 + pos.z * 0.71);
            float grainN = 0.5;
            float microN = 0.5;
            float relief = 0.0;
            if (fineFade > 0.005)
            {
                float2 gUV = rotFine * 3.2;
                grainN = ValueNoise2D(gUV);
                float grainShift = ValueNoise2D(gUV + float2(0.28, 0.22));
                relief = (grainN - grainShift) * fineFade;
                microN = ValueNoise2D(rotMid * 7.5 + 29.1);
            }

            // Harmonized CS2 meadow palette with crisp anti-aliased turf relief (no harsh double-desaturation).
            fixed3 baseGrass = albedo * fixed3(0.90, 0.93, 0.85);
            fixed3 warmPatch = baseGrass * fixed3(1.06, 1.02, 0.88);
            fixed3 deepPatch = baseGrass * fixed3(0.84, 0.94, 0.86);
            fixed3 grassCol = lerp(deepPatch, warmPatch, smoothstep(0.24, 0.76, macroN));
            float tuft = (clumpN - 0.5) * 0.15 * midFade
                + (grainN - 0.5) * 0.14 * fineFade
                + (microN - 0.5) * 0.10 * fineFade
                + relief * 0.24;
            grassCol *= (1.0 + tuft);

            float soilSpeck = smoothstep(0.74, 0.93, clumpN * 0.45 + grainN * 0.35 + microN * 0.20) * fineFade;
            grassCol = lerp(grassCol, fixed3(0.36, 0.32, 0.23), soilSpeck * 0.22);

            if (_XCityQuality >= 2.5)
            {
                float sunDapple = smoothstep(0.58, 0.88, macroN * 0.62 + clumpN * 0.38) * midFade;
                grassCol = lerp(grassCol, grassCol * fixed3(1.06, 1.04, 0.93), sunDapple * 0.24);
            }

            // Slope detection from worldNormal.y -> warm highland earth on gentle slopes, stratified slate on steep cliffs.
            float slope = 1.0 - saturate(n.y);
            float earthMask = smoothstep(0.08, 0.30, slope);
            float rockMask = smoothstep(0.25, 0.52, slope);

            fixed3 finalTerrain = grassCol;
            if (earthMask > 0.005)
            {
                float strataN = ValueNoise2D(float2(pos.y * 1.35 + macroN * 1.8, (pos.x + pos.z) * 0.045));
                float crevice = smoothstep(0.62, 0.92, 1.0 - grainN) * fineFade;

                fixed3 earthCol = fixed3(0.44, 0.35, 0.25) * lerp(0.86, 1.12, strataN)
                    * (1.0 + (clumpN - 0.5) * 0.15 * midFade + relief * 0.26)
                    * (1.0 - crevice * 0.16);
                fixed3 rockCol = fixed3(0.39, 0.40, 0.42) * lerp(0.82, 1.14, strataN)
                    * (1.0 + (microN - 0.5) * 0.14 * fineFade + relief * 0.32)
                    * (1.0 - crevice * 0.24);

                finalTerrain = lerp(finalTerrain, earthCol, earthMask * 0.74);
                finalTerrain = lerp(finalTerrain, rockCol, rockMask * 0.86);
            }

            // Rain wetness darkens and enriches damp turf/earth smoothly.
            finalTerrain *= lerp(fixed3(1.0, 1.0, 1.0), fixed3(0.81, 0.85, 0.83), saturate(_XCityWetness) * 0.85);

            return lerp(albedo, finalTerrain, grassMask);
        }

        #if !defined(XCITY_BACKDROP)
        fixed3 RoadAndSidewalkFinish(Input surface, fixed3 albedo, float footprint)
        {
            float isStatic = step(0.995, surface.color.a);
            float detailEnable = (1.0 - saturate(_XCityInfoView)) * isStatic;
            if (detailEnable < 0.001 || surface.worldNormal.y < 0.90) return albedo;

            float2 pos = surface.worldPos.xz;
            if (surface.wetSurface > 0.5)
            {
                float low = min(albedo.r, min(albedo.g, albedo.b));
                float high = max(albedo.r, max(albedo.g, albedo.b));
                float asphaltMask = (1.0 - smoothstep(0.09, 0.16, high - low))
                    * (1.0 - smoothstep(0.42, 0.54, high))
                    * smoothstep(0.10, 0.18, low);
                if (asphaltMask > 0.005)
                {
                    float fineFade = (1.0 - smoothstep(0.10, 0.55, footprint)) * detailEnable;
                    float midFade = (1.0 - smoothstep(0.45, 2.2, footprint)) * detailEnable;
                    float2 rotA = float2(pos.x * 0.78 - pos.y * 0.62, pos.x * 0.62 + pos.y * 0.78);
                    float macadam = midFade > 0.005 ? (ValueNoise2D(rotA * 0.42 + 19.4) - 0.5) * 0.10 * midFade : 0.0;
                    float grain = fineFade > 0.005 ? (ValueNoise2D(rotA * 4.6 + 5.7) - 0.5) * 0.16 * fineFade : 0.0;
                    float wear = 0.0;
                    if (_XCityQuality >= 0.5 && midFade > 0.005)
                    {
                        float trackX = sin(pos.x * 2.15) * 0.5 + 0.5;
                        float trackZ = sin(pos.y * 2.15) * 0.5 + 0.5;
                        float trackBlend = smoothstep(0.35, 0.65, ValueNoise2D(pos * 0.065 + 31.2));
                        wear = (lerp(trackX, trackZ, trackBlend) - 0.5) * 0.09 * midFade;
                    }
                    return albedo * (1.0 + (macadam + grain - wear) * asphaltMask);
                }
            }

            fixed3 paveRef = fixed3(167.0 / 255.0, 163.0 / 255.0, 151.0 / 255.0);
            fixed3 paveDelta = albedo - paveRef;
            float paveMask = (1.0 - smoothstep(0.0020, 0.0055, dot(paveDelta, paveDelta))) * detailEnable;
            if (paveMask > 0.005)
            {
                float tileFade = (1.0 - smoothstep(0.09, 0.48, footprint)) * paveMask;
                if (tileFade > 0.005)
                {
                    float2 tileUV = pos * 0.85;
                    float2 cell = floor(tileUV);
                    float2 d = abs(frac(tileUV + 0.5) - 0.5);
                    float edge = max(footprint * 0.85, 0.012);
                    float seam = max(
                        1.0 - smoothstep(0.020, 0.020 + edge, d.x),
                        1.0 - smoothstep(0.020, 0.020 + edge, d.y));
                    float tileTone = (Hash21(cell) - 0.5) * 0.07;
                    albedo *= 1.0 + (tileTone - seam * 0.11) * tileFade;
                }
            }
            return albedo;
        }
        #endif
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

            // Quality 1+: gentle directional wall-facing grounding so elevated hillside buildings also feel anchored.
            // Per-building ground AO and roof tint are baked directly into vertex colors in BuildingRendererV2.
            float wallMask = 1.0 - saturate(abs(normal.y));
            if (_XCityQuality >= 0.5)
            {
                float hemi = saturate(normal.y * 0.5 + 0.5);
                float hillWallShade = lerp(0.92, 1.0, hemi);
                albedo *= lerp(1.0, hillWallShade, wallMask);
            }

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
                return albedo * (1.0 - max(seam, join) * 0.21 + tile * 0.055 *
                    (1.0 - smoothstep(0.12, 0.55, roofFootprint)));
            }

            float3 view = normalize(_WorldSpaceCameraPos.xyz - position);
            float facing = 1.0 - saturate(dot(normal, view));
            float horizon = saturate(reflect(-view, normal).y * 1.45 + 0.48);
            fixed3 reflectedSky = lerp(fixed3(0.22, 0.29, 0.32), fixed3(0.58, 0.70, 0.77), horizon);
            if (surface.surfaceType < 3.5)
                return lerp(albedo, reflectedSky, 0.19 + 0.49 * facing * facing);
            if (surface.surfaceType > 4.5)
                return lerp(albedo, reflectedSky, 0.12 + 0.22 * facing * facing);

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

            fixed3 tintRgb = UNITY_ACCESS_INSTANCED_PROP(Props, _Color).rgb;
            fixed3 albedo = IN.color.rgb * tintRgb;
            #if defined(XCITY_ARCHITECTURE)
            albedo = BuildingFinish(IN, albedo);
            // Info views: pale grey buildings so the overlay colours read clearly.
            albedo = lerp(albedo, fixed3(0.80, 0.82, 0.85), _XCityInfoView * 0.85);
            #else
            float groundFootprint = max(fwidth(IN.worldPos.x), fwidth(IN.worldPos.z));
            #if defined(XCITY_BACKDROP)
            if (IN.backdropData.x < 0.5 && distance(_WorldSpaceCameraPos.xyz, IN.worldPos) < 1350)
                albedo = NaturalGround(IN, albedo, IN.backdropData.w, tintRgb, groundFootprint);
            #else
            albedo = IN.naturalGround > 0.5
                ? NaturalGround(IN, albedo, IN.grassCoverage, tintRgb, groundFootprint)
                : RoadAndSidewalkFinish(IN, TerrainFinish(IN, albedo, groundFootprint), groundFootprint);
            #endif
            #endif

            fixed3 emission = fixed3(0, 0, 0);
            if (IN.color.a < 0.005)
            {
                emission = IN.color.rgb * lerp(0.12, 1.75, _XCityNight);
            }
            else if (IN.color.a < 0.025)
            {
                emission = IN.color.rgb * 1.45;
            }
            #if !defined(XCITY_ARCHITECTURE) && !defined(XCITY_BACKDROP)
            UNITY_BRANCH if (_XCityQuality >= 0.5 && IN.wetSurface > 0.5 && _XCityWetness > 0.001 && _XCityInfoView < 0.5)
            {
                float low = min(albedo.r, min(albedo.g, albedo.b));
                float high = max(albedo.r, max(albedo.g, albedo.b));
                float wet = _XCityWetness * (1.0 - smoothstep(0.09, 0.15, high - low))
                    * (1.0 - smoothstep(0.68, 0.78, high));
                float patch = ValueNoise2D(IN.worldPos.xz * float2(0.87, 1.14));
                float edge = max(0.025, fwidth(patch));
                float puddle = smoothstep(0.62 - edge, 0.62 + edge, patch);
                float3 viewDir = normalize(UnityWorldSpaceViewDir(IN.worldPos));
                float3 normal = normalize(IN.worldNormal);
                float grazing = 1.0 - saturate(dot(normal, viewDir));
                float grazing2 = grazing * grazing;
                float fresnel = 0.04 + 0.96 * grazing2 * grazing2 * grazing;
                float gloss = wet * lerp(0.38, 1.0, puddle);
                albedo *= 1.0 - wet * lerp(0.22, 0.42, puddle);
                float sky = saturate(reflect(-viewDir, normal).y);
                emission += _XCitySkyHorizon.rgb * gloss * (0.06 + fresnel * 0.48) * lerp(1.0, 0.64, sky);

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
                    if (_XCityQuality >= 1.5 && lit > 0.001)
                    {
                        // Lightweight 2-layer parallax interior depth (ceiling/floor bounce + Venetian blinds, ALU-only).
                        float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
                        float3 n = normalize(IN.worldNormal);
                        float nDotV = max(abs(dot(n, viewDir)), 0.25);
                        float useZ = step(abs(n.z), abs(n.x));
                        float wallU = lerp(IN.worldPos.x, IN.worldPos.z, useZ);
                        float viewU = lerp(viewDir.x, viewDir.z, useZ);
                        float invN = 0.45 / nDotV;
                        float paraV = frac((IN.worldPos.y - viewDir.y * invN) * 0.32);
                        float paraU = frac((wallU - viewU * invN) * 0.50);
                        float roomDepth = lerp(0.62, 1.18, smoothstep(0.15, 0.85, paraV)) * (0.88 + 0.12 * step(0.18, paraU));
                        float blindDrop = frac(h * 5.7) * 0.62;
                        float blindMask = step(1.0 - blindDrop, frac(IN.worldPos.y * 0.32)) * step(0.45, roomTint);
                        float slats = 0.76 + 0.24 * step(0.45, frac(IN.worldPos.y * 4.5));
                        intensity *= roomDepth * lerp(1.0, 0.52 * slats, blindMask);
                    }
                    emission += winColor * (lit * intensity);
                }
            }
            else if (_XCityNight > 0.01 && IN.surfaceType > 4.5 && IN.surfaceType < 5.5)
            {
                // Illuminated Vietnamese commercial signage, awnings, and ground-floor storefronts.
                float signSeed = Hash21(floor(IN.worldPos.xz * 0.35) + 7.1);
                float nightRamp = smoothstep(0.05 + signSeed * 0.18, 0.42 + signSeed * 0.18, _XCityNight)
                    * (1.0 - saturate(_XCityInfoView));
                fixed3 warmGold = fixed3(1.0, 0.74, 0.32);
                fixed3 neonCoral = fixed3(1.0, 0.36, 0.22);
                fixed3 neonCyan = fixed3(0.45, 0.88, 1.0);
                fixed3 accent = lerp(warmGold, neonCoral, step(0.42, signSeed));
                accent = lerp(accent, neonCyan, step(0.76, signSeed));
                fixed3 signGlow = lerp(albedo * 1.45, accent, 0.42);
                float strength = lerp(0.82, 1.25, frac(signSeed * 7.3));
                emission += signGlow * (nightRamp * strength);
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
            fixed3 finalAlbedo = lerp(albedo, fixed3(1, 0.075, 0.065), _XCityInvalidPlacement * 0.82);
            fixed3 finalEmission = emission * (1.0 - _XCityInvalidPlacement);
            if (_XCityGhostTint.a > 0.001)
            {
                finalAlbedo = lerp(finalAlbedo, _XCityGhostTint.rgb, _XCityGhostTint.a * 0.42);
                finalEmission += _XCityGhostTint.rgb * (_XCityGhostTint.a * lerp(0.38, 0.72, saturate(_XCityNight)));
            }
            if (_XCityLowMist > 0.001 && _XCityInfoView < 0.5)
            {
                float mistBand = 1.0 - smoothstep(-1.0, 14.0, IN.worldPos.y);
                float mistDist = smoothstep(14.0, 110.0, length(_WorldSpaceCameraPos.xyz - IN.worldPos));
                float heightFog = saturate(mistBand * mistDist * _XCityLowMist * 0.62);
                finalAlbedo *= (1.0 - heightFog);
                finalEmission = finalEmission * (1.0 - heightFog) + _XCitySkyHorizon.rgb * heightFog;
            }
            output.Albedo = finalAlbedo;
            output.Emission = finalEmission;
            output.Alpha = _XCityOpacity;
        }
        ENDCG
    }
}
