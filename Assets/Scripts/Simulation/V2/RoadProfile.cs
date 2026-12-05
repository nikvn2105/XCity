using System;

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
        None = 0, SolidCenterLine = 1, NoLeftTurnStart = 2, NoLeftTurnEnd = 4, BusBayLeft = 8,
        BusBayRight = 16, ForceTrafficLightStart = 32, ForceTrafficLightEnd = 64, ReverseOneWay = 128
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
        public RoadKind Kind { get; }
        public float HalfWidth { get; }
        public float RoadwayHalfWidth { get; }
        public float MedianHalfWidth { get; }
        public float SidewalkWidth { get; }
        public float MinTurnRadius { get; }
        public float MaxGrade { get; }
        public bool AllowsZoning { get; }
        public float CostPerMeter { get; }
        public float UpkeepPerMeter { get; }
        public float SpeedLimit { get; } // km/h
        private readonly LaneSpec[] _lanes;
        public ReadOnlySpan<LaneSpec> Lanes => _lanes;
        public static RoadProfile Get(RoadKind kind) => Profiles[(int)kind];

        private RoadProfile(RoadKind kind, int count, float laneWidth, float median, float shoulder, float sidewalk,
            bool oneWay, bool zoning, float radius, float grade, float cost, float upkeep, float speed,
            RoadLaneAgents agents = RoadLaneAgents.AllVehicles)
        {
            Kind = kind; MedianHalfWidth = median; SidewalkWidth = sidewalk;
            RoadwayHalfWidth = count * laneWidth / 2 + median + shoulder;
            HalfWidth = RoadwayHalfWidth + sidewalk;
            AllowsZoning = zoning; MinTurnRadius = radius; MaxGrade = grade;
            CostPerMeter = cost; UpkeepPerMeter = upkeep; SpeedLimit = speed;
            _lanes = new LaneSpec[count];
            for (int i = 0; i < count; i++)
            {
                float offset = (i + .5f - count * .5f) * laneWidth;
                _lanes[i] = new LaneSpec(offset + Math.Sign(offset) * median, laneWidth, oneWay || offset >= 0, agents);
            }
        }

        private static readonly RoadProfile[] Profiles =
        {
            new RoadProfile(RoadKind.Street, 2, 3, 0, 0, 1.5f, false, true, 6, .15f, 20, .15f, 40),
            new RoadProfile(RoadKind.OneWay, 2, 3, 0, 0, 1.5f, true, true, 6, .15f, 20, .15f, 40),
            new RoadProfile(RoadKind.Boulevard, 2, 3.25f, 0, 1.5f, 2, false, true, 9, .12f, 32, .45f, 50),
            new RoadProfile(RoadKind.Avenue, 4, 3.25f, 1, 0, 2, false, true, 12, .12f, 48, .75f, 60),
            new RoadProfile(RoadKind.Pedestrian, 2, 2, 0, 0, 1, false, true, 3, .15f, 15, .15f, 10,
                RoadLaneAgents.Pedestrian | RoadLaneAgents.Service),
            new RoadProfile(RoadKind.Highway, 4, 3.75f, 1.5f, 2, 0, false, false, 60, .07f, 80, 1f, 100),
            new RoadProfile(RoadKind.HighwayRamp, 1, 3.5f, 0, 1, 0, true, false, 18, .10f, 28, .4f, 50)
        };
    }
}
