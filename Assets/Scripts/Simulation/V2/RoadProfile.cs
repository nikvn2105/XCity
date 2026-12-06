using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum RoadKind : byte { Street, OneWay, Boulevard, Avenue, Pedestrian, Highway, HighwayRamp }
    public enum RoadElevationMode : byte { Ground, Elevated, Bridge, Tunnel }
    [Flags] public enum RoadLaneAgents : byte
    {
        None = 0, Car = 1, Service = 2, Bus = 4, Freight = 8, Pedestrian = 16,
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
        OpenMedian = 16384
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
        public const float DefaultParkingShoulder = 1.8f;
        public const float ParkingTaperLength = 4.0f;
        public const float SidewalkOuterOverhang = 0.55f;
        public const float DefaultGradingMargin = 1.25f;
        public const float DefaultGradingEmbankment = 3.5f;
        public const float MedianOpeningLength = 16f;
        public const float MedianFullOpenThreshold = 20f;
        public const byte LaneCountMask = 0x0F;
        public const byte TreesFlag = 1 << 4;
        public const byte WidePedestrianFlag = 1 << 5;
        public const byte CustomProfileMask = LaneCountMask | TreesFlag | WidePedestrianFlag;

        public RoadKind Kind { get; }
        public float HalfWidth { get; }
        public float RoadwayHalfWidth { get; }
        public float TravelHalfWidth { get; }
        public float MedianHalfWidth { get; }
        public bool HasMedian => MedianHalfWidth > 0f;
        public float ParkingShoulder { get; }
        public float SidewalkWidth { get; }
        public float MinTurnRadius { get; }
        public float MaxGrade { get; }
        public bool AllowsZoning { get; }
        public bool HasTreesDecoration { get; }
        public float CostPerMeter { get; }
        public float UpkeepPerMeter { get; }
        public float SpeedLimit { get; } // km/h
        private readonly LaneSpec[] _lanes;
        public ReadOnlySpan<LaneSpec> Lanes => _lanes;

        public static bool SupportsCurbParking(RoadKind kind) =>
            kind == RoadKind.Street || kind == RoadKind.OneWay || kind == RoadKind.Boulevard;

        public static RoadProfile Get(RoadKind kind) => Profiles[(int)kind];

        public static RoadProfile Get(in RoadEdge edge) => Get(edge.Kind, edge.LaneFlags, edge.EditFlags);

        public static bool TryGetMedianOpeningSpan(in RoadEdge edge, float startTrim, float endTrim, out float cutStart, out float cutEnd)
        {
            cutStart = 0f;
            cutEnd = 0f;
            if (!edge.OpenMedian || Get(edge).MedianHalfWidth <= 0f) return false;
            float usableStart = MathF.Max(0f, startTrim);
            float usableEnd = MathF.Min(edge.Length, edge.Length - MathF.Max(0f, endTrim));
            float usable = usableEnd - usableStart;
            if (usable <= 0.1f) return false;
            if (usable <= MedianFullOpenThreshold)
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

        public void GetVisualHalfWidths(bool parkingBay, out float roadwayHalfWidth, out float halfWidth)
            => GetVisualHalfWidths(parkingBay ? 1f : 0f, out roadwayHalfWidth, out halfWidth);

        public void GetVisualHalfWidths(float parkingFactor, out float roadwayHalfWidth, out float halfWidth)
        {
            roadwayHalfWidth = RoadwayHalfWidth;
            halfWidth = HalfWidth;
            if (ParkingShoulder <= 0f) return;
            float t = float.IsFinite(parkingFactor) ? Math.Clamp(parkingFactor, 0f, 1f) : 0f;
            if (t <= 0f) return;
            float fullRoadway = MathF.Max(RoadwayHalfWidth, TravelHalfWidth + ParkingShoulder);
            float fullHalf = MathF.Max(HalfWidth, fullRoadway + MathF.Min(SidewalkWidth, 1.0f));
            if (t >= 1f)
            {
                roadwayHalfWidth = fullRoadway;
                halfWidth = fullHalf;
                return;
            }
            roadwayHalfWidth = RoadwayHalfWidth + (fullRoadway - RoadwayHalfWidth) * t;
            halfWidth = HalfWidth + (fullHalf - HalfWidth) * t;
        }

        public static float ComputeParkingTaperFactor(
            float s, float usableStart, float usableEnd,
            bool continuousStart, bool continuousEnd,
            float taperLength = ParkingTaperLength)
        {
            float usableLength = usableEnd - usableStart;
            if (usableLength <= 0.001f)
                return (continuousStart && continuousEnd) ? 1f : 0f;
            float taper = MathF.Min(MathF.Max(0f, taperLength), usableLength * 0.45f);
            if (taper <= 0.001f)
                return (continuousStart && continuousEnd) ? 1f : 0f;

            float startFactor = continuousStart ? 1f : SmoothStep01((s - usableStart) / taper);
            float endFactor = continuousEnd ? 1f : SmoothStep01((usableEnd - s) / taper);
            return MathF.Min(startFactor, endFactor);
        }

        private static float SmoothStep01(float x)
        {
            float t = float.IsFinite(x) ? Math.Clamp(x, 0f, 1f) : 0f;
            return t * t * (3f - 2f * t);
        }

        public float GetGradingHalfWidth(float margin = DefaultGradingMargin)
        {
            GetVisualHalfWidths(ParkingShoulder > 0f, out _, out float visualHalfWidth);
            float outer = SidewalkWidth > 0f ? visualHalfWidth + SidewalkOuterOverhang : visualHalfWidth;
            return outer + margin;
        }

        public static byte EncodeLaneFlags(byte existingFlags, int laneCount, bool hasTrees, bool widePedestrian = false)
        {
            byte preserved = (byte)(existingFlags & ~CustomProfileMask);
            byte count = (byte)Math.Clamp(laneCount, 0, 15);
            if (hasTrees) preserved |= TreesFlag;
            if (widePedestrian) preserved |= WidePedestrianFlag;
            return (byte)(preserved | count);
        }

        public static int DefaultLaneCount(RoadKind kind) => Profiles[(int)kind]._lanes.Length;

        public static int LaneCountOf(RoadKind kind, byte laneFlags)
        {
            int custom = laneFlags & LaneCountMask;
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

        public static RoadProfile Get(RoadKind kind, byte laneFlags, RoadEditFlags editFlags = RoadEditFlags.None)
        {
            byte customBits = (byte)(laneFlags & CustomProfileMask);
            bool busLane = (editFlags & RoadEditFlags.BusLane) != 0 &&
                kind != RoadKind.Highway && kind != RoadKind.HighwayRamp && kind != RoadKind.Pedestrian;
            bool noCurbParking = SupportsCurbParking(kind) && (editFlags & RoadEditFlags.NoCurbParking) != 0;
            if (customBits == 0 && !busLane && !noCurbParking)
                return Profiles[(int)kind];

            int count = LaneCountOf(kind, laneFlags);
            bool trees = HasTrees(kind, laneFlags);
            bool widePed = IsWidePedestrian(kind, laneFlags);
            if (!busLane && !noCurbParking && count == DefaultLaneCount(kind) &&
                trees == (kind == RoadKind.Boulevard || kind == RoadKind.Avenue) && !widePed)
                return Profiles[(int)kind];

            int key = ((int)kind << 11) | (count << 5) | (trees ? 8 : 0) | (widePed ? 4 : 0) | (busLane ? 2 : 0) | (noCurbParking ? 1 : 0);
            lock (CacheSync)
            {
                if (CustomCache.TryGetValue(key, out var cached)) return cached;
                var built = BuildCustom(kind, count, trees, widePed, busLane, noCurbParking);
                CustomCache[key] = built;
                return built;
            }
        }

        private static RoadProfile BuildCustom(RoadKind kind, int count, bool trees, bool widePed, bool busLane, bool noCurbParking)
        {
            if (kind == RoadKind.Pedestrian)
            {
                float laneW = widePed ? 3.5f : 2f;
                float sidewalk = widePed ? 1.5f : 1f;
                float cost = widePed ? 24f : 15f;
                float upkeep = widePed ? 0.25f : 0.15f;
                return new RoadProfile(kind, 2, laneW, 0, 0, sidewalk, false, true, 3, .15f, cost, upkeep, 10,
                    RoadLaneAgents.Pedestrian | RoadLaneAgents.Service, trees, false, 0f);
            }
            if (kind == RoadKind.Highway)
            {
                float cost = count >= 6 ? 115f : 80f;
                float upkeep = count >= 6 ? 1.35f : 1f;
                return new RoadProfile(kind, count, 3.75f, 1.5f, 2f, 0f, false, false, 60f, .07f, cost, upkeep, 100f,
                    RoadLaneAgents.AllVehicles, false, false, 0f);
            }
            if (kind == RoadKind.HighwayRamp)
            {
                float cost = count >= 2 ? 42f : 28f;
                float upkeep = count >= 2 ? 0.6f : 0.4f;
                return new RoadProfile(kind, count, 3.5f, 0f, 1f, 0f, true, false, 18f, .10f, cost, upkeep, 50f,
                    RoadLaneAgents.AllVehicles, false, false, 0f);
            }
            if (kind == RoadKind.OneWay)
            {
                float laneW = trees ? 3.25f : 3f;
                float shoulder = trees ? 1.0f : 0f;
                float parkingShoulder = noCurbParking ? 0f : DefaultParkingShoulder;
                float sidewalk = trees ? 2f : 1.5f;
                float cost = count * 10f + (trees ? 10f : 0f);
                float upkeep = count * 0.08f + (trees ? 0.2f : 0f);
                float radius = count >= 3 ? 10f : 6f;
                float speed = count >= 3 ? 50f : 40f;
                return new RoadProfile(kind, count, laneW, 0f, shoulder, sidewalk, true, true, radius, .15f,
                    cost, upkeep, speed, RoadLaneAgents.AllVehicles, trees, busLane && count >= 2, parkingShoulder);
            }
            // Urban 2-way (Street, Boulevard, Avenue) parameterized across 2 / 4 / 6 lanes + optional trees.
            float median = count >= 4 ? 1f : 0f;
            float urbanLaneW = count >= 4 || trees ? 3.25f : 3f;
            float urbanShoulder = count == 2 && trees ? 1.5f : 0f;
            float urbanParkingShoulder = SupportsCurbParking(kind) && !noCurbParking ? DefaultParkingShoulder : 0f;
            float urbanSidewalk = count >= 4 || trees ? 2f : 1.5f;
            float urbanRadius = count >= 6 ? 15f : count >= 4 ? 12f : trees ? 9f : 6f;
            float urbanGrade = count >= 4 || trees ? .12f : .15f;
            float urbanCost = count == 6 ? (trees ? 68f : 60f) : count == 4 ? (trees ? 48f : 42f) : (trees ? 32f : 20f);
            float urbanUpkeep = count == 6 ? (trees ? 1.05f : 0.9f) : count == 4 ? (trees ? 0.75f : 0.6f) : (trees ? 0.45f : 0.15f);
            float urbanSpeed = count >= 6 ? 65f : count >= 4 ? 60f : trees ? 50f : 40f;
            return new RoadProfile(kind, count, urbanLaneW, median, urbanShoulder, urbanSidewalk, false, true,
                urbanRadius, urbanGrade, urbanCost, urbanUpkeep, urbanSpeed, RoadLaneAgents.AllVehicles, trees, busLane && count >= 4,
                urbanParkingShoulder);
        }

        private RoadProfile(RoadKind kind, int count, float laneWidth, float median, float shoulder, float sidewalk,
            bool oneWay, bool zoning, float radius, float grade, float cost, float upkeep, float speed,
            RoadLaneAgents agents = RoadLaneAgents.AllVehicles, bool hasTrees = false, bool busLane = false,
            float parkingShoulder = 0f)
        {
            Kind = kind; MedianHalfWidth = median; ParkingShoulder = parkingShoulder; SidewalkWidth = sidewalk;
            TravelHalfWidth = count * laneWidth / 2 + median;
            RoadwayHalfWidth = TravelHalfWidth + shoulder;
            HalfWidth = RoadwayHalfWidth + sidewalk;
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
                _lanes[i] = new LaneSpec(offset + Math.Sign(offset) * median, laneWidth, oneWay || offset >= 0, laneAgents);
            }
        }

        private static readonly object CacheSync = new object();
        private static readonly Dictionary<int, RoadProfile> CustomCache = new Dictionary<int, RoadProfile>();

        private static readonly RoadProfile[] Profiles =
        {
            new RoadProfile(RoadKind.Street, 2, 3, 0, 0, 1.5f, false, true, 6, .15f, 20, .15f, 40,
                parkingShoulder: DefaultParkingShoulder),
            new RoadProfile(RoadKind.OneWay, 2, 3, 0, 0, 1.5f, true, true, 6, .15f, 20, .15f, 40,
                parkingShoulder: DefaultParkingShoulder),
            new RoadProfile(RoadKind.Boulevard, 2, 3.25f, 0, 1.5f, 2, false, true, 9, .12f, 32, .45f, 50,
                hasTrees: true, parkingShoulder: DefaultParkingShoulder),
            new RoadProfile(RoadKind.Avenue, 4, 3.25f, 1, 0, 2, false, true, 12, .12f, 48, .75f, 60, hasTrees: true),
            new RoadProfile(RoadKind.Pedestrian, 2, 2, 0, 0, 1, false, true, 3, .15f, 15, .15f, 10,
                RoadLaneAgents.Pedestrian | RoadLaneAgents.Service),
            new RoadProfile(RoadKind.Highway, 4, 3.75f, 1.5f, 2, 0, false, false, 60, .07f, 80, 1f, 100),
            new RoadProfile(RoadKind.HighwayRamp, 1, 3.5f, 0, 1, 0, true, false, 18, .10f, 28, .4f, 50)
        };
    }
}
