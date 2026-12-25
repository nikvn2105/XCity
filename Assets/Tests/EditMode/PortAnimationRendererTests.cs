using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace XCity.Tests
{
    public class PortAnimationRendererTests
    {
        [Test]
        public void ShrinkingPortBatchReplacesAllVertexChannels()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = Type.GetType("XCity.V2.PortAnimationRendererV2, Assembly-CSharp", true);
            var batch = Activator.CreateInstance(type, flags, null, new object[4], null);
            T Field<T>(string name) => (T)type.GetField(name, flags).GetValue(batch);
            var mesh = Field<Mesh>("_mesh");
            var cityBounds = (Bounds)type.GetField("CityBounds", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var bounds = new List<Bounds>();
            try
            {
                var upload = type.GetMethod("UploadMesh", flags);
                foreach (int count in new[] { 6, 3, 0, 6 })
                {
                    void Fill<T>(string name, Func<int, T> value)
                    {
                        var list = Field<List<T>>(name);
                        list.Clear();
                        for (int i = 0; i < count; i++) list.Add(value(i));
                    }
                    Fill("_vertices", i => new Vector3(i, count, 0));
                    Fill("_normals", i => Vector3.up);
                    Fill("_colors", i => new Color32((byte)count, 0, 0, 255));
                    Fill("_triangles", i => i);
                    upload.Invoke(batch, null);
                    bounds.Add(mesh.bounds);
                    Assert.That(mesh.vertices, Is.EqualTo(Field<List<Vector3>>("_vertices")));
                    Assert.That(mesh.normals, Is.EqualTo(Field<List<Vector3>>("_normals")));
                    Assert.That(mesh.colors32, Is.EqualTo(Field<List<Color32>>("_colors")));
                    Assert.That(mesh.triangles, Is.EqualTo(Field<List<int>>("_triangles")));
                }
                Assert.That(bounds, Is.All.EqualTo(cityBounds), "Port bounds after 6, 3, 0 and 6 vertices");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(Field<GameObject>("_root"));
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
