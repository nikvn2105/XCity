using System;
using UnityEngine;

namespace XCity
{
    internal static class RailStockMeshes
    {
        private static readonly Color32 Steel = new Color32(91, 104, 109, 255);
        private static readonly Color32 Frame = new Color32(43, 49, 51, 255);
        private static readonly Color32 Roof = new Color32(155, 166, 168, 255);
        private static readonly Color32 Glass = new Color32(27, 52, 66, 255);
        private static readonly Color32 White = new Color32(226, 224, 211, 255);
        private static readonly Color32 Navy = new Color32(39, 68, 97, 255);
        private static readonly Color32 Red = new Color32(157, 57, 49, 255);
        private static readonly Color32 Gold = new Color32(214, 173, 101, 255);
        private static readonly Color32 Headlight = new Color32(255, 238, 189, 225);
        private static readonly Color32 TailLight = new Color32(246, 48, 37, 210);
        private static readonly Color32 WindowLight = new Color32(255, 204, 132, 125);

        internal static (Mesh Body, Mesh Glow) Build(RailStockId id, float legacyLength = 0)
        {
            ref readonly var spec = ref RailStockCatalog.Get(id);
            float length = legacyLength > 0 ? legacyLength : spec.Length;
            float half = length * .5f;
            var body = new MeshBuilder();
            var glow = new MeshBuilder();
            RunningGear(body, half, spec.Width, legacyLength > 0 ? V2.RailNetworkV2.BogieSpacing :
                RailStockCatalog.BogieSpacing(id), id == RailStockId.LocomotiveDiesel ? 3 : 2);

            switch (id)
            {
                case RailStockId.LocomotiveShunter: Shunter(body, glow, half); break;
                case RailStockId.LocomotiveDiesel:
                case RailStockId.LocomotiveElectric: Mainline(body, glow, half, id == RailStockId.LocomotiveElectric); break;
                case RailStockId.PassengerHardSeat:
                case RailStockId.PassengerSoftAc:
                case RailStockId.PassengerSleeper: Coach(body, glow, half, id); break;
                case RailStockId.FreightOpen: OpenWagon(body, half); break;
                case RailStockId.FreightTanker: Tanker(body, half); break;
                case RailStockId.FreightContainer: Containers(body); break;
            }

            if (spec.Category == RailStockCategory.FreightCar)
                TailLamps(body, glow, half, 1.40f);

            Mesh bodyMesh = Bake(body, $"Rail {id}");
            Mesh glowMesh = Bake(glow, $"Rail lights {id}");
#if XCITY_CAPTURE_PREVIEW
            Bounds bounds = bodyMesh.bounds;
            if (Mathf.Abs(bounds.size.x - spec.Width) > .001f || Mathf.Abs(bounds.size.z - length) > .001f ||
                Mathf.Abs(bounds.min.y) > .001f || Mathf.Abs(bounds.center.z) > .001f ||
                Mathf.Abs(bounds.center.x) > .001f || bounds.max.y < 3.8f || bounds.max.y > 4.2f ||
                !bounds.Contains(glowMesh.bounds.min) || !bounds.Contains(glowMesh.bounds.max) ||
                body.TriangleCount > 1600 || glow.TriangleCount > 120)
                throw new InvalidOperationException($"Rail stock {id} has invalid bounds or mesh budget: {bounds}.");
#endif
            return (bodyMesh, glowMesh);
        }

        private static Mesh Bake(MeshBuilder builder, string name)
        {
            var mesh = new Mesh { name = name };
            builder.ApplyTo(mesh);
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static void RunningGear(MeshBuilder b, float half, float width, float wheelbase, int axles)
        {
            Box(b, 0, 1.13f, 0, width, .36f, 2 * half - .74f, Frame, Steel);
            Box(b, 0, .79f, 0, 1.72f, .36f, half * .54f, Frame, Frame);
            for (int end = -1; end <= 1; end += 2)
            {
                float truck = end * wheelbase * .5f;
                Box(b, 0, .79f, truck, 1.91f, .44f, axles == 3 ? 3.24f : 2.45f, Steel, Frame);
                Box(b, 0, .82f, end * (half - .23f), .40f, .27f, .46f, Frame, Steel);
                Box(b, 0, .97f, end * (half - .46f), 2.30f, .24f, .24f, Steel, Steel);
                for (int axle = 0; axle < axles; axle++)
                {
                    float z = truck + (axle - (axles - 1) * .5f) * 1.14f;
                    for (int side = -1; side <= 1; side += 2)
                        b.AddWheelCylinder(new Vector3(side * .73f, .47f, z), .47f, .18f, 12, Frame, Steel);
                }
            }
        }

        private static void Shunter(MeshBuilder b, MeshBuilder g, float half)
        {
            var green = new Color32(59, 108, 91, 255);
            Box(b, 0, 2.00f, half * .30f, 1.74f, 1.38f, half * 1.18f, green, Roof);
            Box(b, 0, 2.04f, -half * .72f, 1.82f, 1.46f, half * .31f, green, Roof);
            float cab = -half * .37f;
            Box(b, 0, 2.60f, cab, 2.72f, 2.58f, 2.38f, green, Roof);
            Box(b, 0, 3.94f, cab, 2.84f, .18f, 2.54f, Roof, Roof);
            for (int side = -1; side <= 1; side += 2)
            {
                Side(b, side * 1.364f, 2.77f, 3.56f, cab - .90f, cab + .94f, Glass);
                Box(b, side * 1.37f, 3.15f, cab + .09f, .04f, .78f, .065f, green, green);
                Box(b, side * 1.39f, 2.22f, half * .20f, .055f, .055f, half * 1.29f, Gold, Gold);
                for (int i = 0; i < 4; i++)
                    Box(b, side * 1.39f, 1.77f, half * (-.43f + .41f * i), .052f, .90f, .052f, Gold, Gold);
                Face(b, 0, 3.19f, cab + side * 1.194f, 2.14f, .76f, side, Glass);
            }
            float nose = half * .89f;
            Face(b, 0, 2.19f, nose + .005f, 1.42f, .71f, 1, Frame);
            for (int row = 0; row < 6; row++)
                Face(b, 0, 1.93f + row * .10f, nose + .010f, 1.32f, .035f, 1, Steel);
            Lamp(b, g, 0, 2.62f, nose + .01f, 1, .30f, .19f, Headlight);
            Lamp(b, g, 0, 2.65f, -half * .875f - .012f, -1, .30f, .19f, Headlight);
            TailLamps(b, g, half, 1.73f);
        }

        private static void Mainline(MeshBuilder b, MeshBuilder g, float half, bool electric)
        {
            var body = electric ? White : Navy;
            var accent = electric ? new Color32(44, 112, 110, 255) : Red;
            float end = half - .40f;
            float cab = end - (electric ? 1.58f : .74f);
            float height = electric ? 3.42f : 3.86f;
            Shell(b, -end, -cab, cab, end, 1.31f, height, electric ? .76f : .91f, body);
            for (int side = -1; side <= 1; side += 2)
            {
                Side(b, side * 1.482f, 1.59f, 1.94f, -cab, cab, accent);
                Side(b, side * 1.484f, 2.13f, 2.91f, -half * .40f, half * .31f, Frame);
                for (int i = 0; i < 9; i++)
                {
                    float z = Mathf.Lerp(-half * .37f, half * .28f, i / 8f);
                    Side(b, side * 1.486f, 2.18f, 2.86f, z - .045f, z + .045f, Steel);
                }
                for (int cabEnd = -1; cabEnd <= 1; cabEnd += 2)
                {
                    float inspection = cabEnd * (cab - .65f);
                    Side(b, side * 1.484f, 2.55f, electric ? 2.87f : 3.22f,
                        inspection - .49f, inspection + .49f, Glass);
                }
                Face(b, 0, electric ? 2.74f : 3.00f, side * (end + .008f),
                    electric ? 1.94f : 2.24f, electric ? .60f : .66f, side, Glass);
            }
            if (electric)
            {
                Pantograph(-half * .31f);
                Pantograph(half * .31f);
                Lamp(b, g, 0, 2.13f, end + .015f, 1, 1.72f, .085f, Headlight);
            }
            else
            {
                Box(b, 0, 3.96f, -half * .15f, .53f, .20f, .67f, Frame, Steel);
                Lamp(b, g, 0, 3.52f, end + .015f, 1, .27f, .16f, Headlight);
                for (int side = -1; side <= 1; side += 2)
                    Lamp(b, g, side * .80f, 2.03f, end + .015f, 1, .23f, .16f, Headlight);
            }
            TailLamps(b, g, half, 1.73f);

            void Pantograph(float z)
            {
                Box(b, 0, 3.46f, z, 1.12f, .23f, 1.36f, Steel, Frame);
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * .40f;
                    Beam(b, new Vector3(x, 3.55f, z - .60f), new Vector3(x, 3.81f, z + .32f), .055f);
                    Beam(b, new Vector3(x, 3.81f, z + .32f), new Vector3(x, 4.09f, z - .22f), .055f);
                }
                Box(b, 0, 4.12f, z - .22f, 1.44f, .08f, .15f, Frame, Steel);
            }
        }

        private static void Coach(MeshBuilder b, MeshBuilder g, float half, RailStockId id)
        {
            bool hard = id == RailStockId.PassengerHardSeat;
            bool sleeper = id == RailStockId.PassengerSleeper;
            Color32 baseColor = sleeper ? Navy : White;
            Color32 stripe = sleeper ? Gold : new Color32(39, 102, 116, 255);
            float end = half - .42f, span = half - 1.94f;
            Shell(b, -end, -end + .28f, end - .28f, end, 1.31f, 3.85f, .93f, baseColor);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.482f;
                Side(b, x, 1.54f, hard ? 2.13f : 1.82f, -end + .30f, end - .30f, stripe);
                if (!hard && !sleeper) Side(b, x, 2.30f, 3.31f, -span, span, Glass);
                int count = sleeper ? 7 : hard ? 10 : 9;
                float pitch = span * 2f / count;
                for (int i = 0; i < count; i++)
                {
                    float center = -span + (i + .5f) * pitch;
                    float w = pitch * (sleeper ? .76f : .82f);
                    Side(b, x + side * .002f, 2.40f, 3.18f, center - w * .5f, center + w * .5f, Glass);
                    float lit = sleeper ? w * .67f : w * .93f;
                    Side(g, x + side * .004f, 2.48f, sleeper ? 3.05f : 3.10f, center - w * .43f,
                        center - w * .43f + Mathf.Min(lit, w * .86f), WindowLight);
                    if (sleeper) Side(b, x + side * .004f, 2.42f, 3.16f, center + w * .25f, center + w * .48f, Gold);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float z = sign * (end - .93f);
                    Side(b, x + side * .002f, 1.47f, 3.28f, z - .43f, z + .43f, Steel);
                    Side(b, x + side * .004f, 2.57f, 3.14f, z - .29f, z + .29f, Glass);
                }
            }
            for (int endSign = -1; endSign <= 1; endSign += 2)
            {
                if (!hard)
                {
                    Box(b, 0, 2.39f, endSign * (end + .12f), 1.39f, 2.05f, .27f, Frame, Steel);
                    Face(b, 0, 2.40f, endSign * (end + .261f), .89f, 1.70f, endSign, Glass);
                    Hvac(b, 3.85f, endSign * half * .40f);
                }
            }
            TailLamps(b, g, half, 1.73f);
        }

        private static void OpenWagon(MeshBuilder b, float half)
        {
            var panel = new Color32(113, 76, 59, 255);
            float interior = half - .60f;
            const float top = 3.82f;
            Box(b, 0, 1.51f, 0, 2.88f, .40f, 2 * interior, Frame, Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, side * 1.36f, 2.70f, 0, .14f, 2.15f, 2 * interior, panel, Steel);
                Box(b, side * 1.37f, top - .075f, 0, .25f, .15f, 2 * interior, Steel, Steel);
                Box(b, 0, 2.70f, side * (interior - .08f), 2.70f, 2.15f, .16f, panel, Steel);
                for (int rib = -4; rib <= 4; rib++)
                    Box(b, side * 1.46f, 2.66f, rib * interior * .21f, .08f, 1.98f, .17f, panel, Steel);
            }
            for (int i = 0; i < 7; i++)
            {
                var stone = new Color32((byte)(54 + i % 3 * 11), (byte)(58 + i % 3 * 10), (byte)(59 + i % 3 * 9), 255);
                float z = Mathf.Lerp(-interior + 1.32f, interior - 1.32f, i / 6f);
                b.AddCylinder(new Vector3((i % 3 - 1) * .14f, 1.69f, z), 1.16f, .40f, 1.36f + i % 3 * .17f, 7, stone, true, stone);
            }
        }

        private static void Tanker(MeshBuilder b, float half)
        {
            const float y = 2.51f, radius = 1.19f;
            float length = half - 1.19f;
            var tank = new Color32(168, 178, 178, 255);
            Tube(b, y, -length, length, radius, 1f, tank);
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * (length + .67f);
                Tube(b, y, end * length, z, radius, .56f, tank);
                Box(b, 0, 1.43f, end * (half - .65f), 2.78f, .21f, .78f, Steel, Steel);
                float strap = end * length * .57f;
                Tube(b, y, strap - .105f, strap + .105f, radius + .035f, 1f, Steel);
            }
            b.AddCylinder(new Vector3(0, 3.67f, 0), .44f, .42f, .42f, 12, Steel, true, Roof);
            for (int side = -1; side <= 1; side += 2)
                Beam(b, new Vector3(1.38f, 1.45f, side * .26f), new Vector3(.38f, 3.90f, side * .26f), .058f);
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                Box(b, Mathf.Lerp(1.38f, .38f, t), Mathf.Lerp(1.45f, 3.90f, t), 0, .075f, .052f, .55f, Steel, Steel);
            }
        }

        private static void Containers(MeshBuilder b)
        {
            const float width = 2.44f, height = 2.59f, length = 6.06f, floor = 1.31f;
            for (int container = -1; container <= 1; container += 2)
            {
                float z = container * 3.25f;
                var color = container < 0 ? Red : new Color32(56, 109, 113, 255);
                Box(b, 0, floor + height * .5f, z, width - .08f, height, length - .20f, color, color);
                for (int end = -1; end <= 1; end += 2)
                {
                    Box(b, 0, floor + height * .5f, z + end * (length * .5f - .08f), width, height, .12f, color, color);
                    for (int side = -1; side <= 1; side += 2)
                        Box(b, side * .53f, floor + height * .5f, z + end * (length * .5f - .012f),
                            .034f, height - .23f, .024f, Steel, Steel);
                }
                for (int rib = -8; rib <= 8; rib++)
                for (int side = -1; side <= 1; side += 2)
                    Box(b, side * (width * .5f - .039f), floor + height * .5f, z + rib * .33f, .078f, height - .20f, .086f, color, color);
            }
        }

        private static void Tube(MeshBuilder b, float y, float from, float to, float radius, float taper, Color32 color)
        {
            const int samples = 16;
            for (int i = 0; i < samples; i++)
            {
                float a = i * 2f * Mathf.PI / samples, c = (i + 1) * 2f * Mathf.PI / samples;
                var p = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                var q = new Vector3(Mathf.Cos(c), Mathf.Sin(c), 0);
                var start = new Vector3(0, y, from);
                var end = new Vector3(0, y, to);
                b.AddQuadColors(start + p * radius, end + p * radius * taper, end + q * radius * taper,
                    start + q * radius, color, color, color, color, (p + q).normalized,
                    normals: (p, p, q, q));
                if (taper != 1f)
                    b.AddTriangle(end, end + p * radius * taper, end + q * radius * taper, Vector3.forward * Mathf.Sign(to - from), color);
            }
        }

        private static void Shell(MeshBuilder b, float rear, float rearShoulder, float frontShoulder, float front,
            float low, float high, float taper, Color32 paint)
        {
            Span<Vector3> previous = stackalloc Vector3[8];
            Span<Vector3> next = stackalloc Vector3[8];
            Ring(previous, rear, taper);
            Cap(previous, rear, Vector3.back);
            for (int i = 0; i < 3; i++)
            {
                Ring(next, i == 0 ? rearShoulder : i == 1 ? frontShoulder : front, i == 2 ? taper : 1f);
                for (int j = 0; j < 8; j++)
                {
                    int k = (j + 1) % 8;
                    Vector3 outward = Vector3.Cross(previous[k] - previous[j], next[j] - previous[j]);
                    b.AddQuad(previous[j], previous[k], next[k], next[j], outward.normalized, j is 3 or 4 or 5 ? Roof : paint);
                }
                next.CopyTo(previous);
            }
            Cap(previous, front, Vector3.forward);

            void Ring(Span<Vector3> ring, float z, float scale)
            {
                float top = high - (1f - scale);
                ring[0] = new Vector3(-1.28f * scale, low, z);
                ring[1] = new Vector3(1.28f * scale, low, z);
                ring[2] = new Vector3(1.48f * scale, low + .19f, z);
                ring[3] = new Vector3(1.48f * scale, top - .53f, z);
                ring[4] = new Vector3(1.01f * scale, top, z);
                ring[5] = new Vector3(-1.01f * scale, top, z);
                ring[6] = new Vector3(-1.48f * scale, top - .53f, z);
                ring[7] = new Vector3(-1.48f * scale, low + .19f, z);
            }

            void Cap(ReadOnlySpan<Vector3> ring, float z, Vector3 direction)
            {
                var center = new Vector3(0, (low + high) * .5f, z);
                for (int i = 0; i < 8; i++)
                    b.AddTriangle(center, ring[i], ring[(i + 1) % 8], direction, paint);
            }
        }

        private static void Hvac(MeshBuilder b, float y, float z)
        {
            Box(b, 0, y + .12f, z, 1.62f, .24f, 1.62f, Roof, Steel);
            for (int i = -1; i <= 1; i++)
                b.AddFlatQuad(-.51f, z + i * .25f - .045f, .51f, z + i * .25f + .045f, y + .243f, Frame);
        }

        private static void TailLamps(MeshBuilder b, MeshBuilder g, float half, float y)
        {
            Box(b, 0, (y + 1.13f) * .5f, -half + .21f, 2.18f, y - .97f, .36f, Frame, Steel);
            for (int side = -1; side <= 1; side += 2)
                Lamp(b, g, side * .93f, y, -half + .035f, -1, .19f, .10f, TailLight);
        }

        private static void Lamp(MeshBuilder b, MeshBuilder g, float x, float y, float z, int side, float w, float h, Color32 light)
        {
            Box(b, x, y, z - side * .02f, w + .065f, h + .06f, .08f, Frame, Frame);
            Face(b, x, y, z + side * .024f, w, h, side, new Color32(light.r, light.g, light.b, 255));
            Face(g, x, y, z + side * .028f, w * .93f, h * .90f, side, light);
        }

        private static void Face(MeshBuilder b, float x, float y, float z, float w, float h, int side, Color32 c) =>
            b.AddQuad(new Vector3(x - w * .5f, y - h * .5f, z), new Vector3(x + w * .5f, y - h * .5f, z),
                new Vector3(x + w * .5f, y + h * .5f, z), new Vector3(x - w * .5f, y + h * .5f, z),
                Vector3.forward * side, c);

        private static void Side(MeshBuilder b, float x, float low, float high, float from, float to, Color32 c) =>
            b.AddQuad(new Vector3(x, low, from), new Vector3(x, low, to), new Vector3(x, high, to),
                new Vector3(x, high, from), Vector3.right * Mathf.Sign(x), c);

        private static void Box(MeshBuilder b, float x, float y, float z, float w, float h, float l, Color32 c, Color32 top) =>
            b.AddSimpleBox(new Vector3(x, y, z), new Vector3(w, h, l), c, top);

        private static void Beam(MeshBuilder b, Vector3 from, Vector3 to, float width)
        {
            Vector3 across = Vector3.right * (width * .5f);
            Vector3 depth = Vector3.Cross(across, to - from).normalized * width * .5f;
            b.AddQuad(from - across - depth, from + across - depth, to + across - depth, to - across - depth, -depth.normalized, Steel);
            b.AddQuad(from + across - depth, from + across + depth, to + across + depth, to + across - depth, Vector3.right, Steel);
            b.AddQuad(from + across + depth, from - across + depth, to - across + depth, to + across + depth, depth.normalized, Steel);
            b.AddQuad(from - across + depth, from - across - depth, to - across - depth, to - across + depth, Vector3.left, Steel);
        }
    }
}
