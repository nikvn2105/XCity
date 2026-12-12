using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum RoadKind : byte { Street, OneWay, Boulevard, Avenue, Pedestrian, Highway, HighwayRamp }
    public enum RoadElevationMode : byte { Ground, Elevated, Bridge, Tunnel }

    public enum RoadBridgeStyle : byte { Legacy, Automatic, ConcreteGirder, SteelArch, SteelTruss, TwinTowerCableStayed }

    public readonly struct RoadBridgeDesign
    {
        public readonly RoadBridgeStyle Style;
        internal readonly float From, To, SpanLength;

        internal RoadBridgeDesign(RoadBridgeStyle style, float from, float to, float spanLength)
        {
            Style = style;
            From = from;
            To = to;
            SpanLength = spanLength;
        }

        internal static RoadBridgeDesign Restore(RoadBridgeStyle style, float from, float to, float length) =>
            IsSelectable(style) &&
            float.IsFinite(length) && length > 0 && from >= 0 && to <= 1 && to > from
                ? new RoadBridgeDesign(style, from, to, length) : default;

        internal static bool IsSelectable(RoadBridgeStyle style) => style is
            RoadBridgeStyle.ConcreteGirder or RoadBridgeStyle.SteelArch or
            RoadBridgeStyle.SteelTruss or RoadBridgeStyle.TwinTowerCableStayed;

        internal const float StructureOffset = .42f;
        internal const float TrussBottom = .40f;
        internal const float TrussHeight = 6.6f;
        internal const float TowerOffset = 1.05f;
        internal const float TowerSetback = 2.75f;
        internal const float CableInset = .91f;
        internal float TowerHeight => Math.Clamp(SpanLength * .24f, 29f, 65f);
        internal int TrussPanels => Math.Max(5, (int)MathF.Ceiling(SpanLength / 7f));
        internal float StructureHeight(float t) => Style switch
        {
            RoadBridgeStyle.SteelArch => ArchHeight(t),
            RoadBridgeStyle.SteelTruss => TrussHeight,
            RoadBridgeStyle.TwinTowerCableStayed =>
                TowerHeight * Math.Max(0, 1f - 2f * Math.Min(t, 1f - t)) + .6f,
            _ => 0f
        };

        internal float Position(float t) => From + (To - From) * t;
        internal RoadBridgeDesign Section(float from, float to) => Style == RoadBridgeStyle.Legacy
            ? default : new RoadBridgeDesign(Style, Position(from), Position(to), SpanLength);
        internal float ArchHeight(float t) => Math.Clamp(SpanLength * .18f, 4f, 25f) * 4 * t * (1 - t);
    }
    [Flags] public enum RoadLaneAgents : byte
    {
        None = 0, Car = 1, Service = 2, Bus = 4, Freight = 8, Pedestrian = 16, Bicycle = 32, Tram = 64,
        AllVehicles = Car | Service | Bus | Freight
    }
    [Flags] public enum RoadEditFlags : uint
    {
        None = 0,
        SolidCenterLine = 1,
        NoLeftTurnStart = 2,
        NoLeftTurnEnd = 4,
        BusBayLeft = 8,
        BusBayRight = 16,
        ForceTrafficLightStart = 32,
        ForceTrafficLightEnd = 64,
        ReverseOneWay = 128,
        NoCurbParking = 256,
        BusLane = 512,
        NoCrosswalkStart = 1024,
        NoCrosswalkEnd = 2048,
        StopSignStart = 4096,
        StopSignEnd = 8192,
        OpenMedian = 16384,
        DetachedAccess = 32768,
        YieldStart = 65536,
        YieldEnd = 131072,
        BikeLane = 262144,
        TramTrack = 524288,
        PedestrianOverpassStart = 1048576,
        PedestrianOverpassEnd = 2097152,
        // Set with OpenMedian: the cut spans the whole usable edge instead of a centered 16 m gap.
        OpenMedianFull = 4194304,
        ShapedHighwayRamp = 1 << 23,
        HighwayRampShoulderStart = 1 << 24,
        HighwayRampShoulderEnd = 1 << 25
    }
    public readonly struct LaneSpec
    {
        public readonly float LateralOffset, Width;
        public readonly bool Forward;
        public readonly RoadLaneAgents AllowedAgents;
        public LaneSpec(float offset, float width, bool forward, RoadLaneAgents allowed)
            => (LateralOffset, Width, Forward, AllowedAgents) = (offset, width, forward, allowed);
    }
    public sealed class RoadProfile
    {
        public const float DefaultParkingShoulder = 2.2f;
        internal const RoadEditFlags RampGeometryFlags = RoadEditFlags.ShapedHighwayRamp |
            RoadEditFlags.HighwayRampShoulderStart | RoadEditFlags.HighwayRampShoulderEnd;
        public const float DefaultGradingMargin = 1.25f;
        public const float DefaultGradingEmbankment = 3.5f;
        public const float MedianOpeningLength = 16f;
        public const float MedianFullOpenThreshold = 20f;
        public const float SidewalkCenterFraction = 0.55f;
        public const float SidewalkOuterClearance = 0.45f;
        public const float StreetlightCurbInset = 0.22f;
        public const float StreetlightArmReach = 0.55f;
        public const byte LaneCountMask = 0x0F;
        public const byte TreesFlag = 1 << 4;
        public const byte WidePedestrianFlag = 1 << 5;
        public const byte OneWayHighwayFlag = 1 << 5;
        public const byte CustomProfileMask = LaneCountMask | TreesFlag | WidePedestrianFlag;

        public RoadKind Kind { get; }
        public float HalfWidth { get; }
        public float RoadwayHalfWidth { get; }
        internal float ZoneLayoutHalfWidth { get; }
        public float TravelHalfWidth { get; }
        public float MedianHalfWidth { get; }
        public bool HasMedian => MedianHalfWidth > 0f;
        public bool IsOneWay { get; }
        public float ParkingShoulder { get; }
        public bool CurbParkingAllowed { get; }
        public float SidewalkWidth { get; }
        public float MinTurnRadius { get; }
        public float MaxGrade { get; }
        public bool AllowsZoning { get; }
        public bool HasTreesDecoration { get; }
        public bool HasBikeLane { get; }
        public bool HasTramTrack { get; }
        public float CostPerMeter { get; }
        public float UpkeepPerMeter { get; }
        public float SpeedLimit { get; } // km/h
        private readonly LaneSpec[] _lanes;
        public ReadOnlySpan<LaneSpec> Lanes => _lanes;

        public static bool SupportsCurbParking(RoadKind kind) =>
            kind is RoadKind.Street or RoadKind.OneWay or RoadKind.Boulevard or RoadKind.Avenue;

        public static bool SupportsBikeLane(RoadKind kind) =>
            kind is RoadKind.Street or RoadKind.OneWay or RoadKind.Boulevard or RoadKind.Avenue;

        public static bool SupportsTramTrack(RoadKind kind) =>
            kind is RoadKind.Boulevard or RoadKind.Avenue;

        public static bool IsTramLane(in LaneSpec lane) =>
            (lane.AllowedAgents & RoadLaneAgents.Tram) != 0;

        public static RoadProfile Get(RoadKind kind) => Profiles[(int)kind];

        public static RoadProfile Get(in RoadEdge edge) => Get(edge.Kind, edge.LaneFlags, edge.EditFlags);

        // Flags that describe the road body rather than one junction end: route and span edits copy only these.
        public const RoadEditFlags CorridorFlags = RoadEditFlags.SolidCenterLine | RoadEditFlags.BusBayLeft |
            RoadEditFlags.BusBayRight | RoadEditFlags.NoCurbParking | RoadEditFlags.BusLane | RoadEditFlags.OpenMedian |
            RoadEditFlags.OpenMedianFull | RoadEditFlags.BikeLane | RoadEditFlags.TramTrack;

        public static bool TryGetMedianOpeningSpan(in RoadEdge edge, float startTrim, float endTrim, out float cutStart, out float cutEnd)
        {
            cutStart = 0f;
            cutEnd = 0f;
            if (!edge.OpenMedian || Get(edge).MedianHalfWidth <= 0f) return false;
            float usableStart = MathF.Max(0f, startTrim);
            float usableEnd = MathF.Min(edge.Length, edge.Length - MathF.Max(0f, endTrim));
            float usable = usableEnd - usableStart;
            if (usable <= 0.1f) return false;
            if (usable <= MedianFullOpenThreshold || (edge.EditFlags & RoadEditFlags.OpenMedianFull) != 0)
            {
                cutStart = usableStart;
                cutEnd = usableEnd;
                return true;
            }
            float mid = (usableStart + usableEnd) * 0.5f;
            float half = MedianOpeningLength * 0.5f;
            cutStart = MathF.Max(usableStart, mid - half);
            cutEnd = MathF.Min(usableEnd, mid + half);
            return cutEnd > cutStart + 0.1f;
        }

        public float GetGradingHalfWidth(float margin = DefaultGradingMargin) => HalfWidth + margin;

        /// <summary>
        /// Lateral distance from road centerline to the pedestrian walking centerline.
        /// Placed cleanly inside the sidewalk away from both the curb-side streetlight pole
        /// and the outer edge / bridge guardrail.
        /// </summary>
        public static float SidewalkCenterOffset(RoadProfile profile)
        {
            if (profile == null) return 0f;
            if (profile.SidewalkWidth <= 0f) return profile.RoadwayHalfWidth;
            float desired = profile.RoadwayHalfWidth + profile.SidewalkWidth * SidewalkCenterFraction;
            float maxSafe = profile.HalfWidth - MathF.Min(SidewalkOuterClearance, profile.SidewalkWidth * 0.45f);
            return MathF.Min(desired, maxSafe);
        }

        /// <summary>
        /// Returns true when streetlights should sit on the center raised median
        /// rather than along the sidewalk curb edge.
        /// </summary>
        public static bool UsesCenterMedianStreetlights(RoadProfile profile, in RoadEdge edge) =>
            profile != null && profile.MedianHalfWidth > 0.4f && !edge.OpenMedian;

        /// <summary>
        /// Lateral distance from road centerline to the streetlight pole foot.
        /// Divided roads with a physical raised median use 0; non-divided roads with sidewalks
        /// place the pole cleanly at the curb edge, leaving the pedestrian walkway unobstructed.
        /// </summary>
        public static float StreetlightLateralOffset(RoadProfile profile, bool divided)
        {
            if (profile == null || divided) return 0f;
            if (profile.SidewalkWidth <= 0f) return profile.RoadwayHalfWidth;
            return profile.RoadwayHalfWidth + MathF.Min(StreetlightCurbInset, profile.SidewalkWidth * 0.22f);
        }

        public static byte EncodeLaneFlags(byte existingFlags, int laneCount, bool hasTrees, bool widePedestrian = false, bool oneWayHighway = false)
        {
            byte preserved = (byte)(existingFlags & ~CustomProfileMask);
            byte count = (byte)Math.Clamp(laneCount, 0, 15);
            if (hasTrees) preserved |= TreesFlag;
            if (widePedestrian) preserved |= WidePedestrianFlag;
            if (oneWayHighway) preserved |= OneWayHighwayFlag;
            return (byte)(preserved | count);
        }

        public static byte EncodeOneWayHighwayFlags(int laneCount, byte existingFlags = 0) =>
            EncodeLaneFlags(existingFlags, Math.Clamp(laneCount, 2, 4), hasTrees: false, widePedestrian: false, oneWayHighway: true);

        public static int DefaultLaneCount(RoadKind kind) => Profiles[(int)kind]._lanes.Length;

        public static int LaneCountOf(RoadKind kind, byte laneFlags)
        {
            int custom = laneFlags & LaneCountMask;
            if (kind == RoadKind.Highway && (laneFlags & OneWayHighwayFlag) != 0)
                return custom == 0 ? 2 : Math.Clamp(custom, 2, 4);
            if (custom == 0) return DefaultLaneCount(kind);
            return kind switch
            {
                RoadKind.Highway => custom >= 6 ? 6 : 4,
                RoadKind.HighwayRamp => Math.Clamp(custom, 1, 2),
                RoadKind.OneWay => Math.Clamp(custom, 1, 3),
                RoadKind.Pedestrian => 2,
                _ => custom >= 6 ? 6 : custom >= 4 ? 4 : 2
            };
        }

        public static bool HasTrees(RoadKind kind, byte laneFlags) =>
            (laneFlags & TreesFlag) != 0 || kind == RoadKind.Boulevard || kind == RoadKind.Avenue;

        public static bool IsWidePedestrian(RoadKind kind, byte laneFlags) =>
            kind == RoadKind.Pedestrian && (laneFlags & WidePedestrianFlag) != 0;

        public static bool IsOneWayHighway(RoadKind kind, byte laneFlags) =>
            kind == RoadKind.Highway && (laneFlags & OneWayHighwayFlag) != 0;

        public static RoadProfile Get(RoadKind kind, byte laneFlags, RoadEditFlags editFlags = RoadEditFlags.None)
        {
            byte customBits = (byte)(laneFlags & CustomProfileMask);
            bool busLane = (editFlags & RoadEditFlags.BusLane) != 0 &&
                kind != RoadKind.Highway && kind != RoadKind.HighwayRamp && kind != RoadKind.Pedestrian;
            bool noCurbParking = SupportsCurbParking(kind) && (editFlags & RoadEditFlags.NoCurbParking) != 0;
            bool bikeLane = SupportsBikeLane(kind) && (editFlags & RoadEditFlags.BikeLane) != 0;
            bool tramTrack = SupportsTramTrack(kind) && (editFlags & RoadEditFlags.TramTrack) != 0;
            if (customBits == 0 && !busLane && !noCurbParking && !bikeLane && !tramTrack)
                return Profiles[(int)kind];

            int count = LaneCountOf(kind, laneFlags);
            bool trees = HasTrees(kind, laneFlags);
            bool widePed = IsWidePedestrian(kind, laneFlags);
            bool oneWayHighway = IsOneWayHighway(kind, laneFlags);
            if (!busLane && !noCurbParking && !bikeLane && !tramTrack && !oneWayHighway && count == DefaultLaneCount(kind) &&
                trees == (kind == RoadKind.Boulevard || kind == RoadKind.Avenue) && !widePed)
                return Profiles[(int)kind];

            int options = (tramTrack ? 64 : 0) | (oneWayHighway ? 32 : 0) | (bikeLane ? 16 : 0) | (trees ? 8 : 0) | (widePed ? 4 : 0) | (busLane ? 2 : 0) | (noCurbParking ? 1 : 0);
            int key = ((int)kind << 13) | (count << 7) | options;
            var spec = (kind, count, options);
            lock (CacheSync)
            {
                // iOS builds handed back the first custom profile for every key, so a hit must prove it was built for this request.
                if (CustomCache.TryGetValue(key, out var cached) && cached._customSpec == spec) return cached;
                if (cached != null)
                    LastLaneTrace = $"key={key} want={spec} got={cached._customSpec} lanes={cached._lanes.Length} cache={CustomCache.Count}";
                var built = BuildCustom(kind, count, trees, widePed, oneWayHighway, busLane, noCurbParking, bikeLane, tramTrack);
                built._customSpec = spec;
                CustomCache[key] = built;
                return built;
            }
        }

        private (RoadKind Kind, int Count, int Options) _customSpec;

        // shortcut: temporary trace for the device-only lane bug; delete together with LaneProbe.
        public static string LastLaneTrace { get; private set; } = "";

        private static RoadProfile BuildCustom(RoadKind kind, int count, bool trees, bool widePed, bool oneWayHighway, bool busLane, bool noCurbParking, bool bikeLane, bool tramTrack)
        {
            if (kind == RoadKind.Pedestrian)
            {
                float laneW = widePed ? 3.5f : 2f;
                float sidewalk = widePed ? 1.5f : 1f;
                float cost = widePed ? 24f : 15f;
                float upkeep = widePed ? .10f : .06f;
                return new RoadProfile(kind, 2, laneW, 0, 0, sidewalk, false, true, 3, .15f, cost, upkeep, 10,
                    RoadLaneAgents.Pedestrian | RoadLaneAgents.Service, trees);
            }
            if (kind == RoadKind.Highway)
            {
                if (oneWayHighway)
                {
                    int lanes = Math.Clamp(count, 2, 4);
                    float cost = lanes * 18f;
                    float upkeep = lanes * .11f;
                    return new RoadProfile(kind, lanes, 3.75f, 0f, 1.5f, 0f, true, false, 45f, .07f, cost, upkeep, 100f,
                        RoadLaneAgents.AllVehicles);
                }
                float twoWayCost = count >= 6 ? 115f : 80f;
                float twoWayUpkeep = count >= 6 ? .65f : .48f;
                return new RoadProfile(kind, count, 3.75f, 1.5f, 2f, 0f, false, false, 60f, .07f, twoWayCost, twoWayUpkeep, 100f,
                    RoadLaneAgents.AllVehicles);
            }
            if (kind == RoadKind.HighwayRamp)
            {
                float cost = count >= 2 ? 42f : 28f;
                float upkeep = count >= 2 ? .28f : .18f;
                return new RoadProfile(kind, count, 3.5f, 0f, 1f, 0f, true, false, 18f, .10f, cost, upkeep, 50f,
                    RoadLaneAgents.AllVehicles);
            }
            if (kind == RoadKind.OneWay)
            {
                float laneW = trees ? 3.25f : 3f;
                float sidewalk = trees ? 2f : 1.5f;
                float cost = OneWayPrice(count, trees);
                float upkeep = OneWayUpkeep(count, trees);
                float radius = count >= 3 ? 10f : 6f;
                float speed = count >= 3 ? 50f : 40f;
                return new RoadProfile(kind, count, laneW, 0f, 0f, sidewalk, true, true, radius, .15f,
                    cost, upkeep, speed, RoadLaneAgents.AllVehicles, trees, busLane && count >= 2, noCurbParking, bikeLane);
            }
            // Urban 2-way (Street, Boulevard, Avenue) parameterized across 2 / 4 / 6 lanes + optional trees.
            float median = count >= 4 ? 1f : 0f;
            float urbanLaneW = count >= 4 || trees ? 3.25f : 3f;
            float urbanSidewalk = count >= 4 || trees ? 2f : 1.5f;
            float urbanRadius = count >= 6 ? 15f : count >= 4 ? 12f : trees ? 9f : 6f;
            float urbanGrade = count >= 4 || trees ? .12f : .15f;
            float urbanCost = UrbanPrice(count, trees) + (tramTrack ? 18f : 0f);
            float urbanUpkeep = UrbanUpkeep(count, trees) + (tramTrack ? .15f : 0f);
            float urbanSpeed = count >= 6 ? 65f : count >= 4 ? 60f : trees ? 50f : 40f;
            return new RoadProfile(kind, count, urbanLaneW, median, 0f, urbanSidewalk, false, true,
                urbanRadius, urbanGrade, urbanCost, urbanUpkeep, urbanSpeed, RoadLaneAgents.AllVehicles, trees, busLane && count >= 4,
                noCurbParking, bikeLane, tramTrack);
        }

        private static float UrbanPrice(int count, bool trees) =>
            (count == 6 ? 28f : count == 4 ? 22f : 16f) + (trees ? 8f : 0f);

        private static float OneWayPrice(int count, bool trees) => count * 8f + (trees ? 10f : 0f);

        private static float UrbanUpkeep(int count, bool trees) => count switch
        {
            6 => trees ? .44f : .36f,
            4 => trees ? .30f : .24f,
            _ => trees ? .16f : .06f
        };

        private static float OneWayUpkeep(int count, bool trees) => count * .035f + (trees ? .08f : 0f);

        private RoadProfile(RoadKind kind, int count, float laneWidth, float median, float shoulder, float sidewalk,
            bool oneWay, bool zoning, float radius, float grade, float cost, float upkeep, float speed,
            RoadLaneAgents agents = RoadLaneAgents.AllVehicles, bool hasTrees = false, bool busLane = false,
            bool noCurbParking = false, bool bikeLane = false, bool tramTrack = false)
        {
            Kind = kind;
            MedianHalfWidth = median;
            IsOneWay = oneWay;
            SidewalkWidth = sidewalk;
            bool supportsParking = SupportsCurbParking(kind);
            ParkingShoulder = supportsParking ? DefaultParkingShoulder : 0f;
            CurbParkingAllowed = supportsParking && !noCurbParking;
            HasBikeLane = bikeLane && SupportsBikeLane(kind);
            HasTramTrack = tramTrack && SupportsTramTrack(kind) && !oneWay && count >= 2;
            TravelHalfWidth = count * laneWidth / 2 + median;
            RoadwayHalfWidth = TravelHalfWidth + (supportsParking ? ParkingShoulder : shoulder);
            HalfWidth = RoadwayHalfWidth + sidewalk;
            // Saved strip column indices use the junction setback before parking was part of the physical width.
            ZoneLayoutHalfWidth = TravelHalfWidth + shoulder + sidewalk;
            AllowsZoning = zoning; MinTurnRadius = radius; MaxGrade = grade;
            CostPerMeter = cost; UpkeepPerMeter = upkeep; SpeedLimit = speed;
            HasTreesDecoration = hasTrees || kind == RoadKind.Boulevard || kind == RoadKind.Avenue;
            _lanes = new LaneSpec[count];
            for (int i = 0; i < count; i++)
            {
                float offset = (i + .5f - count * .5f) * laneWidth;
                bool isOuter = i == 0 || i == count - 1;
                bool hasParallelCarLane = oneWay ? count >= 2 : count >= 4;
                RoadLaneAgents laneAgents = busLane && hasParallelCarLane && isOuter && (!oneWay || i == count - 1)
                    ? (RoadLaneAgents.Bus | RoadLaneAgents.Service)
                    : agents;
                if (HasBikeLane && isOuter && (!oneWay || i == count - 1))
                    laneAgents |= RoadLaneAgents.Bicycle;
                bool isCenterInner = !oneWay && (i == count / 2 - 1 || i == count / 2);
                if (HasTramTrack && isCenterInner)
                    laneAgents |= RoadLaneAgents.Tram;
                _lanes[i] = new LaneSpec(offset + Math.Sign(offset) * median, laneWidth, oneWay || offset >= 0, laneAgents);
            }
        }

        private static readonly object CacheSync = new object();
        private static readonly Dictionary<int, RoadProfile> CustomCache = new Dictionary<int, RoadProfile>();

        private static readonly RoadProfile[] Profiles =
        {
            new RoadProfile(RoadKind.Street, 2, 3, 0, 0, 1.5f, false, true, 6, .15f, UrbanPrice(2, false), UrbanUpkeep(2, false), 40),
            new RoadProfile(RoadKind.OneWay, 2, 3, 0, 0, 1.5f, true, true, 6, .15f, OneWayPrice(2, false), OneWayUpkeep(2, false), 40),
            new RoadProfile(RoadKind.Boulevard, 2, 3.25f, 0, 0, 2, false, true, 9, .12f, UrbanPrice(2, true), UrbanUpkeep(2, true), 50,
                hasTrees: true),
            new RoadProfile(RoadKind.Avenue, 4, 3.25f, 1, 0, 2, false, true, 12, .12f, UrbanPrice(4, true), UrbanUpkeep(4, true), 60, hasTrees: true),
            new RoadProfile(RoadKind.Pedestrian, 2, 2, 0, 0, 1, false, true, 3, .15f, 15, .06f, 10,
                RoadLaneAgents.Pedestrian | RoadLaneAgents.Service),
            new RoadProfile(RoadKind.Highway, 4, 3.75f, 1.5f, 2, 0, false, false, 60, .07f, 80, .48f, 100),
            new RoadProfile(RoadKind.HighwayRamp, 1, 3.5f, 0, 1, 0, true, false, 18, .10f, 28, .18f, 50)
        };
    }
}
