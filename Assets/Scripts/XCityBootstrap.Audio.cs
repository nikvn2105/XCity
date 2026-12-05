using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] AudioVolumeLabels = {
            UiText.AudioMaster, UiText.AudioEffects, UiText.AudioAmbience, UiText.AudioMusic
        };
        private void BuildAudioSettings(VisualElement page)
        {
            for (int i = 0; i < AudioVolumeLabels.Length; i++)
            {
                var channel = (AudioVolume)i;
                AddSliderRow(page, AudioVolumeLabels[i], 0f, 1f, _audio.Volume(channel), false,
                    value => HudFormat.Percent(Mathf.RoundToInt(value * 100f)), value =>
                    {
                        _audio.SetVolume(channel, value);
                        _audioSettingsDirty = true;
                    });
            }
        }
    }
}
