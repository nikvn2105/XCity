using System;
using UnityEngine;

namespace XCity
{
    internal enum RailStockModel : byte
    {
        PassengerCab, PassengerTail, PassengerCoach, FreightEngine, LoadedWagon, EmptyWagon,
        LightPassenger, StandardPassenger, HeavyPassenger,
        LightFreight, StandardFreight, HeavyFreight,
        LightCoach, StandardCoach, HeavyCoach, Count
    }

    internal static class RailStockMeshes
    {
        private static readonly Color32 Graphite = new Color32(35, 43, 47, 255);
        private static readonly Color32 Iron = new Color32(63, 72, 73, 255);
        private static readonly Color32 Steel = new Color32(127, 140, 143, 255);
        private static readonly Color32 PaleMetal = new Color32(195, 203, 201, 255);
        private static readonly Color32 Gasket = new Color32(16, 27, 32, 255);
        private static readonly Color32 Glass = new Color32(24, 50, 62, 255);
        private static readonly Color32 GlassReflection = new Color32(100, 135, 143, 255);
        private static readonly Color32 IvoryLamp = new Color32(252, 238, 195, 0);
        private static readonly Color32 RedLamp = new Color32(231, 44, 43, 0);
        private static readonly Color32 Warning = new Color32(229, 167, 63, 255);

        private readonly struct Paint
        {
            internal readonly Color32 Body, Belt, Accent, Roof;

            internal Paint(Color32 body, Color32 belt, Color32 accent, Color32 roof)
            { Body = body; Belt = belt; Accent = accent; Roof = roof; }
        }

        private readonly struct Section
        {
            internal readonly float Z, Width, Bottom, Top;

            internal Section(float z, float width, float bottom, float top)
            { Z = z; Width = width; Bottom = bottom; Top = top; }

            internal Vector3 Point(Vector2 profile) =>
                new Vector3(profile.x * Width, Bottom + (Top - Bottom) * profile.y, Z);
        }

        private static readonly Vector2[] ShellProfile =
        {
            new Vector2(-.82f, 0f), new Vector2(.82f, 0f), new Vector2(.97f, .10f),
            new Vector2(1f, .22f), new Vector2(1f, .70f), new Vector2(.973f, .82f),
            new Vector2(.87f, .91f), new Vector2(.65f, .975f), new Vector2(.35f, 1f),
            new Vector2(-.35f, 1f), new Vector2(-.65f, .975f), new Vector2(-.87f, .91f),
            new Vector2(-.973f, .82f), new Vector2(-1f, .70f), new Vector2(-1f, .22f),
            new Vector2(-.97f, .10f)
        };

        internal static RailStockModel Select(RailEngine engine, bool freight, int car, int count, bool managed)
        {
            if (freight)
            {
                if (car != 0) return managed ? RailStockModel.EmptyWagon : RailStockModel.LoadedWagon;
                return engine switch
                {
                    RailEngine.Light => RailStockModel.LightFreight,
                    RailEngine.Standard => RailStockModel.StandardFreight,
                    RailEngine.Heavy => RailStockModel.HeavyFreight,
                    _ => RailStockModel.FreightEngine
                };
            }

            if (engine == RailEngine.Legacy)
                return car == 0 ? RailStockModel.PassengerCab : car == count - 1 ?
                    RailStockModel.PassengerTail : RailStockModel.PassengerCoach;
            return car == 0 ? engine switch
            {
                RailEngine.Light => RailStockModel.LightPassenger,
                RailEngine.Standard => RailStockModel.StandardPassenger,
                _ => RailStockModel.HeavyPassenger
            } : engine switch
            {
                RailEngine.Light => RailStockModel.LightCoach,
                RailEngine.Standard => RailStockModel.StandardCoach,
                _ => RailStockModel.HeavyCoach
            };
        }

        internal static Mesh Build(RailStockModel model, bool detail)
        {
            var mesh = new Mesh { name = $"Rail stock {model} ({(detail ? "near" : "far")})" };
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            switch (model)
            {
                case RailStockModel.LoadedWagon:
                case RailStockModel.EmptyWagon:
                    AddWagon(b, model == RailStockModel.LoadedWagon, detail);
                    break;
                case RailStockModel.FreightEngine:
                case RailStockModel.LightFreight:
                case RailStockModel.StandardFreight:
                case RailStockModel.HeavyFreight:
                    AddFreightEngine(b, model, detail);
                    break;
                default:
                    AddPassenger(b, model, detail);
                    break;
            }
            b.ApplyTo(mesh);
            return mesh;
        }

        private static Paint PassengerPaint(RailStockModel model) => model switch
        {
            RailStockModel.LightPassenger or RailStockModel.LightCoach => new Paint(
                new Color32(213, 231, 224, 255), new Color32(35, 91, 86, 255), new Color32(126, 175, 146, 255), PaleMetal),
            RailStockModel.StandardPassenger or RailStockModel.StandardCoach => new Paint(
                new Color32(215, 224, 233, 255), new Color32(33, 57, 93, 255), new Color32(91, 153, 173, 255), PaleMetal),
            RailStockModel.HeavyPassenger or RailStockModel.HeavyCoach => new Paint(
                new Color32(237, 222, 193, 255), new Color32(103, 43, 57, 255), new Color32(191, 146, 82, 255), PaleMetal),
            _ => new Paint(new Color32(218, 230, 229, 255), new Color32(38, 86, 110, 255),
                new Color32(87, 156, 155, 255), PaleMetal)
        };

        private static Paint FreightPaint(RailStockModel model) => model switch
        {
            RailStockModel.LightFreight => new Paint(new Color32(151, 77, 51, 255), new Color32(92, 45, 36, 255),
                new Color32(204, 164, 91, 255), Iron),
            RailStockModel.StandardFreight => new Paint(new Color32(63, 95, 86, 255), new Color32(36, 76, 75, 255),
                new Color32(188, 169, 105, 255), Iron),
            RailStockModel.HeavyFreight => new Paint(new Color32(132, 55, 65, 255), new Color32(72, 37, 49, 255),
                new Color32(201, 161, 91, 255), Iron),
            _ => new Paint(new Color32(93, 106, 126, 255), new Color32(46, 58, 75, 255),
                new Color32(218, 161, 80, 255), Iron)
        };

        private static void AddPassenger(MeshBuilder b, RailStockModel model, bool detail)
        {
            Paint paint = PassengerPaint(model);
            bool cab = model is RailStockModel.PassengerCab or RailStockModel.PassengerTail or RailStockModel.LightPassenger
                or RailStockModel.StandardPassenger or RailStockModel.HeavyPassenger;
            bool tail = model == RailStockModel.PassengerTail;
            bool light = model is RailStockModel.LightPassenger or RailStockModel.LightCoach;
            bool heavy = model is RailStockModel.HeavyPassenger or RailStockModel.HeavyCoach;
            float width = light ? .352f : heavy ? .389f : .374f;
            float roof = light ? .773f : heavy ? .835f : .802f;
            float nose = heavy ? .17f : light ? .115f : .135f;
            const float sill = .248f;
            float wallEnd = cab ? .540f - nose : .505f;
            var rear = new Section(-.538f, width * .92f, sill, roof - .028f);
            var mid = new Section(-.491f, width, sill, roof);
            var front = new Section(wallEnd, width, sill, roof);
            var lip = new Section(.548f, width * (cab ? .72f : .92f), sill + (cab ? .033f : 0f),
                roof - (cab ? .130f : .028f));
            Section[] sections = cab && detail
                ? new[] { rear, mid, front, new Section(.483f, width * .91f, sill + .014f, roof - .046f), lip }
                : new[] { rear, mid, front, lip };
            AddShell(b, sections, paint);
            AddRunningGear(b, .655f, detail, passenger: true);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (width + .002f);
                SidePanel(b, x, .355f, .385f, -.486f, wallEnd, .008f, paint.Accent);
                float doorCenter = cab ? -.313f : -.337f;
                AddPassengerDoor(b, x, doorCenter, paint, detail);
                float begin = -.217f;
                float end = cab ? wallEnd - .022f : .244f;
                int windows = cab ? 3 : 4;
                float interval = (end - begin) / windows;
                for (int i = 0; i < windows; i++)
                {
                    float start = begin + interval * i + .008f;
                    float top = roof - .145f;
                    SidePanel(b, x, .492f, top, start, start + interval - .014f, .016f, Gasket);
                    SideGlass(b, x + side * .002f, .503f, top - .010f, start + .009f, start + interval - .023f, detail);
                    if (detail)
                        SidePanel(b, x + side * .003f, .488f, .494f, start + .006f, start + interval - .020f, .002f, Steel);
                }
                if (!cab) AddPassengerDoor(b, x, .350f, paint, detail);

                if (detail)
                {
                    // Recessed sill and individual window trim interrupt the long painted side.
                    SidePanel(b, x, .307f, .326f, -.473f, wallEnd - .026f, .003f, Graphite);
                    SidePanel(b, x, .332f, .337f, -.473f, wallEnd - .026f, .003f, Steel);
                    SidePanel(b, x, .406f, .427f, -.166f, -.080f, .003f, paint.Belt);
                    SidePanel(b, x + side * .002f, .411f, .419f, -.155f, -.130f, .002f, paint.Accent);
                    SidePanel(b, x + side * .002f, .411f, .419f, -.122f, -.098f, .002f, paint.Accent);
                }
            }

            if (cab)
            {
                float screenTop = lip.Top - .047f;
                float screenBottom = screenTop - .151f;
                AddWindshield(b, .550f, lip.Width * .85f, screenBottom, screenTop, detail);
                for (int side = -1; side <= 1; side += 2)
                {
                    float at = side * lip.Width * .69f;
                    b.AddBox(new Vector3(at, sill + .128f, .551f), new Vector3(.083f, .050f, .014f), Graphite, Graphite);
                    b.AddBox(new Vector3(at, sill + .130f, .559f), new Vector3(.064f, .024f, .006f),
                        tail ? RedLamp : IvoryLamp, PaleMetal);
                }
                b.AddBox(new Vector3(0f, sill + .056f, .548f), new Vector3(lip.Width * 1.47f, .022f, .017f),
                    paint.Belt, paint.Accent);
            }

            AddGangway(b, -1, sill, paint, detail);
            if (!cab) AddGangway(b, 1, sill, paint, detail);
            AddRoofUnit(b, roof, cab ? -.176f : -.028f, detail, .202f, cab ? .23f : .29f);
            if (heavy && cab && detail)
            {
                b.AddBox(new Vector3(0f, roof + .014f, -.379f), new Vector3(.174f, .032f, .112f), Iron, Steel);
                b.AddBox(new Vector3(0f, roof + .039f, -.38f), new Vector3(.144f, .012f, .021f), PaleMetal, Steel);
            }
        }

        private static void AddPassengerDoor(MeshBuilder b, float x, float z, Paint paint, bool detail)
        {
            float outward = Math.Sign(x) * .002f;
            SidePanel(b, x, .296f, .638f, z - .070f, z + .070f, .012f, Gasket);
            SidePanel(b, x + outward, .304f, .631f, z - .063f, z + .063f, .010f, paint.Belt);
            SideGlass(b, x + outward * 2f, .482f, .599f, z - .044f, z + .044f, detail);
            if (detail)
            {
                SidePanel(b, x + outward * 3f, .359f, .373f, z + .032f, z + .051f, .002f, PaleMetal);
                SidePanel(b, x + outward * 3f, .306f, .312f, z - .055f, z + .055f, .001f, Steel);
            }
        }

        private static void AddFreightEngine(MeshBuilder b, RailStockModel model, bool detail)
        {
            Paint paint = FreightPaint(model);
            bool light = model == RailStockModel.LightFreight;
            bool heavy = model == RailStockModel.HeavyFreight;
            float hood = light ? .661f : heavy ? .74f : .699f;
            float roof = light ? .805f : heavy ? .895f : .844f;
            float cabHalf = light ? .342f : heavy ? .392f : .370f;
            var cabBack = new Section(.075f, cabHalf * .94f, .302f, roof - .035f);
            var cabWall = new Section(.121f, cabHalf, .302f, roof);
            var cabFront = new Section(.390f, cabHalf, .302f, roof);
            var cabNose = new Section(.461f, cabHalf * .88f, .305f, roof - .067f);
            AddRunningGear(b, .724f, detail, passenger: false);
            AddShell(b, new[] { new Section(-.521f, .241f, .283f, hood - .049f),
                new Section(-.473f, .279f, .283f, hood), new Section(.106f, .279f, .283f, hood) }, paint);
            AddShell(b, new[] { cabBack, cabWall, cabFront, cabNose }, paint);
            AddWindshield(b, .463f, cabNose.Width * .833f, roof - .237f, roof - .106f, detail);
            b.AddBox(new Vector3(0f, .315f, .502f), new Vector3(.50f, .120f, .101f), paint.Belt, paint.Body);
            b.AddBox(new Vector3(0f, .267f, .548f), new Vector3(.627f, .046f, .018f), paint.Accent, paint.Accent);
            b.AddBox(new Vector3(0f, .235f, .544f), new Vector3(.613f, .031f, .039f), Iron, Steel);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (cabHalf + .004f);
                SidePanel(b, x, .402f, roof - .136f, .248f, .374f, .012f, Gasket);
                SideGlass(b, x + side * .002f, roof - .268f, roof - .151f, .264f, .363f, detail);
                SidePanel(b, x, .352f, roof - .167f, .121f, .229f, .008f, paint.Belt);
                SideGlass(b, x + side * .002f, roof - .264f, roof - .184f, .137f, .214f, detail);
                SidePanel(b, side * .283f, .350f, hood - .087f, -.444f, -.214f, .013f, Graphite);
                SidePanel(b, side * .283f, .371f, hood - .106f, -.169f, -.033f, .012f, paint.Belt);
                b.AddBox(new Vector3(side * .193f, .334f, .558f), new Vector3(.105f, .056f, .014f), Graphite, Graphite);
                b.AddBox(new Vector3(side * .193f, .337f, .567f), new Vector3(.071f, .025f, .006f), IvoryLamp, PaleMetal);
                if (!detail) continue;

                for (int i = 0; i < (heavy ? 7 : 5); i++)
                {
                    float y = .375f + (hood - .473f) / (heavy ? 7f : 5f) * i;
                    SidePanel(b, side * .286f, y, y + .010f, -.432f, -.225f, .003f, Steel);
                }
                for (int i = 0; i < 3; i++)
                    b.AddBox(new Vector3(side * .329f, .264f - .040f * i, .424f),
                        new Vector3(.120f, .018f, .104f), Iron, Steel);
                b.AddBox(new Vector3(side * .369f, .425f, .457f), new Vector3(.015f, .287f, .014f), paint.Accent, paint.Accent);
                b.AddBox(new Vector3(side * .369f, .563f, .503f), new Vector3(.015f, .014f, .103f), paint.Accent, paint.Accent);
                b.AddBox(new Vector3(side * .369f, .423f, .549f), new Vector3(.015f, .284f, .014f), paint.Accent, paint.Accent);
                SidePanel(b, x + side * .004f, .429f, .439f, .184f, .217f, .003f, PaleMetal);
                SidePanel(b, side * .282f, .319f, .338f, -.467f, .091f, .004f, Iron);
                for (int j = 0; j < 3; j++)
                {
                    float z = -.147f + j * .038f;
                    SidePanel(b, side * .285f, .389f, hood - .125f, z, z + .004f, .002f, Iron);
                }
            }

            AddRoofUnit(b, hood, -.338f, detail, .25f, .197f);
            b.AddBox(new Vector3(0f, hood + .019f, -.102f), new Vector3(.155f, .041f, .142f), Graphite, Steel);
            if (detail)
                b.AddBox(new Vector3(.048f, hood + .045f, -.103f), new Vector3(.048f, .018f, .085f), Iron, Graphite);
        }

        private static void AddWagon(MeshBuilder b, bool loaded, bool detail)
        {
            AddRunningGear(b, .670f, detail, passenger: false);
            b.AddBox(new Vector3(0f, .245f, 0f), new Vector3(WagonDeckWidth, .041f, WagonDeckLength), Iron, Steel);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * .318f, .232f, 0f), new Vector3(.044f, .096f, 1.035f), Graphite, Iron);
                for (int i = 0; i < TransportRules.CargoPerRailWagon; i++)
                {
                    float z = ContainerPosition(i).z;
                    for (int corner = -1; corner <= 1; corner += 2)
                        b.AddBox(new Vector3(side * .376f, TwistLockTop - .013f, z + corner * .134f),
                            new Vector3(.051f, .026f, .034f), Warning, Warning);
                    if (detail)
                        b.AddBox(new Vector3(side * .344f, .237f, z), new Vector3(.009f, .018f, .029f), PaleMetal, PaleMetal);
                }
            }
            if (detail)
                for (int i = -2; i <= 2; i++)
                    b.AddBox(new Vector3(0f, .267f, i * .163f), new Vector3(.585f, .008f, .026f), Graphite, Steel);
            if (!loaded) return;
            var color = new Color32(172, 86, 56, 255);
            for (int slot = 0; slot < TransportRules.CargoPerRailWagon; slot++)
                IntermodalContainerMesh.Add(b, ContainerPosition(slot), color, crosswise: true, detailed: detail);
        }

        internal const float WagonDeckWidth = .82f, WagonDeckLength = 1.072f;
        private const float ContainerSpacing = .35f, TwistLockTop = .281f;

        internal static Vector3 ContainerPosition(int slot) => new Vector3(0f,
            TwistLockTop + IntermodalContainerMesh.HalfHeight,
            (slot - (TransportRules.CargoPerRailWagon - 1) * .5f) * ContainerSpacing);

        private static void AddRunningGear(MeshBuilder b, float width, bool detail, bool passenger)
        {
            b.AddBox(new Vector3(0f, .199f, 0f), new Vector3(width, .100f, 1.059f), Graphite, Iron, bottom: true);
            b.AddBox(new Vector3(0f, .144f, 0f), new Vector3(width * .55f, .105f, .328f), Iron, Graphite);
            const float axleHeight = .117f;
            for (int truck = -1; truck <= 1; truck += 2)
            {
                float center = truck * .345f;
                b.AddBox(new Vector3(0f, .164f, center), new Vector3(.565f, .106f, .302f), Iron, Graphite);
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    float z = center + axle * .098f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        AddWheel(b, side, z, axleHeight, detail);
                        if (!detail) continue;
                        b.AddBox(new Vector3(side * .321f, .164f, z), new Vector3(.032f, .038f, .044f), Iron, Steel);
                        for (int i = 0; i < 3; i++)
                            b.AddBox(new Vector3(side * .333f, .175f + i * .009f, z),
                                new Vector3(.017f, .0045f, .048f), Steel, Steel);
                    }
                }
                if (detail)
                    for (int side = -1; side <= 1; side += 2)
                        b.AddBox(new Vector3(side * .315f, .158f, center),
                            new Vector3(.038f, .038f, .116f), Graphite, Iron);
            }

            for (int end = -1; end <= 1; end += 2)
            {
                b.AddBox(new Vector3(0f, .182f, end * .536f), new Vector3(width * .83f, .085f, .048f), Graphite, Iron);
                b.AddBox(new Vector3(0f, .168f, end * .564f), new Vector3(.133f, .048f, .034f), Iron, Steel);
                if (detail && !passenger)
                    for (int side = -1; side <= 1; side += 2)
                        b.AddBox(new Vector3(side * .185f, .174f, end * .554f), new Vector3(.048f, .043f, .025f), Iron, Steel);
            }
        }

        private static void AddWheel(MeshBuilder b, int side, float z, float y, bool detail)
        {
            const float inner = .246f, outer = .306f, radius = .117f;
            int segments = detail ? 12 : 7;
            var normal = new Vector3(side, 0f, 0f);
            var center = new Vector3(side * outer, y, z);
            for (int i = 0; i < segments; i++)
            {
                float a = i * (2f * Mathf.PI / segments);
                float t = (i + 1) * (2f * Mathf.PI / segments);
                var v = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                var w = new Vector3(0f, Mathf.Cos(t), Mathf.Sin(t));
                var p = center + v * radius;
                var q = center + w * radius;
                Vector3 inside = normal * (outer - inner);
                b.AddQuad(p - inside, q - inside, q, p, (v + w).normalized, Iron);
                if (detail)
                {
                    var hub = center + normal * .007f;
                    b.AddQuad(p, q, center + w * .089f, center + v * .089f, normal, Steel);
                    b.AddQuad(center + v * .089f, center + w * .089f, hub + w * .035f, hub + v * .035f, normal, Graphite);
                    b.AddTriangle(hub, hub + v * .035f, hub + w * .035f, normal, Steel);
                }
                else b.AddTriangle(center, p, q, normal, Graphite);
            }
        }

        private static void AddShell(MeshBuilder b, Section[] sections, Paint paint)
        {
            for (int ring = 1; ring < sections.Length; ring++)
            for (int i = 0; i < ShellProfile.Length; i++)
            {
                int j = (i + 1) % ShellProfile.Length;
                var a = sections[ring - 1];
                var z = sections[ring];
                var p = a.Point(ShellProfile[i]);
                var q = a.Point(ShellProfile[j]);
                var r = z.Point(ShellProfile[j]);
                var s = z.Point(ShellProfile[i]);
                Vector3 outward = new Vector3((p.x + q.x) * .5f, (ShellProfile[i].y + ShellProfile[j].y) * .5f - .45f, 0f);
                float y = (ShellProfile[i].y + ShellProfile[j].y) * .5f;
                var color = y < .20f ? paint.Belt : y > .90f ? paint.Roof : paint.Body;
                if (y > .76f)
                {
                    // Blend the normals across the roof shoulder while keeping the metal panel edges crisp.
                    var n0 = ShellNormal(a, z, i);
                    var n1 = ShellNormal(a, z, j);
                    b.AddTriangleColors(p, q, r, color, color, color, outward, normals: (n0, n1, n1));
                    b.AddTriangleColors(p, r, s, color, color, color, outward, normals: (n0, n1, n0));
                }
                else b.AddQuad(p, q, r, s, outward, color);
            }

            Cap(sections[0], Vector3.back);
            Cap(sections[^1], Vector3.forward);

            void Cap(Section section, Vector3 outward)
            {
                var mid = new Vector3(0f, (section.Top + section.Bottom) * .5f, section.Z);
                for (int i = 0; i < ShellProfile.Length; i++)
                    b.AddTriangle(mid, section.Point(ShellProfile[i]),
                        section.Point(ShellProfile[(i + 1) % ShellProfile.Length]), outward, paint.Body);
            }
        }

        private static Vector3 ShellNormal(Section a, Section z, int corner)
        {
            int previous = (corner + ShellProfile.Length - 1) % ShellProfile.Length;
            int next = (corner + 1) % ShellProfile.Length;
            var edge = a.Point(ShellProfile[next]) - a.Point(ShellProfile[previous]);
            return Vector3.Cross(edge, z.Point(ShellProfile[corner]) - a.Point(ShellProfile[corner])).normalized;
        }

        private static void SidePanel(MeshBuilder b, float x, float low, float high,
            float from, float to, float radius, Color32 color)
        {
            radius = Math.Min(radius, Math.Min((high - low) * .49f, (to - from) * .49f));
            Vector3 facing = x > 0f ? Vector3.right : Vector3.left;
            b.AddQuad(new Vector3(x, low, from + radius), new Vector3(x, low, to - radius),
                new Vector3(x, high, to - radius), new Vector3(x, high, from + radius), facing, color);
            End(from + radius, from);
            End(to - radius, to);

            void End(float core, float outer)
            {
                b.AddQuad(new Vector3(x, low, core), new Vector3(x, low + radius, outer),
                    new Vector3(x, high - radius, outer), new Vector3(x, high, core), facing, color);
            }
        }

        private static void SideGlass(MeshBuilder b, float x, float low, float high,
            float from, float to, bool detail)
        {
            Vector3 facing = x > 0f ? Vector3.right : Vector3.left;
            b.AddQuadColors(new Vector3(x, low, from), new Vector3(x, low, to),
                new Vector3(x, high, to), new Vector3(x, high, from),
                GlassReflection, Glass, Glass, Glass, facing);
            if (!detail) return;
            float top = high - .016f;
            float bottom = low + .012f;
            float width = to - from;
            Color32 sky = Color32.Lerp(Glass, GlassReflection, .53f);
            x += Math.Sign(x) * .0007f;
            b.AddQuad(new Vector3(x, bottom, from + width * .20f), new Vector3(x, bottom, from + width * .29f),
                new Vector3(x, top, from + width * .57f), new Vector3(x, top, from + width * .48f), facing, sky);
        }

        private static void AddWindshield(MeshBuilder b, float z, float half, float low, float high, bool detail)
        {
            FrontPanel(half, low, high, z, Graphite, Graphite);
            FrontPanel(half * .92f, low + .011f, high - .011f, z + .002f, GlassReflection, Gasket);
            if (!detail) return;
            float inset = half * .755f;
            b.AddQuad(new Vector3(-inset, low + .037f, z + .005f), new Vector3(inset * .5f, high - .033f, z + .005f),
                new Vector3(inset * .81f, high - .033f, z + .005f), new Vector3(-inset * .50f, low + .037f, z + .005f),
                Vector3.forward, Color32.Lerp(Glass, GlassReflection, .65f));
            b.AddBox(new Vector3(0f, (low + high) * .5f, z + .006f), new Vector3(.012f, high - low, .008f), Gasket, Gasket);
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(side * half * .50f, low + .032f, z + .010f), new Vector3(.080f, .009f, .006f), Iron, Iron);

            void FrontPanel(float width, float y0, float y1, float depth, Color32 near, Color32 far) =>
                b.AddQuadColors(new Vector3(-width, y0, depth), new Vector3(width, y0, depth),
                    new Vector3(width * .92f, y1, depth), new Vector3(-width * .92f, y1, depth),
                    near, far, Glass, Glass, Vector3.forward);
        }

        private static void AddGangway(MeshBuilder b, int end, float sill, Paint paint, bool detail)
        {
            b.AddBox(new Vector3(0f, sill + .195f, end * .540f), new Vector3(.263f, .350f, .035f), Graphite, Graphite, bottom: true);
            b.AddBox(new Vector3(0f, sill + .195f, end * .560f), new Vector3(.188f, .267f, .012f), paint.Belt, Iron);
            if (!detail) return;
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(side * .118f, sill + .198f, end * .560f),
                    new Vector3(.018f, .329f, .011f), Steel, Iron);
        }

        private static void AddRoofUnit(MeshBuilder b, float roof, float z, bool detail, float width, float length)
        {
            b.AddBox(new Vector3(0f, roof + .007f, z), new Vector3(width, .028f, length), Iron, Steel);
            if (!detail) return;
            for (int side = -1; side <= 1; side += 2)
                b.AddBox(new Vector3(side * width * .44f, roof + .025f, z),
                    new Vector3(width * .08f, .008f, length * .83f), PaleMetal, Steel);
            for (int i = -2; i <= 2; i++)
                b.AddBox(new Vector3(0f, roof + .024f, z + i * length * .14f),
                    new Vector3(width * .73f, .010f, .010f), Graphite, Iron);
        }
    }
}
