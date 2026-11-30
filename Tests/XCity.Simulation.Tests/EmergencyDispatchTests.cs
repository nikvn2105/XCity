using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XCity.Tests
{
    public sealed class EmergencyDispatchTests
    {
        private const int Size = 32;
        private static int At(int x, int z) => x * Size + z;
        private readonly RoadGraph _roads = new RoadGraph(Size);
        private readonly HashSet<int> _open = new HashSet<int>();
        private readonly Dictionary<int, int> _access = new Dictionary<int, int>();
        private readonly EmergencyDispatch _dispatch;

        public EmergencyDispatchTests() => _dispatch = new EmergencyDispatch(_roads, Size, Access, _open.Contains);

        [Theory]
        [InlineData((int)EmergencyKind.Fire, 1, 1)]
        [InlineData((int)EmergencyKind.Fire, 2, 3)]
        [InlineData((int)EmergencyKind.Fire, 3, 6)]
        [InlineData((int)EmergencyKind.Medical, 1, 1)]
        [InlineData((int)EmergencyKind.Medical, 2, 3)]
        [InlineData((int)EmergencyKind.Medical, 3, 6)]
        [InlineData((int)EmergencyKind.Police, 1, 2)]
        [InlineData((int)EmergencyKind.Police, 2, 4)]
        [InlineData((int)EmergencyKind.Police, 3, 8)]
        public void EnforcesFleetSize(int kindValue, int tier, int expected)
        {
            var kind = (EmergencyKind)kindValue;
            Line(2, 18, 5);
            Station(1, kind, tier, 2, 5);
            for (int i = 0; i < 12; i++) Report(kind, 10 + i, 5 + i, 5);
            Update();
            Assert.Equal(expected, _dispatch.Active.Count);
        }

        [Fact]
        public void DispatchChoosesTheShorterRoadRouteAcrossDetour()
        {
            Line(3, 12, 4);
            Line(3, 12, 7);
            for (int z = 4; z <= 7; z++) Road(3, z);
            Station(1, EmergencyKind.Medical, 1, 12, 4);
            Station(2, EmergencyKind.Medical, 1, 7, 7);
            Report(EmergencyKind.Medical, 3, 12, 7);
            Update();
            var unit = Assert.Single(_dispatch.Active);
            Assert.Equal(2, unit.Home.Site);
            Assert.Equal(5, unit.Route.Count);
        }

        [Fact]
        public void BusyAmbulanceCompletesDwellAndReturnBeforeNextDispatch()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Medical, 1, 2, 5);
            var first = Report(EmergencyKind.Medical, 2, 5, 5);
            var second = Report(EmergencyKind.Medical, 3, 8, 5);
            Update();
            var ambulance = Assert.Single(_dispatch.Active);
            int id = ambulance.Id;
            Until(() => ambulance.State == EmergencyTripState.OnScene);
            Update(9.8f);
            Assert.False(ambulance.CarryingPatient);
            Assert.Equal(0, second.Assigned);
            Update(.3f);
            Assert.True(ambulance.CarryingPatient);
            Assert.False(ambulance.Siren);
            Assert.False(first.Closed);
            Until(() => second.Assigned != 0);
            Assert.True(first.Closed);
            var next = Assert.Single(_dispatch.Active);
            Assert.Equal(second, next.Incident);
            Assert.NotEqual(id, next.Id);
            Assert.Equal(1, next.Home.Site);
        }

        [Fact]
        public void IndustryGetsTwoFireTrucksFromTheTwoNearestStations()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 4, 5);
            Station(2, EmergencyKind.Fire, 1, 2, 5);
            Station(3, EmergencyKind.Fire, 1, 10, 5);
            var incident = Report(EmergencyKind.Fire, 4, 5, 5,
                EmergencyDispatch.FireResponders(CellType.Industrial, 2f));
            Update();
            Assert.Equal(new[] { 1, 2 }, _dispatch.Active.Select(unit => unit.Home.Site));
            Assert.Equal(2, incident.Assigned);
            Assert.Equal(0, _dispatch.Active.Count(unit => unit.State == EmergencyTripState.OnScene));
            Until(() => _dispatch.Active.All(unit => unit.State == EmergencyTripState.OnScene));
            Assert.All(_dispatch.Active, unit => Assert.Equal(At(5, 5), unit.Road));
            Assert.Equal(2, _dispatch.Active.Select(unit => unit.SceneSlot).Distinct().Count());
            Assert.Equal(2, EmergencyDispatch.FireResponders(CellType.Residential, 4f));
            Assert.Equal(1, EmergencyDispatch.FireResponders(CellType.Residential, 3.99f));
        }

        [Fact]
        public void FindsDetourWhenRoadBreaksDuringTrip()
        {
            Line(2, 11, 5);
            Line(5, 9, 7);
            Road(5, 6);
            Road(9, 6);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            Report(EmergencyKind.Fire, 2, 11, 5);
            Update();
            var truck = Assert.Single(_dispatch.Active);
            int id = truck.Id;
            Until(() => truck.Road == At(5, 5));
            Road(7, 5, false);
            Update();
            Assert.Equal(id, truck.Id);
            Assert.Equal(EmergencyTripState.Outbound, truck.State);
            Assert.Equal(3, truck.NextDirection);
            Until(() => truck.State == EmergencyTripState.OnScene);
            Assert.Equal(At(11, 5), truck.Road);
        }

        [Fact]
        public void AbandonsCutOutboundRouteAndReturnsToStation()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 10, 5);
            Update();
            var truck = Assert.Single(_dispatch.Active);
            Until(() => truck.Road == At(5, 5));
            Road(7, 5, false);
            Update();
            Assert.Equal(EmergencyTripState.Returning, truck.State);
            Assert.False(truck.Waiting);
            Assert.Equal(0, incident.Assigned);
            Until(() => _dispatch.Active.Count == 0);
            Assert.False(incident.Closed);
        }

        [Fact]
        public void StrandedVehicleWaitsOnARoadAndRetriesAfterReconnection()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            Report(EmergencyKind.Fire, 2, 10, 5);
            Update();
            var truck = Assert.Single(_dispatch.Active);
            Until(() => truck.Road == At(5, 5));
            Road(4, 5, false);
            Road(7, 5, false);
            Update();
            Assert.True(truck.Waiting);
            Assert.Equal(At(5, 5), truck.Road);
            Update(20f);
            Assert.Equal(At(5, 5), truck.Road);
            Road(4, 5);
            Update();
            Assert.False(truck.Waiting);
            Until(() => _dispatch.Active.Count == 0);
        }

        [Fact]
        public void WhenOnlyTheSceneReconnectsTheStrandedCrewResumesItsOwnMission()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 10, 5);
            Update();
            var truck = Assert.Single(_dispatch.Active);
            Until(() => truck.Road == At(5, 5));
            Road(4, 5, false);
            Road(7, 5, false);
            Update();
            Assert.True(truck.Waiting);
            Assert.Equal(incident, truck.Incident);
            Road(7, 5);
            Update();
            Assert.False(truck.Waiting);
            Until(() => truck.State == EmergencyTripState.OnScene);
            Assert.Equal(At(10, 5), truck.Road);
        }

        [Fact]
        public void IncidentWithNoRouteStartsOnlyAfterRoadReopens()
        {
            Line(2, 10, 5);
            Road(6, 5, false);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 10, 5);
            Update();
            Assert.Empty(_dispatch.Active);
            Road(6, 5);
            Update();
            Assert.Equal(incident, Assert.Single(_dispatch.Active).Incident);
        }

        [Fact]
        public void RoadCutBeforeBayExitReleasesVehicleAndIncidentWaits()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 10, 5);
            Update();
            Assert.True(Assert.Single(_dispatch.Active).InBay);
            Road(6, 5, false);
            Update();
            Until(() => _dispatch.Active.Count == 0);
            Assert.Equal(0, incident.Assigned);
            Road(6, 5);
            Update();
            Assert.Equal(incident, Assert.Single(_dispatch.Active).Incident);
        }

        [Fact]
        public void PoliceLimitPatrolsAndPrioritizeNearestPatroller()
        {
            for (int z = 4; z <= 16; z++) Line(4, 16, z);
            _access[At(10, 10)] = At(10, 10);
            _dispatch.SetStation(At(10, 10), EmergencyKind.Police, 2, 8);
            Update(patrol: true);
            Assert.Equal(2, _dispatch.Active.Count);
            Assert.All(_dispatch.Active, unit => { Assert.True(unit.Patrol); Assert.False(unit.Siren); });
            Until(() => _dispatch.Active.All(unit => !unit.InBay) &&
                        _dispatch.Active[0].Road != _dispatch.Active[1].Road, patrol: true);
            var nearest = _dispatch.Active[0];
            int id = nearest.Id;
            int site = 1;
            _access[site] = nearest.Road;
            var incident = _dispatch.Report(EmergencyKind.Police, site);
            Update(patrol: true);
            var dispatched = Assert.Single(_dispatch.Active, unit => unit.Incident == incident);
            Assert.Equal(id, dispatched.Id);
            Assert.True(dispatched.Siren);
            Assert.InRange(_dispatch.Active.Count(unit => unit.Patrol), 0, 2);
            Until(() => dispatched.State == EmergencyTripState.OnScene, patrol: true);
            Update(14.8f);
            Assert.Equal(EmergencyTripState.OnScene, dispatched.State);
            Update(.3f);
            Assert.Equal(EmergencyTripState.Returning, dispatched.State);
            Assert.False(dispatched.Siren);
        }

        [Fact]
        public void FollowedVehicleRetainsIdAtBaseAndUsesOnePoolSlotUntilReleased()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 5, 5);
            Update();
            var vehicle = Assert.Single(_dispatch.Active);
            int id = vehicle.Id;
            _dispatch.SetFollowed(id);
            Until(() => vehicle.State == EmergencyTripState.OnScene);
            _dispatch.Close(incident);
            Until(() => vehicle.State == EmergencyTripState.AtBase);
            Assert.Equal(id, Assert.Single(_dispatch.Active).Id);
            Assert.False(vehicle.Visible);
            Assert.Equal(0, _dispatch.VisibleCount);
            _dispatch.SetFollowed(0);
            Assert.Empty(_dispatch.Active);
        }

        [Fact]
        public void DemolishedStationLetsAssignedCrewFinishAtLegalRoad()
        {
            Line(2, 10, 5);
            Station(1, EmergencyKind.Fire, 1, 2, 5);
            var incident = Report(EmergencyKind.Fire, 2, 8, 5);
            Update();
            var vehicle = Assert.Single(_dispatch.Active);
            _dispatch.SetFollowed(vehicle.Id);
            _dispatch.SetStation(1, EmergencyKind.Fire, 0, 0);
            Until(() => vehicle.State == EmergencyTripState.OnScene);
            _dispatch.Close(incident);
            Update();
            Assert.Equal(EmergencyTripState.AtBase, vehicle.State);
            Assert.Equal(At(8, 5), vehicle.Road);
            Assert.False(vehicle.InBay);
        }

        [Fact]
        public void VisibleFleetNeverExceedsTwelve()
        {
            Line(2, 22, 5);
            Station(1, EmergencyKind.Fire, 3, 2, 5);
            Station(2, EmergencyKind.Fire, 3, 3, 5);
            Station(3, EmergencyKind.Fire, 3, 4, 5);
            var incidents = Enumerable.Range(0, 16).Select(i => Report(EmergencyKind.Fire, 10 + i, 6 + i, 5)).ToArray();
            Update();
            Assert.Equal(12, _dispatch.VisibleCount);
            Assert.Equal(0, incidents[12].Assigned);
            _dispatch.Close(incidents[0]);
            Until(() => incidents[12].Assigned != 0);
            Assert.Equal(12, _dispatch.VisibleCount);
        }

        private void Update(float dt = 0f, bool patrol = false) => _dispatch.Update(dt, patrol);

        private void Until(Func<bool> condition, bool patrol = false)
        {
            for (int i = 0; i < 1200 && !condition(); i++) Update(.1f, patrol);
            Assert.True(condition());
        }

        private int Access(int site) => _access.TryGetValue(site, out int road) ? road : -1;

        private void Road(int x, int z, bool open = true)
        {
            _roads.SetRoad(x, z, open);
            if (open) _open.Add(At(x, z));
            else _open.Remove(At(x, z));
        }

        private void Line(int start, int end, int z)
        {
            for (int x = start; x <= end; x++) Road(x, z);
        }

        private void Station(int site, EmergencyKind kind, int tier, int x, int z)
        {
            _access[site] = At(x, z);
            _dispatch.SetStation(site, kind, tier, 8);
        }

        private EmergencyDispatch.Incident Report(EmergencyKind kind, int site, int x, int z, int required = 1)
        {
            _access[site] = At(x, z);
            return _dispatch.Report(kind, site, required);
        }
    }
}
