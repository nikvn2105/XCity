#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureBuildBarPreview()
        {
            Application.runInBackground = true;
            _simSpeed = 0f;
            yield return null;
            var traffic = _buildGroups[0];
            traffic.Button.onClick.Invoke();
            var rail = traffic.Categories[2];
            OpenBuildPicker(rail);
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("build-bar.png");
                if (_openBuildCategory != rail || !rail.Cards[1].Picture.enabled)
                    throw new InvalidOperationException("The rail station card has no artwork.");
                OpenBuildPicker(_buildGroups[1].Categories[0]);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("build-cards-zone.png");
                OpenBuildPicker(_buildGroups[2].Categories[0]);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                WriteUiKitPreviewFrame("build-cards-power.png");
                if (!_openBuildCategory.Cards[0].Picture.enabled)
                    throw new InvalidOperationException("The power building card has no artwork.");
                CloseBuildPicker();
                Debug.Log("XCITY_BUILD_BAR v2 cards=pass");
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }
    }
}
#endif
