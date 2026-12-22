using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;

namespace XCity.EditModeTests
{
    public sealed class TreeMeshAllocationTests
    {
        [TestCase("BuildBirch")]
        [TestCase("BuildSpruce")]
        public void WarmCanopyBuildDoesNotAllocate(string method)
        {
            var factory = Type.GetType("XCity.TreeMeshFactory, Assembly-CSharp", true);
            var build = factory.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            var builder = Activator.CreateInstance(build.GetParameters()[0].ParameterType, false, false);
            // Bind the builder once so reflection and argument boxing stay outside the sample.
            var draw = (Action<Vector3, float, uint>)build.CreateDelegate(typeof(Action<Vector3, float, uint>), builder);
            draw(Vector3.zero, 1f, 42u);
            builder.GetType().GetMethod("Clear").Invoke(builder, null);

            Assert.That(() => draw(Vector3.zero, 1f, 42u), NUnit.Framework.Is.Not.AllocatingGCMemory());
        }
    }
}
