using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal enum VehicleCategory
    {
        Any,
        Residential,
        Commercial,
        Industrial,
        Civic
    }

    internal sealed class VehicleTemplate
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Color32[] Colors;
        public int[] Triangles;
        public byte[] PartIds;
        public Vector3[] PartPivots;
        public float Speed;
        public float WheelRadius;
        public float Length;
        public float RealWidth;
        public float RealHeight;
        public float RealLength;
        public Vector3 RealScale;
        public Vector3 DriverEye;
        public DriverCabinKind DriverCabin;
        public VehicleCategory Category;
        public string DisplayName;
        public bool IsTwoWheeler;
        public bool CanPark;
        public bool HasTrailer;
        public bool HasEmergencyLights;
        public Color32 StrobeLeftColor;
        public Color32 StrobeRightColor;
    }

    internal static class VehicleMeshFactory
    {
        public const byte PartBody = 0;
        public const byte PartWheelFL = 1;
        public const byte PartWheelFR = 2;
        public const byte PartWheelRL = 3;
        public const byte PartWheelRR = 4;
        public const byte PartStrobeL = 5;
        public const byte PartStrobeR = 6;
        public const byte PartWheelML = 7;
        public const byte PartWheelMR = 8;
        public const byte PartTrailer = 9;
        public const byte PartTrailerWheelFL = 10;
        public const byte PartTrailerWheelFR = 11;
        public const byte PartTrailerWheelRL = 12;
        public const byte PartTrailerWheelRR = 13;
        public const int PartCount = 14;

        private static readonly Color32 WheelDark = new Color32(28, 30, 34, 255);
        private static readonly Color32 WheelHub = new Color32(118, 124, 132, 255);
        private static readonly Color32 ChassisDark = new Color32(44, 48, 54, 255);
        private static readonly Color32 ChromeSilver = new Color32(204, 210, 218, 255);
        private static readonly Color32 SteelGrey = new Color32(82, 90, 100, 255);
        private static readonly Color32 GlassDark = new Color32(40, 52, 68, 255);
        private static readonly Color32 HeadlightWarm = new Color32(255, 240, 180, 0);
        private static readonly Color32 TaillightRed = new Color32(215, 45, 45, 0);
        private static readonly Color32 StrobeBlue = new Color32(45, 130, 255, 0);
        private static readonly Color32 StrobeRed = new Color32(255, 45, 45, 0);
        private static readonly Color32 StrobeWhite = new Color32(245, 248, 255, 0);
        private static readonly Color32 StrobeAmber = new Color32(255, 178, 36, 0);

        private static readonly Color32[] SedanColors =
        {
            new Color32(232, 232, 224, 255), // Pearl white
            new Color32(109, 41, 51, 255),   // Burgundy
            new Color32(37, 54, 77, 255),    // Deep navy
            new Color32(168, 175, 181, 255), // Metallic silver
            new Color32(52, 58, 65, 255)     // Gunmetal
        };

        private static readonly Color32[] MotorcyclePaints =
        {
            new Color32(104, 38, 51, 255), new Color32(53, 65, 80, 255),
            new Color32(223, 221, 207, 255), new Color32(49, 87, 79, 255),
            new Color32(177, 183, 187, 255), new Color32(45, 61, 76, 255),
            new Color32(46, 48, 52, 255), new Color32(62, 80, 63, 255)
        };

        private readonly struct WeightedTemplate
        {
            public readonly VehicleTemplate Template;
            public readonly int Weight;

            public WeightedTemplate(VehicleTemplate template, int weight)
            {
                Template = template;
                Weight = weight;
            }
        }

        private static WeightedTemplate[] _pool;
        private static VehicleTemplate[] _cargoTrucks;

        internal static VehicleTemplate FarmTruck
        {
            get
            {
                EnsureBuilt();
                return _cargoTrucks[0];
            }
        }

        private static VehicleTemplate _movingVan;
        internal static VehicleTemplate MovingVan => _movingVan ??=
            BuildDeliveryVan(new Color32(241, 233, 211, 255), new Color32(202, 104, 45, 255));

        private static int _totalWeight;
        private static WeightedTemplate[][] _categoryPools;
        private static int[] _categoryWeights;

        private static readonly VehicleTemplate[] ParkedCars = new VehicleTemplate[SedanColors.Length];
        private static readonly VehicleTemplate[] ResidentVehicles = new VehicleTemplate[VehicleScaleCatalog.ResidentVariantCount];

        internal static VehicleTemplate ParkedCar(int color)
        {
            int index = color % ParkedCars.Length;
            return ParkedCars[index] ??= BuildSedan(SedanColors[index], false, false);
        }

        private static VehicleTemplate _coveredPickup;

        internal static VehicleTemplate ResidentVehicle(byte visualVariant, int style = 0)
        {
            int slot = visualVariant & (VehicleScaleCatalog.ResidentVariantCount - 1);
            if (slot == 7 && (style & 1) != 0)
                return _coveredPickup ??= BuildPickup(new Color32(52, 73, 91, 255), VehicleCategory.Residential);
            if (slot == VehicleScaleCatalog.ResidentBicycleSlot) return Bicycle(style);
            ref VehicleTemplate cached = ref ResidentVehicles[slot];
            if (cached != null) return cached;

            if (slot == 4)
                return cached = BuildPassengerCar(new Color32(211, 173, 77, 255), VehicleModelKind.Taxi);
            if (slot == 3)
                return cached = BuildPassengerCar(SedanColors[slot], VehicleModelKind.Hatchback);
            if (slot < SedanColors.Length)
                return cached = ParkedCar(slot);
            if (slot == 5)
                return cached = BuildSuv(new Color32(72, 84, 98, 255));
            if (slot == 6)
                return cached = BuildPassengerCar(new Color32(189, 174, 148, 255), VehicleModelKind.Mpv);
            if (slot == 7)
                return cached = BuildPickup(new Color32(117, 53, 47, 255), VehicleCategory.Residential);

            int scooterIndex = (slot - VehicleScaleCatalog.ResidentScooterVariantStart) % MotorcyclePaints.Length;
            return cached = BuildMotorcycle(scooterIndex);
        }

        private static VehicleTemplate _routeBus;
        internal static VehicleTemplate RouteBus => _routeBus ??= BuildBus(new Color32(34, 161, 166, 255));
        private static VehicleTemplate _garbageTruck;
        internal static VehicleTemplate GarbageTruck => _garbageTruck ??= BuildGarbageTruck();
        private static VehicleTemplate _hearse;
        internal static VehicleTemplate Hearse => _hearse ??= BuildHearse();

        internal static VehicleTemplate PreviewDriverCabinTemplate(DriverCabinKind kind)
        {
            if (kind == DriverCabinKind.CityBus) return RouteBus;
            if (kind == DriverCabinKind.RefuseTruck) return GarbageTruck;
            EnsureBuilt();
            foreach (var entry in _pool)
                if (entry.Template.DriverCabin == kind) return entry.Template;
            foreach (var template in _cargoTrucks)
                if (template.DriverCabin == kind) return template;
            return null;
        }

        internal static VehicleTemplate PickOrdinary(System.Random rng, VehicleCategory district)
        {
            VehicleTemplate template;
            do template = PickForDistrict(rng, district);
            while (template.HasEmergencyLights);
            return template;
        }

        public static VehicleTemplate PickRandom(System.Random rng) =>
            PickForDistrict(rng, VehicleCategory.Any);

        public static VehicleTemplate PickForDistrict(System.Random rng, VehicleCategory district)
        {
            EnsureBuilt();
            int cat = (int)district;
            if (cat > 0 && cat < _categoryPools.Length && _categoryWeights[cat] > 0 && rng.Next(100) < 74)
                return PickFromPool(rng, _categoryPools[cat], _categoryWeights[cat]);
            return PickFromPool(rng, _pool, _totalWeight);
        }

        private static VehicleTemplate PickFromPool(System.Random rng, WeightedTemplate[] pool, int totalWeight)
        {
            int roll = rng.Next(totalWeight);
            int acc = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                acc += pool[i].Weight;
                if (roll < acc) return pool[i].Template;
            }
            return pool[0].Template;
        }

        private static void EnsureBuilt()
        {
            if (_pool != null) return;

            var list = new List<WeightedTemplate>(32);

            // Scooters (Residential — ~50% Vietnamese urban residential traffic)
            for (int i = 0; i < MotorcyclePaints.Length; i++)
                list.Add(new WeightedTemplate(BuildMotorcycle(i), 5));

            // Sedans across 5 colors (Residential & general)
            for (int i = 0; i < SedanColors.Length; i++)
                list.Add(new WeightedTemplate(BuildSedan(SedanColors[i], false, false), 4));

            list.Add(new WeightedTemplate(BuildPassengerCar(new Color32(52, 93, 87, 255), VehicleModelKind.Hatchback), 4));
            list.Add(new WeightedTemplate(BuildPassengerCar(new Color32(189, 174, 148, 255), VehicleModelKind.Mpv), 4));

            // Pickups & SUVs
            list.Add(new WeightedTemplate(BuildPickup(new Color32(117, 53, 47, 255), VehicleCategory.Residential), 5));
            list.Add(new WeightedTemplate(BuildPickup(new Color32(52, 92, 146, 255), VehicleCategory.Industrial), 4));
            list.Add(new WeightedTemplate(BuildSuv(new Color32(72, 84, 98, 255)), 5));
            list.Add(new WeightedTemplate(BuildSuv(new Color32(218, 222, 226, 255)), 4));

            // Taxi & Commercial Delivery Vans
            list.Add(new WeightedTemplate(BuildSedan(new Color32(211, 173, 77, 255), true, false), 6));
            list.Add(new WeightedTemplate(BuildDeliveryVan(new Color32(92, 62, 46, 255), new Color32(236, 186, 46, 255)), 5));
            list.Add(new WeightedTemplate(BuildDeliveryVan(new Color32(240, 244, 248, 255), new Color32(44, 126, 206, 255)), 5));

            // Civic & Emergency Fleet (Police, Ambulance, Fire Truck, School Bus)
            list.Add(new WeightedTemplate(BuildSedan(new Color32(238, 240, 244, 255), false, true), 5));
            list.Add(new WeightedTemplate(BuildAmbulance(), 5));
            list.Add(new WeightedTemplate(BuildFireTruck(), 6));
            list.Add(new WeightedTemplate(BuildSchoolBus(), 5));

            // Municipal service vehicles. City buses only enter traffic through scheduled routes.

            // Freight vehicles enter the scene in proportion to modeled cargo trips.
            _cargoTrucks = new[]
            {
                BuildTruck(),
                BuildDumpTruck(),
                BuildTankerSemi(),
                BuildContainerSemi(ContainerTractors[0], ContainerBoxes[0]),
                BuildContainerSemi(ContainerTractors[1], ContainerBoxes[1]),
                BuildContainerSemi(ContainerTractors[2], ContainerBoxes[2])
            };

            _pool = list.ToArray();
            _totalWeight = 0;
            for (int i = 0; i < _pool.Length; i++)
                _totalWeight += _pool[i].Weight;

            int categoryCount = 5;
            var catLists = new List<WeightedTemplate>[categoryCount];
            _categoryWeights = new int[categoryCount];
            for (int c = 0; c < categoryCount; c++)
                catLists[c] = new List<WeightedTemplate>(8);

            for (int i = 0; i < _pool.Length; i++)
            {
                int c = (int)_pool[i].Template.Category;
                if (c <= 0 || c >= categoryCount) continue;
                catLists[c].Add(_pool[i]);
                _categoryWeights[c] += _pool[i].Weight;
            }

            _categoryPools = new WeightedTemplate[categoryCount][];
            for (int c = 0; c < categoryCount; c++)
                _categoryPools[c] = catLists[c].ToArray();
        }

        private sealed class PartTracker
        {
            private readonly List<byte> _parts = new List<byte>(384);
            public readonly Vector3[] Pivots = new Vector3[PartCount];

            public void AssignFrom(MeshBuilder b, int startVert, byte partId)
            {
                int end = b.VertexCount;
                while (_parts.Count < end)
                    _parts.Add(partId);
                for (int i = startVert; i < end; i++)
                    _parts[i] = partId;
            }

            public byte[] ToArray(int vertexCount)
            {
                while (_parts.Count < vertexCount)
                    _parts.Add(PartBody);
                return _parts.ToArray();
            }
        }

        private static VehicleTemplate BuildSedan(Color32 color, bool isTaxi, bool isPolice) =>
            BuildPassengerCar(color, isPolice ? VehicleModelKind.Police :
                isTaxi ? VehicleModelKind.Taxi : VehicleModelKind.TouringSedan);

        private static VehicleTemplate BuildPickup(Color32 color, VehicleCategory category) =>
            BuildPassengerCar(color, VehicleModelKind.Pickup, category);

        private static VehicleTemplate BuildSuv(Color32 color) => BuildPassengerCar(color, VehicleModelKind.Crossover);

        private static VehicleTemplate BuildPassengerCar(Color32 paint, VehicleModelKind kind,
            VehicleCategory category = VehicleCategory.Residential)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();
            bool pickup = kind == VehicleModelKind.Pickup;
            bool suv = kind == VehicleModelKind.Crossover;
            bool mpv = kind == VehicleModelKind.Mpv;
            bool hatch = kind == VehicleModelKind.Hatchback;
            bool taxi = kind == VehicleModelKind.Taxi;
            bool police = kind == VehicleModelKind.Police;
            bool tall = pickup || suv || mpv;
            bool wagon = suv || mpv || hatch;
            float halfLength = pickup ? .97f : tall ? .92f : .85f;
            float halfWidth = tall ? .41f : .40f;
            float axle = tall ? .56f : .50f;
            float tire = tall ? .146f : .137f;
            float rocker = tall ? .117f : .088f;
            float shoulder = tall ? .52f : .455f;
            float roof = tall ? .84f : .755f;
            float frontGlass = pickup ? .49f : mpv ? .55f : .43f;
            float rearGlass = pickup ? -.25f : wagon ? -.77f : -.57f;
            float roofFront = frontGlass - (suv || pickup ? .16f : .24f);
            float roofRear = rearGlass + (wagon || pickup ? .085f : .22f);
            float belt = halfWidth - .028f;
            float roofWidth = halfWidth - .098f;
            var trim = new Color32(24, 29, 35, 255);
            var glass = new Color32(42, 56, 68, 255);
            var reflectedGlass = new Color32(70, 87, 100, 255);
            var wheelWell = Darken(paint, .42f);

            // Chamfered corners and shaped hood/trunk continue the beltline through both bumpers.
            float nose = halfLength - .008f;
            float tail = -halfLength + .008f;
            float noseTop = shoulder - (mpv ? .075f : .055f);
            float tailTop = shoulder - .032f;
            float bumperWidth = halfWidth - .035f;
            b.AddBox(new Vector3(0, rocker + .026f, 0), new Vector3(halfWidth * 1.54f, .072f, halfLength * 1.81f), trim, trim);
            if (pickup)
            {
                // The open bed has a dark stamped liner and raised tailgate; the other paint
                // treatments represent a tonneau cover or a cross-bed sports bar.
                b.AddBox(new Vector3(0, shoulder - .10f, -.61f), new Vector3(.70f, .06f, .64f), trim, SteelGrey);
                if (paint.r < 90)
                    b.AddBox(new Vector3(0, shoulder - .012f, -.59f), new Vector3(.69f, .033f, .61f), trim, SteelGrey);
                else
                    b.AddBox(new Vector3(0, shoulder + .055f, -.34f), new Vector3(.70f, .037f, .05f), trim, SteelGrey);
                b.AddBox(new Vector3(0, shoulder - .071f, -.92f), new Vector3(.75f, .14f, .04f), paint, paint);
            }
            else
            {
                Deck(tail, tailTop, belt, rearGlass, shoulder, belt);
                Deck(rearGlass, shoulder, belt, frontGlass, shoulder, belt);
            }
            Deck(frontGlass, shoulder, belt, nose, noseTop, belt);

            for (int side = -1; side <= 1; side += 2)
            {
                var outward = Vector3.right * side;
                if (pickup)
                    b.AddBox(new Vector3(side * (belt - .023f), shoulder - .025f, -.604f),
                        new Vector3(.049f, .045f, .68f), Darken(paint, .68f), paint);
                float radius = tire + .014f;
                float start = tail;
                foreach (float wheel in new[] { -axle, axle })
                {
                    Side(start, rocker, wheel - radius, rocker);
                    Vector3 last = new Vector3(halfWidth * side, rocker, wheel - radius);
                    for (int i = 1; i <= 6; i++)
                    {
                        float angle = Mathf.PI * (1f - i / 6f);
                        var next = new Vector3(halfWidth * side, Mathf.Max(rocker, tire + radius * Mathf.Sin(angle)),
                            wheel + radius * Mathf.Cos(angle));
                        Side(last.z, last.y, next.z, next.y);
                        var lip = new Vector3(.028f * side, 0, 0);
                        b.AddQuad(last, next, next - lip, last - lip, outward, wheelWell);
                        last = next;
                    }
                    start = wheel + radius;
                }
                Side(start, rocker, nose, rocker);
                b.AddBox(new Vector3((belt + .030f) * side, shoulder + .06f, frontGlass - .041f),
                    new Vector3(.073f, .043f, .076f), trim, paint);

                // Keep the opaque shell continuous, then project each window onto the
                // slope of the cabin. The gaps form the pillars at city-camera distances.
                Vector3 lowerRear = new Vector3(belt * side, shoulder, rearGlass);
                Vector3 lowerFront = new Vector3(belt * side, shoulder, frontGlass);
                Vector3 upperRear = new Vector3(roofWidth * side, roof, roofRear);
                Vector3 upperFront = new Vector3(roofWidth * side, roof, roofFront);
                b.AddQuad(lowerRear, lowerFront, upperFront, upperRear, outward, paint);
                int panes = wagon && !hatch ? 3 : 2;
                for (int pane = 0; pane < panes; pane++)
                {
                    float from = (pane + .06f) / panes;
                    float to = (pane + .94f) / panes;
                    var offset = outward * .006f;
                    var loA = Vector3.Lerp(lowerRear, lowerFront, from);
                    var loB = Vector3.Lerp(lowerRear, lowerFront, to);
                    var hiA = Vector3.Lerp(upperRear, upperFront, from);
                    var hiB = Vector3.Lerp(upperRear, upperFront, to);
                    b.AddQuadColors(Vector3.Lerp(loA, hiA, .12f) + offset, Vector3.Lerp(loB, hiB, .12f) + offset,
                        Vector3.Lerp(loB, hiB, .94f) + offset, Vector3.Lerp(loA, hiA, .94f) + offset,
                        trim, trim, reflectedGlass, reflectedGlass, outward);
                }
                b.AddBox(new Vector3(side * (halfWidth + .001f), shoulder - .07f, .01f),
                    new Vector3(.006f, .022f, .067f), Darken(paint, .70f), ChromeSilver);
                if (taxi || police)
                {
                    var livery = police ? new Color32(35, 65, 101, 255) : new Color32(53, 74, 67, 255);
                    b.AddBox(new Vector3(side * (halfWidth + .002f), shoulder - .118f, -.015f),
                        new Vector3(.006f, police ? .071f : .030f, .66f), livery, livery);
                }
                if (suv)
                    b.AddBox(new Vector3(side * (roofWidth - .027f), roof + .026f, -.16f),
                        new Vector3(.033f, .041f, .72f), trim, SteelGrey);

                void Side(float za, float ya, float zb, float yb)
                {
                    if (za < rearGlass && rearGlass < zb)
                    {
                        float y = Mathf.Lerp(ya, yb, Mathf.InverseLerp(za, zb, rearGlass));
                        Side(za, ya, rearGlass, y);
                        Side(rearGlass, y, zb, yb);
                        return;
                    }
                    if (za < frontGlass && frontGlass < zb)
                    {
                        float y = Mathf.Lerp(ya, yb, Mathf.InverseLerp(za, zb, frontGlass));
                        Side(za, ya, frontGlass, y);
                        Side(frontGlass, y, zb, yb);
                        return;
                    }
                    var lowerA = new Vector3(halfWidth * side, ya, za);
                    var lowerB = new Vector3(halfWidth * side, yb, zb);
                    var upperB = new Vector3(belt * side, Top(zb), zb);
                    var upperA = new Vector3(belt * side, Top(za), za);
                    b.AddQuadColors(lowerA, lowerB, upperB, upperA, Darken(paint, .72f), Darken(paint, .72f),
                        paint, paint, outward);
                }
            }

            GlassFace(frontGlass, roofFront, Vector3.forward);
            GlassFace(rearGlass, roofRear, Vector3.back);
            b.AddQuad(new Vector3(-roofWidth, roof, roofRear), new Vector3(roofWidth, roof, roofRear),
                new Vector3(roofWidth, roof, roofFront), new Vector3(-roofWidth, roof, roofFront), Vector3.up, paint);

            FrontOrRear(nose, noseTop, Vector3.forward, HeadlightWarm);
            FrontOrRear(tail, tailTop, Vector3.back, TaillightRed);
            b.AddBox(new Vector3(0, noseTop - .072f, nose + .004f), new Vector3(.29f, .068f, .013f), trim, trim);
            b.AddBox(new Vector3(0, noseTop - .053f, nose + .012f), new Vector3(.27f, .009f, .005f), SteelGrey, ChromeSilver);
            b.AddBox(new Vector3(0, tailTop - .12f, tail - .008f), new Vector3(.16f, .038f, .009f), SteelGrey, ChromeSilver);
            if (taxi)
            {
                var sign = new Color32(240, 218, 156, 0);
                b.AddBox(new Vector3(0, roof + .026f, .045f), new Vector3(.26f, .049f, .087f), sign, sign);
            }
            if (police)
                b.AddBox(new Vector3(0, roof + .012f, .026f), new Vector3(.52f, .024f, .082f), trim, trim);

            tracker.AssignFrom(b, 0, PartBody);
            if (police)
            {
                int left = b.VertexCount;
                b.AddBox(new Vector3(-.135f, roof + .036f, .026f), new Vector3(.24f, .032f, .074f), StrobeBlue, StrobeBlue);
                tracker.AssignFrom(b, left, PartStrobeL);
                int right = b.VertexCount;
                b.AddBox(new Vector3(.135f, roof + .036f, .026f), new Vector3(.24f, .032f, .074f), StrobeRed, StrobeRed);
                tracker.AssignFrom(b, right, PartStrobeR);
            }

            AddPassengerWheel(-1, axle, PartWheelFL);
            AddPassengerWheel(1, axle, PartWheelFR);
            AddPassengerWheel(-1, -axle, PartWheelRL);
            AddPassengerWheel(1, -axle, PartWheelRR);
            var cabin = police ? DriverCabinKind.Police : taxi ? DriverCabinKind.Taxi :
                pickup ? DriverCabinKind.Pickup : tall ? DriverCabinKind.Suv : DriverCabinKind.Sedan;
            Vector3 eye = pickup ? new Vector3(-.19f, .72f, .35f) :
                tall ? new Vector3(-.19f, .72f, .20f) : new Vector3(-.18f, .65f, .12f);
            var template = Bake(b, tracker, pickup ? 5.7f : tall ? 5.8f : 6f, tire, halfLength * 2,
                police ? VehicleCategory.Civic : taxi ? VehicleCategory.Commercial : category, false,
                false, police, StrobeBlue, StrobeRed, eye, cabin, kind);
            template.CanPark = !police && !pickup;
            return template;

            void AddPassengerWheel(int side, float z, byte part)
            {
                const float width = .118f;
                var center = new Vector3(side * (halfWidth - .062f), tire, z);
                int start = b.VertexCount;
                b.AddWheelCylinder(center, tire, width, 8, WheelDark, WheelDark);
                var face = center + Vector3.right * (side * (width * .5f + .001f));
                for (int spoke = 0; spoke < 8; spoke++)
                {
                    var a = Radial(spoke, tire * .71f);
                    var d = Radial(spoke + 1, tire * .71f);
                    var h = Radial(spoke, tire * .18f);
                    var k = Radial(spoke + 1, tire * .18f);
                    b.AddQuad(h, a, Vector3.Lerp(a, d, .46f), k, Vector3.right * side, ChromeSilver);
                }
                tracker.Pivots[part] = center;
                tracker.AssignFrom(b, start, part);

                Vector3 Radial(int segment, float radius)
                {
                    float angle = segment * (Mathf.PI / 4);
                    return face + new Vector3(0, radius * Mathf.Sin(angle), radius * Mathf.Cos(angle));
                }
            }

            float Top(float z) => z < rearGlass ? Mathf.Lerp(tailTop, shoulder, Mathf.InverseLerp(tail, rearGlass, z)) :
                Mathf.Lerp(shoulder, noseTop, Mathf.InverseLerp(frontGlass, nose, z));

            void Deck(float za, float ya, float wa, float zb, float yb, float wb) =>
                b.AddQuad(new Vector3(-wa, ya, za), new Vector3(wa, ya, za),
                    new Vector3(wb, yb, zb), new Vector3(-wb, yb, zb),
                    new Vector3(0, zb - za, ya - yb).normalized, paint);

            void GlassFace(float z0, float z1, Vector3 outward)
            {
                var loA = new Vector3(-belt, shoulder, z0);
                var loB = new Vector3(belt, shoulder, z0);
                var hiA = new Vector3(-roofWidth, roof, z1);
                var hiB = new Vector3(roofWidth, roof, z1);
                var normal = new Vector3(0, Mathf.Abs(z1 - z0), outward.z * (roof - shoulder)).normalized;
                var offset = normal * .006f;
                b.AddQuad(loA, loB, hiB, hiA, normal, paint);
                loA.x += .034f;
                loB.x -= .034f;
                hiA.x += .025f;
                hiB.x -= .025f;
                b.AddQuadColors(Vector3.Lerp(loA, hiA, .08f) + offset, Vector3.Lerp(loB, hiB, .08f) + offset,
                    Vector3.Lerp(loB, hiB, .94f) + offset, Vector3.Lerp(loA, hiA, .94f) + offset,
                    glass, glass, reflectedGlass, reflectedGlass, normal);
            }

            void FrontOrRear(float z, float top, Vector3 outward, Color32 lamp)
            {
                b.AddBox(new Vector3(0, (rocker + top) * .5f, z - .019f * outward.z),
                    new Vector3(2 * belt, top - rocker, .038f), paint, paint);
                b.AddBox(new Vector3(0, rocker + .056f, z), new Vector3(2 * bumperWidth + .025f, .06f, .026f),
                    Darken(paint, .68f), paint);
                float lensZ = z + .004f * outward.z;
                for (int side = -1; side <= 1; side += 2)
                {
                    var a = new Vector3(side * (bumperWidth - .018f), top - .029f, lensZ);
                    var c = new Vector3(side * (bumperWidth - .162f), top - .070f, lensZ);
                    b.AddQuad(a, a + new Vector3(-side * .137f, -.021f, 0), c,
                        a - Vector3.up * .029f, outward, lamp);
                }
            }
        }

        internal static VehicleTemplate BuildHearse()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 obsidian = new Color32(28, 30, 36, 255);
            Color32 charcoalRoof = new Color32(38, 42, 48, 255);
            Color32 goldTrim = new Color32(198, 172, 108, 255);

            // Lower ceremonial chassis + elongated rear coach body
            Vector3 bodyCenter = new Vector3(0f, 0.42f, -0.02f);
            Vector3 bodySize = new Vector3(0.76f, 0.56f, 2.02f);
            AddCommercialShell(b, bodyCenter, bodySize, obsidian, charcoalRoof, rake: 0.06f);

            // Subtle gold ceremonial side molding stripe
            b.AddFacadeRect(bodyCenter, bodySize, 2, -0.90f, 0.72f, 0.38f, 0.43f, goldTrim);
            b.AddFacadeRect(bodyCenter, bodySize, 3, -0.90f, 0.72f, 0.38f, 0.43f, goldTrim);

            var cabin = new Vector3(0, .66f, -.27f);
            var cabinSize = new Vector3(.73f, .32f, 1.51f);
            AddCommercialShell(b, cabin, cabinSize, obsidian, charcoalRoof, rake: .036f);
            AddCommercialWindshield(b, cabin, cabinSize, -.31f, .31f, .65f, .78f);
            for (int side = 2; side <= 3; side++)
            {
                b.AddFacadeRect(cabin, cabinSize, side, -.71f, .05f, .63f, .78f, GlassDark);
                b.AddFacadeRect(cabin, cabinSize, side, .10f, .63f, .63f, .78f, GlassDark);
                for (int fold = 0; fold < 6; fold++)
                {
                    float z = -.67f + fold * .115f;
                    b.AddFacadeRect(cabin, new Vector3(.734f, .32f, 1.51f), side,
                        z, z + .036f, .645f, .762f, charcoalRoof);
                }
                b.AddFacadeRect(cabin, new Vector3(.735f, .32f, 1.51f), side,
                    -.71f, .05f, .627f, .637f, goldTrim);
            }
            b.AddFacadeRect(cabin, cabinSize, 1, -.28f, .28f, .63f, .78f, GlassDark);

            var grille = new Vector3(0, .34f, .998f);
            var grilleSize = new Vector3(.33f, .15f, .024f);
            b.AddBox(grille, grilleSize, SteelGrey, obsidian);
            for (int slat = 0; slat < 4; slat++)
            {
                float y = .29f + slat * .027f;
                b.AddBox(new Vector3(0, y, 1.012f), new Vector3(.29f, .012f, .012f), obsidian, SteelGrey);
            }
            AddHeadAndTailLights(b, bodyCenter, bodySize, .32f, .40f);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.12f;
            AddFourWheels(b, tracker, 0.35f, 0.64f, wheelRadius, 0.10f);

            return Bake(b, tracker, 5.2f, wheelRadius, 2.02f, VehicleCategory.Civic, false, false, false, default, default,
                new Vector3(-0.18f, 0.62f, 0.66f), DriverCabinKind.Sedan, VehicleModelKind.Hearse);
        }

        private static VehicleTemplate BuildAmbulance()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 white = new Color32(242, 244, 246, 255);
            Color32 stripeRed = new Color32(215, 48, 48, 255);

            Vector3 bodyCenter = new Vector3(0f, 0.50f, -0.04f);
            Vector3 bodySize = new Vector3(0.82f, 0.72f, 2.08f);
            AddCommercialShell(b, bodyCenter, bodySize, white, white, rake: .066f);

            b.AddFacadeRect(bodyCenter, bodySize, 2, -0.92f, 0.45f, 0.36f, 0.46f, stripeRed);
            b.AddFacadeRect(bodyCenter, bodySize, 3, -0.92f, 0.45f, 0.36f, 0.46f, stripeRed);
            b.AddFacadeRect(bodyCenter, bodySize, 2, -0.45f, -0.15f, 0.54f, 0.72f, stripeRed);
            b.AddFacadeRect(bodyCenter, bodySize, 3, -0.45f, -0.15f, 0.54f, 0.72f, stripeRed);

            AddCommercialWindshield(b, bodyCenter, bodySize, -0.34f, 0.34f, 0.50f, 0.78f);
            AddHeadAndTailLights(b, bodyCenter, bodySize, 0.22f, 0.34f);
            AddCargoDoors(b, bodyCenter, bodySize);
            AddCommercialCabDetails(b, bodyCenter, bodySize, .65f, false);
            b.AddBox(new Vector3(0f, .864f, .62f), new Vector3(.59f, .044f, .19f), ChassisDark, SteelGrey);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * .414f;
                b.AddBox(new Vector3(x, .63f, -.54f), new Vector3(.012f, .22f, .058f), stripeRed, stripeRed);
                b.AddBox(new Vector3(x, .63f, -.54f), new Vector3(.013f, .054f, .22f), stripeRed, stripeRed);
            }
            tracker.AssignFrom(b, 0, PartBody);

            int sL = b.VertexCount;
            b.AddBox(new Vector3(-0.16f, 0.90f, 0.62f), new Vector3(0.24f, 0.08f, 0.16f), StrobeRed, StrobeRed);
            tracker.AssignFrom(b, sL, PartStrobeL);

            int sR = b.VertexCount;
            b.AddBox(new Vector3(0.16f, 0.90f, 0.62f), new Vector3(0.24f, 0.08f, 0.16f), StrobeWhite, StrobeWhite);
            tracker.AssignFrom(b, sR, PartStrobeR);

            const float wheelRadius = 0.12f;
            AddFourWheels(b, tracker, 0.37f, 0.65f, wheelRadius, 0.11f);

            return Bake(b, tracker, 6.2f, wheelRadius, 2.08f, VehicleCategory.Civic, false, false, true, StrobeRed, StrobeWhite,
                new Vector3(-0.2f, 0.7f, 0.76f), DriverCabinKind.Ambulance, VehicleModelKind.Ambulance);
        }

        private static VehicleTemplate BuildFireTruck()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 fireRed = new Color32(172, 35, 32, 255);
            Color32 fireDark = new Color32(154, 24, 24, 255);
            Color32 whiteCap = new Color32(244, 246, 248, 255);
            Color32 hazardYellow = new Color32(246, 204, 46, 255);
            Color32 shutterSilver = new Color32(186, 194, 204, 255);

            // Lower chassis apron
            b.AddBox(new Vector3(0f, 0.21f, -0.02f), new Vector3(0.84f, 0.14f, 2.70f), ChassisDark, ChassisDark);

            // Double crew cab at front
            Vector3 cabCenter = new Vector3(0f, 0.56f, 0.92f);
            Vector3 cabSize = new Vector3(0.86f, 0.72f, 0.84f);
            AddCommercialShell(b, cabCenter, cabSize, fireRed, whiteCap, rake: .066f);
            b.AddBox(new Vector3(0f, 0.94f, 0.90f), new Vector3(0.84f, 0.05f, 0.78f), whiteCap, whiteCap);

            // Heavy chrome bumper & grille
            b.AddBox(new Vector3(0f, 0.22f, 1.38f), new Vector3(0.90f, 0.14f, 0.08f), ChromeSilver, ChromeSilver);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.24f, 0.24f, 0.28f, 0.48f, ChromeSilver);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.36f, 0.36f, 0.54f, 0.84f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.34f, 0.32f, 0.56f, 0.82f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.34f, 0.32f, 0.56f, 0.82f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.38f, -0.26f, 0.28f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.26f, 0.38f, 0.28f, 0.40f, HeadlightWarm);

            // Midship pump control panel
            b.AddBox(new Vector3(0f, 0.52f, 0.40f), new Vector3(0.84f, 0.62f, 0.22f), SteelGrey, ChassisDark);
            b.AddBox(new Vector3(0f, 0.58f, 0.40f), new Vector3(0.88f, 0.22f, 0.14f), ChromeSilver, SteelGrey);

            // Rear compartment body with 3 silver roll-up equipment bays per side
            Vector3 rearCenter = new Vector3(0f, 0.55f, -0.52f);
            Vector3 rearSize = new Vector3(0.88f, 0.68f, 1.64f);
            AddCommercialShell(b, rearCenter, rearSize, fireRed, fireDark);
            for (int bay = -1; bay <= 1; bay++)
            {
                float uCenter = bay * 0.52f;
                b.AddFacadeRect(rearCenter, rearSize, 2, uCenter - 0.20f, uCenter + 0.20f, 0.28f, 0.78f, shutterSilver);
                b.AddFacadeRect(rearCenter, rearSize, 3, uCenter - 0.20f, uCenter + 0.20f, 0.28f, 0.78f, shutterSilver);
            }
            // Shutter guides and steps cast local baked shading at a distance.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int rung = 0; rung < 3; rung++)
                    b.AddBox(new Vector3(side * .445f, .36f + rung * .14f, -.52f),
                        new Vector3(.011f, .014f, 1.39f), SteelGrey, shutterSilver);
                b.AddBox(new Vector3(side * .42f, .215f, .70f),
                    new Vector3(.12f, .038f, .42f), SteelGrey, ChromeSilver);
            }
            b.AddBox(new Vector3(0f, .971f, 1.16f), new Vector3(.67f, .042f, .17f), ChassisDark, SteelGrey);
            // Reflective yellow/white safety stripe on sides & rear
            b.AddFacadeRect(rearCenter, rearSize, 2, -0.78f, 0.78f, 0.22f, 0.27f, hazardYellow);
            b.AddFacadeRect(rearCenter, rearSize, 3, -0.78f, 0.78f, 0.22f, 0.27f, hazardYellow);
            b.AddFacadeRect(rearCenter, rearSize, 1, -0.36f, 0.36f, 0.24f, 0.36f, hazardYellow);
            b.AddFacadeRect(rearCenter, rearSize, 1, -0.38f, -0.22f, 0.26f, 0.38f, TaillightRed);
            b.AddFacadeRect(rearCenter, rearSize, 1, 0.22f, 0.38f, 0.26f, 0.38f, TaillightRed);

            // Turntable pedestal & aerial extension ladder
            b.AddBox(new Vector3(0f, 0.93f, -0.84f), new Vector3(0.46f, 0.08f, 0.46f), SteelGrey, ChassisDark);
            b.AddBox(new Vector3(-0.15f, 1.02f, -0.04f), new Vector3(0.055f, 0.11f, 2.34f), ChromeSilver, whiteCap);
            b.AddBox(new Vector3(0.15f, 1.02f, -0.04f), new Vector3(0.055f, 0.11f, 2.34f), ChromeSilver, whiteCap);
            for (int rung = 0; rung < 9; rung++)
            {
                float rz = -1.08f + rung * 0.26f;
                b.AddBox(new Vector3(0f, 1.00f, rz), new Vector3(0.28f, 0.045f, 0.05f), ChromeSilver, ChromeSilver);
            }
            // Ladder nozzle / tip platform
            b.AddBox(new Vector3(0f, 1.05f, 1.12f), new Vector3(0.32f, 0.10f, 0.16f), fireRed, ChromeSilver);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.14f, false);
            tracker.AssignFrom(b, 0, PartBody);

            // Alternating emergency lightbars (cab front & rear deck)
            int sL = b.VertexCount;
            b.AddBox(new Vector3(-0.22f, 1.00f, 1.16f), new Vector3(0.24f, 0.08f, 0.14f), StrobeRed, StrobeRed);
            b.AddBox(new Vector3(-0.32f, 0.94f, -1.26f), new Vector3(0.14f, 0.08f, 0.12f), StrobeRed, StrobeRed);
            tracker.AssignFrom(b, sL, PartStrobeL);

            int sR = b.VertexCount;
            b.AddBox(new Vector3(0.22f, 1.00f, 1.16f), new Vector3(0.24f, 0.08f, 0.14f), StrobeWhite, StrobeWhite);
            b.AddBox(new Vector3(0.32f, 0.94f, -1.26f), new Vector3(0.14f, 0.08f, 0.12f), StrobeWhite, StrobeWhite);
            tracker.AssignFrom(b, sR, PartStrobeR);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.39f, 0.94f, -0.58f, -0.96f, wheelRadius, 0.12f);

            return Bake(b, tracker, 5.6f, wheelRadius, 2.76f, VehicleCategory.Civic, false, false, true, StrobeRed, StrobeWhite,
                new Vector3(-0.22f, 0.71f, 1.1f), DriverCabinKind.FireEngine, VehicleModelKind.FireTruck);
        }

        private static VehicleTemplate BuildContainerSemi(Color32 tractorColor, Color32 containerColor,
            bool loaded = true)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            const float kingpinZ = 0.48f;
            tracker.Pivots[PartTrailer] = new Vector3(0f, 0f, kingpinZ);

            // Tractor frame & fifth wheel plate
            b.AddBox(new Vector3(0f, 0.21f, 0.94f), new Vector3(0.56f, 0.14f, 1.32f), ChassisDark, ChassisDark);
            b.AddBox(new Vector3(0f, 0.31f, kingpinZ), new Vector3(0.46f, 0.06f, 0.32f), SteelGrey, SteelGrey);

            // Heavy tractor cab
            Vector3 cabCenter = new Vector3(0f, 0.59f, 1.18f);
            Vector3 cabSize = new Vector3(0.84f, 0.74f, 0.78f);
            AddCommercialShell(b, cabCenter, cabSize, tractorColor, tractorColor, rake: .066f);

            // Aerodynamic roof wind deflector & sun visor
            b.AddBox(new Vector3(0f, 1.03f, 1.06f), new Vector3(0.78f, 0.15f, 0.48f), tractorColor, tractorColor);
            b.AddBox(new Vector3(0f, 0.87f, 1.59f), new Vector3(0.78f, 0.06f, 0.05f), ChassisDark, ChassisDark);

            // Front bumper, chrome grille, windshield & windows
            b.AddBox(new Vector3(0f, 0.22f, 1.60f), new Vector3(0.88f, 0.14f, 0.08f), ChromeSilver, ChromeSilver);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.24f, 0.24f, 0.28f, 0.50f, ChromeSilver);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.35f, 0.35f, 0.56f, 0.84f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.26f, 0.32f, 0.58f, 0.82f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.26f, 0.32f, 0.58f, 0.82f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.37f, -0.26f, 0.28f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.26f, 0.37f, 0.28f, 0.40f, HeadlightWarm);

            // Fuel tanks & twin vertical chrome exhaust stacks behind sleeper
            b.AddBox(new Vector3(-0.34f, 0.25f, 0.68f), new Vector3(0.14f, 0.14f, 0.34f), ChromeSilver, ChromeSilver);
            b.AddBox(new Vector3(0.34f, 0.25f, 0.68f), new Vector3(0.14f, 0.14f, 0.34f), ChromeSilver, ChromeSilver);
            b.AddBox(new Vector3(-0.35f, 0.76f, 0.73f), new Vector3(0.065f, 0.76f, 0.065f), ChromeSilver, ChassisDark);
            b.AddBox(new Vector3(0.35f, 0.76f, 0.73f), new Vector3(0.065f, 0.76f, 0.065f), ChromeSilver, ChassisDark);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.37f, false);
            tracker.AssignFrom(b, 0, PartBody);

            // Articulated container trailer
            int trailerStart = b.VertexCount;
            float rearZ = loaded ? -2.10f : -1.62f;
            float deckLength = .54f - rearZ;
            float deckCenter = .54f - deckLength * .5f;
            b.AddBox(new Vector3(0f, .29f, deckCenter), new Vector3(.76f, .10f, deckLength), ChassisDark, ChassisDark);
            b.AddBox(new Vector3(-0.26f, 0.18f, 0.16f), new Vector3(0.08f, 0.18f, 0.08f), SteelGrey, SteelGrey);
            b.AddBox(new Vector3(0.26f, 0.18f, 0.16f), new Vector3(0.08f, 0.18f, 0.08f), SteelGrey, SteelGrey);
            b.AddBox(new Vector3(0f, 0.21f, rearZ + .025f), new Vector3(0.84f, 0.10f, 0.06f), ChromeSilver, ChassisDark);

            // The short container uses the inner locks. The outer positions are visible on the bare frame.
            for (int i = 0; i < 5; i++)
                b.AddBox(new Vector3(0f, .35f, .38f - i * .46f), new Vector3(.80f, .04f, .085f), SteelGrey, SteelGrey);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * .35f, .37f, .44f), new Vector3(.075f, .055f, .09f), ChromeSilver, SteelGrey);
                b.AddBox(new Vector3(side * .35f, .37f, -1.52f), new Vector3(.075f, .055f, .09f), ChromeSilver, SteelGrey);
                for (int end = -1; end <= 1; end += 2)
                    b.AddBox(ContainerTruckLoadCenter + new Vector3(side * .144f, -IntermodalContainerMesh.HalfHeight - .013f,
                        end * .378f), new Vector3(.061f, .026f, .068f), ChromeSilver, SteelGrey);
            }
            if (loaded)
            {
                var container = new Vector3(0, .767f, -.64f);
                var size = new Vector3(.88f, .756f, 2.89f);
                Color32 ribs = Darken(containerColor, 1.24f), trim = Darken(containerColor, .69f);
                AddCommercialShell(b, container, size, containerColor, Darken(containerColor, 1.11f));
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int rib = -8; rib <= 8; rib++)
                        b.AddBox(container + new Vector3(side * .443f, 0, rib * .149f),
                            new Vector3(.018f, .627f, .025f), ribs, ribs);
                    b.AddBox(container + new Vector3(side * .434f, -.342f, 0),
                        new Vector3(.027f, .056f, 2.85f), trim, trim);
                }
                AddCargoDoors(b, container, size);
            }

            Vector3 tailBarCenter = new Vector3(0f, 0.29f, deckCenter);
            Vector3 tailBarSize = new Vector3(0.84f, 0.12f, deckLength);
            b.AddFacadeRect(tailBarCenter, tailBarSize, 1, -0.36f, -0.22f, 0.22f, 0.32f, TaillightRed);
            b.AddFacadeRect(tailBarCenter, tailBarSize, 1, 0.22f, 0.36f, 0.22f, 0.32f, TaillightRed);
            tracker.AssignFrom(b, trailerStart, PartTrailer);

            const float wheelRadius = 0.135f;
            AddWheelPart(b, tracker, new Vector3(-0.39f, wheelRadius, 1.28f), wheelRadius, 0.12f, PartWheelFL);
            AddWheelPart(b, tracker, new Vector3(0.39f, wheelRadius, 1.28f), wheelRadius, 0.12f, PartWheelFR);
            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, kingpinZ), wheelRadius, 0.16f, PartWheelML);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, kingpinZ), wheelRadius, 0.16f, PartWheelMR);

            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, loaded ? -1.34f : -.94f), wheelRadius, 0.14f, PartTrailerWheelFL);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, loaded ? -1.34f : -.94f), wheelRadius, 0.14f, PartTrailerWheelFR);
            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, loaded ? -1.73f : -1.28f), wheelRadius, 0.14f, PartTrailerWheelRL);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, loaded ? -1.73f : -1.28f), wheelRadius, 0.14f, PartTrailerWheelRR);

            var template = Bake(b, tracker, 4.3f, wheelRadius, 3.28f, VehicleCategory.Industrial, false, true, false, default, default,
                new Vector3(-0.21f, 0.74f, 1.29f), DriverCabinKind.ContainerTruck, VehicleModelKind.ContainerSemi);
            if (loaded)
            {
                // Keep the full-length loaded truck centered about the simulated vehicle.
                float front = float.NegativeInfinity, rear = float.PositiveInfinity;
                foreach (var vertex in template.Vertices)
                {
                    front = Mathf.Max(front, vertex.z);
                    rear = Mathf.Min(rear, vertex.z);
                }
                var shift = new Vector3(0, 0, -(front + rear) * .5f);
                for (int i = 0; i < template.Vertices.Length; i++) template.Vertices[i] += shift;
                for (int i = 0; i < template.PartPivots.Length; i++) template.PartPivots[i] += shift;
                template.DriverEye += shift;
            }
            return template;
        }

        internal static readonly Vector3 ContainerTruckLoadCenter = new Vector3(0f, .395f + IntermodalContainerMesh.HalfHeight, -.52f);
        private static readonly Color32 FreightTractorColor = new Color32(240, 242, 245, 255);
        private static readonly Color32 FreightContainerColor = new Color32(51, 94, 116, 255);
        private static readonly Color32[] ContainerTractors =
        {
            FreightTractorColor,
            new Color32(48, 58, 74, 255),
            new Color32(178, 44, 42, 255)
        };
        private static readonly Color32[] ContainerBoxes =
        {
            FreightContainerColor,
            new Color32(204, 84, 42, 255),
            new Color32(38, 134, 86, 255)
        };
        private static readonly VehicleTemplate[] _emptyContainerTrucks = new VehicleTemplate[ContainerTractors.Length];

        internal static VehicleTemplate EmptyContainerTruck => _emptyContainerTrucks[0] ??=
            BuildContainerSemi(ContainerTractors[0], ContainerBoxes[0], loaded: false);

        internal static void AddFreightTruckLoad(MeshBuilder builder) =>
            IntermodalContainerMesh.Add(builder, Vector3.zero, FreightContainerColor);

        // Four eight-point sections keep large painted surfaces planar for trim, with
        // rolled shoulders and dark lower facets instead of an uninterrupted box.
        private static void AddCommercialShell(MeshBuilder b, Vector3 center, Vector3 size, Color32 paint, Color32 roof, float rake = 0)
        {
            Span<Vector3> rings = stackalloc Vector3[32];
            float chamfer = Mathf.Min(size.x, size.z) * .074f;
            Ring(rings.Slice(0, 8), center - Vector3.up * (size.y * .5f), size, chamfer, .029f);
            Ring(rings.Slice(8, 8), center - Vector3.up * (size.y * .5f - .049f), size, chamfer, 0);
            Ring(rings.Slice(16, 8), center + Vector3.up * (size.y * .5f - .048f), size, chamfer, 0);
            Ring(rings.Slice(24, 8), center + Vector3.up * (size.y * .5f), size, chamfer, .027f);
            for (int i = 0; i < 8; i++)
            {
                if (rings[16 + i].z <= center.z) continue;
                rings[16 + i] -= Vector3.forward * rake;
                rings[24 + i] -= Vector3.forward * rake;
            }
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 8; i++)
                {
                    int a = j * 8 + i, next = j * 8 + (i + 1) % 8;
                    var face = Vector3.Cross(rings[next] - rings[a], rings[a + 8] - rings[a]).normalized;
                    Color32 tint = Darken(paint, j == 0 ? .65f : j == 1 ? .97f : 1.07f);
                    b.AddQuad(rings[a], rings[next], rings[next + 8], rings[a + 8], face, tint);
                }
            for (int i = 1; i < 7; i++)
                b.AddTriangle(rings[24], rings[24 + i], rings[25 + i], Vector3.up, roof);

            static void Ring(Span<Vector3> points, Vector3 c, Vector3 size, float bevel, float inset)
            {
                float x = size.x * .5f - inset, z = size.z * .5f - inset;
                points[0] = c + new Vector3(-x + bevel, 0, z);
                points[1] = c + new Vector3(x - bevel, 0, z);
                points[2] = c + new Vector3(x, 0, z - bevel);
                points[3] = c + new Vector3(x, 0, -z + bevel);
                points[4] = c + new Vector3(x - bevel, 0, -z);
                points[5] = c + new Vector3(-x + bevel, 0, -z);
                points[6] = c + new Vector3(-x, 0, -z + bevel);
                points[7] = c + new Vector3(-x, 0, z - bevel);
            }
        }

        private static void AddCommercialWindshield(MeshBuilder b, Vector3 center, Vector3 size,
            float left, float right, float bottom, float top)
        {
            float y0 = center.y - size.y * .5f + .049f, y1 = center.y + size.y * .5f - .048f;
            float front = center.z + size.z * .5f + .004f;
            float zBottom = front - .066f * Mathf.InverseLerp(y0, y1, bottom);
            float zTop = front - .066f * Mathf.InverseLerp(y0, y1, top);
            float limit = size.x * .5f - Mathf.Min(size.x, size.z) * .074f - .011f;
            left = Mathf.Max(left, -limit);
            right = Mathf.Min(right, limit);
            var a = new Vector3(left, bottom, zBottom);
            var d = new Vector3(left + .014f, top, zTop);
            var e = new Vector3(right - .014f, top, zTop);
            var normal = new Vector3(0, .066f / (y1 - y0), 1).normalized;
            b.AddQuadColors(a, new Vector3(right, bottom, zBottom), e, d,
                GlassDark, GlassDark, new Color32(74, 95, 117, 255), new Color32(74, 95, 117, 255), normal);
        }

        private static void AddCommercialCabDetails(MeshBuilder b, Vector3 cab, Vector3 size, float mirrorZ, bool longNose)
        {
            float width = size.x * .5f;
            float front = cab.z + size.z * .5f;
            if (!longNose)
            {
                float grilleY = cab.y - size.y * .25f;
                b.AddBox(new Vector3(0, grilleY, front + .007f),
                    new Vector3(width * .91f, .11f, .022f), ChassisDark, SteelGrey);
                for (int bar = -1; bar <= 1; bar++)
                    b.AddBox(new Vector3(0, grilleY + bar * .033f, front + .020f),
                        new Vector3(width * .85f, .010f, .009f), SteelGrey, ChromeSilver);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float y = cab.y + size.y * .26f;
                b.AddBox(new Vector3(side * (width + .014f), y, mirrorZ),
                    new Vector3(.054f, .025f, .030f), ChassisDark, ChassisDark);
                b.AddBox(new Vector3(side * (width + .038f), y + .019f, mirrorZ - .014f),
                    new Vector3(.040f, .084f, .058f), ChassisDark, SteelGrey);
                b.AddBox(new Vector3(side * (width + .038f), y + .019f, mirrorZ - .045f),
                    new Vector3(.030f, .065f, .005f), ChromeSilver, ChromeSilver);
                b.AddBox(new Vector3(side * (width + .007f), cab.y - .061f, mirrorZ - .29f),
                    new Vector3(.014f, .016f, .075f), SteelGrey, ChromeSilver);
            }
        }

        private static void AddCargoDoors(MeshBuilder b, Vector3 center, Vector3 size)
        {
            float back = center.z - size.z * .5f;
            b.AddBox(new Vector3(0, center.y, back - .004f),
                new Vector3(.012f, size.y * .83f, .010f), ChassisDark, SteelGrey);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * size.x * .27f;
                b.AddBox(new Vector3(x, center.y, back - .009f),
                    new Vector3(.018f, size.y * .68f, .019f), SteelGrey, ChromeSilver);
                b.AddBox(new Vector3(x + side * .049f, center.y - .066f, back - .015f),
                    new Vector3(.105f, .023f, .025f), ChassisDark, ChromeSilver);
                b.AddBox(new Vector3(side * size.x * .38f, center.y - size.y * .31f, back - .016f),
                    new Vector3(.082f, .042f, .021f), TaillightRed, TaillightRed);
            }
        }

        private static VehicleTemplate BuildTankerSemi()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 cabOrange = new Color32(178, 101, 52, 255);
            Color32 tankSilver = new Color32(226, 232, 238, 255);
            Color32 tankEnd = new Color32(182, 190, 200, 255);
            Color32 hazmatRed = new Color32(204, 48, 44, 255);
            const float kingpinZ = 0.48f;
            tracker.Pivots[PartTrailer] = new Vector3(0f, 0f, kingpinZ);

            // Tractor
            b.AddBox(new Vector3(0f, 0.21f, 0.94f), new Vector3(0.56f, 0.14f, 1.32f), ChassisDark, ChassisDark);
            b.AddBox(new Vector3(0f, 0.31f, kingpinZ), new Vector3(0.46f, 0.06f, 0.32f), SteelGrey, SteelGrey);

            Vector3 cabCenter = new Vector3(0f, 0.58f, 1.18f);
            Vector3 cabSize = new Vector3(0.84f, 0.72f, 0.76f);
            AddCommercialShell(b, cabCenter, cabSize, cabOrange, cabOrange, rake: .066f);
            b.AddBox(new Vector3(0f, 0.22f, 1.59f), new Vector3(0.88f, 0.14f, 0.08f), ChromeSilver, ChromeSilver);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.24f, 0.24f, 0.28f, 0.48f, ChassisDark);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.35f, 0.35f, 0.55f, 0.82f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.26f, 0.30f, 0.57f, 0.80f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.26f, 0.30f, 0.57f, 0.80f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.37f, -0.25f, 0.27f, 0.39f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.25f, 0.37f, 0.27f, 0.39f, HeadlightWarm);
            b.AddBox(new Vector3(-0.34f, 0.74f, 0.74f), new Vector3(0.06f, 0.70f, 0.06f), ChromeSilver, ChassisDark);
            b.AddBox(new Vector3(0.34f, 0.74f, 0.74f), new Vector3(0.06f, 0.70f, 0.06f), ChromeSilver, ChassisDark);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.37f, false);
            tracker.AssignFrom(b, 0, PartBody);

            // Articulated Tank Trailer
            int trailerStart = b.VertexCount;
            b.AddBox(new Vector3(0f, 0.29f, -0.54f), new Vector3(0.76f, 0.10f, 2.12f), ChassisDark, ChassisDark);
            b.AddBox(new Vector3(-0.26f, 0.18f, 0.16f), new Vector3(0.08f, 0.18f, 0.08f), SteelGrey, SteelGrey);
            b.AddBox(new Vector3(0.26f, 0.18f, 0.16f), new Vector3(0.08f, 0.18f, 0.08f), SteelGrey, SteelGrey);
            b.AddBox(new Vector3(0f, 0.21f, -1.59f), new Vector3(0.84f, 0.10f, 0.06f), ChromeSilver, ChassisDark);

            AddHorizontalCylinderZ(b, new Vector3(0f, 0.73f, -0.52f), 0.42f, 0.37f, 2.04f, 8, tankSilver, tankEnd);
            // Side hazard band & top catwalk hatches
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * .423f;
                b.AddQuad(new Vector3(x, .708f, -.93f), new Vector3(x, .708f, -.53f),
                    new Vector3(x, .763f, -.53f), new Vector3(x, .763f, -.93f),
                    Vector3.right * side, hazmatRed);
            }
            b.AddBox(new Vector3(0f, 1.12f, -0.52f), new Vector3(0.24f, 0.04f, 1.76f), SteelGrey, SteelGrey);
            for (int d = -1; d <= 1; d++)
                b.AddCylinder(new Vector3(0f, 1.14f, -0.52f + d * 0.56f), 0.10f, 0.10f, 0.05f, 6, ChromeSilver, true, SteelGrey);

            Vector3 tailBarCenter = new Vector3(0f, 0.29f, -0.54f);
            Vector3 tailBarSize = new Vector3(0.84f, 0.12f, 2.12f);
            b.AddFacadeRect(tailBarCenter, tailBarSize, 1, -0.36f, -0.22f, 0.22f, 0.32f, TaillightRed);
            b.AddFacadeRect(tailBarCenter, tailBarSize, 1, 0.22f, 0.36f, 0.22f, 0.32f, TaillightRed);
            tracker.AssignFrom(b, trailerStart, PartTrailer);

            const float wheelRadius = 0.135f;
            AddWheelPart(b, tracker, new Vector3(-0.39f, wheelRadius, 1.26f), wheelRadius, 0.12f, PartWheelFL);
            AddWheelPart(b, tracker, new Vector3(0.39f, wheelRadius, 1.26f), wheelRadius, 0.12f, PartWheelFR);
            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, kingpinZ), wheelRadius, 0.16f, PartWheelML);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, kingpinZ), wheelRadius, 0.16f, PartWheelMR);

            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, -0.92f), wheelRadius, 0.14f, PartTrailerWheelFL);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, -0.92f), wheelRadius, 0.14f, PartTrailerWheelFR);
            AddWheelPart(b, tracker, new Vector3(-0.38f, wheelRadius, -1.26f), wheelRadius, 0.14f, PartTrailerWheelRL);
            AddWheelPart(b, tracker, new Vector3(0.38f, wheelRadius, -1.26f), wheelRadius, 0.14f, PartTrailerWheelRR);

            return Bake(b, tracker, 4.4f, wheelRadius, 3.22f, VehicleCategory.Industrial, false, true, false, default, default,
                new Vector3(-0.21f, 0.73f, 1.29f), DriverCabinKind.Tanker, VehicleModelKind.TankerSemi);
        }

        private static VehicleTemplate BuildDumpTruck()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 yellow = new Color32(200, 154, 52, 255);
            Color32 bedGrey = new Color32(110, 118, 128, 255);
            Color32 sand = new Color32(198, 174, 124, 255);

            b.AddBox(new Vector3(0f, 0.21f, -0.02f), new Vector3(0.68f, 0.14f, 2.38f), ChassisDark, ChassisDark);

            Vector3 cabCenter = new Vector3(0f, 0.56f, 0.80f);
            Vector3 cabSize = new Vector3(0.80f, 0.68f, 0.72f);
            AddCommercialShell(b, cabCenter, cabSize, yellow, yellow, rake: .066f);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.32f, 0.32f, 0.54f, 0.82f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.24f, 0.24f, 0.56f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.24f, 0.24f, 0.56f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.34f, -0.20f, 0.28f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.20f, 0.34f, 0.28f, 0.40f, HeadlightWarm);

            // Dump bed + cab overhang canopy + sand load
            Vector3 bedCenter = new Vector3(0f, 0.56f, -0.42f);
            Vector3 bedSize = new Vector3(0.86f, 0.56f, 1.50f);
            AddCommercialShell(b, bedCenter, bedSize, bedGrey, sand);
            b.AddBox(new Vector3(0f, 0.92f, 0.52f), new Vector3(0.84f, 0.06f, 0.44f), bedGrey, bedGrey);
            AddCommercialShell(b, new Vector3(0f, .88f, -.42f), new Vector3(.74f, .15f, 1.24f), sand, Darken(sand, 1.06f));
            for (int side = -1; side <= 1; side += 2)
                for (int rib = 0; rib < 5; rib++)
                    b.AddBox(new Vector3(side * .434f, .61f, -.98f + rib * .27f),
                         new Vector3(.026f, .34f, .031f), Darken(bedGrey, .82f), bedGrey);
            b.AddFacadeRect(bedCenter, bedSize, 2, -0.64f, 0.64f, 0.48f, 0.58f, yellow);
            b.AddFacadeRect(bedCenter, bedSize, 3, -0.64f, 0.64f, 0.48f, 0.58f, yellow);
            b.AddFacadeRect(bedCenter, bedSize, 1, -0.34f, -0.20f, 0.30f, 0.40f, TaillightRed);
            b.AddFacadeRect(bedCenter, bedSize, 1, 0.20f, 0.34f, 0.30f, 0.40f, TaillightRed);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.04f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.38f, 0.78f, -0.48f, -0.86f, wheelRadius, 0.12f);

            return Bake(b, tracker, 4.6f, wheelRadius, 2.46f, VehicleCategory.Industrial, false, false, false, default, default,
                new Vector3(-0.2f, 0.72f, 0.91f), DriverCabinKind.DumpTruck, VehicleModelKind.DumpTruck);
        }

        private static VehicleTemplate BuildGarbageTruck()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 green = new Color32(59, 107, 89, 255);
            Color32 bodyWhite = new Color32(234, 238, 234, 255);

            b.AddBox(new Vector3(0f, 0.21f, -0.02f), new Vector3(0.70f, 0.14f, 2.40f), ChassisDark, ChassisDark);

            Vector3 cabCenter = new Vector3(0f, 0.56f, 0.84f);
            Vector3 cabSize = new Vector3(0.82f, 0.70f, 0.72f);
            AddCommercialShell(b, cabCenter, cabSize, green, green, rake: .066f);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.34f, 0.34f, 0.52f, 0.82f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.24f, 0.24f, 0.54f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.24f, 0.24f, 0.54f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.34f, -0.20f, 0.26f, 0.38f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.20f, 0.34f, 0.26f, 0.38f, HeadlightWarm);

            // Compactor body + rear loader hopper
            Vector3 compCenter = new Vector3(0f, 0.62f, -0.32f);
            Vector3 compSize = new Vector3(0.86f, 0.78f, 1.38f);
            AddCommercialShell(b, compCenter, compSize, bodyWhite, bodyWhite);
            b.AddFacadeRect(compCenter, compSize, 2, -0.60f, 0.60f, 0.44f, 0.58f, green);
            b.AddFacadeRect(compCenter, compSize, 3, -0.60f, 0.60f, 0.44f, 0.58f, green);
            var hopper = new Vector3(0f, .54f, -1.14f);
            var hopperSize = new Vector3(.84f, .62f, .30f);
            AddCommercialShell(b, hopper, hopperSize, green, green);
            b.AddFacadeRect(hopper, hopperSize, 1, -.28f, .28f, .42f, .66f, ChassisDark);
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddBox(new Vector3(side * .32f, .31f, -1.29f), new Vector3(.12f, .077f, .025f), TaillightRed, TaillightRed);
                b.AddBox(new Vector3(side * .36f, .54f, -1.30f), new Vector3(.054f, .30f, .038f), SteelGrey, ChromeSilver);
            }
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.05f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.38f, 0.82f, -0.46f, -0.84f, wheelRadius, 0.12f);

            return Bake(b, tracker, 4.2f, wheelRadius, 2.50f, VehicleCategory.Residential, false, false, false, default, default,
                new Vector3(-0.2f, 0.72f, 0.95f), DriverCabinKind.RefuseTruck, VehicleModelKind.GarbageTruck);
        }

        private static VehicleTemplate BuildTruck()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 cabColor = new Color32(56, 78, 106, 255);
            Color32 cargoColor = new Color32(230, 230, 225, 255);

            Vector3 cabCenter = new Vector3(0f, 0.48f, 0.78f);
            Vector3 cabSize = new Vector3(0.76f, 0.72f, 0.76f);
            AddCommercialShell(b, cabCenter, cabSize, cabColor, cabColor, rake: .066f);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.32f, 0.32f, 0.48f, 0.76f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.25f, 0.25f, 0.48f, 0.74f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.25f, 0.25f, 0.48f, 0.74f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.30f, -0.16f, 0.20f, 0.32f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.16f, 0.30f, 0.20f, 0.32f, HeadlightWarm);

            var cargo = new Vector3(0f, .59f, -.40f);
            var cargoSize = new Vector3(.85f, .90f, 1.60f);
            AddCommercialShell(b, cargo, cargoSize, cargoColor, cargoColor);
            AddCargoDoors(b, cargo, cargoSize);

            AddCommercialCabDetails(b, cabCenter, cabSize, 1.06f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddFourWheels(b, tracker, 0.37f, 0.75f, wheelRadius, 0.12f);

            return Bake(b, tracker, 4.5f, wheelRadius, 2.40f, VehicleCategory.Industrial, false, false, false, default, default,
                new Vector3(-0.19f, 0.66f, 0.91f), DriverCabinKind.BoxTruck, VehicleModelKind.BoxTruck);
        }

        private static VehicleTemplate BuildDeliveryVan(Color32 bodyColor, Color32 stripeColor)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Vector3 bodyCenter = new Vector3(0f, 0.49f, -0.02f);
            Vector3 bodySize = new Vector3(0.80f, 0.70f, 2.02f);
            AddCommercialShell(b, bodyCenter, bodySize, bodyColor, Darken(bodyColor, 1.05f), rake: .066f);

            b.AddFacadeRect(bodyCenter, bodySize, 2, -0.88f, 0.48f, 0.36f, 0.48f, stripeColor);
            b.AddFacadeRect(bodyCenter, bodySize, 3, -0.88f, 0.48f, 0.36f, 0.48f, stripeColor);
            AddCommercialWindshield(b, bodyCenter, bodySize, -0.34f, 0.34f, 0.48f, 0.76f);
            b.AddFacadeRect(bodyCenter, bodySize, 2, 0.52f, 0.90f, 0.50f, 0.76f, GlassDark);
            b.AddFacadeRect(bodyCenter, bodySize, 3, 0.52f, 0.90f, 0.50f, 0.76f, GlassDark);
            AddHeadAndTailLights(b, bodyCenter, bodySize, 0.20f, 0.32f);
            AddCargoDoors(b, bodyCenter, bodySize);
            AddCommercialCabDetails(b, bodyCenter, bodySize, .70f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.12f;
            AddFourWheels(b, tracker, 0.36f, 0.64f, wheelRadius, 0.11f);
            return Bake(b, tracker, 5.6f, wheelRadius, 2.02f, VehicleCategory.Commercial, false, false, false, default, default,
                new Vector3(-0.2f, 0.67f, 0.76f), DriverCabinKind.Van, VehicleModelKind.DeliveryVan);
        }

        // Modern low-floor city bus: tall front glass, LED route sign, roof air-con, dark skirt,
        // split side windows and two glazed doors on the curb (+X) side for right-hand traffic.
        private static VehicleTemplate BuildBus(Color32 busColor)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 roof = new Color32(236, 238, 236, 255);
            Color32 skirt = Darken(busColor, 0.45f);
            Color32 doorGlass = new Color32(58, 74, 92, 255);
            Color32 routeSign = new Color32(255, 176, 48, 3); // alpha < 0.025: always lit
            Color32 trim = new Color32(244, 246, 244, 255);

            Vector3 bodyCenter = new Vector3(0f, 0.60f, 0f);
            Vector3 bodySize = new Vector3(0.88f, 0.92f, 2.76f);
            AddCommercialShell(b, bodyCenter, bodySize, busColor, roof);
            const float front = 1.38f, rear = -1.38f;

            // Roof air-con pod and a low front bumper.
            b.AddBox(new Vector3(0f, 1.10f, -0.35f), new Vector3(0.62f, 0.10f, 0.95f), new Color32(214, 218, 220, 255),
                new Color32(200, 205, 208, 255));
            b.AddBox(new Vector3(0f, 0.20f, front + 0.02f), new Vector3(0.86f, 0.12f, 0.06f), skirt, skirt);

            // Front: tall windshield, route sign above it, lights low on the bumper line.
            b.AddFacadeRect(bodyCenter, bodySize, 0, -0.40f, 0.40f, 0.42f, 0.92f, GlassDark);
            b.AddFacadeRect(bodyCenter, bodySize, 0, -0.32f, 0.32f, 0.95f, 1.03f, routeSign);
            b.AddFacadeRect(bodyCenter, bodySize, 0, -0.38f, -0.24f, 0.26f, 0.34f, HeadlightWarm);
            b.AddFacadeRect(bodyCenter, bodySize, 0, 0.24f, 0.38f, 0.26f, 0.34f, HeadlightWarm);

            // Rear: small window, route number, tail lights.
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.30f, 0.30f, 0.66f, 0.92f, GlassDark);
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.16f, 0.16f, 0.95f, 1.02f, routeSign);
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.38f, -0.26f, 0.26f, 0.42f, TaillightRed);
            b.AddFacadeRect(bodyCenter, bodySize, 1, 0.26f, 0.38f, 0.26f, 0.42f, TaillightRed);

            for (int side = 2; side <= 3; side++)
            {
                // Dark skirt and a light belt line under the windows.
                b.AddFacadeRect(bodyCenter, bodySize, side, rear, front, 0.14f, 0.30f, skirt);
                b.AddFacadeRect(bodyCenter, bodySize, side, rear, front, 0.50f, 0.53f, trim);
            }

            // Window panes; on the curb side two doors replace panes (front door and centre door).
            float[] panes = { -1.28f, -0.86f, -0.44f, -0.02f, 0.40f, 0.82f };
            const float pane = 0.38f;
            foreach (float z0 in panes)
            {
                b.AddFacadeRect(bodyCenter, bodySize, 3, z0, z0 + pane, 0.57f, 0.94f, GlassDark);
                bool door = z0 > -0.10f && z0 < 0.10f || z0 > 0.75f;
                if (!door) b.AddFacadeRect(bodyCenter, bodySize, 2, z0, z0 + pane, 0.57f, 0.94f, GlassDark);
            }
            foreach (float z0 in new[] { -0.05f, 0.88f })
            {
                b.AddFacadeRect(bodyCenter, bodySize, 2, z0, z0 + 0.20f, 0.18f, 0.94f, doorGlass);
                b.AddFacadeRect(bodyCenter, bodySize, 2, z0 + 0.22f, z0 + 0.42f, 0.18f, 0.94f, doorGlass);
            }

            AddCommercialCabDetails(b, bodyCenter, bodySize, 1.31f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddFourWheels(b, tracker, 0.40f, 0.88f, wheelRadius, 0.12f);

            var template = Bake(b, tracker, 4.1f, wheelRadius, 2.81f, VehicleCategory.Commercial, false, false, false, default, default,
                new Vector3(-0.22f, 0.81f, 1.2f), DriverCabinKind.CityBus, VehicleModelKind.Bus);
            return template;
        }

        private static VehicleTemplate BuildSchoolBus()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 yellow = new Color32(221, 167, 52, 255);
            Color32 roofWhite = new Color32(242, 244, 246, 255);

            // Front engine nose + passenger coach
            b.AddBox(new Vector3(0f, 0.36f, 1.10f), new Vector3(0.76f, 0.42f, 0.46f), yellow, yellow);
            Vector3 coachCenter = new Vector3(0f, 0.58f, -0.18f);
            Vector3 coachSize = new Vector3(0.86f, 0.86f, 2.20f);
            AddCommercialShell(b, coachCenter, coachSize, yellow, roofWhite);

            b.AddFacadeRect(coachCenter, coachSize, 0, -0.36f, 0.36f, 0.58f, 0.88f, GlassDark);
            b.AddFacadeRect(coachCenter, coachSize, 1, -0.32f, 0.32f, 0.60f, 0.88f, GlassDark);
            for (int side = 2; side <= 3; side++)
                for (int i = 0; i < 6; i++)
                {
                    float z = -1.02f + i * .33f;
                    b.AddFacadeRect(coachCenter, coachSize, side, z, z + .304f, .58f, .86f, GlassDark);
                }
            b.AddFacadeRect(coachCenter, coachSize, 2, -1.04f, 1.04f, 0.42f, 0.48f, ChassisDark);
            b.AddFacadeRect(coachCenter, coachSize, 3, -1.04f, 1.04f, 0.42f, 0.48f, ChassisDark);

            b.AddBox(new Vector3(-0.24f, 0.30f, 1.34f), new Vector3(0.14f, 0.10f, 0.03f), HeadlightWarm, HeadlightWarm);
            b.AddBox(new Vector3(0.24f, 0.30f, 1.34f), new Vector3(0.14f, 0.10f, 0.03f), HeadlightWarm, HeadlightWarm);
            b.AddBox(new Vector3(-0.26f, 0.34f, -1.29f), new Vector3(0.14f, 0.10f, 0.03f), TaillightRed, TaillightRed);
            b.AddBox(new Vector3(0.26f, 0.34f, -1.29f), new Vector3(0.14f, 0.10f, 0.03f), TaillightRed, TaillightRed);
            AddCommercialCabDetails(b, coachCenter, coachSize, .89f, true);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddFourWheels(b, tracker, 0.38f, 0.82f, wheelRadius, 0.12f);
            var template = Bake(b, tracker, 4.3f, wheelRadius, 2.66f, VehicleCategory.Civic, false, false, false, default, default,
                new Vector3(-0.21f, 0.79f, 0.78f), DriverCabinKind.SchoolBus, VehicleModelKind.Bus);
            return template;
        }

        private static readonly Color32[] BicycleFrames =
        {
            new Color32(212, 64, 52, 255), new Color32(48, 130, 196, 255),
            new Color32(236, 190, 52, 255), new Color32(64, 156, 96, 255)
        };

        // Diamond-frame commuter bike authored in 1:1 metres (1.75m x 0.60m x 1.45m) with basket,
        // rear rack, lamps and a seated rider. Wheels are thin discs registered as PartWheelFL/RL.
        // shortcut: wheels are solid discs, not individual spokes (vertex budget for instancing).
        private static VehicleTemplate BuildBicycle(int style)
        {
            var frame = BicycleFrames[style & 3];
            var shirt = MotorcyclePaints[(style + 3) & 7];
            var trousers = new Color32(50, 58, 70, 255);
            var skin = new Color32(175, 139, 114, 255);
            var wicker = new Color32(176, 138, 82, 255);
            const float r = .33f, front = .54f, rear = -.54f;
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            var bb = new Vector3(0, .30f, -.04f);
            var seatTop = new Vector3(0, .80f, -.22f);
            var headTop = new Vector3(0, .82f, .35f);
            var headBottom = new Vector3(0, .65f, .39f);
            var rearAxle = new Vector3(0, r, rear);
            var frontAxle = new Vector3(0, r, front);
            BikeRod(b, bb, seatTop, .022f, frame);
            BikeRod(b, seatTop, headTop, .021f, frame);
            BikeRod(b, bb, headBottom, .025f, frame);
            BikeRod(b, headTop, headBottom, .026f, frame);
            BikeRod(b, seatTop, rearAxle, .014f, frame);
            BikeRod(b, bb, rearAxle, .014f, frame);
            BikeRod(b, headTop, new Vector3(0, .96f, .32f), .018f, ChromeSilver);
            BikeRod(b, new Vector3(-.28f, .96f, .30f), new Vector3(.28f, .96f, .30f), .016f, ChassisDark);
            BikeShell(b, new Vector3(0, .84f, -.24f), new Vector3(.15f, .05f, .27f),
                new Vector3(.025f, .014f, .05f), WheelDark, ChassisDark);
            for (int side = -1; side <= 1; side += 2)
            {
                BikeRod(b, headBottom + new Vector3(side * .045f, 0, 0), frontAxle + new Vector3(side * .045f, 0, 0), .012f, ChromeSilver);
                BikeRod(b, new Vector3(side * .12f, .30f, -.04f), new Vector3(side * .12f, .30f, .02f), .024f, SteelGrey);
            }

            // Front wicker basket, rear rack with parcel box, front headlamp and rear reflector.
            b.AddBox(new Vector3(0, .72f, .52f), new Vector3(.28f, .18f, .20f), wicker, Darken(wicker, .8f));
            b.AddBox(new Vector3(0, .68f, -.56f), new Vector3(.18f, .022f, .32f), SteelGrey, SteelGrey);
            b.AddBox(new Vector3(0, .77f, -.56f), new Vector3(.20f, .15f, .24f), Darken(frame, .85f), frame);
            b.AddBox(new Vector3(0, .92f, .40f), new Vector3(.07f, .05f, .04f), HeadlightWarm, HeadlightWarm);
            b.AddBox(new Vector3(0, .66f, -.73f), new Vector3(.07f, .05f, .03f), TaillightRed, TaillightRed);

            // Seated rider reaching ~1.44m helmet crown.
            var hip = new Vector3(0, .90f, -.24f);
            var shoulder = new Vector3(0, 1.24f, -.08f);
            BikeShell(b, hip, new Vector3(.23f, .16f, .22f), new Vector3(.04f, .035f, .035f), trousers, ChassisDark);
            BikeRod(b, hip, shoulder, .095f, shirt);
            BikeShell(b, new Vector3(0, 1.36f, -.04f), new Vector3(.19f, .19f, .20f),
                new Vector3(.045f, .045f, .045f), skin, ChassisDark);
            BikeShell(b, new Vector3(0, 1.40f, -.05f), new Vector3(.21f, .09f, .22f),
                new Vector3(.045f, .03f, .045f), frame, ChassisDark);
            for (int side = -1; side <= 1; side += 2)
            {
                var knee = new Vector3(side * .13f, .68f, .12f);
                var foot = new Vector3(side * .12f, .30f + side * .05f, -.02f);
                BikeRod(b, hip + new Vector3(side * .08f, 0, 0), knee, .06f, trousers);
                BikeRod(b, knee, foot, .048f, trousers);
                b.AddBox(foot + new Vector3(0, -.02f, .04f), new Vector3(.09f, .05f, .16f), WheelDark, ChassisDark);
                BikeRod(b, shoulder + new Vector3(side * .11f, 0, 0), new Vector3(side * .25f, .96f, .30f), .042f, shirt);
            }

            tracker.AssignFrom(b, 0, PartBody);
            AddBicycleWheel(front, PartWheelFL);
            AddBicycleWheel(rear, PartWheelRL);
            return Bake(b, tracker, 3.2f, r, 1.75f, VehicleCategory.Residential, true, false, false, default, default,
                new Vector3(0, 1.34f, -.04f), DriverCabinKind.Scooter, VehicleModelKind.Bicycle);

            void AddBicycleWheel(float z, byte part)
            {
                int start = b.VertexCount;
                var center = new Vector3(0, r, z);
                tracker.Pivots[part] = center;
                b.AddWheelCylinder(center, r, .045f, 16, WheelDark, WheelHub);
                b.AddWheelCylinder(center, r * .82f, .050f, 16, ChromeSilver, ChromeSilver);
                b.AddWheelCylinder(center, r * .18f, .075f, 8, SteelGrey, ChassisDark);
                tracker.AssignFrom(b, start, part);
            }
        }

        private static readonly Color32[] CoachBody =
        {
            new Color32(238, 240, 242, 255), new Color32(238, 240, 242, 255), new Color32(176, 184, 190, 255)
        };

        private static readonly Color32[] CoachAccent =
        {
            new Color32(36, 92, 168, 255), new Color32(196, 56, 44, 255), new Color32(40, 128, 88, 255)
        };

        // High-deck long-distance coach: panoramic glass, under-floor luggage hatches, roof marker lights.
        private static VehicleTemplate BuildIntercityCoach(int livery)
        {
            livery = (int)((uint)livery % (uint)CoachBody.Length);
            Color32 body = CoachBody[livery], accent = CoachAccent[livery];
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            // Shell flat vertical walls span y in [0.229f, 1.212f].
            var center = new Vector3(0f, 0.72f, 0f);
            var size = new Vector3(0.88f, 1.08f, 2.90f);
            AddCommercialShell(b, center, size, body, Darken(body, 1.04f));
            const float front = 1.45f, rear = -1.45f;

            b.AddFacadeRect(center, size, 0, -0.40f, 0.40f, 0.68f, 1.14f, GlassDark);
            b.AddFacadeRect(center, size, 0, -0.32f, 0.32f, 1.15f, 1.20f, accent);
            b.AddFacadeRect(center, size, 0, -0.38f, -0.26f, 0.32f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(center, size, 0, 0.26f, 0.38f, 0.32f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(center, size, 1, -0.30f, 0.30f, 0.86f, 1.18f, GlassDark);
            b.AddFacadeRect(center, size, 1, -0.38f, -0.26f, 0.32f, 0.44f, TaillightRed);
            b.AddFacadeRect(center, size, 1, 0.26f, 0.38f, 0.32f, 0.44f, TaillightRed);

            // Side windows: full length on traffic side (3); terminate before curb door on curb side (2).
            b.AddFacadeRect(center, size, 3, rear + 0.10f, front - 0.10f, 0.74f, 1.18f, GlassDark);
            b.AddFacadeRect(center, size, 2, rear + 0.10f, 0.90f, 0.74f, 1.18f, GlassDark);
            b.AddFacadeRect(center, size, 2, 0.96f, 1.24f, 0.24f, 1.18f, GlassDark); // curb entry door
            b.AddFacadeRect(center, size, 3, rear, front, 0.62f, 0.72f, accent);
            b.AddFacadeRect(center, size, 2, rear, 0.92f, 0.62f, 0.72f, accent);
            for (int side = 2; side <= 3; side++)
            {
                for (int i = 0; i < 4; i++) // luggage hatches cleanly ahead of rear wheel & behind curb door
                {
                    float z0 = -1.16f + i * 0.48f;
                    b.AddFacadeRect(center, size, side, z0, z0 + 0.40f, 0.32f, 0.58f, Darken(body, .78f));
                    b.AddFacadeRect(center, size, side, z0 + 0.15f, z0 + 0.25f, 0.49f, 0.52f, ChromeSilver);
                }
            }

            b.AddBox(new Vector3(0f, 1.30f, -0.45f), new Vector3(0.60f, 0.09f, 0.90f), new Color32(214, 218, 220, 255),
                new Color32(200, 205, 208, 255));
            for (int i = -2; i <= 2; i++)
                b.AddBox(new Vector3(i * 0.12f, 1.28f, 1.36f), new Vector3(0.06f, 0.035f, 0.04f), StrobeAmber, StrobeAmber);
            b.AddBox(new Vector3(0f, 0.20f, front + 0.02f), new Vector3(0.86f, 0.12f, 0.06f), ChassisDark, ChassisDark);
            AddCommercialCabDetails(b, center, size, 1.38f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.40f, 0.98f, -0.78f, -1.12f, wheelRadius, 0.12f);
            return Bake(b, tracker, 5.0f, wheelRadius, 2.90f, VehicleCategory.Commercial, false, false, false, default, default,
                new Vector3(-0.22f, 1.08f, 1.22f), DriverCabinKind.CityBus, VehicleModelKind.IntercityCoach);
        }

        private static void AddTiltedDrum(MeshBuilder b, Vector3 frontPt, Vector3 rearPt, int sides, Color32 drum, Color32 stripe)
        {
            Vector3 axis = (rearPt - frontPt).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            float[] ts = { 0f, 0.26f, 0.56f, 0.64f, 0.84f, 1.0f };
            float[] radii = { 0.19f, 0.36f, 0.40f, 0.40f, 0.34f, 0.22f };
            float step = Mathf.PI * 2f / sides;

            for (int seg = 0; seg < ts.Length - 1; seg++)
            {
                Vector3 c0 = Vector3.Lerp(frontPt, rearPt, ts[seg]);
                Vector3 c1 = Vector3.Lerp(frontPt, rearPt, ts[seg + 1]);
                float r0 = radii[seg], r1 = radii[seg + 1];
                Color32 bandColor = seg == 2 ? stripe : drum;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * step, a1 = (i + 1) * step, mid = (a0 + a1) * 0.5f;
                    Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                    Vector3 d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                    Vector3 outward = (u * Mathf.Cos(mid) + v * Mathf.Sin(mid)).normalized;
                    b.AddQuad(c0 + d0 * r0, c0 + d1 * r0, c1 + d1 * r1, c1 + d0 * r1, outward, bandColor);
                }
            }
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * step, a1 = (i + 1) * step;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                Vector3 d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                b.AddTriangle(frontPt, frontPt + d1 * radii[0], frontPt + d0 * radii[0], -axis, ChassisDark);
                b.AddTriangle(rearPt, rearPt + d0 * radii[radii.Length - 1], rearPt + d1 * radii[radii.Length - 1], axis, ChassisDark);
            }
        }

        private static VehicleTemplate BuildConcreteMixer()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 cabPaint = new Color32(226, 228, 230, 255);
            Color32 drum = new Color32(214, 118, 38, 255);
            Color32 stripe = new Color32(244, 244, 238, 255);

            b.AddBox(new Vector3(0f, 0.21f, -0.05f), new Vector3(0.68f, 0.14f, 2.55f), ChassisDark, ChassisDark);
            Vector3 cabCenter = new Vector3(0f, 0.56f, 0.95f);
            Vector3 cabSize = new Vector3(0.80f, 0.68f, 0.66f);
            AddCommercialShell(b, cabCenter, cabSize, cabPaint, cabPaint, rake: .066f);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.32f, 0.32f, 0.54f, 0.82f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.22f, 0.22f, 0.56f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.22f, 0.22f, 0.56f, 0.78f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.34f, -0.20f, 0.28f, 0.40f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.20f, 0.34f, 0.28f, 0.40f, HeadlightWarm);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.22f, false);

            AddTiltedDrum(b, new Vector3(0f, 0.64f, 0.42f), new Vector3(0f, 1.02f, -1.14f), 10, drum, stripe);
            b.AddBox(new Vector3(0f, 0.52f, -0.20f), new Vector3(0.52f, 0.12f, 0.18f), SteelGrey, SteelGrey); // roller cradle
            b.AddBox(new Vector3(0f, 0.55f, -1.02f), new Vector3(0.50f, 0.20f, 0.10f), SteelGrey, SteelGrey); // rear pedestal
            BikeRod(b, new Vector3(0f, 0.68f, -1.16f), new Vector3(0f, 0.38f, -1.46f), 0.055f, SteelGrey);     // discharge chute
            b.AddBox(new Vector3(-0.28f, 0.33f, -1.34f), new Vector3(0.12f, 0.08f, 0.03f), TaillightRed, TaillightRed);
            b.AddBox(new Vector3(0.28f, 0.33f, -1.34f), new Vector3(0.12f, 0.08f, 0.03f), TaillightRed, TaillightRed);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.38f, 0.92f, -0.62f, -1.00f, wheelRadius, 0.12f);
            return Bake(b, tracker, 4.2f, wheelRadius, 2.80f, VehicleCategory.Industrial, false, false, false, default, default,
                new Vector3(-0.2f, 0.72f, 1.06f), DriverCabinKind.DumpTruck, VehicleModelKind.ConcreteMixer);
        }

        private static VehicleTemplate BuildMaintenanceTruck()
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 orange = new Color32(224, 122, 28, 255);
            Color32 panel = new Color32(88, 94, 102, 255);

            b.AddBox(new Vector3(0f, 0.21f, -0.04f), new Vector3(0.66f, 0.14f, 2.40f), ChassisDark, ChassisDark);
            Vector3 cabCenter = new Vector3(0f, 0.54f, 0.78f);
            Vector3 cabSize = new Vector3(0.78f, 0.66f, 0.70f);
            AddCommercialShell(b, cabCenter, cabSize, orange, orange, rake: .066f);
            AddCommercialWindshield(b, cabCenter, cabSize, -0.32f, 0.32f, 0.52f, 0.80f);
            b.AddFacadeRect(cabCenter, cabSize, 2, -0.24f, 0.24f, 0.54f, 0.76f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 3, -0.24f, 0.24f, 0.54f, 0.76f, GlassDark);
            b.AddFacadeRect(cabCenter, cabSize, 0, -0.32f, -0.18f, 0.26f, 0.38f, HeadlightWarm);
            b.AddFacadeRect(cabCenter, cabSize, 0, 0.18f, 0.32f, 0.26f, 0.38f, HeadlightWarm);
            AddCommercialCabDetails(b, cabCenter, cabSize, 1.04f, false);

            // Tool body flat vertical wall spans y in [0.339f, 0.762f].
            Vector3 bodyCenter = new Vector3(0f, 0.55f, -0.50f);
            Vector3 bodySize = new Vector3(0.80f, 0.52f, 1.32f);
            AddCommercialShell(b, bodyCenter, bodySize, orange, Darken(orange, .9f));
            for (int side = 2; side <= 3; side++)
            {
                for (int i = 0; i < 3; i++)
                {
                    float z0 = -0.58f + i * 0.40f;
                    b.AddFacadeRect(bodyCenter, bodySize, side, z0, z0 + 0.34f, 0.42f, 0.70f, panel);
                    b.AddFacadeRect(bodyCenter, bodySize, side, z0 + 0.12f, z0 + 0.22f, 0.54f, 0.57f, ChromeSilver);
                }
                b.AddFacadeRect(bodyCenter, bodySize, side, -0.60f, 0.60f, 0.35f, 0.39f, new Color32(40, 40, 40, 255));
            }
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.30f, 0.30f, 0.42f, 0.68f, new Color32(236, 200, 52, 255));
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.36f, -0.24f, 0.34f, 0.40f, TaillightRed);
            b.AddFacadeRect(bodyCenter, bodySize, 1, 0.24f, 0.36f, 0.34f, 0.40f, TaillightRed);

            // Small folding crane stowed over the body: pedestal, two boom segments, hook line.
            b.AddBox(new Vector3(0f, 0.86f, -0.22f), new Vector3(0.22f, 0.10f, 0.22f), panel, SteelGrey);
            BikeRod(b, new Vector3(0f, 0.90f, -0.22f), new Vector3(0f, 1.12f, -0.62f), 0.04f, new Color32(236, 200, 52, 255));
            BikeRod(b, new Vector3(0f, 1.12f, -0.62f), new Vector3(0f, 1.00f, -1.08f), 0.034f, new Color32(236, 200, 52, 255));
            BikeRod(b, new Vector3(0f, 1.00f, -1.08f), new Vector3(0f, 0.84f, -1.08f), 0.01f, ChassisDark);
            b.AddBox(new Vector3(0f, 0.82f, -1.08f), new Vector3(0.06f, 0.05f, 0.05f), SteelGrey, SteelGrey);
            tracker.AssignFrom(b, 0, PartBody);

            // Amber light bar on the cab roof (two blinking halves).
            int sL = b.VertexCount;
            b.AddBox(new Vector3(-0.16f, 0.90f, 0.74f), new Vector3(0.28f, 0.07f, 0.14f), StrobeAmber, StrobeAmber);
            tracker.AssignFrom(b, sL, PartStrobeL);
            int sR = b.VertexCount;
            b.AddBox(new Vector3(0.16f, 0.90f, 0.74f), new Vector3(0.28f, 0.07f, 0.14f), StrobeAmber, StrobeAmber);
            tracker.AssignFrom(b, sR, PartStrobeR);

            const float wheelRadius = 0.13f;
            AddSixWheels(b, tracker, 0.37f, 0.78f, -0.40f, -0.84f, wheelRadius, 0.12f);
            return Bake(b, tracker, 4.8f, wheelRadius, 2.45f, VehicleCategory.Industrial, false, false, true, StrobeAmber, StrobeAmber,
                new Vector3(-0.2f, 0.70f, 0.90f), DriverCabinKind.BoxTruck, VehicleModelKind.MaintenanceTruck);
        }

        // BRT-style electric bus: full-height glazing, flush roof battery pack, tinted skirt/door bands.
        private static VehicleTemplate BuildElectricBus(Color32 tint)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 white = new Color32(240, 242, 242, 255);
            Color32 doorGlass = new Color32(58, 74, 92, 255);
            Color32 routeSign = new Color32(120, 220, 255, 3); // alpha < 0.025: always lit
            Color32 battery = new Color32(86, 96, 108, 255);

            // Shell flat vertical wall spans y in [0.189f, 1.012f].
            Vector3 center = new Vector3(0f, 0.60f, 0f);
            Vector3 size = new Vector3(0.88f, 0.92f, 2.76f);
            AddCommercialShell(b, center, size, white, white);
            const float front = 1.38f, rear = -1.38f;

            // Roof battery pack: low flat box with tinted end caps and cooling slats.
            b.AddBox(new Vector3(0f, 1.09f, -0.30f), new Vector3(0.66f, 0.07f, 1.50f), battery, Darken(battery, 1.15f));
            b.AddBox(new Vector3(0f, 1.09f, 0.50f), new Vector3(0.66f, 0.07f, 0.06f), tint, tint);
            for (int i = 0; i < 6; i++)
                b.AddBox(new Vector3(0f, 1.135f, -0.85f + i * 0.22f), new Vector3(0.50f, 0.012f, 0.05f), ChassisDark, ChassisDark);

            b.AddFacadeRect(center, size, 0, -0.40f, 0.40f, 0.38f, 0.93f, GlassDark);
            b.AddFacadeRect(center, size, 0, -0.34f, 0.34f, 0.95f, 1.00f, routeSign);
            b.AddFacadeRect(center, size, 0, -0.38f, -0.24f, 0.24f, 0.32f, HeadlightWarm);
            b.AddFacadeRect(center, size, 0, 0.24f, 0.38f, 0.24f, 0.32f, HeadlightWarm);
            b.AddFacadeRect(center, size, 1, -0.32f, 0.32f, 0.60f, 0.96f, GlassDark);
            b.AddFacadeRect(center, size, 1, -0.38f, -0.26f, 0.26f, 0.42f, TaillightRed);
            b.AddFacadeRect(center, size, 1, 0.26f, 0.38f, 0.26f, 0.42f, TaillightRed);

            // Traffic side (3): continuous skirt, accent belt, panoramic glass.
            b.AddFacadeRect(center, size, 3, rear + 0.04f, front - 0.04f, 0.19f, 0.34f, Darken(tint, .5f));
            b.AddFacadeRect(center, size, 3, rear + 0.04f, front - 0.04f, 0.36f, 0.43f, tint);
            b.AddFacadeRect(center, size, 3, rear + 0.08f, front - 0.08f, 0.52f, 0.96f, GlassDark);

            // Curb side (2): leave door openings (-0.22..0.24 and 0.78..1.24) clean without overlapping panes.
            b.AddFacadeRect(center, size, 2, rear + 0.04f, -0.24f, 0.19f, 0.34f, Darken(tint, .5f));
            b.AddFacadeRect(center, size, 2, 0.26f, 0.76f, 0.19f, 0.34f, Darken(tint, .5f));
            b.AddFacadeRect(center, size, 2, rear + 0.04f, -0.24f, 0.36f, 0.43f, tint);
            b.AddFacadeRect(center, size, 2, 0.26f, 0.76f, 0.36f, 0.43f, tint);
            b.AddFacadeRect(center, size, 2, rear + 0.08f, -0.24f, 0.52f, 0.96f, GlassDark);
            b.AddFacadeRect(center, size, 2, 0.26f, 0.76f, 0.52f, 0.96f, GlassDark);
            foreach (float z0 in new[] { 0.80f, -0.20f })
            {
                b.AddFacadeRect(center, size, 2, z0, z0 + 0.20f, 0.20f, 0.96f, doorGlass);
                b.AddFacadeRect(center, size, 2, z0 + 0.22f, z0 + 0.42f, 0.20f, 0.96f, doorGlass);
            }
            AddCommercialCabDetails(b, center, size, 1.31f, false);
            tracker.AssignFrom(b, 0, PartBody);

            const float wheelRadius = 0.13f;
            AddFourWheels(b, tracker, 0.40f, 0.88f, wheelRadius, 0.12f);
            return Bake(b, tracker, 4.4f, wheelRadius, 2.81f, VehicleCategory.Commercial, false, false, false, default, default,
                new Vector3(-0.22f, 0.81f, 1.2f), DriverCabinKind.CityBus, VehicleModelKind.ElectricBus);
        }

        private static readonly VehicleTemplate[] _bicycles = new VehicleTemplate[BicycleFrames.Length];
        private static readonly VehicleTemplate[] _coaches = new VehicleTemplate[CoachBody.Length];
        private static readonly VehicleTemplate[] _electricBuses = new VehicleTemplate[16];
        private static readonly VehicleTemplate[] _trams = new VehicleTemplate[16];
        private static readonly VehicleTemplate[] _deliveryVans = new VehicleTemplate[3];
        private static VehicleTemplate _schoolBus, _concreteMixer, _maintenanceTruck, _freightPickup;

        internal static VehicleTemplate Bicycle(int style) => _bicycles[style & 3] ??= BuildBicycle(style);
        internal static VehicleTemplate IntercityCoach(int style) =>
            _coaches[(int)((uint)style % (uint)_coaches.Length)] ??= BuildIntercityCoach((int)((uint)style % (uint)_coaches.Length));
        internal static VehicleTemplate ConcreteMixer => _concreteMixer ??= BuildConcreteMixer();
        internal static VehicleTemplate MaintenanceTruck => _maintenanceTruck ??= BuildMaintenanceTruck();
        internal static VehicleTemplate SchoolBus => _schoolBus ??= BuildSchoolBus();

        internal static VehicleTemplate BusVariant(byte variant)
        {
            if (VehicleScaleCatalog.IsSchoolBusVariant(variant)) return SchoolBus;
            if (VehicleScaleCatalog.ResolveBusKind(variant) != VehicleModelKind.ElectricBus) return RouteBus;
            int tint = VehicleScaleCatalog.ElectricBusTintIndex(variant);
            return _electricBuses[tint] ??= BuildElectricBus(Darken(DistrictPalette.DistrictColor(tint), 0.88f));
        }

        internal static VehicleTemplate Tram(byte variant)
        {
            int tint = variant & 15;
            return _trams[tint] ??= BuildTram(Darken(DistrictPalette.DistrictColor(tint), 0.88f));
        }

        // Lightweight procedural 2-car articulated urban light-rail tram with central bellows and roof pantograph.
        private static VehicleTemplate BuildTram(Color32 tint)
        {
            var b = new MeshBuilder();
            b.SetFrame(Vector3.zero, 0);
            var tracker = new PartTracker();

            Color32 bodyWhite = new Color32(236, 240, 244, 255);
            Color32 skirt = Darken(tint, 0.55f);
            Color32 roof = new Color32(104, 114, 126, 255);
            Color32 bellows = new Color32(42, 46, 52, 255);
            Color32 routeSign = new Color32(130, 230, 255, 3);
            Color32 steel = new Color32(156, 166, 178, 255);

            // Two articulated car modules (front + rear) separated by a dark flexible joint.
            const float carLength = 1.92f;
            const float carHalf = carLength * 0.5f;
            Vector3 carSize = new Vector3(0.84f, 0.90f, carLength);
            float[] carCentersZ = { 1.08f, -1.08f };
            for (int c = 0; c < carCentersZ.Length; c++)
            {
                float cz = carCentersZ[c];
                Vector3 center = new Vector3(0f, 0.58f, cz);
                AddCommercialShell(b, center, carSize, bodyWhite, roof);
                // Side skirt, accent livery stripe, and panoramic windows on both sides.
                for (int side = 2; side <= 3; side++)
                {
                    b.AddFacadeRect(center, carSize, side, -carHalf + 0.04f, carHalf - 0.04f, 0.16f, 0.30f, skirt);
                    b.AddFacadeRect(center, carSize, side, -carHalf + 0.04f, carHalf - 0.04f, 0.31f, 0.39f, tint);
                    b.AddFacadeRect(center, carSize, side, -carHalf + 0.08f, carHalf - 0.08f, 0.48f, 0.92f, GlassDark);
                }
                // Roof HVAC pod.
                b.AddBox(new Vector3(0f, 1.07f, cz), new Vector3(0.56f, 0.06f, 0.96f), roof, Darken(roof, 1.12f));
            }

            // Articulation bellows connecting the two cars.
            b.AddBox(new Vector3(0f, 0.58f, 0f), new Vector3(0.76f, 0.82f, 0.28f), bellows, bellows);

            // Bi-directional cab windshields, LED destination headers, headlights & taillights.
            Vector3 frontCenter = new Vector3(0f, 0.58f, 1.08f);
            Vector3 rearCenter = new Vector3(0f, 0.58f, -1.08f);
            b.AddFacadeRect(frontCenter, carSize, 0, -0.36f, 0.36f, 0.36f, 0.88f, GlassDark);
            b.AddFacadeRect(frontCenter, carSize, 0, -0.30f, 0.30f, 0.90f, 0.97f, routeSign);
            b.AddFacadeRect(frontCenter, carSize, 0, -0.34f, -0.20f, 0.22f, 0.30f, HeadlightWarm);
            b.AddFacadeRect(frontCenter, carSize, 0, 0.20f, 0.34f, 0.22f, 0.30f, HeadlightWarm);

            b.AddFacadeRect(rearCenter, carSize, 1, -0.36f, 0.36f, 0.36f, 0.88f, GlassDark);
            b.AddFacadeRect(rearCenter, carSize, 1, -0.30f, 0.30f, 0.90f, 0.97f, routeSign);
            b.AddFacadeRect(rearCenter, carSize, 1, -0.34f, -0.22f, 0.22f, 0.34f, TaillightRed);
            b.AddFacadeRect(rearCenter, carSize, 1, 0.22f, 0.34f, 0.22f, 0.34f, TaillightRed);

            // Compact roof pantograph on lead car.
            b.AddBox(new Vector3(0f, 1.13f, 1.12f), new Vector3(0.32f, 0.03f, 0.24f), ChassisDark, ChassisDark);
            b.AddBox(new Vector3(0f, 1.24f, 1.18f), new Vector3(0.05f, 0.22f, 0.05f), steel, steel);
            b.AddBox(new Vector3(0f, 1.36f, 1.14f), new Vector3(0.46f, 0.025f, 0.06f), steel, steel);

            tracker.AssignFrom(b, 0, PartBody);

            // Low-floor steel rail bogies tucked beneath each module.
            const float wheelRadius = 0.11f;
            AddFourWheels(b, tracker, 0.36f, 1.56f, wheelRadius, 0.10f);
            AddWheelPart(b, tracker, new Vector3(-.36f, wheelRadius, .58f), wheelRadius, .10f, PartTrailerWheelFL);
            AddWheelPart(b, tracker, new Vector3(.36f, wheelRadius, .58f), wheelRadius, .10f, PartTrailerWheelFR);
            AddWheelPart(b, tracker, new Vector3(-.36f, wheelRadius, -.58f), wheelRadius, .10f, PartTrailerWheelRL);
            AddWheelPart(b, tracker, new Vector3(.36f, wheelRadius, -.58f), wheelRadius, .10f, PartTrailerWheelRR);
            return Bake(b, tracker, 4.4f, wheelRadius, 4.10f, VehicleCategory.Commercial, false, false, false, default, default,
                new Vector3(-0.18f, 0.78f, 1.85f), DriverCabinKind.CityBus, VehicleModelKind.Tram);
        }

        // Freight/delivery variant -> template. `style` (vehicle index) picks the colour set so a fleet is not uniform.
        internal static VehicleTemplate FreightVehicle(byte variant, int style)
        {
            EnsureBuilt();
            int colour = (int)((uint)style % 3u);
            switch (VehicleScaleCatalog.ResolveFreightKind(variant))
            {
                case VehicleModelKind.ContainerSemi:
                {
                    int tractor = VehicleScaleCatalog.ContainerTractorIndex(variant);
                    if (VehicleScaleCatalog.IsEmptyContainerVariant(variant))
                        return _emptyContainerTrucks[tractor] ??=
                            BuildContainerSemi(ContainerTractors[tractor], ContainerBoxes[tractor], loaded: false);
                    return _cargoTrucks[3 + tractor];
                }
                case VehicleModelKind.TankerSemi: return _cargoTrucks[2];
                case VehicleModelKind.DumpTruck: return _cargoTrucks[1];
                case VehicleModelKind.ConcreteMixer: return ConcreteMixer;
                case VehicleModelKind.MaintenanceTruck: return MaintenanceTruck;
                case VehicleModelKind.Pickup:
                    return _freightPickup ??= BuildPickup(new Color32(52, 92, 146, 255), VehicleCategory.Industrial);
                case VehicleModelKind.DeliveryVan:
                    return _deliveryVans[colour] ??= colour == 0
                        ? BuildDeliveryVan(new Color32(92, 62, 46, 255), new Color32(236, 186, 46, 255))
                        : colour == 1
                            ? BuildDeliveryVan(new Color32(240, 244, 248, 255), new Color32(44, 126, 206, 255))
                            : BuildDeliveryVan(new Color32(54, 112, 78, 255), new Color32(238, 238, 230, 255));
                default: return _cargoTrucks[0];
            }
        }

        private static VehicleTemplate BuildMotorcycle(int variant)
        {
            var kind = (VehicleModelKind)((int)VehicleModelKind.Underbone + variant / 2);
            bool sport = kind == VehicleModelKind.SportMotorcycle;
            bool stepThrough = kind == VehicleModelKind.UrbanScooter || kind == VehicleModelKind.DeliveryScooter;
            const float rear = -.67f, front = .67f;
            float radius = sport ? .333f : stepThrough ? .29f : .31f;
            float width = sport ? .17f : .115f;
            float seat = sport ? .83f : .77f;
            var paint = MotorcyclePaints[variant];
            var leather = new Color32(44, 43, 41, 255);
            var b = new MeshBuilder();
            var tracker = new PartTracker();

            // Separate the engine, front fairing and seat shell so the gap beneath the rider stays open.
            BikeShell(b, new Vector3(0, .40f, -.13f), new Vector3(.32f, .25f, .47f),
                new Vector3(.02f, .015f, .045f), SteelGrey, ChassisDark);
            BikeShell(b, new Vector3(0, seat - .13f, -.48f), new Vector3(stepThrough ? .51f : .35f, .24f, .65f),
                new Vector3(.05f, .035f, .085f), paint, ChassisDark);
            BikeShell(b, new Vector3(0, seat, -.33f), new Vector3(.32f, .095f, .63f),
                new Vector3(.065f, .02f, .065f), leather, ChassisDark);
            BikeShell(b, new Vector3(0, stepThrough ? .74f : .64f, .47f),
                new Vector3(stepThrough ? .48f : .32f, .47f, .27f),
                new Vector3(.07f, .055f, .042f), paint, ChassisDark);
            if (sport || !stepThrough)
                BikeShell(b, new Vector3(0, sport ? .81f : .66f, .12f),
                    new Vector3(sport ? .43f : .29f, sport ? .30f : .23f, .49f),
                    new Vector3(.06f, .04f, .08f), paint, ChassisDark);
            else
                BikeShell(b, new Vector3(0, .43f, .09f), new Vector3(.39f, .09f, .52f),
                    new Vector3(.04f, .02f, .035f), leather, ChassisDark);

            // Head unit, fenders, fork, silencer, pillion grab rail and two mirrors.
            BikeShell(b, new Vector3(0, 1.03f, .49f), new Vector3(.33f, .17f, .23f),
                new Vector3(.047f, .027f, .035f), paint, ChassisDark);
            BikeShell(b, new Vector3(0, 1.035f, .611f), new Vector3(.21f, .058f, .027f),
                new Vector3(.025f, .012f, .008f), HeadlightWarm, HeadlightWarm);
            BikeShell(b, new Vector3(0, seat - .065f, -.796f), new Vector3(.23f, .064f, .035f),
                new Vector3(.022f, .012f, .01f), TaillightRed, TaillightRed);
            BikeShell(b, new Vector3(0, 2 * radius + .03f, front), new Vector3(width + .057f, .085f, .45f),
                new Vector3(.027f, .02f, .077f), paint, ChassisDark);
            BikeShell(b, new Vector3(0, 2 * radius + .01f, rear), new Vector3(width + .045f, .07f, .39f),
                new Vector3(.017f, .018f, .062f), leather, ChassisDark);
            BikeRod(b, new Vector3(.16f, .28f, -.06f), new Vector3(.18f, sport ? .55f : .38f, -.79f), .041f, ChassisDark);
            BikeRod(b, new Vector3(.18f, sport ? .49f : .34f, -.54f),
                new Vector3(.18f, sport ? .55f : .38f, -.79f), .049f, SteelGrey);
            BikeRod(b, new Vector3(-.20f, 1.04f, .43f), new Vector3(.20f, 1.04f, .43f), .023f, ChassisDark);
            BikeRod(b, new Vector3(-.11f, seat + .035f, -.75f), new Vector3(.11f, seat + .035f, -.75f), .019f, SteelGrey);
            for (int side = -1; side <= 1; side += 2)
            {
                BikeRod(b, new Vector3(side * .075f, radius, front), new Vector3(side * .085f, .91f, .47f), .025f, ChromeSilver);
                BikeRod(b, new Vector3(side * .15f, 1.04f, .46f), new Vector3(side * .31f, 1.16f, .46f), .011f, SteelGrey);
                BikeShell(b, new Vector3(side * .32f, 1.16f, .47f), new Vector3(.106f, .062f, .049f),
                    new Vector3(.025f, .016f, .012f), GlassDark, ChassisDark);
            }

            if (kind == VehicleModelKind.DeliveryScooter)
            {
                Color32 cargo = variant % 2 == 0 ? new Color32(171, 93, 48, 255) : new Color32(60, 108, 83, 255);
                BikeShell(b, new Vector3(0, 1.02f, -.65f), new Vector3(.51f, .44f, .48f),
                    new Vector3(.036f, .033f, .034f), cargo, leather);
                BikeShell(b, new Vector3(0, 1.21f, -.65f), new Vector3(.525f, .065f, .487f),
                    new Vector3(.032f, .022f, .03f), cargo, leather);
                b.AddBox(new Vector3(0, 1.055f, -.893f), new Vector3(.36f, .027f, .007f), ChromeSilver, ChromeSilver);
            }
            else if (kind == VehicleModelKind.UrbanScooter && variant % 2 != 0)
            {
                b.AddQuad(new Vector3(-.15f, 1.08f, .60f), new Vector3(.15f, 1.08f, .60f),
                    new Vector3(.11f, 1.24f, .51f), new Vector3(-.11f, 1.24f, .51f), Vector3.forward, GlassDark);
            }

            AddMotorcycleRider(b, variant, seat, sport, stepThrough);
            tracker.AssignFrom(b, 0, PartBody);
            AddMotorcycleWheel(front, PartWheelFL);
            AddMotorcycleWheel(rear, PartWheelRL);
            return Bake(b, tracker, 5.5f, radius, .70f, VehicleCategory.Residential, true, false, false, default, default,
                new Vector3(0, sport ? 1.31f : 1.39f, sport ? .17f : .02f), DriverCabinKind.Scooter, kind);

            void AddMotorcycleWheel(float z, byte part)
            {
                int start = b.VertexCount;
                var center = new Vector3(0, radius, z);
                tracker.Pivots[part] = center;
                b.AddWheelCylinder(center, radius, width, 12, WheelDark, WheelHub);
                b.AddWheelCylinder(center, radius * .70f, width + .006f, 12, WheelHub, ChromeSilver);
                b.AddWheelCylinder(center, radius * .22f, width + .018f, 8, SteelGrey, ChassisDark);
                tracker.AssignFrom(b, start, part);
            }
        }

        private static void AddMotorcycleRider(MeshBuilder b, int variant, float seat, bool sport, bool stepThrough)
        {
            Color32 shirt = MotorcyclePaints[(variant + 5) % MotorcyclePaints.Length];
            Color32 helmet = MotorcyclePaints[(variant + 2) % MotorcyclePaints.Length];
            var trousers = new Color32(50, 58, 70, 255);
            var hands = new Color32(175, 139, 114, 255);
            float chestZ = sport ? .05f : -.16f;
            float chestY = sport ? 1.04f : 1.13f;
            BikeShell(b, new Vector3(0, seat + .115f, -.25f), new Vector3(.304f, .22f, .27f),
                new Vector3(.045f, .041f, .034f), trousers, ChassisDark);
            BikeRod(b, new Vector3(0, seat + .12f, -.25f), new Vector3(0, chestY, chestZ), .142f, shirt);
            float headZ = chestZ + (sport ? .17f : .04f);
            float headY = chestY + .17f;
            BikeShell(b, new Vector3(0, headY, headZ), new Vector3(.23f, .26f, .25f),
                new Vector3(.049f, .055f, .051f), helmet, ChassisDark);
            BikeShell(b, new Vector3(0, headY - .022f, headZ + .111f), new Vector3(.19f, .092f, .055f),
                new Vector3(.035f, .02f, .016f), GlassDark, ChassisDark);
            for (int side = -1; side <= 1; side += 2)
            {
                var elbow = new Vector3(side * .215f, sport ? .96f : 1.01f, .22f);
                BikeRod(b, new Vector3(side * .109f, chestY, chestZ), elbow, .053f, shirt);
                BikeRod(b, elbow, new Vector3(side * .19f, 1.04f, .43f), .04f, hands);
                var knee = new Vector3(side * .18f, seat - .03f, stepThrough ? .23f : .11f);
                var ankle = new Vector3(side * .17f, .46f, stepThrough ? .16f : -.12f);
                BikeRod(b, new Vector3(side * .095f, seat + .075f, -.25f), knee, .078f, trousers);
                BikeRod(b, knee, ankle, .056f, trousers);
                BikeShell(b, ankle + new Vector3(0, -.011f, .05f), new Vector3(.10f, .085f, .21f),
                    new Vector3(.023f, .018f, .035f), WheelDark, ChassisDark);
            }
        }

        // Eight-sided end sections make a continuous bevel and let the side and top carry distinct baked tones.
        private static void BikeShell(MeshBuilder b, Vector3 center, Vector3 size, Vector3 bevel, Color32 paint, Color32 shade)
        {
            Vector3 half = size * .5f;
            Span<Vector2> profile = stackalloc Vector2[]
            {
                new Vector2(-half.x, -half.y + bevel.y), new Vector2(-half.x + bevel.x, -half.y),
                new Vector2(half.x - bevel.x, -half.y), new Vector2(half.x, -half.y + bevel.y),
                new Vector2(half.x, half.y - bevel.y), new Vector2(half.x - bevel.x, half.y),
                new Vector2(-half.x + bevel.x, half.y), new Vector2(-half.x, half.y - bevel.y)
            };
            for (int i = 0; i < profile.Length; i++)
            {
                int next = (i + 1) % profile.Length;
                Vector2 p = profile[i], q = profile[next];
                Vector3 n = new Vector3(q.y - p.y, p.x - q.x, 0).normalized;
                Color32 side = n.y < -.1f ? Color32.Lerp(paint, shade, -n.y * .70f) : paint;
                Vector3 rearP = center + new Vector3(p.x, p.y, -half.z + bevel.z);
                Vector3 rearQ = center + new Vector3(q.x, q.y, -half.z + bevel.z);
                Vector3 frontP = center + new Vector3(p.x, p.y, half.z - bevel.z);
                Vector3 frontQ = center + new Vector3(q.x, q.y, half.z - bevel.z);
                Vector3 rearInsetP = center + new Vector3(p.x * .8f, p.y * .8f, -half.z);
                Vector3 rearInsetQ = center + new Vector3(q.x * .8f, q.y * .8f, -half.z);
                Vector3 frontInsetP = center + new Vector3(p.x * .8f, p.y * .8f, half.z);
                Vector3 frontInsetQ = center + new Vector3(q.x * .8f, q.y * .8f, half.z);
                b.AddQuad(rearP, rearQ, frontQ, frontP, n, side);
                b.AddQuad(rearInsetP, rearInsetQ, rearQ, rearP, (n + Vector3.back).normalized, side);
                b.AddQuad(frontP, frontQ, frontInsetQ, frontInsetP, (n + Vector3.forward).normalized, side);
                b.AddTriangle(center + Vector3.back * half.z, rearInsetP, rearInsetQ, Vector3.back, paint);
                b.AddTriangle(center + Vector3.forward * half.z, frontInsetP, frontInsetQ, Vector3.forward, paint);
            }
        }

        private static void BikeRod(MeshBuilder b, Vector3 start, Vector3 end, float radius, Color32 color)
        {
            Vector3 axis = (end - start).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            const int sides = 6;
            for (int i = 0; i < sides; i++)
            {
                float t = i * (2 * Mathf.PI / sides);
                float next = (i + 1) * (2 * Mathf.PI / sides);
                Vector3 a = u * Mathf.Cos(t) + v * Mathf.Sin(t);
                Vector3 c = u * Mathf.Cos(next) + v * Mathf.Sin(next);
                b.AddQuad(start + a * radius, start + c * radius, end + c * radius, end + a * radius,
                    (a + c).normalized, color);
                b.AddTriangle(start, start + a * radius, start + c * radius, -axis, color);
                b.AddTriangle(end, end + a * radius, end + c * radius, axis, color);
            }
        }

        private static void AddHeadAndTailLights(MeshBuilder b, Vector3 bodyCenter, Vector3 bodySize, float y0, float y1)
        {
            b.AddFacadeRect(bodyCenter, bodySize, 0, -0.34f, -0.18f, y0, y1, HeadlightWarm);
            b.AddFacadeRect(bodyCenter, bodySize, 0, 0.18f, 0.34f, y0, y1, HeadlightWarm);
            b.AddFacadeRect(bodyCenter, bodySize, 1, -0.34f, -0.18f, y0, y1, TaillightRed);
            b.AddFacadeRect(bodyCenter, bodySize, 1, 0.18f, 0.34f, y0, y1, TaillightRed);
        }

        private static void AddFourWheels(MeshBuilder b, PartTracker tracker, float xOffset, float zOffset, float radius, float width)
        {
            AddWheelPart(b, tracker, new Vector3(-xOffset, radius, zOffset), radius, width, PartWheelFL);
            AddWheelPart(b, tracker, new Vector3(xOffset, radius, zOffset), radius, width, PartWheelFR);
            AddWheelPart(b, tracker, new Vector3(-xOffset, radius, -zOffset), radius, width, PartWheelRL);
            AddWheelPart(b, tracker, new Vector3(xOffset, radius, -zOffset), radius, width, PartWheelRR);
        }

        private static void AddSixWheels(MeshBuilder b, PartTracker tracker, float xOffset, float zFront, float zMid, float zRear, float radius, float width)
        {
            AddWheelPart(b, tracker, new Vector3(-xOffset, radius, zFront), radius, width, PartWheelFL);
            AddWheelPart(b, tracker, new Vector3(xOffset, radius, zFront), radius, width, PartWheelFR);
            AddWheelPart(b, tracker, new Vector3(-xOffset, radius, zMid), radius, width, PartWheelML);
            AddWheelPart(b, tracker, new Vector3(xOffset, radius, zMid), radius, width, PartWheelMR);
            AddWheelPart(b, tracker, new Vector3(-xOffset, radius, zRear), radius, width, PartWheelRL);
            AddWheelPart(b, tracker, new Vector3(xOffset, radius, zRear), radius, width, PartWheelRR);
        }

        private static void AddWheelPart(MeshBuilder b, PartTracker tracker, Vector3 center, float radius, float width, byte partId)
        {
            int start = b.VertexCount;
            tracker.Pivots[partId] = center;
            b.AddWheelCylinder(center, radius, width, 6, WheelDark, WheelHub);
            tracker.AssignFrom(b, start, partId);
        }

        private static void AddHorizontalCylinderZ(
            MeshBuilder b,
            Vector3 center,
            float radiusX,
            float radiusY,
            float length,
            int segments,
            Color32 bodyColor,
            Color32 capColor)
        {
            float z0 = center.z - length * 0.5f;
            float z1 = center.z + length * 0.5f;
            Vector3 backCenter = new Vector3(center.x, center.y, z0);
            Vector3 frontCenter = new Vector3(center.x, center.y, z1);
            float step = Mathf.PI * 2f / segments;

            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float mid = (a0 + a1) * 0.5f;

                float x0 = center.x + Mathf.Cos(a0) * radiusX;
                float y0 = center.y + Mathf.Sin(a0) * radiusY;
                float x1 = center.x + Mathf.Cos(a1) * radiusX;
                float y1 = center.y + Mathf.Sin(a1) * radiusY;

                Vector3 b0 = new Vector3(x0, y0, z0);
                Vector3 b1 = new Vector3(x1, y1, z0);
                Vector3 f0 = new Vector3(x0, y0, z1);
                Vector3 f1 = new Vector3(x1, y1, z1);
                Vector3 outward = new Vector3(Mathf.Cos(mid), Mathf.Sin(mid), 0f);

                b.AddQuad(b0, b1, f1, f0, outward, bodyColor);
                b.AddTriangle(frontCenter, f0, f1, Vector3.forward, capColor);
                b.AddTriangle(backCenter, b1, b0, Vector3.back, capColor);
            }
        }

        private static Color32 Darken(Color32 c, float factor)
        {
            byte Scale(byte v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * factor), 0, 255);
            return new Color32(Scale(c.r), Scale(c.g), Scale(c.b), 255);
        }

        private static VehicleTemplate Bake(
            MeshBuilder b,
            PartTracker tracker,
            float speed,
            float wheelRadius,
            float length,
            VehicleCategory category,
            bool isTwoWheeler,
            bool hasTrailer,
            bool hasEmergencyLights,
            Color32 strobeLeft,
            Color32 strobeRight,
            Vector3 driverEye,
            DriverCabinKind driverCabin,
            VehicleModelKind modelKind)
        {
            var mesh = new Mesh();
            b.ApplyTo(mesh);
            Vector3[] verts = mesh.vertices;
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (v.x < minX) minX = v.x;
                if (v.x > maxX) maxX = v.x;
                if (v.y < minY) minY = v.y;
                if (v.y > maxY) maxY = v.y;
                if (v.z < minZ) minZ = v.z;
                if (v.z > maxZ) maxZ = v.z;
            }
            float meshW = verts.Length > 0 ? Mathf.Max(0.01f, maxX - minX) : 1f;
            float meshH = verts.Length > 0 ? Mathf.Max(0.01f, maxY - minY) : 1f;
            float meshL = verts.Length > 0 ? Mathf.Max(0.01f, maxZ - minZ) : Mathf.Max(0.01f, length);
            VehicleDimensions real = VehicleScaleCatalog.Get(modelKind);
            VehicleScaleCatalog.ComputeNonUniformScale(
                real.Width, real.Height, real.Length,
                meshW, meshH, meshL,
                out float sx, out float sy, out float sz);

            Vector3[] norms = mesh.normals;
            Color32[] cols = mesh.colors32;
            int[] tris = mesh.triangles;
            byte[] parts = tracker.ToArray(verts.Length);

            // Bake a soft, ultra-lightweight octagonal contact shadow disc at world y = 0.03f
            // (after RealScale is computed so vehicle dimensions are completely unaffected).
            if (verts.Length > 0)
            {
                const int sides = 8;
                int baseV = verts.Length;
                int baseT = tris.Length;
                Array.Resize(ref verts, baseV + sides + 1);
                Array.Resize(ref norms, baseV + sides + 1);
                Array.Resize(ref cols, baseV + sides + 1);
                Array.Resize(ref parts, baseV + sides + 1);
                Array.Resize(ref tris, baseT + sides * 3);

                float cx = (minX + maxX) * 0.5f;
                float cz = (minZ + maxZ) * 0.5f;
                float rx = meshW * (isTwoWheeler ? 0.58f : 0.56f);
                float rz = meshL * 0.54f;
                float shadowY = minY + 0.03f / Mathf.Max(0.05f, sy);
                var shadowCore = new Color32(22, 26, 32, 255);
                var shadowRim = new Color32(46, 52, 60, 255);

                verts[baseV] = new Vector3(cx, shadowY, cz);
                norms[baseV] = Vector3.up;
                cols[baseV] = shadowCore;
                parts[baseV] = PartBody;

                const float step = Mathf.PI * 2f / sides;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * step;
                    int vi = baseV + 1 + i;
                    verts[vi] = new Vector3(cx + Mathf.Cos(a) * rx, shadowY, cz + Mathf.Sin(a) * rz);
                    norms[vi] = Vector3.up;
                    cols[vi] = shadowRim;
                    parts[vi] = PartBody;

                    int nextVi = baseV + 1 + ((i + 1) % sides);
                    int ti = baseT + i * 3;
                    tris[ti] = baseV;
                    tris[ti + 1] = nextVi;
                    tris[ti + 2] = vi;
                }
            }

            var tpl = new VehicleTemplate
            {
                Vertices = verts,
                Normals = norms,
                Colors = cols,
                Triangles = tris,
                PartIds = parts,
                PartPivots = tracker.Pivots,
                Speed = speed,
                WheelRadius = wheelRadius,
                Length = length,
                RealWidth = real.Width,
                RealHeight = real.Height,
                RealLength = real.Length,
                RealScale = new Vector3(sx, sy, sz),
                DriverEye = driverEye,
                DriverCabin = driverCabin,
                Category = category,
                DisplayName = ResolveDisplayName(modelKind, category),
                IsTwoWheeler = isTwoWheeler,
                HasTrailer = hasTrailer,
                HasEmergencyLights = hasEmergencyLights,
                StrobeLeftColor = strobeLeft,
                StrobeRightColor = strobeRight
            };
            UnityEngine.Object.Destroy(mesh);
            return tpl;
        }

        private static string ResolveDisplayName(VehicleModelKind kind, VehicleCategory category) => kind switch
        {
            VehicleModelKind.Police => UiText.VehiclePolice,
            VehicleModelKind.Ambulance => UiText.VehicleAmbulance,
            VehicleModelKind.Hearse => UiText.VehicleHearse,
            VehicleModelKind.FireTruck => UiText.VehicleFireEngine,
            VehicleModelKind.Bus => category == VehicleCategory.Civic ? UiText.VehicleSchoolBus : UiText.VehicleCityBus,
            VehicleModelKind.ElectricBus => UiText.VehicleElectricBus,
            VehicleModelKind.Tram => UiText.VehicleTram,
            VehicleModelKind.Bicycle => UiText.VehicleBicycle,
            VehicleModelKind.IntercityCoach => UiText.VehicleIntercityCoach,
            VehicleModelKind.ConcreteMixer => UiText.VehicleConcreteMixer,
            VehicleModelKind.MaintenanceTruck => UiText.VehicleMaintenanceTruck,
            VehicleModelKind.GarbageTruck => UiText.VehicleRefuseTruck,
            VehicleModelKind.BoxTruck => UiText.VehicleBoxTruck,
            VehicleModelKind.DumpTruck => UiText.VehicleDumpTruck,
            VehicleModelKind.ContainerSemi => UiText.VehicleContainerTruck,
            VehicleModelKind.TankerSemi => UiText.VehicleTanker,
            VehicleModelKind.DeliveryVan => UiText.VehicleDeliveryVan,
            VehicleModelKind.Pickup => UiText.VehiclePickup,
            VehicleModelKind.Suv or VehicleModelKind.Crossover => UiText.VehicleSuv,
            VehicleModelKind.Taxi => UiText.VehicleTaxi,
            VehicleModelKind.Scooter or VehicleModelKind.Underbone or VehicleModelKind.UrbanScooter or
                VehicleModelKind.DeliveryScooter or VehicleModelKind.SportMotorcycle => UiText.VehicleMotorcycle,
            _ => UiText.VehiclePassengerCar
        };
    }
}
