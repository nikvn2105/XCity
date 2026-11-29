using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    internal sealed class UiAudio : MonoBehaviour
    {
        internal XCityAudioSystem System;

        internal static void Wire(Button button)
        {
            var audio = button.GetComponentInParent<UiAudio>();
            if (audio != null) button.onClick.AddListener(audio.Click);
        }

        private void Click() => System?.PlayClick();
    }
}
