using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace XCity.EditModeTests
{
    public sealed class AudioVolumeEditModeTests
    {
        private const string Prefix = "xcity.audio.";
        private const string Muted = Prefix + "muted";
        private static readonly string[] Keys = { "master", "traffic", "ambience", "music", "works", "alerts", "interface", "effects" };
        private static readonly float[] Levels = { .91f, .82f, .73f, .64f, .55f, .46f, .37f };
        private static readonly Type Audio = Type.GetType("XCity.XCityAudioSystem, Assembly-CSharp", true);
        private static readonly Type Channel = Type.GetType("XCity.AudioVolume, Assembly-CSharp", true);
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly float?[] _previous = new float?[Keys.Length];
        private int? _muted;

        [SetUp]
        public void SaveProfile()
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Prefix + Keys[i];
                _previous[i] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null;
            }
            _muted = PlayerPrefs.HasKey(Muted) ? PlayerPrefs.GetInt(Muted) : (int?)null;
        }

        [TearDown]
        public void RestoreProfile()
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Prefix + Keys[i];
                if (_previous[i].HasValue) PlayerPrefs.SetFloat(key, _previous[i].Value);
                else PlayerPrefs.DeleteKey(key);
            }
            if (_muted.HasValue) PlayerPrefs.SetInt(Muted, _muted.Value);
            else PlayerPrefs.DeleteKey(Muted);
            PlayerPrefs.Save();
        }

        private static void SeedLegacyProfile()
        {
            foreach (string key in Keys) PlayerPrefs.DeleteKey(Prefix + key);
            PlayerPrefs.SetFloat(Prefix + "effects", 0f);
            PlayerPrefs.SetInt(Muted, 0);
            PlayerPrefs.Save();
        }

        private static void WriteLevels(object audio)
        {
            var set = Audio.GetMethod("SetVolume", Instance);
            for (int i = 0; i < Levels.Length; i++)
                set.Invoke(audio, new object[] { Enum.Parse(Channel, Keys[i], true), Levels[i] });
            PlayerPrefs.Save();
        }

        private static void CheckLevels(object audio, float[] expected)
        {
            var get = Audio.GetMethod("Volume", Instance);
            for (int i = 0; i < expected.Length; i++)
                Assert.That(get.Invoke(audio, new[] { Enum.Parse(Channel, Keys[i], true) }),
                    Is.EqualTo(expected[i]).Within(.00001f), Keys[i]);
            Assert.That(PlayerPrefs.GetFloat(Prefix + "effects", -1f), Is.Zero);
        }

        [Test]
        public void SevenKeysStayIndependentAcrossMuteAndUnmute()
        {
            SeedLegacyProfile();
            var audio = Activator.CreateInstance(Audio, new object[] { null, null, true });
            WriteLevels(audio);
            foreach (int muted in new[] { 1, 0 })
            {
                Audio.GetMethod("ToggleMute").Invoke(audio, null);
                Assert.That(PlayerPrefs.GetInt(Muted, -1), Is.EqualTo(muted));
                Assert.That(Audio.GetProperty("Muted").GetValue(audio), Is.EqualTo(muted == 1));
                CheckLevels(audio, Levels);
                for (int i = 0; i < Levels.Length; i++)
                    Assert.That(PlayerPrefs.GetFloat(Prefix + Keys[i], -1f), Is.EqualTo(Levels[i]).Within(.00001f), Keys[i]);
            }
        }

        private static object Open()
        {
            var audio = Activator.CreateInstance(Audio, new object[] { null, null, true });
            Audio.GetMethod("LoadVolumePreferences", Instance).Invoke(audio, null);
            return audio;
        }

        [Test]
        public void LegacySilentEffectsAndExplicitLevelsSurviveReopening()
        {
            SeedLegacyProfile();
            var first = Open();
            CheckLevels(first, new[] { 1f, 0f, .70f, .45f, 0f, 0f, 0f });
            WriteLevels(first);
            var second = Open();
            CheckLevels(second, Levels);
            Audio.GetMethod("ToggleMute").Invoke(second, null);
            var muted = Open();
            Assert.That(Audio.GetProperty("Muted").GetValue(muted), Is.True);
            CheckLevels(muted, Levels);
            Audio.GetMethod("ToggleMute").Invoke(muted, null);
            var last = Open();
            Assert.That(Audio.GetProperty("Muted").GetValue(last), Is.False);
            CheckLevels(last, Levels);
        }
    }
}
