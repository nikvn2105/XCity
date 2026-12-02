using System;
using System.Collections.Generic;

namespace XCity
{
    internal static partial class MapGenerator
    {
        internal const float MinimumPortDepth = 5f;
        internal const float DeepSeaDepth = 8f;
        internal const int MinimumBeachWidth = 10;
        internal const int MinimumBeachLength = 20;
        private const float BeachDepth = 0.75f;

        private static bool ShapeCoasts(float[] height, WaterKind[] water, byte[] tiers,
            (int X, int Z) start, int seed, bool wideBeaches, out byte[] sand)
        {
            sand = null;
            int salt = (int)(unchecked((uint)seed * 2654435761u) % 65521u);
            var candidates = new List<(int X, int Z, int Facing, float Score)>();
            const int margin = 14;
            for (int x = margin; x < Size - margin; x++)
            for (int z = margin; z < Size - margin; z++)
            {
                if (water[x * Size + z] != WaterKind.Land ||
                    (Math.Abs(x - start.X) < StartArea / 2 + margin &&
                    Math.Abs(z - start.Z) < StartArea / 2 + margin)) continue;
                for (int side = 0; side < 4; side++)
                {
                    int dx = WaterDx[side], dz = WaterDz[side];
                    if (water[(x + dx) * Size + z + dz] != WaterKind.Sea) continue;
                    if (!Matches(x, z, dx, dz, -2, 5, -7, 0, WaterKind.Land) ||
                        !Matches(x, z, dx, dz, -3, 11, 1, 4, WaterKind.Sea)) continue;
                    candidates.Add((x, z, side, WorldTerrain.Hash(x + salt, z + side * 211)));
                }
            }
            if (candidates.Count == 0) return false;

            // Give beaches a narrow underwater shelf, with deep ocean beyond it.
            for (int i = 0; i < height.Length; i++)
                if (water[i] == WaterKind.Sea) height[i] = -DeepSeaDepth;

            for (int x = 1; x < Size - 1; x++)
            for (int z = 1; z < Size - 1; z++)
            {
                int index = x * Size + z;
                if (water[index] != WaterKind.Land) continue;
                if (water[index + Size] != WaterKind.Sea && water[index - Size] != WaterKind.Sea &&
                    water[index + 1] != WaterKind.Sea && water[index - 1] != WaterKind.Sea) continue;
                for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3 + Math.Abs(dx); dz <= 3 - Math.Abs(dx); dz++)
                {
                    int wx = x + dx, wz = z + dz;
                    if ((uint)wx >= Size || (uint)wz >= Size) continue;
                    int sea = wx * Size + wz;
                    if (water[sea] != WaterKind.Sea) continue;
                    int distance = Math.Abs(dx) + Math.Abs(dz);
                    float depth = distance == 1 ? BeachDepth : distance == 2 ? 2.25f : 4.5f;
                    height[sea] = Math.Max(height[sea], -depth);
                }
            }

            // Space the elevated frontages apart so each has its own back road and ship approach.
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
            var ports = new List<(int X, int Z)>(3);
            foreach (var (x, z, facing, _) in candidates)
            {
                if (ports.Exists(port => Math.Abs(x - port.X) + Math.Abs(z - port.Z) < 55)) continue;
                int seaX = WaterDx[facing], seaZ = WaterDz[facing];
                byte harborTier = WorldTerrain.Hash(x, z + salt) > .65f ? (byte)2 : (byte)1;
                for (int across = -2; across <= 5; across++)
                for (int depth = -7; depth <= 0; depth++)
                    tiers[Offset(x, z, seaX, seaZ, across, depth)] = harborTier;
                for (int across = -3; across <= 11; across++)
                for (int depth = 1; depth <= 4; depth++)
                    height[Offset(x, z, seaX, seaZ, across, depth)] = -DeepSeaDepth;
                ports.Add((x, z));
                if (ports.Count == 3) break;
            }
            if (wideBeaches) sand = BuildWideBeaches(height, water, tiers, start, ports, salt);
            return !wideBeaches || sand != null;

            bool Matches(int x, int z, int dx, int dz, int from, int to, int near, int far, WaterKind kind)
            {
                for (int across = from; across <= to; across++)
                for (int depth = near; depth <= far; depth++)
                    if (water[Offset(x, z, dx, dz, across, depth)] != kind) return false;
                return true;
            }

            static int Offset(int x, int z, int dx, int dz, int across, int depth) =>
                (x + dx * depth + dz * across) * Size + z + dz * depth - dx * across;
        }

        private static byte[] BuildWideBeaches(float[] height, WaterKind[] water, byte[] tiers,
            (int X, int Z) start, List<(int X, int Z)> ports, int salt)
        {
            const int feather = 3;
            const int maxBeaches = 4;
            const int coreWidth = MinimumBeachWidth + feather;
            var candidates = new List<(int X, int Z, int Facing, float Score)>();
            for (int x = 1; x < Size - 1; x++)
            for (int z = 1; z < Size - 1; z++)
            {
                if (water[x * Size + z] != WaterKind.Land) continue;
                for (int facing = 0; facing < 4; facing++)
                {
                    int dx = WaterDx[facing], dz = WaterDz[facing];
                    if (BeachWidth(x, z, dx, dz, coreWidth) == coreWidth)
                        candidates.Add((x, z, facing, WorldTerrain.Hash(x + salt, z + facing * 173)));
                }
            }
            candidates.Sort((a, b) =>
            {
                int score = b.Score.CompareTo(a.Score);
                if (score != 0) return score;
                return ((a.X * Size + a.Z) * 4 + a.Facing).CompareTo((b.X * Size + b.Z) * 4 + b.Facing);
            });

            var sand = new byte[height.Length];
            var beaches = new List<(int X, int Z)>(maxBeaches);
            var left = new List<(int X, int Z)>(36);
            var right = new List<(int X, int Z)>(36);
            foreach (var (x, z, facing, _) in candidates)
            {
                if (beaches.Exists(beach => Math.Abs(x - beach.X) + Math.Abs(z - beach.Z) < 72)) continue;
                int dx = WaterDx[facing], dz = WaterDz[facing];
                int reach = 16 + (int)(WorldTerrain.Hash(x + salt + 11, z) * 19f);
                Trace(left, -1);
                Trace(right, 1);
                if (left.Count + right.Count + 1 < MinimumBeachLength + 2 * feather) continue;

                int wantedWidth = 16 + (int)(WorldTerrain.Hash(x, z + salt + 7) * 8f);
                Paint(x, z, Math.Min(left.Count, right.Count));
                for (int i = 0; i < left.Count; i++)
                    Paint(left[i].X, left[i].Z, left.Count - i - 1);
                for (int i = 0; i < right.Count; i++)
                    Paint(right[i].X, right[i].Z, right.Count - i - 1);
                beaches.Add((x, z));
                if (beaches.Count == maxBeaches) break;

                // Each line across the beach starts at the real sea edge, including where the coast bends.
                void Trace(List<(int X, int Z)> rows, int side)
                {
                    rows.Clear();
                    int rx = x, rz = z;
                    for (int row = 0; row < reach; row++)
                    {
                        rx += dz * side;
                        rz -= dx * side;
                        bool found = false;
                        for (int shift = 0; shift <= 4; shift++)
                        {
                            int offset = (shift + 1) / 2 * (shift % 2 == 0 ? 1 : -1);
                            int sx = rx + dx * offset, sz = rz + dz * offset;
                            if (BeachWidth(sx, sz, dx, dz, coreWidth) != coreWidth) continue;
                            rows.Add((sx, sz));
                            rx = sx;
                            rz = sz;
                            found = true;
                            break;
                        }
                        if (!found) break;
                    }
                }

                void Paint(int sx, int sz, int fromEnd)
                {
                    int width = BeachWidth(sx, sz, dx, dz, wantedWidth);
                    for (int inland = -1; inland < width; inland++)
                    {
                        int cell = (sx - dx * inland) * Size + sz - dz * inland;
                        int strength = (1 + Math.Min(fromEnd, width - inland - 1)) * 255 / (feather + 1);
                        byte coverage = (byte)Math.Min(255, strength);
                        sand[cell] = Math.Max(sand[cell], coverage);
                        if (inland >= 0 && coverage == 255) tiers[cell] = 0;
                    }
                }
            }
            return beaches.Count == 0 ? null : sand;

            int BeachWidth(int x, int z, int dx, int dz, int limit)
            {
                int wx = x + dx, wz = z + dz;
                if ((uint)wx >= Size || (uint)wz >= Size ||
                    water[wx * Size + wz] != WaterKind.Sea || height[wx * Size + wz] != -BeachDepth) return 0;
                int width = 0;
                for (; width < limit; width++, x -= dx, z -= dz)
                {
                    if ((uint)x >= Size || (uint)z >= Size || water[x * Size + z] != WaterKind.Land) break;
                    if (Math.Abs(x - start.X) <= StartArea / 2 + 2 && Math.Abs(z - start.Z) <= StartArea / 2 + 2)
                        break;
                    if (NearPort(x, z)) break;
                }
                return width;
            }

            bool NearPort(int x, int z)
            {
                foreach (var port in ports)
                    if (Math.Abs(x - port.X) + Math.Abs(z - port.Z) < 22) return true;
                return false;
            }
        }

        private static void BuildTerraces(float[] height, WaterKind[] water, int[] downstream,
            int[] coast, (int X, int Z) start, byte[] tiers)
        {
            // Smooth the height signal before quantizing, so terraces have continuous interiors.
            const int reach = 8;
            var signal = new float[height.Length];
            for (int i = 0; i < height.Length; i++)
                signal[i] = Math.Max(0f, height[i]) * 0.72f + Math.Min(coast[i], 75) * (0.28f / 75f);
            for (int x = reach; x < Size - reach; x++)
            for (int z = reach; z < Size - reach; z++)
            {
                int cell = x * Size + z;
                if (water[cell] != WaterKind.Land || coast[cell] <= 5) continue;
                float average = 0f;
                for (int dx = -reach; dx <= reach; dx += reach)
                for (int dz = -reach; dz <= reach; dz += reach)
                    average += signal[cell + dx * Size + dz];
                tiers[cell] = average >= 7.02f ? (byte)3 : average >= 5.04f ? (byte)2 :
                    average >= 2.88f ? (byte)1 : (byte)0;
            }

            // Reserve the start plateau plus a two-cell land shoulder for building on its edges.
            const int half = StartArea / 2;
            int minX = start.X - half - 2, maxX = start.X + half + 1;
            int minZ = start.Z - half - 2, maxZ = start.Z + half + 1;
            byte startTier = tiers[start.X * Size + start.Z];
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (water[x * Size + z] == WaterKind.Land)
                    startTier = Math.Min(startTier, tiers[x * Size + z]);
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (water[x * Size + z] == WaterKind.Land)
                    tiers[x * Size + z] = startTier;

            GradeFreshWater(water, downstream, tiers);
        }

        internal static float[] BuildSurfaceCorners(byte[] tiers, WaterKind[] water, float[] coastalHeight = null)
        {
            const int stride = Size + 1;
            var corners = new float[stride * stride];
            // For a straight edge the two interior samples are smoothstep(1/3) and smoothstep(2/3).
            // Bias the three-cell band by half a cell so its two outer limits land on grid corners.
            for (int x = 0; x <= Size; x++)
            for (int z = 0; z <= Size; z++)
                corners[x * stride + z] = SurfaceCorner(tiers, water, x, z, coastalHeight: coastalHeight);
            return corners;
        }

        internal static float SurfaceCorner(byte[] tiers, WaterKind[] water, int x, int z,
            int changedIndex = -1, byte proposedTier = 0, IReadOnlyDictionary<int, byte> planned = null,
            float[] coastalHeight = null)
        {
            int weightedTiers = 0, totalWeight = 0;
            for (int dx = -2; dx <= 0; dx++)
            {
                int nx = x + dx;
                if ((uint)nx >= Size) continue;
                int row = nx * Size;
                int wx = dx == -1 ? 13 : 7;
                for (int dz = -2; dz <= 0; dz++)
                {
                    int nz = z + dz;
                    if ((uint)nz >= Size || water[row + nz] != WaterKind.Land) continue;
                    int weight = wx * (dz == -1 ? 13 : 7);
                    int index = row + nz;
                    byte tier = index == changedIndex ? proposedTier :
                        planned != null && planned.TryGetValue(index, out byte next) ? next : tiers[index];
                    weightedTiers += tier * weight;
                    totalWeight += weight;
                }
            }
            if (totalWeight == 0) return 0f;
            float elevation = WorldTerrain.TerraceStep * weightedTiers / totalWeight;
            bool beach = false, fresh = false;
            // Keep the land lip above any adjoining water surface without grading the water itself.
            for (int dx = -1; dx <= 0; dx++)
            for (int dz = -1; dz <= 0; dz++)
            {
                int nx = x + dx, nz = z + dz;
                if ((uint)nx >= Size || (uint)nz >= Size) continue;
                int cell = nx * Size + nz;
                if (water[cell] == WaterKind.River || water[cell] == WaterKind.Lake)
                {
                    fresh = true;
                    elevation = Math.Max(elevation, tiers[cell] * WorldTerrain.TerraceStep + BridgeProfile.WaterSurface + 0.05f);
                }
                if (coastalHeight != null && water[cell] == WaterKind.Sea && coastalHeight[cell] >= -BeachDepth)
                    beach = true;
            }
            if (beach && !fresh)
                elevation -= .56f * Math.Clamp(1f - elevation, 0f, 1f);
            return elevation;
        }

        private static void GradeFreshWater(WaterKind[] water, int[] downstream, byte[] tiers)
        {
            var arrivals = new byte[tiers.Length];
            var queue = new int[tiers.Length];
            int riverTail = 0;
            for (int cell = 0; cell < tiers.Length; cell++)
                if (water[cell] == WaterKind.Lake && arrivals[cell] == 0)
                    LevelLake(cell);

            for (int cell = 0; cell < tiers.Length; cell++)
            {
                if (water[cell] != WaterKind.River) continue;
                if (downstream[cell] >= 0) arrivals[downstream[cell]]++;
                tiers[cell] = downstream[cell] < 0 ? (byte)0 : RiverBankTier(cell);
            }

            for (int cell = 0; cell < tiers.Length; cell++)
                if (water[cell] == WaterKind.River && arrivals[cell] == 0)
                    queue[riverTail++] = cell;
            for (int head = 0; head < riverTail; head++)
            {
                int cell = queue[head];
                int next = downstream[cell];
                if (next < 0) continue;
                tiers[next] = Math.Min(tiers[next], tiers[cell]);
                if (--arrivals[next] == 0) queue[riverTail++] = next;
            }

            byte BankTier(int cell)
            {
                byte result = 3;
                for (int d = 0; d < 4; d++)
                {
                    int neighbor = Neighbour(cell, d);
                    if (neighbor < 0 || water[neighbor] == WaterKind.Sea) return 0;
                    if (water[neighbor] == WaterKind.Land) result = Math.Min(result, tiers[neighbor]);
                }
                return result;
            }

            byte RiverBankTier(int cell)
            {
                byte level = BankTier(cell);
                // A channel can be several cells wide. Use neighboring banks and the lake outlet level.
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbor = cell;
                    for (int reach = 1; reach <= 3; reach++)
                    {
                        neighbor = Neighbour(neighbor, direction);
                        if (neighbor < 0) break;
                        if (water[neighbor] == WaterKind.River) continue;
                        level = Math.Min(level, tiers[neighbor]);
                        break;
                    }
                }
                return level;
            }

            void LevelLake(int first)
            {
                int tail = 1;
                byte level = 3;
                queue[0] = first;
                arrivals[first] = 1;
                for (int head = 0; head < tail; head++)
                {
                    int cell = queue[head];
                    level = Math.Min(level, BankTier(cell));
                    for (int d = 0; d < 4; d++)
                    {
                        int neighbor = Neighbour(cell, d);
                        if (neighbor < 0 || water[neighbor] != WaterKind.Lake || arrivals[neighbor] != 0) continue;
                        arrivals[neighbor] = 1;
                        queue[tail++] = neighbor;
                    }
                }
                for (int i = 0; i < tail; i++) tiers[queue[i]] = level;
            }
        }
    }
}
