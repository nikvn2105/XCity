using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace XCity.Tests
{
    public class FireVfxRenderersTests
    {
        [Test]
        public void FacadeUsesCurrentBuffersWhenShrinkingEvenAfterHiddenFrame()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = Type.GetType("XCity.FireVfxRenderers, Assembly-CSharp", true);
            var batch = Activator.CreateInstance(type, flags, null, new object[] { null, 1, 1, 1, 6 }, null);
            T Field<T>(string name) => (T)type.GetField(name, flags).GetValue(batch);
            var mesh = Field<Mesh>("_facade");
            try
            {
                var renderer = Field<MeshRenderer>("_facadeRenderer");
                var filter = renderer.GetComponent<MeshFilter>();
                var begin = type.GetMethod("BeginFrame", flags);
                var add = type.GetMethod("AddFacade", flags);
                var end = type.GetMethod("EndFrame", flags);
                int frame = 0;
                foreach (int count in new[] { 6, 3, 0, 1, 6, 0, 2 })
                {
                    frame++;
                    begin.Invoke(batch, null);
                    for (int i = 0; i < count; i++)
                    {
                        add.Invoke(batch, new object[] {
                            new Vector3(i, frame, 0), Vector3.right, 1f,
                            new Color(i / 6f, frame / 8f, 0f), (i + frame) % 2 == 0
                        });
                    }
                    end.Invoke(batch, new object[] { Vector3.zero, 0f, 0f });
                    Assert.That(renderer.enabled, Is.EqualTo(count > 0));
                    Assert.That(filter.sharedMesh, Is.SameAs(mesh));
                    LogAssert.NoUnexpectedReceived();
                    if (count == 0) continue;

                    Assert.That(mesh.vertices, Is.EqualTo(Field<Vector3[]>("_vertices").Take(count * 4)));
                    Assert.That(mesh.uv, Is.EqualTo(Field<Vector2[]>("_uvs").Take(count * 4)));
                    Assert.That(mesh.colors32, Is.EqualTo(Field<Color32[]>("_colors").Take(count * 4)));
                    Assert.That(mesh.triangles, Is.EqualTo(Field<int[]>("_indices").Take(count * 6)));
                }
            }
            finally
            {
                Object.DestroyImmediate(Field<GameObject>("_root"));
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(Field<Material>("_fireMaterial"));
                Object.DestroyImmediate(Field<Material>("_smokeMaterial"));
                Object.DestroyImmediate(Field<Material>("_sparkMaterial"));
            }
        }
    }
}
