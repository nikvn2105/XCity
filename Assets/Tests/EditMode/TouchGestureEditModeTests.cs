using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace XCity.EditModeTests
{
    public sealed class TouchGestureEditModeTests
    {
        [TestCase(-1, -1, 3, TouchPhase.Moved, false, TestName = "RejectedHudPinchCannotStartMapPan")]
        [TestCase(2, 3, 4, TouchPhase.Moved, false, TestName = "UnrelatedSurvivingFingerCannotStartMapPan")]
        [TestCase(2, 3, 3, TouchPhase.Began, false, TestName = "ReusedFingerIdCannotResumePinchAsPan")]
        [TestCase(2, 3, 2, TouchPhase.Stationary, true, TestName = "FirstPinchFingerCanContinuePanning")]
        [TestCase(2, 3, 3, TouchPhase.Moved, true, TestName = "SecondPinchFingerCanContinuePanning")]
        public void OnlyAnExistingFingerFromAnAcceptedPinchCanContinuePanning(
            int pinchFirst, int pinchSecond, int finger, TouchPhase phase, bool expectedPan)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = Type.GetType("XCity.XCityBootstrap, Assembly-CSharp", throwOnError: true);
            var host = new GameObject("Pinch handoff test");
            host.SetActive(false);
            try
            {
                var bootstrap = host.AddComponent(type);
                var waitForRelease = type.GetField("_waitForTouchRelease", instance);
                var activeFinger = type.GetField("_activeFingerId", instance);
                var position = new Vector2(120, 80);
                waitForRelease.SetValue(bootstrap, true);
                type.GetField("_pinchFirstId", instance).SetValue(bootstrap, pinchFirst);
                type.GetField("_pinchSecondId", instance).SetValue(bootstrap, pinchSecond);
                var touch = new Touch { fingerId = finger, phase = phase, position = position };

                type.GetMethod("HandleWorldTouches", instance).Invoke(bootstrap, new object[] { 1, touch, default(Touch), null });

                Assert.That(waitForRelease.GetValue(bootstrap), Is.EqualTo(!expectedPan));
                Assert.That(activeFinger.GetValue(bootstrap), Is.EqualTo(expectedPan ? finger : -1));
                Assert.That(type.GetField("_isDragging", instance).GetValue(bootstrap), Is.EqualTo(expectedPan));
                if (expectedPan)
                    Assert.That(type.GetField("_lastPointerPos", instance).GetValue(bootstrap), Is.EqualTo(position));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
