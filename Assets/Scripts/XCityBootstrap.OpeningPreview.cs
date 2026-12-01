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
            QualitySettings.vSyncCount = 0;
            _simSpeed = 0f;
            _save = new CitySave(Path.Combine(_previewOutput, "opening-preview-save"), JsonUtility.ToJson,
                JsonUtility.FromJson, tick => (int)GameClock.DayAt(tick), message => Debug.LogWarning(message),
                deferTraffic: true);
            yield return null;
            ShowMainMenu(intro: true);
            Debug.Log("XCITY_OPENING_PREVIEW started");
            bool city = false, title = false;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (_introOverlay != null && Time.realtimeSinceStartup < deadline)
            {
                if (!city && _openingRenderedTime >= .55 && _openingRenderedTime < 1.5)
                {
                    yield return SaveOpeningFrame("city");
                    city = true;
                }
                if (!title && _openingRenderedTime >= 3.2)
                {
                    yield return SaveOpeningFrame("title");
                    title = true;
                }
                yield return null;
            }

            if (!city || !title || !OpeningMenuReady())
            {
                Debug.LogError($"Opening playback failed. City={city}, title={title}, menu={OpeningMenuReady()}.");
                Application.Quit(1);
                yield break;
            }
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

        private bool OpeningMenuReady() => _introOverlay == null && _mainMenu.activeSelf &&
            _menuControls.interactable && Mathf.Approximately(_menuWindowGroup.alpha, 1f);

        private IEnumerator SaveOpeningFrame(string name)
        {
            yield return new WaitForEndOfFrame();
            Texture2D screenshot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_previewOutput, $"opening-{name}.png"), screenshot.EncodeToPNG());
            Destroy(screenshot);
        }
    }
}
#endif
