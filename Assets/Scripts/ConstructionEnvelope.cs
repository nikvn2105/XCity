using UnityEngine;

namespace XCity
{
    internal readonly struct ConstructionEnvelope
    {
        public readonly Vector3 Origin;
        public readonly float LotWidth;
        public readonly float LotDepth;
        public readonly float BodyWidth;
        public readonly float BodyDepth;
        public readonly float BodyOffsetX;
        public readonly float BodyOffsetZ;
        public readonly float Height;
        public readonly int QuarterTurns;
        public readonly int MinCellX;
        public readonly int MaxCellX;
        public readonly int MinCellZ;
        public readonly int MaxCellZ;

        public ConstructionEnvelope(
            Vector3 origin,
            float lotWidth,
            float lotDepth,
            float bodyWidth,
            float bodyDepth,
            float bodyOffsetX,
            float bodyOffsetZ,
            float height,
            int quarterTurns,
            int minCellX,
            int maxCellX,
            int minCellZ,
            int maxCellZ)
        {
            Origin = origin;
            LotWidth = lotWidth;
            LotDepth = lotDepth;
            BodyWidth = bodyWidth;
            BodyDepth = bodyDepth;
            BodyOffsetX = bodyOffsetX;
            BodyOffsetZ = bodyOffsetZ;
            Height = height;
            QuarterTurns = quarterTurns;
            MinCellX = minCellX;
            MaxCellX = maxCellX;
            MinCellZ = minCellZ;
            MaxCellZ = maxCellZ;
        }
    }
}
