using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2CityIncidentsTests
    {
        private sealed class City
        {
            internal readonly BuildingManagerV2 Buildings;
            internal readonly CityEconomyV2 Economy;
            internal readonly LaneGraph Lanes = new LaneGraph();
            internal readonly VehicleSimulationV2 Fleet;
            internal readonly EmergencyDispatchV2 Dispatch;
            internal CityIncidentsV2 Incidents => Economy.Incidents;

            internal City()
            {
                var terrain = new ContinuousHeightmap(129, 4);
                var roads = new RoadNetworkV2(terrain.WorldSize);
                var previous = new Vec3(20, 0, 90);
                var node = roads.AddNode(previous);
                foreach (int x in new[] { 95, 205, 300, 460 })
                {
                    var point = new Vec3(x, 0, 90);
                    var next = roads.AddNode(point);
                    roads.AddEdge(node, next, CubicBezier3D.Line(previous, point), RoadKind.Street);
                    node = next;
                    previous = point;
                }
                Buildings = new BuildingManagerV2(roads, terrain, 2_000_000) { BypassPollutionSeparation = true };
                Economy = new CityEconomyV2(Buildings);
                Lanes.Build(roads, terrain);
                Fleet = new VehicleSimulationV2(roads, Lanes, new TrafficSignalSystemV2(roads, Lanes));
                Dispatch = new EmergencyDispatchV2(Buildings, Lanes, Fleet);
                Incidents.Bind(Dispatch);
            }

            internal EntityId Place(BuildingModel model, float x, ushort residents = 0)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, 105), 0, 1, out var building), model.ToString());
                At(building.BuildingId).ResidentCount = residents;
                return building.BuildingId;
            }

            internal ref BuildingEntity At(EntityId id) => ref Buildings.GetSimulationRef(id);

            internal void Drive(float seconds)
            {
                for (int i = 0; i < (int)MathF.Round(seconds * 10); i++)
                {
                    Fleet.Step(.1f);
                    Incidents.Step(.1f);
                    Dispatch.Step(.1f);
                }
            }
        }

        [Fact]
        public void FireCollapsesAfterSixtySecondsAndRuinsAreClearedOnTheThirdDay()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.Economy.StepTick();
            Assert.True(city.Incidents.Ignite(house));
            city.Incidents.Step(59.5f);
            Assert.False(city.At(house).Collapsed);
            city.Incidents.Step(.5f);
            Assert.True(city.At(house).Collapsed);
            Assert.False(city.At(house).Abandoned);
            Assert.Equal(0, city.At(house).ResidentCount);
            Assert.Equal(0, city.At(house).FireRemaining);
            city.Economy.StepTick();
            Assert.Equal(0, city.Economy.Utilities.PowerDemandKw);
            Assert.Equal(0, city.Economy.Services.GarbageProduced);
            Assert.Equal(0, city.Economy.Population);

            var ids = new List<EntityId> { house };
            city.Incidents.NewDay(ids);
            city.Incidents.NewDay(ids);
            Assert.Equal(1, city.At(house).CollapseCleanupDays);
            city.Incidents.NewDay(ids);
            Assert.False(city.Buildings.IsAlive(house));
            Assert.False(city.Buildings.RemoveBuilding(house));
            Assert.True(city.Place(BuildingModel.RowHouse, 229).IsValid);
        }

        [Fact]
        public void UtilityFireDeratesSupplyAndRecoversWithoutAResponder()
        {
            var city = new City();
            var plant = city.Place(BuildingModel.DieselPlant, 380);
            int ratedCapacity = BuildingRules.PowerCapacity(BuildingModel.DieselPlant);
            city.Economy.Tick();
            Assert.Equal(ratedCapacity, city.Economy.Utilities.PowerCapacityKw);

            Assert.True(city.Incidents.Ignite(plant));
            city.Economy.Tick();
            Assert.Equal(ratedCapacity / 2, city.Economy.Utilities.PowerCapacityKw);

            city.Incidents.Step(CityIncidentsV2.FireSeconds);
            city.Economy.Tick();
            Assert.Equal(ratedCapacity, city.Economy.Utilities.PowerCapacityKw);
            Assert.Equal(0, city.At(plant).FireRemaining);
            Assert.False(city.At(plant).Collapsed);
            Assert.Equal(0, city.At(plant).CollapseCleanupDays);
        }

        [Theory]
        [InlineData(1, 8)]
        [InlineData(2, 4)]
        public void RespondersPauseTheCollapseClockAndExtinguishAtTheirCombinedRate(int engines, float sceneSeconds)
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            var station = city.Place(BuildingModel.FireStation, 148);
            var parked = new SavedEmergencyUnit[engines];
            for (int i = 0; i < engines; i++)
                parked[i] = new SavedEmergencyUnit
                {
                    Station = new SavedId(station), Incident = new SavedId(house), Target = new SavedId(house),
                    Service = (byte)EmergencyServiceV2.Fire, Phase = (byte)EmergencyDispatchV2.Phase.Parked, Timer = 8,
                    Position = new SavedPoint(city.At(house).Position), ManagedIncident = true
                };
            city.Dispatch.Restore(parked);
            Assert.True(city.Incidents.Ignite(house));
            city.At(house).FireRemaining = 1;
            city.Incidents.Step(sceneSeconds - .25f);
            Assert.Equal(1, city.At(house).FireRemaining);
            city.Incidents.Step(.25f);
            Assert.Equal(0, city.At(house).FireRemaining);
            Assert.False(city.At(house).Collapsed);
            Assert.Equal(0, city.Dispatch.Responders(EmergencyServiceV2.Fire, house, true));
        }

        [Fact]
        public void FireDispatchIsCausalAndEnginesReachTheBuilding()
        {
            var city = new City();
            city.Place(BuildingModel.FireStation, 148);
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            Assert.True(city.Incidents.Ignite(house));
            city.Drive(.1f);
            Assert.NotNull(city.Dispatch.FindResponse(EmergencyServiceV2.Fire, house));
            city.Drive(42);
            Assert.False(city.At(house).Collapsed);
            Assert.Equal(0, city.At(house).FireRemaining);
        }

        [Fact]
        public void ReturningHelicopterRescuesTheEarlierFireBeforeANewerCall()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 112);
            city.At(station).RoofUpgraded = true;
            var older = city.Place(BuildingModel.RowHouse, 414, 8);
            var newer = city.Place(BuildingModel.RowHouse, 381, 8);
            // Start on a return leg and hold road traffic still until the first rescue.
            city.Incidents.AirStation = station;
            city.Incidents.AirTarget = city.Place(BuildingModel.RowHouse, 229);
            city.Incidents.AirService = EmergencyServiceV2.Fire;
            city.Incidents.AirReturning = true;
            city.Incidents.AirSeconds = 6;
            Assert.True(city.Incidents.Ignite(older));
            city.Incidents.Step(3);
            Assert.True(city.Incidents.Ignite(newer));
            for (int i = 0; i < 60; i++) city.Incidents.Step(.1f);
            Assert.Equal(older, city.Incidents.AirTarget);
            Assert.True(city.Incidents.AirSeconds > 0);
            Assert.Equal(8, city.At(older).FireWorkRemaining);
            bool reached = false;
            for (int i = 0; i < 140; i++)
            {
                city.Incidents.Step(.1f);
                reached |= city.Incidents.AirOnScene(EmergencyServiceV2.Fire, older);
            }
            Assert.True(reached);
            Assert.False(city.At(older).Collapsed);
            Assert.Equal(0, city.At(older).FireRemaining);
            city.Drive(120);
            Assert.False(city.At(newer).Collapsed);
            Assert.Equal(0, city.At(newer).FireRemaining);
            Assert.False(city.Incidents.AirStation.IsValid);
            Assert.Equal(0, city.Dispatch.Deployed(station));
        }

        [Fact]
        public void HelicopterRechecksQueuedFireAsSoonAsItLandsBetweenRetries()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 112);
            var house = city.Place(BuildingModel.RowHouse, 414, 8);
            city.At(station).RoofUpgraded = true;
            city.Incidents.AirStation = station;
            city.Incidents.AirTarget = city.Place(BuildingModel.RowHouse, 229);
            city.Incidents.AirService = EmergencyServiceV2.Fire;
            city.Incidents.AirReturning = true;
            city.Incidents.AirSeconds = 1;
            Assert.True(city.Incidents.Ignite(house));
            city.Incidents.Step(.5f);
            Assert.True(city.Incidents.AirReturning);
            city.Incidents.Step(.5f);
            Assert.Equal(house, city.Incidents.AirTarget);
            Assert.False(city.Incidents.AirReturning);
            Assert.True(city.Incidents.AirSeconds > 0);
        }

        [Fact]
        public void FireRetryLeavesTheHelicopterFreeWhenItCannotBeatTheDeadline()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 112);
            var house = city.Place(BuildingModel.RowHouse, 414, 8);
            Assert.True(city.Incidents.Ignite(house));
            city.Incidents.Step(55);
            city.At(station).RoofUpgraded = true;
            city.Incidents.Step(2);
            Assert.False(city.Incidents.AirStation.IsValid);
            city.Incidents.Step(3);
            Assert.True(city.At(house).Collapsed);
        }

        [Fact]
        public void TallFireWaitsForASafeSecondDepartureAndBothEnginesWorkAndReturn()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.At(house).Height = 24;
            Assert.True(city.Incidents.Ignite(house));
            var first = Assert.Single(city.Dispatch.Responses);
            var firstId = first.Vehicle;
            // No road movement for two retries. The first engine still occupies the exit.
            for (int i = 0; i < 25; i++) city.Dispatch.Step(.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++) city.Dispatch.Step(.1f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Single(city.Dispatch.Responses);
            for (int i = 0; i < 50 && city.Dispatch.ActiveResponses == 1; i++) city.Drive(.1f);
            Assert.Equal(2, city.Dispatch.Deployed(station));
            var second = city.Dispatch.Responses[1];
            var secondId = second.Vehicle;
            Assert.NotEqual(firstId, secondId);
            Assert.True(city.Fleet.TryGetVehicle(firstId, out var a));
            Assert.True(city.Fleet.TryGetVehicle(secondId, out var b));
            Assert.True(a.Active && b.Active && a.Travelled >= (a.Length + b.Length) / 2 + 1);
            for (int i = 0; i < 400 && !(first.OnScene && second.OnScene); i++) city.Drive(.1f);
            Assert.True(first.OnScene && second.OnScene);
            Assert.True(city.Fleet.TryGetVehicle(secondId, out b) && b.Travelled > 0);
            Assert.True((first.Position - second.Position).Length >= (a.Length + b.Length) / 2);
            float work = city.At(house).FireWorkRemaining;
            city.Drive(.1f);
            Assert.Equal(work - .2f, city.At(house).FireWorkRemaining, 4);
            city.Drive(100);
            Assert.False(city.At(house).Collapsed);
            Assert.Equal(0, city.At(house).FireRemaining);
            Assert.True(first.Returned && second.Returned);
            Assert.Equal(0, city.Dispatch.Deployed(station));
            Assert.False(city.Fleet.TryGetVehicle(firstId, out _));
            Assert.False(city.Fleet.TryGetVehicle(secondId, out _));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SecondEngineRequestIsUniqueAndCancelledWithItsCall(bool wildfire)
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var site = city.Place(wildfire ? BuildingModel.RowHouse : BuildingModel.Factory, 229);
            EmergencyDispatchV2.Response Request() => wildfire ? city.Dispatch.DispatchDisasterFire(site)
                : city.Dispatch.Dispatch(EmergencyServiceV2.Fire, site);
            var call = Request();
            Assert.NotNull(call);
            Assert.Same(call, Request());
            city.Drive(4);
            Assert.Same(call, Request());
            Assert.Equal(2, city.Dispatch.Deployed(station));
            city.Dispatch.Cancel(EmergencyServiceV2.Fire, site);
            city.Drive(80);
            Assert.Equal(0, city.Dispatch.Deployed(station));
            Assert.NotNull(Request());
            city.Dispatch.Cancel(EmergencyServiceV2.Fire, site);
            city.Drive(4);
            Assert.Equal(0, city.Dispatch.Responders(EmergencyServiceV2.Fire, site, false));
        }

        [Fact]
        public void BusySingleEngineStationRetriesWithoutAllocatingOrOverbooking()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStationSmall, 148);
            var site = city.Place(BuildingModel.Factory, 229);
            Assert.Equal(1, city.Dispatch.FleetSize(station));
            Assert.True(city.Incidents.Ignite(site));
            for (int i = 0; i < 50; i++) city.Dispatch.Step(.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 80; i++) city.Dispatch.Step(.1f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(1, city.Dispatch.Deployed(station));
            city.Drive(100);
            Assert.Equal(0, city.Dispatch.Deployed(station));
            Assert.False(city.At(site).Collapsed);
        }

        [Fact]
        public void TwoFiresShareTheStationWithoutExceedingItsFleet()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var older = city.Place(BuildingModel.Factory, 229);
            var newer = city.Place(BuildingModel.Factory, 414);
            Assert.True(city.Incidents.Ignite(older));
            Assert.True(city.Incidents.Ignite(newer));
            int peak = 0;
            for (int i = 0; i < 1500; i++)
            {
                city.Drive(.1f);
                peak = Math.Max(peak, city.Dispatch.Deployed(station));
                Assert.InRange(city.Dispatch.Responders(EmergencyServiceV2.Fire, older, false), 0, 2);
                Assert.InRange(city.Dispatch.Responders(EmergencyServiceV2.Fire, newer, false), 0, 2);
            }
            Assert.Equal(city.Dispatch.FleetSize(station), peak);
            Assert.False(city.At(older).Collapsed || city.At(newer).Collapsed);
            Assert.Equal(0, city.Dispatch.Deployed(station));
        }

        [Fact]
        public void SavedFireRetriesTheSecondDepartureAfterReload()
        {
            var city = new City();
            city.Place(BuildingModel.FireStation, 148);
            var site = city.Place(BuildingModel.Factory, 229);
            Assert.True(city.Incidents.Ignite(site));
            city.Drive(.5f);
            var units = city.Dispatch.Capture();
            Assert.Single(units);
            var roads = city.Buildings.Roads;
            var fleet = new VehicleSimulationV2(roads, city.Lanes, new TrafficSignalSystemV2(roads, city.Lanes));
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Lanes, fleet);
            city.Incidents.Bind(dispatch);
            dispatch.Restore(units);
            for (int i = 0; i < 50; i++)
            {
                fleet.Step(.1f);
                city.Incidents.Step(.1f);
                dispatch.Step(.1f);
            }
            Assert.Equal(2, dispatch.Responders(EmergencyServiceV2.Fire, site, false));
        }

        [Fact]
        public void SevereCasesDieAtDeadlineAndTransferToDeathcare()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.Incidents.AddSevere(ref city.At(house), 3);
            city.Incidents.Step(74.5f);
            Assert.Equal(8, city.At(house).ResidentCount);
            city.Incidents.Step(.5f);
            var home = city.At(house);
            Assert.Equal(5, home.ResidentCount);
            Assert.Equal(3, home.PendingDeceased);
            Assert.Equal(3, city.Economy.TodayDeaths);
            Assert.Equal(0, home.SevereIllnessCount);
            Assert.Equal(2, home.HealthPenaltyLevel);
            Assert.Equal(house, city.Incidents.ConsumeMedicalDeath());
            Assert.False(city.Incidents.ConsumeMedicalDeath().IsValid);
        }

        [Fact]
        public void AmbulanceTreatsSeverePatientsWithoutCasualties()
        {
            var city = new City();
            city.Place(BuildingModel.Clinic, 148);
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.Incidents.AddSevere(ref city.At(house), 3);
            city.Drive(40);
            Assert.Equal(0, city.At(house).SevereIllnessCount);
            Assert.Equal(8, city.At(house).ResidentCount);
            Assert.Equal(0, city.At(house).PendingDeceased);
            Assert.Equal(0, city.At(house).HealthPenaltyTicks);
        }

        [Fact]
        public void AirAmbulanceCoversALongTripAndItsCountdownSurvivesSave()
        {
            var city = new City();
            var hospital = city.Place(BuildingModel.Hospital, 112);
            city.At(hospital).RoofUpgraded = true;
            var house = city.Place(BuildingModel.RowHouse, 414, 8);
            city.Incidents.AddSevere(ref city.At(house), 2);
            Assert.Equal(house, city.Incidents.AirTarget);
            Assert.Equal(hospital, city.Incidents.AirStation);
            Assert.Equal(EmergencyServiceV2.Medical, city.Incidents.AirService);
            city.Drive(3);
            var snapshot = CitySnapshotV2.Capture(city.Economy, MapSpec.Classic);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var loaded));
            Assert.Equal(city.Incidents.AirSeconds, loaded.Economy.Incidents.AirSeconds);
            Assert.Equal(house, loaded.Economy.Incidents.AirTarget);
            city.Drive(14);
            Assert.Equal(8, city.At(house).ResidentCount);
            Assert.Equal(0, city.At(house).SevereIllnessCount);
        }

        [Fact]
        public void UntreatedMildIllnessResolvesWithPenaltyAndCanProgress()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 12);
            city.At(house).MildIllnessCount = 12;
            city.At(house).IllnessKindMask = (byte)IllnessKindV2.Infectious;
            var ids = new List<EntityId> { house };
            for (int i = 0; i < 3; i++) city.Incidents.Evaluate(ids, 199);
            Assert.Equal(0, city.At(house).MildIllnessCount);
            Assert.InRange(city.At(house).SevereIllnessCount, (ushort)1, (ushort)11);
            Assert.Equal(1, city.At(house).HealthPenaltyLevel);
            Assert.Equal(CityIncidentsV2.MedicalSeconds, city.At(house).SevereWaitRemaining);
        }

        [Fact]
        public void FullDetentionBlocksArrestsUntilDailyReleaseAndArrivalCompletesCustody()
        {
            var city = new City();
            var station = city.Place(BuildingModel.PolicePost, 148);
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            int capacity = CityIncidentsV2.DetentionCapacity(city.Buildings, in city.At(station));
            Assert.Equal(6, capacity);
            city.At(station).DetainedCount = (ushort)capacity;
            city.At(house).ActiveCrime = true;
            city.At(house).CrimeWaitRemaining = 60;
            city.At(house).CrimeRisk = 80;
            city.Drive(3);
            Assert.Null(city.Dispatch.FindResponse(EmergencyServiceV2.Police, house));
            city.Incidents.NewDay(new List<EntityId> { station, house });
            Assert.Equal(4, city.At(station).DetainedCount);
            city.Drive(55);
            Assert.False(city.At(house).ActiveCrime);
            Assert.InRange(city.At(house).CrimeRisk, (byte)0, (byte)45);
            Assert.Equal(5, city.At(station).DetainedCount);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DetaineeTransportOnlyWaitsWhileADetentionStationExists(bool demolishStation)
        {
            var city = new City();
            var station = city.Place(BuildingModel.PolicePost, 148);
            var hospital = city.Place(BuildingModel.ProvincialHospital, 70);
            city.At(hospital).RoofUpgraded = true;
            var target = city.Place(BuildingModel.RowHouse, 229, 8);
            var medicalTarget = city.Place(BuildingModel.RowHouse, 414, 8);
            city.At(target).ActiveCrime = true;
            city.At(target).CrimeWaitRemaining = CityIncidentsV2.CrimeSeconds;
            city.Incidents.Step(.1f);
            var car = city.Dispatch.FindResponse(EmergencyServiceV2.Police, target);
            Assert.NotNull(car);
            var carId = car.Vehicle;
            for (int i = 0; i < 400 && !car.CarryingDetainee; i++) city.Drive(.1f);
            Assert.True(car.CarryingDetainee);

            // Model a second arrest by air already returning to the same station.
            city.Incidents.AirStation = station;
            city.Incidents.AirTarget = target;
            city.Incidents.AirService = EmergencyServiceV2.Police;
            city.Incidents.AirReturning = city.Incidents.AirDetaining = true;
            city.Incidents.AirSeconds = .1f;
            if (demolishStation) Assert.True(city.Buildings.RemoveBuilding(station));
            else city.At(station).DetainedCount = 6;
            city.Drive(45f);

            if (demolishStation)
            {
                Assert.False(city.Fleet.TryGetVehicle(carId, out _));
                Assert.Equal(0, city.Dispatch.ActiveResponses);
                Assert.False(car.CarryingDetainee);
                Assert.False(car.ArrestReservation);
                Assert.False(city.Incidents.AirStation.IsValid);
                Assert.False(city.Incidents.AirTarget.IsValid);
                Assert.False(city.Incidents.AirReturning);
                Assert.False(city.Incidents.AirDetaining);
                Assert.Equal(0f, city.Incidents.AirSeconds);

                city.Incidents.AddSevere(ref city.At(medicalTarget), 1);
                Assert.Equal(medicalTarget, city.Incidents.AirTarget);
                Assert.Equal(EmergencyServiceV2.Medical, city.Incidents.AirService);
            }
            else
            {
                Assert.True(city.Fleet.TryGetVehicle(carId, out var vehicle) && vehicle.Parked);
                Assert.True(car.CarryingDetainee);
                Assert.True(city.Incidents.AirDetaining);
                city.Incidents.NewDay(new List<EntityId> { station });
                city.Drive(30);
                Assert.Equal(6, city.At(station).DetainedCount);
                Assert.False(city.Fleet.TryGetVehicle(carId, out _));
                Assert.False(city.Incidents.AirStation.IsValid);
            }
        }

        [Fact]
        public void CollapsedHouseClearsDeceasedAndCancelsHearsePickup()
        {
            var city = new City();
            var crematorium = city.Place(BuildingModel.Crematorium, 148);
            city.At(crematorium).Powered = true;
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            var deathcare = new DeathcareDispatchV2(city.Buildings, city.Lanes, city.Fleet);
            city.At(house).PendingDeceased = 2;
            city.At(house).DeceasedWaitTicks = 4;
            deathcare.Step(.1f);
            Assert.Equal(1, deathcare.ActiveHearses);

            Assert.True(city.Incidents.Ignite(house));
            city.Incidents.Step(CityIncidentsV2.FireSeconds);
            Assert.True(city.At(house).Collapsed);
            Assert.Equal(0, city.At(house).PendingDeceased);
            Assert.Equal(0, city.At(house).DeceasedWaitTicks);

            // A save from before the fix can still contain a stale count on a ruin.
            city.At(house).PendingDeceased = 1;
            deathcare.Step(4f);
            Assert.Equal(0, deathcare.ActiveHearses);
            Assert.Equal(0, deathcare.CompletedPickups);
        }

        [Fact]
        public void CrimeLossKeepsFullHappinessPenaltyBelowMinorCrimeThreshold()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            ref var building = ref city.At(house);
            building.CrimeRisk = CityIncidentsV2.MinorCrime - 1;
            int baseline = city.Economy.HomeHappiness(building, out var baselinePenalties);
            building.CrimeLossTicks = 1;
            Assert.Equal(baseline - 12, city.Economy.HomeHappiness(building, out var penalties));
            Assert.Equal(baselinePenalties | HomeHappinessPenalty.Crime, penalties);
        }

        [Fact]
        public void CrimeWithoutAResponseTimesOutAndAppliesLocalLoss()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.At(house).ActiveCrime = true;
            city.At(house).CrimeWaitRemaining = 60;
            city.At(house).CrimeRisk = 80;
            city.Incidents.Step(59.5f);
            Assert.True(city.At(house).ActiveCrime);
            city.Incidents.Step(.5f);
            Assert.False(city.At(house).ActiveCrime);
            Assert.Equal(12, city.At(house).CrimeLossTicks);
            Assert.Equal(0, city.At(house).AbandonmentCounter);
            Assert.False(city.At(house).Abandoned);
            Assert.Equal(8, city.At(house).ResidentCount);
        }

        [Fact]
        public void PopulationGatesAndCoverageControlNewIllnessAndCrime()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.At(house).MildIllnessCount = 3;
            city.At(house).Coverage = CoverageV2.Health;
            city.At(house).HealthcareTier = 3;
            city.Incidents.Evaluate(new List<EntityId> { house }, 199);
            Assert.Equal(0, city.At(house).MildIllnessCount);
            Assert.Equal(0, city.At(house).HealthPenaltyTicks);
            for (int i = 0; i < 45; i++) city.Incidents.Evaluate(new List<EntityId> { house }, 199);
            Assert.Equal(0, city.At(house).CrimeRisk);
            Assert.Equal(0, city.At(house).SevereIllnessCount);
            city.Incidents.Evaluate(new List<EntityId> { house }, 500);
            Assert.True(city.At(house).CrimeRisk > 0);
        }

        [Fact]
        public void LegacySnapshotsDefaultToHealthyAndActiveIncidentsRoundTrip()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            var burned = city.Place(BuildingModel.RowHouse, 320);
            city.Place(BuildingModel.FireStation, 148);
            Assert.True(city.Incidents.Ignite(house));
            city.At(burned).Collapsed = true;
            city.At(burned).CollapseCleanupDays = 2;
            city.Incidents.AddSevere(ref city.At(house), 2);
            city.At(house).ActiveCrime = true;
            city.At(house).CrimeWaitRemaining = 60;
            city.Drive(2.5f);
            var capture = CitySnapshotV2.Capture(city.Economy, MapSpec.Classic);
            capture.EmergencyUnits = city.Dispatch.Capture();
            var options = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(capture, options);
            var saved = JsonSerializer.Deserialize<CitySnapshotV2>(json, options);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var loaded));
            ref var persisted = ref loaded.Buildings.GetSimulationRef(house);
            Assert.Equal(city.At(house).FireRemaining, persisted.FireRemaining);
            Assert.Equal(city.At(house).SevereWaitRemaining, persisted.SevereWaitRemaining);
            Assert.Equal(city.At(house).CrimeWaitRemaining, persisted.CrimeWaitRemaining);
            Assert.True(persisted.ActiveCrime);
            Assert.True(loaded.Buildings.GetSimulationRef(burned).Collapsed);
            Assert.Equal(2, loaded.Buildings.GetSimulationRef(burned).CollapseCleanupDays);
            Assert.True(Assert.Single(loaded.EmergencyUnits).ManagedIncident);

            var legacy = JsonNode.Parse(json).AsObject();
            legacy["FormatVersion"] = 4;
            legacy.Remove("ResidentPopulation");
            foreach (var entry in legacy["Buildings"].AsArray())
            {
                var row = entry.AsObject();
                foreach (var field in new[] { "FireRemaining", "FireWorkRemaining", "FireSpreadRemaining", "SevereWaitRemaining",
                    "SevereIllnessCount", "MildIllnessCount", "CrimeWaitRemaining", "ActiveCrime", "Collapsed", "CollapseCleanupDays" })
                    row.Remove(field);
            }
            legacy.Remove("EmergencyUnits");
            saved = JsonSerializer.Deserialize<CitySnapshotV2>(legacy.ToJsonString(), options);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out loaded));
            var old = loaded.Buildings.GetSimulationRef(house);
            Assert.Equal(0, old.FireRemaining);
            Assert.Equal(0, old.SevereIllnessCount);
            Assert.False(old.ActiveCrime);
            Assert.False(loaded.Buildings.GetSimulationRef(burned).Collapsed);
        }

        [Fact]
        public void IncidentClockWithActiveFireAllocatesNothingAfterWarmup()
        {
            var city = new City();
            var house = city.Place(BuildingModel.RowHouse, 229, 8);
            city.Incidents.Ignite(house);
            city.Incidents.Step(.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) city.Incidents.Step(.1f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void SpreadDistanceUsesRotatedFootprintEdgesInsteadOfCenterDistance()
        {
            var a = Obb2D.FromAngle(new Vec2(20, 20), 12, 4, MathF.PI / 4);
            var b = Obb2D.FromAngle(new Vec2(40, 40), 12, 4, MathF.PI / 4);
            var c = Obb2D.FromAngle(new Vec2(45, 45), 12, 4, MathF.PI / 4);
            Assert.True(CityIncidentsV2.Within(in a, in b, 8));
            Assert.False(CityIncidentsV2.Within(in a, in c, 8));
            Assert.True(CityIncidentsV2.Within(in a, in c, 16));
        }
    }
}
