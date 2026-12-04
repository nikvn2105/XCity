using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] AudioVolumeLabels = {
            UiText.AudioMaster, UiText.AudioEffects, UiText.AudioAmbience, UiText.AudioMusic
        };
        private void BuildAudioSettings(Transform parent)
        {
            for (int i = 0; i < AudioVolumeLabels.Length; i++)
            {
                var channel = (AudioVolume)i;
                var row = BuildRect(parent, "Volume" + i, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                CreateUiLabeledSlider(row, AudioVolumeLabels[i], 0f, 1f, _audio.Volume(channel),
                    value =>
                    {
                        _audio.SetVolume(channel, value);
                        _audioSettingsDirty = true;
                    });
            }
        }
    }
}
