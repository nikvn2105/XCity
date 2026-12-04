using System;
using System.Reflection;
using Xunit;

namespace XCity.Tests
{
    // Unity's JsonUtility never yields null: it writes a null array as [] and a null string as "".
    // The System.Text.Json codec used elsewhere keeps nulls, so those tests cannot see this.
    [Collection("WorldMap")]
    public sealed class UnityJsonSaveTests
    {
        [Fact]
        public void FreshCityWithRoad_LoadsAfterUnityStyleRoundTrip()
        {
            var (x, z) = NetworkTests.FindLand(196, 4, 12);
            var city = new CitySimulation();
            for (int dz = 0; dz < 8; dz++) Assert.True(city.TrySetCell(x, z + dz, CellType.Road));

            var snapshot = city.CreateSnapshot();
            LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(CellType.Road, restored.GetCell(x, z + 3).Type);
        }

        [Fact]
        public void EmptyCity_LoadsAfterUnityStyleRoundTrip()
        {
            var snapshot = new CitySimulation().CreateSnapshot();
            LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out _));
        }

        [Fact]
        public void CityWithRouteDistrictAndPolicy_LoadsAfterUnityStyleRoundTrip()
        {
            var (x, z) = NetworkTests.FindLand(196, 4, 12);
            var city = new CitySimulation();
            for (int dz = 0; dz < 12; dz++) Assert.True(city.TrySetCell(x + 1, z + dz, CellType.Road));
            Assert.True(city.TrySetCell(x, z + 1, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TrySetCell(x, z + 10, CellType.CivicService, BuildingModel.BusStop));
            Assert.True(city.TryCreateBusRoute(new[] { CitySimulation.CellIndex(x, z + 10), CitySimulation.CellIndex(x, z + 1) }));
            int district = city.CreateDistrict();
            Assert.True(city.TryPaintDistrict(new[] { CitySimulation.CellIndex(x, z + 4) }, district));
            Assert.True(city.SetPolicy(district, CityPolicy.Recycling, true));

            var snapshot = city.CreateSnapshot();
            LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Single(restored.BusRoutes);
        }

        [Fact]
        public void BundledSampleCity_LoadsAfterUnityStyleRoundTrip()
        {
            string json = System.IO.File.ReadAllText(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../Assets/Resources/XCityDemoCityLegacy.json"));
            var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
            var snapshot = System.Text.Json.JsonSerializer.Deserialize<CitySnapshot>(json, options);
            LikeJsonUtility(snapshot);
            MapSpec previous = WorldTerrain.Current;
            try { Assert.True(CitySimulation.TryRestore(snapshot, out _)); }
            finally { WorldTerrain.Use(previous); }
        }

        internal static void LikeJsonUtility(object value)
        {
            if (value == null) return;
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                Type type = field.FieldType;
                object current = field.GetValue(value);
                if (type == typeof(string) && current == null) field.SetValue(value, "");
                else if (type.IsArray)
                {
                    if (current == null) field.SetValue(value, Array.CreateInstance(type.GetElementType(), 0));
                    else if (!type.GetElementType().IsPrimitive)
                        for (int i = 0; i < ((Array)current).Length; i++)
                        {
                            object item = ((Array)current).GetValue(i);
                            LikeJsonUtility(item);
                            ((Array)current).SetValue(item, i); // structs are copied out and back
                        }
                }
            }
        }
    }
}
