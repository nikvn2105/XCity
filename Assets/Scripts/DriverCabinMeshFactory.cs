using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal enum DriverCabinKind
    {
        None, CityBus, SchoolBus, Sedan, Taxi, Police, Pickup, Suv, Van, Ambulance,
        FireEngine, ContainerTruck, Tanker, DumpTruck, RefuseTruck, BoxTruck, Scooter
    }

    internal static class DriverCabinMeshFactory
    {
        private static readonly Color32 Frame = new Color32(49, 57, 63, 230);
        private static readonly Color32 Rubber = new Color32(32, 35, 39, 255);
        private static readonly Color32 Trim = new Color32(86, 92, 98, 208);
        private static readonly Color32 Alloy = new Color32(156, 166, 170, 158);
        private static readonly Color32 Fabric = new Color32(87, 91, 93, 247);
        private static readonly Color32 Floor = new Color32(54, 59, 61, 247);
        private static readonly Color32 DialFace = new Color32(27, 34, 43, 223);
        private static readonly Color32 Display = new Color32(24, 54, 67, 95);
        private static readonly Color32 DialMark = new Color32(195, 224, 219, 28);
        private static readonly Color32 Warning = new Color32(224, 121, 59, 32);
        private static readonly Color32 Handle = new Color32(217, 164, 71, 212);

        private readonly struct Layout
        {
            public readonly float Left, Right, Front, Roof, Sill, Rake, WheelSize;
            public readonly Color32 Dash, Accent;
            public readonly bool Bus, SplitGlass, Tall;

            public Layout(float left, float right, float front, float roof, float sill, float rake, float wheelSize,
                Color32 dash, Color32 accent, bool bus = false, bool splitGlass = false, bool tall = false)
            {
                Left = left; Right = right; Front = front; Roof = roof; Sill = sill; Rake = rake; WheelSize = wheelSize;
                Dash = dash; Accent = accent; Bus = bus; SplitGlass = splitGlass; Tall = tall;
            }
        }

        private static Layout CabinLayout(DriverCabinKind kind)
        {
            var slate = new Color32(68, 80, 87, 235);
            var graphite = new Color32(62, 68, 74, 235);
            var darkBlue = new Color32(60, 72, 88, 235);
            var sand = new Color32(116, 101, 82, 219);
            var orange = new Color32(192, 127, 65, 203);
            var teal = new Color32(75, 142, 146, 205);
            var cream = new Color32(156, 153, 130, 225);
            return kind switch
            {
                DriverCabinKind.CityBus => new Layout(-.33f, .75f, .73f, .32f, -.236f, .046f, 1.03f, slate, teal, bus: true, tall: true),
                DriverCabinKind.SchoolBus => new Layout(-.32f, .70f, .69f, .32f, -.229f, .087f, 1.04f, graphite, orange, bus: true, splitGlass: true, tall: true),
                DriverCabinKind.Sedan => new Layout(-.278f, .56f, .79f, .227f, -.24f, .30f, .91f, graphite, Alloy),
                DriverCabinKind.Taxi => new Layout(-.278f, .56f, .79f, .227f, -.24f, .30f, .91f, graphite, orange),
                DriverCabinKind.Police => new Layout(-.28f, .57f, .79f, .24f, -.24f, .29f, .92f, darkBlue, Alloy),
                DriverCabinKind.Pickup => new Layout(-.30f, .62f, .76f, .264f, -.24f, .19f, 1f, graphite, sand),
                DriverCabinKind.Suv => new Layout(-.29f, .62f, .75f, .27f, -.24f, .225f, .98f, slate, sand),
                DriverCabinKind.Van => new Layout(-.30f, .65f, .71f, .29f, -.235f, .15f, 1f, graphite, teal, tall: true),
                DriverCabinKind.Ambulance => new Layout(-.31f, .67f, .72f, .30f, -.234f, .145f, 1f, darkBlue, cream, tall: true),
                DriverCabinKind.FireEngine => new Layout(-.35f, .70f, .72f, .32f, -.233f, .072f, 1.07f, graphite, new Color32(163, 71, 64, 211), splitGlass: true, tall: true),
                DriverCabinKind.ContainerTruck => new Layout(-.34f, .72f, .73f, .34f, -.24f, .097f, 1.08f, slate, sand, tall: true),
                DriverCabinKind.Tanker => new Layout(-.34f, .72f, .73f, .34f, -.24f, .092f, 1.08f, graphite, orange, tall: true),
                DriverCabinKind.DumpTruck => new Layout(-.32f, .64f, .71f, .30f, -.238f, .112f, 1.04f, graphite, orange, splitGlass: true, tall: true),
                DriverCabinKind.RefuseTruck => new Layout(-.33f, .65f, .70f, .31f, -.231f, .098f, 1.05f, slate, new Color32(95, 135, 107, 215), tall: true),
                DriverCabinKind.BoxTruck => new Layout(-.30f, .63f, .70f, .29f, -.237f, .122f, 1.02f, slate, Alloy, tall: true),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
        }

        internal static Mesh Build(DriverCabinKind kind)
        {
            var mesh = new MeshBuilder();
            if (kind == DriverCabinKind.Scooter) BuildScooter(mesh);
            else
            {
                Layout layout = CabinLayout(kind);
                BuildShell(mesh, layout);
                BuildDashboard(mesh, layout, kind);
                BuildWheel(mesh, layout.WheelSize);
            }
            var result = new Mesh { name = $"DriverCabin_{kind}" };
            mesh.ApplyTo(result);
            result.UploadMeshData(markNoLongerReadable: true);
            return result;
        }

        private static void BuildShell(MeshBuilder mesh, Layout layout)
        {
            float left = layout.Left, right = layout.Right, front = layout.Front;
            float roof = layout.Roof, sill = layout.Sill, floor = sill - .315f;
            float width = right - left, center = (left + right) * .5f;
            float roofFront = front - layout.Rake;
            Box(mesh, new Vector3(center, floor - .025f, -.09f), new Vector3(width + .05f, .05f, 1.80f), Floor);
            Box(mesh, new Vector3(center, (floor + sill) * .5f, front), new Vector3(width + .06f, sill - floor, .07f), Frame);
            Box(mesh, new Vector3(center, roof + .03f, (roofFront - .98f) * .5f),
                new Vector3(width + .055f, .05f, roofFront + 1.0f), Fabric);
            Beam(mesh, new Vector3(left, roof, roofFront), new Vector3(right, roof, roofFront), .036f, .063f, Frame);
            Beam(mesh, new Vector3(left, sill, front), new Vector3(right, sill, front), .035f, .047f, Rubber);
            Side(left, -1f);
            Side(right, 1f);

            if (layout.SplitGlass)
                Beam(mesh, new Vector3(center + .10f, sill, front), new Vector3(center + .10f, roof, roofFront), .019f, .024f, Rubber);
            Mirror(mesh, new Vector3(left - .095f, .053f, front + .053f), new Vector2(.113f, layout.Tall ? .172f : .073f), -14f);
            Mirror(mesh, new Vector3(right + .09f, .063f, front + .058f), new Vector2(.129f, layout.Tall ? .159f : .070f), 14f);
            Mirror(mesh, new Vector3(center + .025f, roof - .063f, roofFront - .049f), new Vector2(.168f, .050f), 6f);

            if (layout.Bus)
            {
                const float doorStile = .24f;
                float x = right - .078f;
                Beam(mesh, new Vector3(right, sill, doorStile), new Vector3(right, roof, doorStile), .035f, .046f, Frame);
                Pipe(mesh, new[] { new Vector3(right - .024f, -.196f, doorStile), new Vector3(x + .014f, -.196f, doorStile),
                    new Vector3(x, -.172f, doorStile), new Vector3(x, .176f, doorStile), new Vector3(x + .014f, .199f, doorStile),
                    new Vector3(right - .024f, .199f, doorStile) }, .011f, 12, Handle, bend: .017f);
                var mountRotation = Quaternion.Euler(0f, 90f, 0f);
                Panel(mesh, new Vector3(right - .023f, -.196f, doorStile), new Vector3(.029f, .034f, .013f), .005f, Rubber, mountRotation);
                Panel(mesh, new Vector3(right - .023f, .199f, doorStile), new Vector3(.029f, .034f, .013f), .005f, Rubber, mountRotation);
            }

            void Side(float x, float side)
            {
                var rotation = Quaternion.Euler(0f, side * 90f, 0f);
                Box(mesh, new Vector3(x, (floor + sill) * .5f, (front - .97f) * .5f),
                    new Vector3(.043f, sill - floor + .02f, front + .99f), layout.Dash);
                Panel(mesh, new Vector3(x - side * .026f, sill - .109f, -.095f), new Vector3(1.41f, .16f, .018f), .023f, Frame, rotation);
                Panel(mesh, new Vector3(x - side * .037f, sill - .082f, .12f), new Vector3(.47f, .021f, .019f), .009f, layout.Accent, rotation);
                Panel(mesh, new Vector3(x - side * .05f, sill - .055f, -.12f), new Vector3(.10f, .021f, .022f), .008f, Alloy, rotation);
                Beam(mesh, new Vector3(x, sill, -.98f), new Vector3(x, sill, front), .04f, .052f, Rubber);
                Beam(mesh, new Vector3(x, roof, -.98f), new Vector3(x, roof, roofFront), .041f, .051f, Frame);
                Beam(mesh, new Vector3(x, sill, front), new Vector3(x + side * -.014f, roof, roofFront), .043f, .061f, Frame);
                Beam(mesh, new Vector3(x - side * .018f, sill + .012f, front - .012f),
                    new Vector3(x - side * .030f, roof - .014f, roofFront - .013f), .017f, .023f, Trim);
                Beam(mesh, new Vector3(x, sill, -.68f), new Vector3(x, roof, -.65f), .04f, .04f, Frame);
            }
        }

        private static void BuildDashboard(MeshBuilder mesh, Layout layout, DriverCabinKind kind)
        {
            float left = layout.Left + .02f, right = layout.Right - .02f;
            float sill = layout.Sill, front = layout.Front;
            // Sweep a rounded leading edge across the cabin. The windshield lip stays crisp.
            const int slices = 20, arc = 10;
            var trim = new Vector3[slices + 1];
            for (int i = 0; i < slices; i++)
            {
                float u = (float)i / slices, v = (float)(i + 1) / slices;
                trim[i] = Edge(u, arc - 2);
                trim[i + 1] = Edge(v, arc - 2);
                Surface(new Vector3(Mathf.Lerp(left, right, u), sill + .005f, front - .025f), Edge(u, 0), Edge(v, 0),
                    new Vector3(Mathf.Lerp(left, right, v), sill + .005f, front - .025f), Vector3.up, Vector3.up);
                for (int j = 0; j < arc; j++)
                    Surface(Edge(u, j), Edge(u, j + 1), Edge(v, j + 1), Edge(v, j), Normal(j), Normal(j + 1));
                Surface(Edge(u, arc), new Vector3(Mathf.Lerp(left, right, u), sill - .31f, Edge(u, arc).z + .025f),
                    new Vector3(Mathf.Lerp(left, right, v), sill - .31f, Edge(v, arc).z + .025f), Edge(v, arc), Vector3.back, Vector3.back);
            }
            Pipe(mesh, trim, .0023f, 6, layout.Accent);

            var tilt = Quaternion.Euler(13f, 0f, 0f);
            float clusterDepth = .532f;
            Vector3 cluster = new Vector3(.012f, sill + .042f, clusterDepth);
            Panel(mesh, cluster + new Vector3(0f, .013f, .031f), new Vector3(.315f, .115f, .108f), .042f, layout.Dash, tilt);
            Panel(mesh, cluster, new Vector3(.286f, .087f, .038f), .030f, Rubber, tilt);
            Panel(mesh, cluster + Vector3.back * .021f, new Vector3(.249f, .068f, .009f), .019f, DialFace, tilt);
            Gauge(mesh, cluster + new Vector3(-.078f, .003f, -.029f), .032f, tilt);
            Gauge(mesh, cluster + new Vector3(.087f, .003f, -.029f), .032f, tilt);
            Screen(mesh, cluster + new Vector3(.005f, -.001f, -.030f), new Vector2(.071f, .038f), tilt);

            var consoleAngle = Quaternion.Euler(16f, -9f, 0f);
            float consoleX = layout.Bus ? .36f : .30f;
            float consoleDepth = Edge(Mathf.InverseLerp(left, right, consoleX), arc).z - .049f;
            Vector3 console = new Vector3(consoleX, sill - .043f, consoleDepth);
            Panel(mesh, console + consoleAngle * Vector3.forward * .035f, new Vector3(.185f, .132f, .097f), .021f, layout.Accent, consoleAngle);
            Panel(mesh, console, new Vector3(.163f, .115f, .036f), .016f, Rubber, consoleAngle);
            Screen(mesh, console + consoleAngle * new Vector3(0f, .017f, -.021f), new Vector2(.119f, .045f), consoleAngle);
            for (int i = 0; i < 5; i++)
            {
                var button = console + consoleAngle * new Vector3((i - 2) * .023f, -.031f, -.023f);
                Panel(mesh, button, new Vector3(.016f, .014f, .009f), .003f, i == 2 ? Warning : Trim, consoleAngle);
            }
            Vent(mesh, new Vector3(left + .08f, sill + .009f, front - .146f), .104f, tilt);
            Vent(mesh, new Vector3(right - .094f, sill + .009f, front - .13f), .122f, tilt);
            if (layout.Bus || layout.Tall)
                SwitchBank(mesh, new Vector3(left + .083f, sill - .055f, .343f), layout.Accent);
            if (kind is DriverCabinKind.Police or DriverCabinKind.Ambulance or DriverCabinKind.FireEngine or DriverCabinKind.Taxi)
                SwitchBank(mesh, new Vector3(consoleX + .036f, sill - .139f, consoleDepth + .051f), layout.Accent);

            Vector3 Edge(float x, int step)
            {
                float centered = 2f * x - 1f;
                float bow = 1f - centered * centered;
                float t = Mathf.PI * .5f * step / arc;
                return new Vector3(Mathf.Lerp(left, right, x), sill + .021f * bow - .102f * (1f - Mathf.Cos(t)),
                    front - .126f - .057f * bow - .087f * Mathf.Sin(t));
            }

            Vector3 Normal(int step)
            {
                float t = Mathf.PI * .5f * step / arc;
                return new Vector3(0f, Mathf.Cos(t) * .087f, -Mathf.Sin(t) * .102f);
            }

            void Surface(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 start, Vector3 end) =>
                mesh.AddQuadColors(a, b, c, d, layout.Dash, layout.Dash, layout.Dash, layout.Dash, start + end,
                    startNormal: start, endNormal: end);
        }

        private static void BuildWheel(MeshBuilder mesh, float scale)
        {
            Vector3 hub = new Vector3(0f, -.226f, .397f);
            var angle = Quaternion.Euler(23f, 0f, 0f);
            Ring(mesh, hub, angle, .137f * scale, .014f * scale, Rubber, 64, 10);
            Ring(mesh, hub + angle * new Vector3(0f, 0f, -.007f), angle, .129f * scale, .00135f, Trim, 64, 5);
            for (int i = 0; i < 3; i++)
            {
                float degrees = i == 0 ? -79f : i == 1 ? 79f : 180f;
                var spoke = angle * Quaternion.Euler(0f, 0f, degrees);
                Panel(mesh, hub + spoke * new Vector3(0f, .066f * scale, .003f),
                    new Vector3(.042f, .108f * scale, .018f), .010f, Frame, spoke);
                Panel(mesh, hub + spoke * new Vector3(0f, .065f * scale, -.009f),
                    new Vector3(.015f, .063f * scale, .003f), .002f, Alloy, spoke);
            }
            Panel(mesh, hub + angle * new Vector3(0f, 0f, -.013f), new Vector3(.091f, .065f, .026f), .023f, Rubber, angle);
            Panel(mesh, hub + angle * new Vector3(0f, .003f, -.029f), new Vector3(.032f, .023f, .004f), .008f, Frame, angle);
            Panel(mesh, hub + angle * new Vector3(0f, .003f, -.033f), new Vector3(.016f, .003f, .001f), .001f, Alloy, angle * Quaternion.Euler(0f, 0f, 38f));
            Panel(mesh, hub + angle * new Vector3(0f, .003f, -.034f), new Vector3(.016f, .003f, .001f), .001f, Alloy, angle * Quaternion.Euler(0f, 0f, -38f));
            Vector3 stalk = hub + new Vector3(-.065f, -.027f, .05f);
            Pipe(mesh, new[] { stalk, stalk + new Vector3(-.080f, .017f, .008f), stalk + new Vector3(-.119f, .021f, -.003f) }, .006f, 10, Frame);
        }

        private static void BuildScooter(MeshBuilder mesh)
        {
            var body = new Color32(53, 125, 134, 181);
            Panel(mesh, new Vector3(0f, -.334f, .64f), new Vector3(.37f, .36f, .15f), .10f, body, Quaternion.Euler(-11f, 0f, 0f));
            Panel(mesh, new Vector3(0f, -.231f, .528f), new Vector3(.243f, .125f, .057f), .059f, Frame, Quaternion.Euler(32f, 0f, 0f));
            Gauge(mesh, new Vector3(0f, -.225f, .493f), .048f, Quaternion.Euler(32f, 0f, 0f));
            var chrome = new Vector3(0f, -.266f, .477f);
            for (int side = -1; side <= 1; side += 2)
            {
                Pipe(mesh, new[] { chrome, chrome + new Vector3(side * .11f, 0f, -.005f),
                    chrome + new Vector3(side * .16f, .017f, -.028f), chrome + new Vector3(side * .255f, .031f, -.064f),
                    chrome + new Vector3(side * .32f, .033f, -.065f) }, .009f, 12, Alloy, bend: .021f);
                Vector3 grip = chrome + new Vector3(side * .268f, .031f, -.064f);
                Vector3 end = grip + Vector3.right * (side * .108f);
                Pipe(mesh, new[] { grip, end }, .023f, 18, Rubber);
                for (int i = 1; i <= 5; i++)
                {
                    Vector3 ring = Vector3.Lerp(grip, end, i / 6f);
                    Ring(mesh, ring, Quaternion.Euler(0f, 90f, 0f), .0227f, .0015f, Frame, 20, 5);
                }
                Pipe(mesh, new[] { grip + new Vector3(0f, .009f, .018f), grip + new Vector3(side * .061f, .013f, .038f),
                    end + new Vector3(side * .016f, .010f, .032f) }, .005f, 10, Alloy, bend: .008f);
                Vector3 mirror = new Vector3(side * .351f, -.075f, .55f);
                Pipe(mesh, new[] { grip, grip + new Vector3(side * .020f, .090f, .055f), mirror }, .006f, 10, Rubber, bend: .018f);
                Mirror(mesh, mirror, new Vector2(.115f, .067f), side * 13f);
                Panel(mesh, grip - Vector3.right * (side * .018f), new Vector3(.047f, .046f, .041f), .012f, Frame, Quaternion.identity);
            }
        }

        private static void Gauge(MeshBuilder mesh, Vector3 center, float radius, Quaternion rotation)
        {
            Ring(mesh, center, rotation, radius, radius * .083f, Alloy, 36, 7);
            var normal = rotation * Vector3.back;
            const int ticks = 17;
            for (int i = 0; i < ticks; i++)
            {
                var tick = rotation * Quaternion.Euler(0f, 0f, 137f - i * 17f);
                bool major = i % 4 == 0;
                Mark(mesh, center + normal * .002f + tick * new Vector3(0f, radius * .77f, 0f),
                    new Vector2(radius * (major ? .067f : .036f), radius * (major ? .23f : .13f)),
                    i > 13 ? Warning : DialMark, tick);
            }
            var needleAngle = rotation * Quaternion.Euler(0f, 0f, 109f);
            Mark(mesh, center + normal * .003f + needleAngle * Vector3.up * (radius * .31f),
                new Vector2(radius * .054f, radius * .65f), Warning, needleAngle);
            Panel(mesh, center + normal * .004f, new Vector3(radius * .26f, radius * .26f, .004f), radius * .13f, Frame, rotation);
        }

        private static void Screen(MeshBuilder mesh, Vector3 center, Vector2 size, Quaternion rotation)
        {
            Panel(mesh, center, new Vector3(size.x, size.y, .004f), .004f, Display, rotation);
            for (int i = 0; i < 3; i++)
            {
                float width = size.x * (.70f - i * .14f);
                Mark(mesh, center + rotation * new Vector3((width - size.x * .70f) * .5f, size.y * (.22f - .21f * i), -.003f),
                    new Vector2(width, size.y * .043f), DialMark, rotation);
            }
        }

        private static void Vent(MeshBuilder mesh, Vector3 center, float width, Quaternion rotation)
        {
            Panel(mesh, center, new Vector3(width, .038f, .024f), .008f, Rubber, rotation);
            for (int i = 0; i < 4; i++)
                Panel(mesh, center + rotation * new Vector3(0f, (i - 1.5f) * .0054f, -.013f),
                    new Vector3(width * .81f, .0018f, .003f), .0005f, Trim, rotation);
            Panel(mesh, center + rotation * new Vector3(.011f, -.001f, -.016f), new Vector3(.017f, .007f, .006f), .0018f, Alloy, rotation);
        }

        private static void SwitchBank(MeshBuilder mesh, Vector3 center, Color32 accent)
        {
            var tilt = Quaternion.Euler(27f, 0f, 0f);
            Panel(mesh, center, new Vector3(.16f, .048f, .026f), .012f, Rubber, tilt);
            for (int i = 0; i < 5; i++)
            {
                var position = center + tilt * new Vector3((i - 2) * .026f, -.002f, -.018f);
                Panel(mesh, position, new Vector3(.021f, .018f, .008f), .004f, i % 2 == 0 ? accent : Trim, tilt);
                Mark(mesh, position + tilt * new Vector3(0f, .004f, -.005f), new Vector2(.010f, .0015f), DialMark, tilt);
            }
        }

        private static void Mirror(MeshBuilder mesh, Vector3 center, Vector2 size, float yaw)
        {
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Panel(mesh, center, new Vector3(size.x, size.y, .026f), .015f, Rubber, rotation);
            Panel(mesh, center + rotation * Vector3.back * .014f, new Vector3(size.x * .84f, size.y * .78f, .003f),
                .009f, new Color32(103, 136, 152, 111), rotation);
        }

        private static void Mark(MeshBuilder mesh, Vector3 center, Vector2 size, Color32 color, Quaternion rotation)
        {
            Vector3 right = rotation * Vector3.right * (size.x * .5f);
            Vector3 up = rotation * Vector3.up * (size.y * .5f);
            mesh.AddQuad(center - right - up, center + right - up, center + right + up, center - right + up,
                rotation * Vector3.back, color);
        }

        private static void Box(MeshBuilder mesh, Vector3 position, Vector3 size, Color32 color) =>
            mesh.AddBox(position, size, color, color, bottom: true);

        private static void Beam(MeshBuilder mesh, Vector3 start, Vector3 end, float width, float depth, Color32 color)
        {
            Vector3 span = end - start;
            Panel(mesh, (start + end) * .5f, new Vector3(width, span.magnitude, depth), width * .19f, color,
                Quaternion.FromToRotation(Vector3.up, span));
        }

        private static void Panel(MeshBuilder mesh, Vector3 center, Vector3 size, float radius, Color32 color, Quaternion rotation)
        {
            // Planar capped profile and a small bevel. Straight spans keep constant normals; corner normals follow the arc.
            int cornerSteps = radius >= .014f ? 5 : 3;
            int count = 4 * (cornerSteps + 1);
            float halfWidth = size.x * .5f, halfHeight = size.y * .5f, halfDepth = size.z * .5f;
            radius = Mathf.Min(radius, Mathf.Min(halfWidth, halfHeight));
            float bevel = Mathf.Min(halfDepth * .50f, radius * .35f);
            Vector3 front = rotation * Vector3.back, back = -front;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                Vector3 n0 = Normal(i), n1 = Normal(j);
                Vector3 a = Point(i, -halfDepth, bevel), b = Point(j, -halfDepth, bevel);
                Vector3 c = Point(i, -halfDepth + bevel, 0f), d = Point(j, -halfDepth + bevel, 0f);
                Vector3 e = Point(i, halfDepth - bevel, 0f), f = Point(j, halfDepth - bevel, 0f);
                Vector3 g = Point(i, halfDepth, bevel), h = Point(j, halfDepth, bevel);
                mesh.AddTriangle(center + front * halfDepth, a, b, front, color);
                mesh.AddTriangle(center + back * halfDepth, g, h, back, color);
                SmoothQuad(mesh, a, b, d, c, front + n0, front + n1, n1 + front * .20f, n0 + front * .20f, color);
                SmoothQuad(mesh, c, d, f, e, n0, n1, n1, n0, color);
                SmoothQuad(mesh, e, f, h, g, n0 + back * .20f, n1 + back * .20f, back + n1, back + n0, color);
            }

            Vector3 Normal(int i)
            {
                float angle = (i / (cornerSteps + 1) + (float)(i % (cornerSteps + 1)) / cornerSteps) * Mathf.PI * .5f;
                return rotation * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            }

            Vector3 Point(int i, float z, float inset)
            {
                int corner = i / (cornerSteps + 1);
                float x = (corner is 0 or 3 ? 1f : -1f) * (halfWidth - radius);
                float y = (corner < 2 ? 1f : -1f) * (halfHeight - radius);
                return center + rotation * new Vector3(x, y, z) + Normal(i) * (radius - inset);
            }
        }

        private static void Ring(MeshBuilder mesh, Vector3 center, Quaternion rotation, float radius, float tube,
            Color32 color, int around, int sides)
        {
            for (int i = 0; i < around; i++)
            for (int j = 0; j < sides; j++)
            {
                var a = Point(i, j); var b = Point(i + 1, j);
                var c = Point(i + 1, j + 1); var d = Point(i, j + 1);
                SmoothQuad(mesh, a.Position, b.Position, c.Position, d.Position, a.Normal, b.Normal, c.Normal, d.Normal, color);
            }

            (Vector3 Position, Vector3 Normal) Point(int i, int j)
            {
                float a = i * (Mathf.PI * 2f / around), b = j * (Mathf.PI * 2f / sides);
                var radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                Vector3 normal = rotation * (radial * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b));
                return (center + rotation * radial * radius + normal * tube, normal);
            }
        }

        private static void Pipe(MeshBuilder mesh, Vector3[] points, float radius, int sides, Color32 color, float bend = 0f)
        {
            if (bend > 0f) points = FilletPipeBends(points, bend);
            var frames = new (Vector3 U, Vector3 V)[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 span = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 u = Vector3.Cross(span, Vector3.forward).normalized;
                if (u.sqrMagnitude < .1f) u = Vector3.Cross(span, Vector3.up).normalized;
                frames[i] = (u, Vector3.Cross(span, u));
            }
            for (int i = 0; i < points.Length - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                Vector3 a = Normal(i, j), b = Normal(i, j + 1), c = Normal(i + 1, j + 1), d = Normal(i + 1, j);
                SmoothQuad(mesh, points[i] + a * radius, points[i] + b * radius,
                    points[i + 1] + c * radius, points[i + 1] + d * radius, a, b, c, d, color);
            }

            Vector3 Normal(int i, int j)
            {
                float angle = Mathf.PI * (2f * j / sides);
                return frames[i].U * Mathf.Cos(angle) + frames[i].V * Mathf.Sin(angle);
            }
        }

        private static Vector3[] FilletPipeBends(Vector3[] points, float bend)
        {
            const int steps = 8;
            var rounded = new List<Vector3>(2 + (points.Length - 2) * (steps + 1)) { points[0] };
            for (int i = 1; i < points.Length - 1; i++)
            {
                Vector3 corner = points[i];
                Vector3 incoming = points[i - 1] - corner, outgoing = points[i + 1] - corner;
                float inset = Mathf.Min(bend, .42f * Mathf.Min(incoming.magnitude, outgoing.magnitude));
                Vector3 start = corner + incoming.normalized * inset, end = corner + outgoing.normalized * inset;
                for (int j = 0; j <= steps; j++)
                {
                    float t = (float)j / steps;
                    rounded.Add(Vector3.Lerp(Vector3.Lerp(start, corner, t), Vector3.Lerp(corner, end, t), t));
                }
            }
            rounded.Add(points[points.Length - 1]);
            return rounded.ToArray();
        }

        private static void SmoothQuad(MeshBuilder mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Color32 color)
        {
            var normal = na + nb + nc + nd;
            mesh.AddTriangleColors(a, b, c, color, color, color, normal, normals: (na.normalized, nb.normalized, nc.normalized));
            mesh.AddTriangleColors(a, c, d, color, color, color, normal, normals: (na.normalized, nc.normalized, nd.normalized));
        }
    }
}
