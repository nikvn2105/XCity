using System;
using System.Reflection;
using Xunit;

namespace XCity.Tests
{
    // Unity's JsonUtility never yields null: it writes a null array as [] and a null string as "".
    // The System.Text.Json codec used elsewhere keeps nulls, so those tests cannot see this.
    public sealed class UnityJsonSaveTests
    {
        [Fact]
        public void EmptyV2CityLoadsAfterUnityStyleRoundTrip()
        {
            var snapshot = V2.CitySnapshotV2.Capture(V2.RestoredCityV2.Create(MapSpec.Classic));
            LikeJsonUtility(snapshot);
            Assert.Equal(V2.SnapshotLoadResult.Success, V2.CitySnapshotV2.Restore(snapshot, out var restored));
            Assert.Equal(0, restored.Roads.EdgeCount);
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
