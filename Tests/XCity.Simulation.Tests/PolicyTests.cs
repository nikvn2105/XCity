using System;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public class PolicyTests
    {
        private static CitySimulation SampleCity(bool qualifiedWorkforce = false)
        {
            string path = System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityLegacy.json");
            var snapshot = System.Text.Json.JsonSerializer.Deserialize<CitySnapshot>(System.IO.File.ReadAllText(path),
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            if (qualifiedWorkforce)
            {
                var levels = new System.Collections.Generic.List<HomeEducationData>();
                for (int i = 0; i < snapshot.cells.Length; i++)
                    if (snapshot.cells[i].Type == CellType.Residential && snapshot.cells[i].Level > 0)
                        levels.Add(new HomeEducationData { index = snapshot.cellIndices[i], level = 2 });
                snapshot.schemaVersion = CitySimulation.CurrentSchemaVersion;
                snapshot.homeEducation = levels.ToArray();
            }
            Assert.True(CitySimulation.TryRestore(snapshot, out var city));
            return city;
        }

        private static int PaintEverything(CitySimulation city)
        {
            int id = city.CreateDistrict();
            var cells = new System.Collections.Generic.List<int>(city.OccupiedIndices);
            Assert.True(city.TryPaintDistrict(cells, id));
            return id;
        }

        [Theory]
        [InlineData(CityPolicy.TaxIncentive, CityPolicy.Recycling)]
        [InlineData(CityPolicy.Recycling, CityPolicy.TaxIncentive)]
        public void PolicyToggleAppliesToSelectedScopeAndPreservesInheritedDistrictSetting(
            CityPolicy policy, CityPolicy otherPolicy)
        {
            var city = new CitySimulation();
            int district = city.CreateDistrict();
            int otherDistrict = city.CreateDistrict();
            Assert.True(PolicyToggle.TryToggle(city, district, otherPolicy));
            Assert.True(PolicyToggle.TryToggle(city, district, policy));
            Assert.True(city.HasPolicy(district, policy));
            Assert.False(city.HasPolicy(otherDistrict, policy));
            Assert.False(city.HasPolicy(0, policy));
            Assert.True(PolicyToggle.TryToggle(city, 0, policy));
            Assert.True(city.HasPolicy(0, policy));
            Assert.True(PolicyToggle.IsInherited(city, district, policy));
            int version = city.PolicyVersion;
            Assert.False(PolicyToggle.TryToggle(city, district, policy));
            Assert.False(PolicyToggle.TryToggle(city, otherDistrict, policy));
            Assert.Equal(version, city.PolicyVersion);
            Assert.True(city.HasPolicy(district, policy));
            Assert.False(city.HasPolicy(otherDistrict, policy));

            Assert.True(PolicyToggle.TryToggle(city, 0, policy));
            Assert.False(PolicyToggle.IsInherited(city, district, policy));
            Assert.True(PolicyToggle.TryToggle(city, district, policy));
            Assert.False(city.HasPolicy(district, policy));
            Assert.True(city.HasPolicy(district, otherPolicy));
        }

        [Fact]
        public void Recycling_CutsGarbageByAFifth_AndChargesOnce()
        {
            try
            {
                var city = SampleCity();
                int before = city.GarbageProduced;
                Assert.True(before > 500);
                int district = PaintEverything(city);
                Assert.True(city.SetPolicy(district, CityPolicy.Recycling, true));
                int after = city.GarbageProduced;
                Assert.InRange(after, before * 76 / 100, before * 84 / 100);

                city.Tick();
                int fee = city.LastBudget.Policies;
                Assert.InRange(fee, before * CitySimulation.RecyclingFeePer100Units / 100 * 9 / 10,
                    before * CitySimulation.RecyclingFeePer100Units / 100 * 12 / 10); // the city keeps growing during the tick

                // City-wide on top of the district: same coverage, no extra cut, no second fee.
                int covered = city.GarbageProduced;
                Assert.True(city.SetPolicy(0, CityPolicy.Recycling, true));
                Assert.Equal(covered, city.GarbageProduced);
                city.Tick();
                Assert.InRange(city.LastBudget.Policies, fee * 9 / 10, fee * 12 / 10); // not doubled

                Assert.True(city.SetPolicy(0, CityPolicy.Recycling, false));
                int stillCovered = city.GarbageProduced;
                Assert.True(city.DeleteDistrict(district));
                Assert.False(city.HasPolicy(district, CityPolicy.Recycling));
                Assert.InRange(city.GarbageProduced, stillCovered * 118 / 100, stillCovered * 132 / 100);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        [Fact]
        public void TaxIncentive_LowersCommercialAndIndustrialTaxOnly()
        {
            try
            {
                var plain = SampleCity(qualifiedWorkforce: true);
                var incentive = SampleCity(qualifiedWorkforce: true);
                Assert.True(incentive.SetPolicy(0, CityPolicy.TaxIncentive, true));
                plain.Tick();
                incentive.Tick();
                BudgetReport a = plain.LastBudget, b = incentive.LastBudget;
                Assert.Equal(a.ResidentialTax, b.ResidentialTax);
                Assert.True(b.CommercialTax < a.CommercialTax);
                Assert.True(b.IndustrialTax < a.IndustrialTax);
                Assert.True(b.TaxIncentiveLoss > 0);
                Assert.InRange(a.CommercialTax + a.IndustrialTax - b.CommercialTax - b.IndustrialTax,
                    b.TaxIncentiveLoss - 2, b.TaxIncentiveLoss + 2);
                Assert.Equal(0, b.Policies);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }

        [Fact]
        public void Policies_SurviveSave_AndRejectUnknownDistricts()
        {
            try
            {
                var city = SampleCity();
                Assert.False(city.SetPolicy(5, CityPolicy.Recycling, true)); // no such district
                int district = PaintEverything(city);
                Assert.True(city.SetPolicy(district, CityPolicy.TaxIncentive, true));
                Assert.True(city.SetPolicy(0, CityPolicy.Recycling, true));
                int garbage = city.GarbageProduced;

                Assert.True(CitySimulation.TryRestore(city.CreateSnapshot(), out var loaded));
                Assert.True(loaded.HasPolicy(district, CityPolicy.TaxIncentive));
                Assert.True(loaded.HasPolicy(0, CityPolicy.Recycling));
                Assert.False(loaded.HasPolicy(0, CityPolicy.TaxIncentive));
                Assert.Equal(garbage, loaded.GarbageProduced);
            }
            finally { WorldTerrain.Use(MapSpec.Classic); }
        }
    }
}
