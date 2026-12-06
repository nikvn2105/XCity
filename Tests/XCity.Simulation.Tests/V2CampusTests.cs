using System;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class V2CampusTests
    {
        [Fact]
        public void EconomyReportIncludesGarageUpkeepAndReconcilesRoofSpending()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 0, 96);
            var b = new Vec3(340, 0, 96);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 100000);
            Assert.True(buildings.TryPlaceManual(BuildingModel.FireStation, new Vec2(100, 104), 0, 1, out var command));
            var economy = new CityEconomyV2(buildings);
            economy.Tick();
            int baseOther = economy.Budget.Other;
            int baseFire = economy.Budget.Fire;
            int before = economy.Money;
            Assert.True(buildings.TryAttachExtension(command.BuildingId, "P", BuildingExtensionKind.Garage, out var garage));
            Assert.True(buildings.TryUpgradeRoof(command.BuildingId, out var undoRoof, out _));
            Assert.Equal(before - garage.Cost - 1200, economy.Money);
            Assert.Equal(garage.Cost + 1200, economy.CumulativeCapex);
            int oldCash = economy.Money;
            economy.Tick();
            Assert.Equal(baseFire, economy.Budget.Fire);
            Assert.Equal(baseOther + CampusCatalog.Upkeep(BuildingExtensionKind.Garage), economy.Budget.Other);
            Assert.Equal(economy.Budget.Net, economy.Money - oldCash);
            Assert.True(buildings.SetUtilityOutput(command.BuildingId, 50));
            Assert.Equal(3, buildings.MaxVehicles(command.BuildingId));
            Assert.True(undoRoof());
            Assert.Equal(garage.Cost, economy.CumulativeCapex);
        }

        [Fact]
        public void EveryCampusCanBeBuiltAndFullyExpandedOnItsFrontage()
        {
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                if (!CampusCatalog.TryGet(model,out var campus)) continue;
                var terrain = new ContinuousHeightmap(129,4);
                var roads = new RoadNetworkV2(terrain.WorldSize);
                var manager = new BuildingManagerV2(roads,terrain,100000);
                const float x = 150, z = 160;
                if (model == BuildingModel.CargoPort)
                    for (int gx = 26; gx <= 48; gx++)
                        for (int gz = 49; gz <= 60; gz++) terrain.SetHeight(gx*129+gz,-5);
                var a = new Vec3(x-65,0,z);
                var b = new Vec3(x+65,0,z);
                roads.AddEdge(roads.AddNode(a),roads.AddNode(b),CubicBezier3D.Line(a,b),RoadKind.Street);
                Assert.True(manager.TryPlaceManual(model,new Vec2(x,z+8),0,1,out var owner,
                    model == BuildingModel.RailStation),model.ToString());
                foreach (var slot in campus.Slots)
                {
                    Assert.True(manager.TryQuoteExtension(owner.BuildingId,slot.Name,slot.Kind,out _,out var issue),
                        $"{model}/{slot.Name}: {issue}");
                    Assert.True(manager.TryAttachExtension(owner.BuildingId,slot.Name,slot.Kind,out _));
                }
                if (campus.RoofUpgrade != CampusRoof.None)
                    Assert.True(manager.TryUpgradeRoof(owner.BuildingId,out _,out _));
                Assert.Equal(campus.MaxVehicles,manager.MaxVehicles(owner.BuildingId));
            }
        }

        [Fact]
        public void CampusCommandsPreserveCashIdentityAndCapacity()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 0, 96);
            var b = new Vec3(340, 0, 96);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a,b), RoadKind.Street);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var manager = new BuildingManagerV2(roads,terrain,100000,districts: districts);
            Assert.True(manager.TryPlaceManual(BuildingModel.FireStation, new Vec2(100,104),0,1,out var owner));
            int start = manager.Money;
            Assert.Equal(3,manager.MaxVehicles(owner.BuildingId));
            Assert.False(manager.TryAttachExtension(owner.BuildingId,"P",BuildingExtensionKind.Silo,out _));
            Assert.True(manager.TryAttachExtension(owner.BuildingId,"P",BuildingExtensionKind.Garage,out var bay));
            Assert.Equal(start - 600,manager.Money);
            Assert.False(manager.TryAttachExtension(owner.BuildingId,"P",BuildingExtensionKind.Garage,out _));
            Assert.True(bay.Undo());
            Assert.Equal(start,manager.Money);
            Assert.True(bay.Redo());
            Assert.True(manager.TryGet(bay.BuildingId,out var part));
            Assert.Equal("P",part.SlotName);
            Assert.Equal(owner.BuildingId,part.ParentBuildingId);
            Assert.Equal(5,manager.MaxVehicles(owner.BuildingId));
            Assert.True(manager.TryUpgradeRoof(owner.BuildingId,out var undoRoof,out var redoRoof));
            Assert.False(manager.TryUpgradeRoof(owner.BuildingId,out _,out _));
            Assert.True(undoRoof());
            Assert.Equal(start-600, manager.Money);
            Assert.True(redoRoof());
            Assert.True(manager.TryRemoveBuilding(owner.BuildingId,out var undoRemoval,out var redoRemoval));
            Assert.False(manager.TryGet(bay.BuildingId,out _));
            Assert.True(undoRemoval());
            Assert.True(manager.TryGet(bay.BuildingId,out part));
            Assert.Equal(BuildingExtensionKind.Garage,part.ExtensionKind);
            Assert.True(manager.TryGet(owner.BuildingId,out var parent));
            Assert.True(parent.RoofUpgraded);
            Assert.True(manager.SetUtilityOutput(owner.BuildingId,50));
            Assert.Equal(3,manager.FleetLimits.MaxVehicles(owner.BuildingId));
            Assert.True(manager.SetUtilityOutput(owner.BuildingId,150));
            Assert.Equal(7,manager.FleetLimits.MaxVehicles(owner.BuildingId));
            var city = new RestoredCityV2(new CityEconomyV2(manager,districts),MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize),null,null,default);
            var snapshot = CitySnapshotV2.Capture(city);
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.Equal(SnapshotLoadResult.Success,CitySnapshotV2.Restore(snapshot,out var loaded));
            Assert.True(loaded.Buildings.TryGet(bay.BuildingId,out var saved));
            Assert.Equal(part.ParentBuildingId,saved.ParentBuildingId);
            Assert.Equal(part.SlotName,saved.SlotName);
            Assert.Equal(part.ExtensionKind,saved.ExtensionKind);
            Assert.True(loaded.Buildings.TryGet(owner.BuildingId,out var savedParent));
            Assert.True(savedParent.RoofUpgraded);
            Assert.Equal(manager.Money,loaded.Buildings.Money);
            Assert.Equal(7,loaded.Buildings.FleetLimits.MaxVehicles(savedParent.Id));
            Assert.True(redoRemoval());
            Assert.False(manager.TryGet(owner.BuildingId,out _));
        }

        [Fact]
        public void SlotsAreSeparateFromParentAndEachOtherAfterRotation()
        {
            int count = 0;
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                if (!CampusCatalog.TryGet(model, out var campus)) continue;
                count++;
                Assert.Equal(0, campus.WidthM % 4);
                Assert.Equal(0, campus.DepthM % 4);
                var body = Obb2D.FromAngle(new Vec2(56, 94), campus.WidthM / 2f, campus.DepthM / 2f, .73f);
                for (int i = 0; i < campus.Slots.Length; i++)
                {
                    var slot = campus.Slots[i];
                    Assert.Equal(0, slot.WidthM % 4);
                    Assert.Equal(0, slot.DepthM % 4);
                    var box = slot.Footprint(body);
                    var interior = new Obb2D(box.Center, box.HalfWidth - .01f, box.HalfDepth - .01f, box.Cos, box.Sin);
                    Assert.False(Geometry2D.Overlaps(interior, body));
                    for (int j = 0; j < i; j++) Assert.False(Geometry2D.Overlaps(interior, campus.Slots[j].Footprint(body)));
                }
            }
            Assert.Equal(19, count);
        }

        [Fact]
        public void UtilityOutputRangeIsCenteredAt100Between50And150()
        {
            Assert.Equal(50, UtilityCatalog.MinOutput);
            Assert.Equal(100, UtilityCatalog.DefaultOutput);
            Assert.Equal(150, UtilityCatalog.MaxOutput);
            Assert.Equal(5, UtilityCatalog.OutputStep);
            Assert.Equal(50, UtilityCatalog.ClampOutput(0));
            Assert.Equal(50, UtilityCatalog.ClampOutput(49));
            Assert.Equal(50, UtilityCatalog.ClampOutput(50));
            Assert.Equal(55, UtilityCatalog.ClampOutput(53));
            Assert.Equal(100, UtilityCatalog.ClampOutput(100));
            Assert.Equal(125, UtilityCatalog.ClampOutput(125));
            Assert.Equal(150, UtilityCatalog.ClampOutput(150));
            Assert.Equal(150, UtilityCatalog.ClampOutput(200));
        }
    }
}
