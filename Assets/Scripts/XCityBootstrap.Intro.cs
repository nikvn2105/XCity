using System.Collections;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

namespace XCity
{
    // The opening plays on app startup. The city keeps orbiting behind the menu once the video ends.
    public partial class XCityBootstrap
    {
        private const float IntroLogoIn = 0.6f;
        private const float IntroHoldUntil = 1.5f;
        private const float IntroRevealUntil = 2.3f;
        private const float IntroMenuUntil = 2.9f;
        private const float MenuStreetPitch = 16f;
        private const float MenuStreetSweep = 5f;
        private const float OpeningPrepareTimeout = 2.5f;
        private const float OpeningMenuFade = 0.38f;
        private const float OpeningDuration = 4f;

        private GameObject _introOverlay;
        private bool _skipIntro;
        private float _openingRenderedTime;
        private float _menuStreetYaw;
        private float _menuStreetTime;
        private RectTransform _menuWindow;
        private CanvasGroup _menuWindowGroup;
        private CanvasGroup _menuLogoGroup;
        private LightingMode _lightingBeforeMenu;
        private float _menuLightingTime;
        private const float MenuLightingDuration = 14f;

        private void BeginMenuLighting()
        {
            _lightingBeforeMenu = _dayNight.Mode;
            _menuLightingTime = 0f;
            if (_previewOutput == null) _dayNight.SetMode(LightingMode.Day);
        }

        private void EndMenuLighting()
        {
            _dayNight.SetMode(_lightingBeforeMenu);
            RefreshUXButtons();
        }

        private void UpdateMenuLighting()
        {
            if (_previewOutput != null || _introOverlay != null) return;
            _menuLightingTime += Time.unscaledDeltaTime;
            if (_menuLightingTime < MenuLightingDuration) return;
            _menuLightingTime -= MenuLightingDuration;
            _dayNight.SetMode(_dayNight.Mode switch
            {
                LightingMode.Day => LightingMode.Sunset,
                LightingMode.Sunset => LightingMode.Night,
                _ => LightingMode.Day
            });
        }

        private void SetMenuFade(float alpha)
        {
            _menuWindowGroup.alpha = alpha;
            _menuLogoGroup.alpha = alpha;
        }

        // Menu and intro share the complete title artwork. The OS icon stays a separate asset.
        private static GameObject CreateTitleArtwork(Transform parent, float height, float fallbackIconSize, int fallbackTextSize)
        {
            var texture = Resources.Load<Texture2D>("XCityTitleArtwork");
            if (texture == null) return CreateLogo(parent, fallbackIconSize, fallbackTextSize);

            var frame = new GameObject("TitleArtwork", typeof(RectTransform));
            frame.transform.SetParent(parent, false);
            var layout = frame.AddComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;

            var graphic = new GameObject("Artwork", typeof(RectTransform));
            graphic.transform.SetParent(frame.transform, false);
            var image = graphic.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            var fit = graphic.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)texture.width / texture.height;
            return frame;
        }

        // The emblem (rounded) beside a bold "XCITY" wordmark.
        private static GameObject CreateLogo(Transform parent, float iconSize, int textSize)
        {
            var row = new GameObject("Logo", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = iconSize * 0.25f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            row.AddComponent<LayoutElement>().minHeight = iconSize;

            var frame = new GameObject("Emblem", typeof(RectTransform));
            frame.transform.SetParent(row.transform, false);
            var size = frame.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = size.minHeight = size.preferredHeight = iconSize;
            var mask = frame.AddComponent<Image>();
            UiTheme.Round(mask, iconSize * 0.22f, outline: false);
            frame.AddComponent<Mask>().showMaskGraphic = false;
            var art = new GameObject("Art", typeof(RectTransform));
            var artRect = (RectTransform)art.transform;
            artRect.SetParent(frame.transform, false);
            artRect.anchorMin = Vector2.zero;
            artRect.anchorMax = Vector2.one;
            artRect.offsetMin = artRect.offsetMax = Vector2.zero;
            var image = art.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("XCityLogo");
            image.raycastTarget = false;

            var word = new GameObject("Wordmark", typeof(RectTransform));
            word.transform.SetParent(row.transform, false);
            var text = word.AddComponent<Text>();
            text.font = UiTheme.Font;
            text.fontSize = textSize;
            text.fontStyle = FontStyle.Bold;
            text.color = UiTheme.Text;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = UiText.Wordmark;
            return row;
        }

        // Frame the city from a street with a clear view between its buildings.
        private void FrameMenuCamera()
        {
            _cameraHeightOffset = 0f;
            long sumX = 0, sumZ = 0;
            int count = 0;
            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / GridSize;
                int z = index % GridSize;
                CityCell cell = _city.GetCell(x, z);
                if (cell.Level == 0 || cell.Type == CellType.Road) continue;
                sumX += x;
                sumZ += z;
                count++;
            }
            _camTarget = count == 0
                ? new Vector3((WorldTerrain.Start.X + 0.5f) * CellSize, 0f, (WorldTerrain.Start.Z + 0.5f) * CellSize)
                : new Vector3((sumX / (float)count + 0.5f) * CellSize, 0f, (sumZ / (float)count + 0.5f) * CellSize);
            _camDistance = Mathf.Clamp(Mathf.Sqrt(count) * CellSize * .54f, 36f, 84f);
            _menuStreetYaw = 45f;
            _menuStreetTime = 0f;
            AlignMenuCameraWithStreet();
            _camTarget.y = WorldTerrain.SurfaceY(_camTarget.x, _camTarget.z, CellSize) + CellSize * .65f;
            _camPitch = MenuStreetPitch;
            _camYaw = _menuStreetYaw;
            UpdateCameraTransform();
        }

        private void AlignMenuCameraWithStreet()
        {
            int centerX = Mathf.FloorToInt(_camTarget.x / CellSize);
            int centerZ = Mathf.FloorToInt(_camTarget.z / CellSize);
            int bestScore = int.MinValue;
            int bestX = centerX, bestZ = centerZ, approach = 0;
            const int radius = 6;
            for (int x = Mathf.Max(0, centerX - radius); x <= Mathf.Min(GridSize - 1, centerX + radius); x++)
            for (int z = Mathf.Max(0, centerZ - radius); z <= Mathf.Min(GridSize - 1, centerZ + radius); z++)
            {
                if (!IsMenuStreet(x, z)) continue;
                ScoreDirection(x, z, 0, 1, 0f);
                ScoreDirection(x, z, 1, 0, 90f);
                ScoreDirection(x, z, 0, -1, 180f);
                ScoreDirection(x, z, -1, 0, 270f);
            }
            if (approach == 0) return;

            _camTarget.x = (bestX + .5f) * CellSize;
            _camTarget.z = (bestZ + .5f) * CellSize;
            _camDistance = Mathf.Min(_camDistance, approach * CellSize);

            void ScoreDirection(int x, int z, int dx, int dz, float yaw)
            {
                int behind = StreetLength(x, z, -dx, -dz);
                if (behind < 6) return;
                int ahead = StreetLength(x, z, dx, dz);
                if (ahead < 3) return;
                int score = behind + 2 * ahead - Mathf.Abs(x - centerX) - Mathf.Abs(z - centerZ);
                if (score <= bestScore) return;
                bestScore = score;
                bestX = x;
                bestZ = z;
                approach = behind;
                _menuStreetYaw = yaw;
            }
        }

        private int StreetLength(int x, int z, int dx, int dz)
        {
            int length = 0;
            while (length < 12 && IsMenuStreet(x + (length + 1) * dx, z + (length + 1) * dz)) length++;
            return length;
        }

        private bool IsMenuStreet(int x, int z)
        {
            if (!CitySimulation.IsInBounds(x, z)) return false;
            CityCell cell = _city.GetCell(x, z);
            return cell.Type == CellType.Road && !cell.IsBridge && cell.RoadType != RoadType.Highway;
        }

        private void OrbitMenuCamera()
        {
            UpdateMenuLighting();
            _menuStreetTime += Time.unscaledDeltaTime;
            _camYaw = _menuStreetYaw + MenuStreetSweep * Mathf.Sin(_menuStreetTime * .32f);
            UpdateCameraTransform();
        }

        private void PlayIntro()
        {
            _skipIntro = false;
            _openingRenderedTime = -1;
            _menuControls.interactable = false;
            SetMenuFade(0f);
            _introOverlay = CreatePanel(_safeAreaRoot.parent, "Intro", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Color.black);
            _introOverlay.AddComponent<Button>().onClick.AddListener(() => _skipIntro = true);
            bool linux = Application.platform is RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxEditor;
            string path = Path.Combine(Application.streamingAssetsPath, linux ? "XCityOpeningFrames.zip" : "XCityOpening.mp4");
#if UNITY_EDITOR_LINUX
            path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "BuildSupport", "XCityOpeningFrames.zip"));
#endif
            if (Application.platform == RuntimePlatform.Android || File.Exists(path))
            {
                StartCoroutine(linux ? PlayOpeningFrames(path) : PlayOpeningClip(path));
                return;
            }

            var logoGroup = new GameObject("IntroLogo", typeof(RectTransform), typeof(CanvasGroup));
            var logoRect = (RectTransform)logoGroup.transform;
            logoRect.SetParent(_introOverlay.transform, false);
            logoRect.anchorMin = logoRect.anchorMax = new Vector2(0.5f, 0.5f);
            bool hasArtwork = Resources.Load<Texture2D>("XCityTitleArtwork") != null;
            float height = hasArtwork ? 420f : 160f;
            logoRect.sizeDelta = new Vector2(600f, height);
            var logoRow = (RectTransform)CreateTitleArtwork(logoRect, height, 140f, 84).transform;
            logoRow.anchorMin = Vector2.zero;
            logoRow.anchorMax = Vector2.one;
            logoRow.offsetMin = logoRow.offsetMax = Vector2.zero;
            StartCoroutine(IntroRoutine(_introOverlay.GetComponent<Image>(), logoGroup.GetComponent<CanvasGroup>(), logoRect));
        }

        private RawImage CreateOpeningSurface()
        {
            var frame = new GameObject("OpeningVideo", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            frame.transform.SetParent(_introOverlay.transform, false);
            var fit = frame.GetComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var image = frame.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private IEnumerator PlayOpeningClip(string path)
        {
            Vector2 windowHome = _menuWindow.anchoredPosition;
            var overlay = _introOverlay.AddComponent<CanvasGroup>();
            RawImage image = CreateOpeningSurface();
            var player = image.gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.renderMode = VideoRenderMode.APIOnly;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.source = VideoSource.Url;
            bool failed = false;
            bool ended = false;
            player.errorReceived += (_, message) =>
            {
                failed = true;
                Debug.LogWarning($"Opening video could not be played. {message}");
            };
            player.loopPointReached += _ => ended = true;

            // Let the first frame initialize the graphics device before opening the decoder.
            yield return null;
            // Android packages StreamingAssets inside the APK. Give its native decoder a local file.
            string cachePath = null;
            if (!_skipIntro && Application.platform == RuntimePlatform.Android)
            {
                cachePath = Path.Combine(Application.temporaryCachePath, "XCityOpeningPlayback.mp4");
                using var request = new UnityWebRequest(path, UnityWebRequest.kHttpVerbGET);
                request.downloadHandler = new DownloadHandlerFile(cachePath) { removeFileOnAbort = true };
                request.timeout = 3;
                UnityWebRequestAsyncOperation copy = request.SendWebRequest();
                while (!_skipIntro && !copy.isDone) yield return null;
                if (_skipIntro) request.Abort();
                else if (request.result == UnityWebRequest.Result.Success) path = cachePath;
                else
                {
                    Debug.LogWarning($"Opening video could not be copied. {request.error}");
                    failed = true;
                }
            }
            if (!_skipIntro && !failed)
            {
                player.url = path;
                player.Prepare();
            }
            float deadline = Time.realtimeSinceStartup + OpeningPrepareTimeout;
            while (!_skipIntro && !failed && !player.isPrepared && Time.realtimeSinceStartup < deadline)
                yield return null;

            if (!_skipIntro && !failed && player.isPrepared)
            {
                player.Play();
                deadline = Time.realtimeSinceStartup + OpeningPrepareTimeout;
                while (!_skipIntro && !failed && player.frame < 0 && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (!_skipIntro && !failed && player.frame >= 0 && player.texture != null)
                {
                    image.texture = player.texture;
                    image.enabled = true;
                    deadline = Time.realtimeSinceStartup + OpeningDuration + 0.75f;
                    while (!_skipIntro && !failed && !ended && Time.realtimeSinceStartup < deadline)
                    {
                        _openingRenderedTime = (float)player.time;
                        yield return null;
                    }
                }
            }

            yield return RevealOpeningMenu(overlay);
            player.Stop();
            FinishIntro(windowHome);
        }

        private IEnumerator PlayOpeningFrames(string path)
        {
            const int framesPerSecond = 24;
            Vector2 windowHome = _menuWindow.anchoredPosition;
            var overlay = _introOverlay.AddComponent<CanvasGroup>();
            RawImage image = CreateOpeningSurface();
            yield return null;

            Texture2D texture = null;
            // The screenshot runner can render below 10 FPS. Sample each twelfth of a second there.
            bool captureFrames = OpeningPreview;
            int captureTick = 0;
            using (ZipArchive archive = _skipIntro ? null : OpenOpeningFrames(path))
            {
                if (archive != null)
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    image.texture = texture;
                    float start = Time.realtimeSinceStartup;
                    int shown = -1;
                    while (!_skipIntro)
                    {
                        float elapsed = captureFrames ? captureTick++ / 12f : Time.realtimeSinceStartup - start;
                        if (elapsed >= OpeningDuration) break;
                        int index = (int)(elapsed * framesPerSecond);
                        if (index != shown)
                        {
                            if (!ReadOpeningFrame(archive, index, texture)) break;
                            shown = index;
                            image.enabled = true;
                            _openingRenderedTime = index / (float)framesPerSecond;
                        }
                        yield return null;
                    }
                }
            }
            yield return RevealOpeningMenu(overlay);
            if (texture != null) Destroy(texture);
            FinishIntro(windowHome);
        }

        private static ZipArchive OpenOpeningFrames(string path)
        {
            try { return ZipFile.OpenRead(path); }
            catch (System.Exception failure) when (failure is IOException or InvalidDataException or System.UnauthorizedAccessException)
            {
                Debug.LogWarning($"Opening frames could not be read. {failure.Message}");
                return null;
            }
        }

        private static bool ReadOpeningFrame(ZipArchive archive, int index, Texture2D texture)
        {
            ZipArchiveEntry entry = archive.GetEntry($"frame{index:D3}.jpg");
            if (entry == null) return false;
            try
            {
                using Stream stream = entry.Open();
                using var bytes = new MemoryStream((int)entry.Length);
                stream.CopyTo(bytes);
                return texture.LoadImage(bytes.ToArray());
            }
            catch (System.Exception failure) when (failure is IOException or InvalidDataException)
            {
                Debug.LogWarning($"Opening frame {index} could not be read. {failure.Message}");
                return false;
            }
        }

        private IEnumerator RevealOpeningMenu(CanvasGroup overlay)
        {
            float revealStart = Time.realtimeSinceStartup;
            while (!_skipIntro && Time.realtimeSinceStartup - revealStart < OpeningMenuFade)
            {
                float reveal = Smooth(0f, OpeningMenuFade, Time.realtimeSinceStartup - revealStart);
                overlay.alpha = 1f - reveal;
                SetMenuFade(reveal);
                yield return null;
            }
        }

        private IEnumerator IntroRoutine(Image black, CanvasGroup logo, RectTransform logoRect)
        {
            float start = Time.unscaledTime;
            Vector2 windowHome = _menuWindow.anchoredPosition;
            while (true)
            {
                float t = _skipIntro ? IntroMenuUntil : Time.unscaledTime - start;
                float reveal = Smooth(IntroHoldUntil, IntroRevealUntil, t);
                logo.alpha = Smooth(0f, IntroLogoIn, t) * (1f - reveal);
                logoRect.localScale = Vector3.one * (1f + 0.12f * reveal);
                black.color = new Color(0f, 0f, 0f, 1f - reveal);
                float menu = Smooth(IntroRevealUntil - 0.3f, IntroMenuUntil, t);
                SetMenuFade(menu);
                _menuWindow.anchoredPosition = windowHome + new Vector2(-60f * (1f - menu), 0f);
                if (t >= IntroMenuUntil) break;
                yield return null;
            }
            FinishIntro(windowHome);
        }

        private void FinishIntro(Vector2 windowHome)
        {
            _menuWindow.anchoredPosition = windowHome;
            SetMenuFade(1f);
            _menuControls.interactable = true;
            Destroy(_introOverlay);
            _introOverlay = null;
        }

        private static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
    }
}
