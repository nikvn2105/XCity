using System;

namespace XCity.V2
{
    public static class XCityPreviewCityV2
    {
        public static RestoredCityV2 BuildDemoCity()
        {
            var map = new ContinuousHeightmap(257, 8);
            // Low river bed and dry floodplain. Store the bed as ordinary terrain deltas.
            for (int x = 153; x <= 163; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                    map.SetHeight(x * map.VertexResolution + z, -5);
            var roads = new RoadNetworkV2(map.WorldSize);
            var districts = new DistrictManagerV2(map.WorldSize);
            var zones = new ZoneStripSystem(roads, map);
            // The model gallery deliberately places examples together so every model can be previewed.
            var buildings = new BuildingManagerV2(roads, map, 5000000, zones, districts) { BypassPollutionSeparation = true };
            var rail = new RailNetworkV2(map.WorldSize);

            Vec3 At(float x, float z, float y = 0) => new Vec3(x, y, z);
            EntityId Connect(EntityId a, EntityId b, RoadKind kind = RoadKind.Street)
            {
                roads.TryGetNode(a, out var start);
                roads.TryGetNode(b, out var end);
                return roads.AddEdge(a, b, CubicBezier3D.Line(start.Position, end.Position), kind);
            }

            EntityId routeRoad = default;
            var spine = roads.AddNode(At(110, 124));
            for (int row = 0; row < 8; row++)
            {
                float z = 220 + row * 96;
                var left = roads.AddNode(At(110, z));
                Connect(spine, left, RoadKind.Avenue);
                spine = left;
                var right = roads.AddNode(At(1100, z + 12));
                var edge = Connect(left, right, row % 3 == 0 ? RoadKind.Avenue : RoadKind.Street);
                if (row == 2) routeRoad = edge;
                for (int col = 0; col < 37; col++)
                {
                    float x = 155 + col * 24;
                    float street = z + (x - 110) * 12 / 990;
                    Place(BuildingModel.Apartment, new Vec2(x, street - 13));
                    Place(col % 4 == 0 ? BuildingModel.Market : BuildingModel.Apartment, new Vec2(x, street + 13));
                }
            }
            var modelRoad = roads.AddNode(At(110, 920));
            Connect(spine, modelRoad, RoadKind.Avenue);
            var modelRoadEnd = roads.AddNode(At(1150, 920));
            Connect(modelRoad, modelRoadEnd);
            var utility = roads.AddNode(At(110, 1030));
            Connect(modelRoad, utility);
            Connect(utility, roads.AddNode(At(1130, 1030)));
            for (int i = 0; i < 3; i++)
                if (!Place(BuildingModel.FusionPlant, new Vec2(150 + i * 125, 1040)))
                    throw new InvalidOperationException("Demo power plant rejected.");
            var bankMiddle = roads.AddNode(At(1172, 920));
            Connect(modelRoadEnd, bankMiddle);
            var bankPortJoin = roads.AddNode(At(1172, 490));
            Connect(bankMiddle, bankPortJoin);
            Connect(bankMiddle, roads.AddNode(At(1172, 1470)));
            var portNorth = roads.AddNode(At(1152, 490));
            Connect(bankPortJoin, portNorth);
            Connect(portNorth, roads.AddNode(At(1152, 90)));
            // Attach the service district from the end of the residential collector.
            var serviceSouth = roads.AddNode(At(1150, 1510));
            Connect(modelRoadEnd, serviceSouth);
            var serviceNorth = roads.AddNode(At(1150, 1740));
            Connect(serviceSouth, serviceNorth);
            Connect(serviceSouth, roads.AddNode(At(65, 1510)));
            Connect(serviceNorth, roads.AddNode(At(65, 1740)));
            const float educationStreetZ = 1920;
            var educationJunction = roads.AddNode(At(1150, educationStreetZ));
            Connect(serviceNorth, educationJunction);
            Connect(educationJunction, roads.AddNode(At(65, educationStreetZ)));
            int schoolLot = 0;
            int shore = 0, inland = 0, utilityLot = 0;
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                if (BuildingRules.IsVietnamIndustrial(model) || BuildingRules.IsVietnamCommercial(model) || BuildingRules.IsVietnamResidential(model) || BuildingRules.IsAirport(model) || BuildingRules.IsUniqueLandmark(model) || BuildingRules.IsEmergencyShelter(model)) continue;
                if (SchoolCatalog.TryGet(model, out _))
                {
                    float x = 160 + schoolLot % 6 * 165;
                    float z = educationStreetZ + (schoolLot < 6 ? -10 : 10);
                    if (!Place(model, new Vec2(x, z)))
                        throw new InvalidOperationException("Missing demo school " + model);
                    schoolLot++;
                    continue;
                }
                if (BuildingManagerV2.NeedsShore(model))
                {
                    float z = model switch
                    {
                        BuildingModel.CargoPort => 205f,
                        BuildingModel.FerryTerminal => 325f,
                        BuildingModel.Marina => 415f,
                        _ => 540f + shore++ * 54f
                    };
                    float minX = BuildingRules.IsMarinePort(model) ? 1140f : 1176f;
                    bool placed = false;
                    for (float x = 1218; x >= minX && !placed; x -= .5f)
                        placed = Place(model, new Vec2(x, z));
                    if (!placed) throw new InvalidOperationException("Missing shore model " + model);
                    continue;
                }
                if (BuildingCatalog.MetricUtilityHeight(model) > 0)
                {
                    float x = 510f + utilityLot++ * 76f;
                    if (!Place(model, new Vec2(x, 1050)))
                        throw new InvalidOperationException("Missing demo utility " + model);
                    continue;
                }
                int lot = inland++;
                float lotX = 100 + lot % 24 * 43;
                float lotZ = lot < 24 ? 1490 : lot < 48 ? 1720 : 1760;
                if (!Place(model, new Vec2(lotX, lotZ)))
                    throw new InvalidOperationException("Missing demo model " + model);
            }

            for (int i = 0; i < 14; i++)
            {
                var model = i % 2 == 0 ? BuildingModel.LargeWaterPump : BuildingModel.WastewaterWorks;
                float z = 755 + i * 51;
                bool placed = false;
                for (float x = 1218; x >= 1176 && !placed; x -= .5f)
                    placed = Place(model, new Vec2(x, z));

            }
            var hub = roads.AddNode(At(425, 1235), hasTrafficLight: true);
            for (int i = 0; i < 5; i++)
            {
                float angle = (.27f + i * 1.26f);
                var end = roads.AddNode(At(425 + MathF.Cos(angle) * 95, 1235 + MathF.Sin(angle) * 95));
                Connect(hub, end, i == 0 ? RoadKind.Avenue : RoadKind.Street);
            }
            var skew = roads.AddNode(At(245, 1310), hasTrafficLight: true);
            for (int i = 0; i < 4; i++)
            {
                float angle = .12f + i * MathF.PI / 2 + (i == 2 ? .13f : 0);
                Connect(skew, roads.AddNode(At(245 + MathF.Cos(angle) * 58, 1310 + MathF.Sin(angle) * 58)));
            }
            RoadCurve(At(670, 1190), At(740, 1140), At(800, 1290), At(930, 1230), RoadKind.Avenue, RoadElevationMode.Ground);
            var bridge = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(At(1140, 1160, 3.8f), At(1210, 1120, 3.8f), At(1320, 1224, 3.8f), At(1410, 1165, 3.8f)),
                Kind = RoadKind.Street
            };
            if (!RoadBuilderV2.QuoteRoad(roads, map, bridge, out var bridgePlan) ||
                !RoadBuilderV2.CommitRoad(roads, map, bridgePlan, out _))
                throw new InvalidOperationException("Demo bridge: " + bridgePlan.Failure);
            var a = At(1430, 1460);
            var b = At(1910, 1460);
            var highway = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Highway);
            if (!RoadBuilderV2.TryPlaceDiamondInterchange(roads, map, highway, .5f, 88, RoadKind.Street, out _, out var failure))
                throw new InvalidOperationException("Demo interchange: " + failure);

            var trackStart = At(230, 1480, .08f);
            var trackEnd = At(945, 1485, .08f);
            rail.AddEdge(rail.AddNode(trackStart), rail.AddNode(trackEnd),
                new CubicBezier3D(trackStart, At(465, 1380, .08f), At(735, 1570, .08f), trackEnd));
            districts.CreateDistrict("Vườn Ven Sông", 2, new[] { new Vec2(100, 180), new Vec2(1120, 180),
                new Vec2(1120, 960), new Vec2(560, 960), new Vec2(560, 700), new Vec2(100, 700) });
            zones.SyncWithRoadNetwork();
            var economy = new CityEconomyV2(buildings, districts, 18513);
            economy.SetTaxRate(TaxZone.Residential, 18);
            economy.SetTaxRate(TaxZone.Commercial, 14);
            economy.SetTaxRate(TaxZone.Industrial, 14);
            buildings.BypassPollutionSeparation = false;
            economy.Tick();
            if (economy.Population < 10000 || economy.Utilities.UnpoweredZones != 0)
                throw new InvalidOperationException($"Demo population {economy.Population}, unpowered {economy.Utilities.UnpoweredZones}.");
            var stopA = new SavedId(new EntityId(0, 1));
            var stopB = new SavedId(new EntityId(1, 1));
            var stops = new[]
            {
                new SavedBusStop { Id = stopA, EdgeId = new SavedId(routeRoad), Distance = 180, Side = 1 },
                new SavedBusStop { Id = stopB, EdgeId = new SavedId(routeRoad), Distance = 780, Side = 1 }
            };
            var routes = new[]
            {
                new SavedTransitRoute { Id = new SavedId(new EntityId(0, 1)), Name = "Ven sông", Stops = new[] { stopA, stopB } }
            };
            return new RestoredCityV2(economy, MapSpec.Classic, rail, stops, routes, new SavedGameClock { Speed = 1 });

            bool Place(BuildingModel model, Vec2 point)
            {
                // Keep the authored shore poses when rebuilding the bundled city snapshot.
                bool success = BuildingManagerV2.NeedsShore(model) && !BuildingRules.IsMarinePort(model)
                    ? buildings.TryPlaceFixedShoreBuilding(model, point, -MathF.PI / 2, out var placed)
                    : buildings.TryPlaceManual(model, point, 0, 1, out placed);
                if (!success) return false;
                ref var building = ref buildings.GetSimulationRef(placed.BuildingId);
                if (model == BuildingModel.Apartment)
                {
                    building.Level = 3;
                    building.Height *= 2f;
                }
                building.ResidentCount = (ushort)Math.Min(ushort.MaxValue, HousingRules.Capacity(UtilitiesV2.Facts(building)));
                return true;
            }

            void RoadCurve(Vec3 from, Vec3 p, Vec3 q, Vec3 to, RoadKind kind, RoadElevationMode mode)
            {
                roads.AddEdge(roads.AddNode(from), roads.AddNode(to), new CubicBezier3D(from, p, q, to), kind, mode);
            }
        }
    }
}
