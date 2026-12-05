#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureOpeningPreview()
        {
            // Xvfb can leave the window unfocused; this capture needs frames across several seconds.
            Application.runInBackground = true;
            QuitOnPreviewException();
            QualitySettings.vSyncCount = 0;
            _simSpeed = 0f;
            yield return null;
            ShowMainMenu(intro: true);
            Debug.Log("XCITY_OPENING_PREVIEW started");
            bool city = false, title = false;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (_introOverlay != null && Time.realtimeSinceStartup < deadline)
            {
                if (!title && _openingRenderedTime >= .52 && _openingRenderedTime < 1.30)
                {
                    yield return SaveOpeningFrame("title");
                    title = true;
                }
                if (!city && _openingRenderedTime >= 1.65)
                {
                    yield return SaveOpeningFrame("city");
                    city = true;
                }
                yield return null;
            }

            if (!city || !title || !OpeningMenuReady())
            {
                Debug.LogError($"Opening playback failed. City={city}, title={title}, menu={OpeningMenuReady()}.");
                Application.Quit(1);
                yield break;
            }
            CheckMenuLayout(_ui.Top, _ui.TopSafe.worldBound);
            yield return SaveOpeningFrame("menu");

            ShowMainMenu(intro: true);
            _introOverlay.GetComponent<Button>().onClick.Invoke();
            deadline = Time.realtimeSinceStartup + 2f;
            while (_introOverlay != null && Time.realtimeSinceStartup < deadline) yield return null;
            if (!OpeningMenuReady())
            {
                Debug.LogError("Skipping the opening did not restore the menu.");
                Application.Quit(1);
                yield break;
            }
            Debug.Log("XCITY_OPENING_PREVIEW playback=complete skip=complete");
            Application.Quit();
        }

        private bool OpeningMenuReady() => _introOverlay == null && MainMenuOpen &&
            Mathf.Approximately(_menuWindow.style.opacity.value, 1f) && Mathf.Approximately(_menuLogo.style.opacity.value, 1f);

        private IEnumerator SaveOpeningFrame(string name)
        {
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame($"opening-{name}.png");
        }
    }
}
#endif
