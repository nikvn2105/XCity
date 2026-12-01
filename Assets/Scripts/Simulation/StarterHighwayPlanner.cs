using System;
using System.Collections.Generic;

namespace XCity
{
    internal static class StarterHighwayPlanner
    {
        private const int Size = CitySimulation.GridSize;
        // Leave short, separate pieces at either edge so bulldozing the route never removes a gate.
        private static readonly float[] Knots = { .5f, 16f, 88f, 160f, 232f, 304f, 376f, 448f, 496f, Size - .5f };

        internal static void CaptureFlatLand(bool[] flat, int x)
        {
            for (int z = 0; z < Size; z++)
                flat[x * Size + z] = WorldTerrain.IsLand(x, z) && !WorldTerrain.IsSlope(x, z);
        }

        // Works on an immutable terrain sample so the menu can run the candidate search in the background.
        internal static RoadSegment[] Select(bool[] flat, (int X, int Z) start, int seed)
        {
            RoadSegment[] selected = null;
            double best = double.PositiveInfinity;
            for (int axis = 0; axis < 2; axis++)
            for (int offset = -3; offset <= 3; offset++)
            for (int bend = 0; bend < 4; bend++)
            {
                int across = axis == 0 ? start.Z : start.X;
                int near = axis == 0 ? start.X : start.Z;
                int middle = Math.Clamp(across + offset * 12, 21, Size - 22);
                int phase = (seed & 1) == 0 ? 1 : -1;
                var path = new RoadSegment[Knots.Length - 1];
                double cost = 0;
                bool previousDeck = false;
                for (int i = 0; i < path.Length; i++)
                {
                    float a = Knots[i], b = Knots[i + 1], u = Across(i), v = Across(i + 1);
                    var p = axis == 0
                        ? RoadSegment.HighwayS(a, u, b, v, alongX: true)
                        : RoadSegment.HighwayS(u, a, v, b, alongX: false);
                    path[i] = p;
                    bool raised = false;
                    for (int sample = 0; sample <= (int)(b - a); sample++)
                    {
                        float t = Math.Min(1f, sample / (b - a));
                        var (x, z) = p.At(t);
                        for (int side = -1; side <= 1; side++)
                        {
                            int tx = Math.Clamp((int)Math.Floor(x + (axis == 0 ? 0 : side)), 0, Size - 1);
                            int tz = Math.Clamp((int)Math.Floor(z + (axis == 0 ? side : 0)), 0, Size - 1);
                            if (!flat[tx * Size + tz]) raised = true;
                        }
                    }
                    if (raised) cost += b - a + (previousDeck ? 0 : 24);
                    previousDeck = raised;
                    if (near >= a && near < b)
                        cost += Math.Abs(across - (u + v) * .5f) * 1.1f;
                }
                if (cost < best)
                {
                    best = cost;
                    selected = path;
                }

                float Across(int i)
                {
                    // Flat tangents at the gates, with two gentle offsets inland.
                    int knot = Math.Clamp(i, 1, Knots.Length - 2);
                    double wave = Math.Sin((knot - 1) * .97 + bend * 1.3);
                    return Math.Clamp(middle + (int)Math.Round(phase * wave * (8 + bend * 4)), 4, Size - 5) + .5f;
                }
            }
            return selected;
        }
    }
}
