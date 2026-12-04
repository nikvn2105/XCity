using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace XCity
{
    public enum BuildTool
    {
        Pan,
        Road,
        Residential,
        Commercial,
        Industrial,
        Bulldoze,
        PowerPlant,
        School,
        CivicService,
        Bridge,
        RaiseTerrain,
        LowerTerrain,
        LevelTerrain,
        SlopeTerrain,
        SoftenTerrain,
        BusRoute,
        TrafficLight,
        RoadEdit,
        District,
        MetroRoute,
        Rail,
        RailPassengerRoute,
        RailFreightRoute,
        DoubleRail,
        CustomPark,
        CustomPlaza,
        Sidewalk,
        FerryRoute,
        Overpass,
        AvenueOverpass,
        RailFreightStation,
        RailYard,
        PortYard,
        Diamond,
        ExitRamp,
        EntranceRamp,
        FreeExitRamp,
        FreeEntranceRamp,
        UnifiedRamp,
        SchoolExtensionV2, FarmExtensionV2, TrainPurchaseV2
    }

    public partial class XCityBootstrap : MonoBehaviour
    {
        private const int GridSize = CitySimulation.GridSize;
        private const float CellSize = CitySimulation.MetersPerCell;
        private const float TickInterval = GameClock.TickSeconds;
#if !XCITY_CAPTURE_PREVIEW
        private static string _previewOutput => null;
        private static bool OpeningPreview => false;
#endif

        private bool _cityDirty;
        private float _nextAutosave;
        private CityChunkRenderer _cityRenderer;
        private BuildingChunkRenderer _buildingRenderer;
        private ChunkRenderScheduler _chunkScheduler;
        private ConstructionSystem _construction;
        private IndustrialSmokeSystem _industrialSmoke;
        private VehicleSystem _vehicles;
        private HelicopterSystem _helicopters;
        private WatercraftSystem _watercraft;
        private CitizenSystem _citizens;
        private DayNightSystem _dayNight;
        private Material _skyMat;
        private Light _sunLight;
        private BuildTool _activeTool = BuildTool.Pan;
        private Camera _cam;
        private Vector3 _camTarget;
        private float _camDistance = 42f;
        private float _camPitch = 48f;
        private float _camYaw = 45f;

        private SimulationTickTimer _simulationTimer;

        private Text _hudStatusText;
        private Button _undoButton;
        private BuildingModel _activeBuildingModel;

        private Material _roadMat;
        private Material _waterMat;
        private Material _vertexColorMat;
        private Material _buildingMaterial;

        private Vector2 _gestureStart;
        private bool _panMoved;
        private Vector2Int? _inspectedCell;
        private Vector2 _lastPointerPos;
        private bool _isDragging;
        private bool _waitForTouchRelease;
        private int _activeFingerId = -1;
        private int _pinchFirstId = -1;
        private int _pinchSecondId = -1;
        private RectTransform _safeAreaRoot;
        private Rect _lastSafeArea;
        private Vector2Int _lastScreenSize;
        private GraphicRaycaster _hudRaycaster;
        private PointerEventData _hudPointer;
        private readonly List<RaycastResult> _hudHits = new List<RaycastResult>();
        private const float ShoreWarningDuration = 3f;
        private float _shoreWarningUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
#if XCITY_CAPTURE_PREVIEW
            if (V2.RoadRibbonPreviewV2.TryStart()) return;
#endif
            if (FindObjectOfType<XCityBootstrap>() != null) return;
            var host = new GameObject("XCityBootstrap");
            DontDestroyOnLoad(host);
            host.AddComponent<XCityBootstrap>();
        }

        private void Awake()
        {
#if XCITY_CAPTURE_PREVIEW
            _previewOutput = GetPreviewOutputArg();
#endif
            _nextAutosave = Time.unscaledTime + 15f;
            CreateMaterials();
            SetupEnvironment();
            LoadDisplaySettings();
            SetupCamera();
            _weather = new WeatherSystem(_cam.transform, transform);
            SyncWeatherAndClock();
            SetupHUD();
            RestoreFpsCounter();
            if (_previewOutput == null)
            {
                ShowMainMenu(intro: true);
            }
#if XCITY_CAPTURE_PREVIEW
            if (_previewOutput != null) StartCoroutine(CapturePreviewShots());
#endif
            else if (CrashLog.TakeStartupNotice()) ShowCrashLogToast(UiText.CrashLogPreviousSession, UiTheme.Warning);
        }

        private void CreateMaterials()
        {
            Shader worldShader = Resources.Load<Shader>("XCityWorld");
            Shader waterShader = Resources.Load<Shader>("XCityWater");
            _waterMat = MakeMat(waterShader != null ? waterShader : worldShader, new Color(0.14f, 0.34f, 0.48f));
            _roadMat = MakeMat(worldShader, new Color(0.18f, 0.20f, 0.23f));
        }

        private static Material MakeMat(Shader shader, Color color)
        {
            var m = new Material(shader);
            m.color = color;
            return m;
        }

        private void SetupEnvironment()
        {
            var lightObj = new GameObject("SunLight");
            _sunLight = lightObj.AddComponent<Light>();
            _sunLight.type = LightType.Directional;
            _sunLight.intensity = 0.96f;
            _sunLight.color = new Color(1f, 0.96f, 0.88f);
            _sunLight.shadows = LightShadows.Soft;
            _sunLight.shadowStrength = 0.64f;
            lightObj.transform.SetParent(transform);
            lightObj.transform.rotation = Quaternion.Euler(56f, -34f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.65f, 0.73f, 0.81f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.55f, 0.50f);
            RenderSettings.ambientGroundColor = new Color(0.31f, 0.34f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.69f, 0.82f, 0.86f);
            UpdateAtmosphereRanges();

            Shader vc = Resources.Load<Shader>("XCityVertexColor");
            if (vc == null)
            {
                Debug.LogError("Could not load XCityVertexColor shader; falling back to XCityWorld.");
                vc = Resources.Load<Shader>("XCityWorld");
            }
            _vertexColorMat = new Material(vc);
            _buildingMaterial = new Material(vc);
            _buildingMaterial.EnableKeyword("XCITY_ARCHITECTURE");
            var city = ReadMenuWorldV2();
            _worldV2 = new V2.CityWorldV2(city, transform, _vertexColorMat, _waterMat);
            _simSpeed = Mathf.Clamp(city.Clock.Speed, 0, 3);
            _audio = new XCityAudioSystem(transform, _previewOutput != null);
            CrashLog.SetMap(city.Map);
        }

        private void SetupCamera()
        {
            var camObj = new GameObject("MainCamera");
            camObj.tag = "MainCamera";
            _cam = camObj.AddComponent<Camera>();
            Shader skyShader = Resources.Load<Shader>("XCitySky");
            if (skyShader != null)
            {
                _skyMat = new Material(skyShader) { hideFlags = HideFlags.DontSave };
                RenderSettings.skybox = _skyMat;
                _cam.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                _cam.clearFlags = CameraClearFlags.SolidColor;
            }
            _cam.backgroundColor = RenderSettings.fogColor;
            _cam.nearClipPlane = 0.5f;
            _cam.farClipPlane = 320f;
            camObj.AddComponent<AudioListener>();

            var terrain = _worldV2.City.Terrain;
            var start = terrain.StartPosition;
            _camTarget = new Vector3(start.X, terrain.SampleHeight(start.X, start.Z), start.Z);
            _dayNight = new DayNightSystem(_sunLight, _cam, _waterMat);
            UpdateCameraTransform();
        }

        private const float CameraGroundClearance = 1.8f;

        private void UpdateCameraTransform()
        {
            if (_driverView) return;
            float orbitPitch = Mathf.Max(_camPitch, OrbitFloorPitch);
            Quaternion rot = Quaternion.Euler(orbitPitch, _camYaw, 0f);
            Vector3 pos = _camTarget + rot * new Vector3(0f, 0f, -_camDistance);
            bool following = _followKind != FollowKind.None;
            float floorY = CameraFloorMinY(pos);
            float sightlineY = RequiredCameraMinY(pos, floorY);
            pos.y = Mathf.Max(pos.y, sightlineY);
            _appliedCameraHeight = Mathf.Max(_cameraHeightOffset, (following ? sightlineY : floorY) - pos.y);
            pos.y += _appliedCameraHeight;
            _cam.transform.position = pos;
            // The elevated camera keeps aiming at the followed vehicle.
            _cam.transform.LookAt(following ? _camTarget : _camTarget + Vector3.up * _appliedCameraHeight);
            if (_camPitch < orbitPitch) _cam.transform.Rotate(_camPitch - orbitPitch, 0f, 0f, Space.Self); // head tilts up
            UpdateAtmosphereRanges();
        }

        private float CameraFloorMinY(Vector3 pos)
        {
            float floor = SampleCameraFloorY(pos.x, pos.z);
            const float probe = 1.2f;
            floor = Mathf.Max(floor, SampleCameraFloorY(pos.x + probe, pos.z));
            floor = Mathf.Max(floor, SampleCameraFloorY(pos.x - probe, pos.z));
            floor = Mathf.Max(floor, SampleCameraFloorY(pos.x, pos.z + probe));
            floor = Mathf.Max(floor, SampleCameraFloorY(pos.x, pos.z - probe));
            return floor + CameraGroundClearance;
        }

        private float RequiredCameraMinY(Vector3 pos, float minY)
        {
            // Keep the sightline between camera and target above intermediate hilltops too.
            for (int i = 1; i <= 2; i++)
            {
                float t = i == 1 ? 0.60f : 0.82f;
                Vector3 sample = Vector3.Lerp(_camTarget, pos, t);
                float ridge = SampleCameraFloorY(sample.x, sample.z) + 1.0f;
                if (ridge > sample.y)
                {
                    float lift = (ridge - sample.y) / t;
                    minY = Mathf.Max(minY, pos.y + lift);
                }
            }
            return minY;
        }

        private float SampleCameraFloorY(float worldX, float worldZ)
        {
            float maxBound = GridSize * CellSize;
            if (worldX < 0f || worldZ < 0f || worldX >= maxBound || worldZ >= maxBound)
                return BridgeProfile.WaterSurface;
            if (_worldV2 != null) return Mathf.Max(0, _worldV2.City.Terrain.SampleHeight(worldX, worldZ));
            return Mathf.Max(BridgeProfile.WaterSurface, WorldTerrain.SurfaceY(worldX, worldZ, CellSize));
        }

        private const float HudReferenceWidth = 1280f;

        private void SetupHUD()
        {
            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var canvasObj = new GameObject("HUDCanvas");
            canvasObj.AddComponent<UiAudio>().System = _audio;
            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(HudReferenceWidth, 720);
            _hudRaycaster = canvasObj.AddComponent<GraphicRaycaster>();
            _hudPointer = new PointerEventData(EventSystem.current);
            _safeAreaRoot = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
            _safeAreaRoot.SetParent(canvas.transform, false);
            UpdateSafeArea();

            Font font = UiTheme.Font;

            var topBar = new GameObject("TopBar", typeof(RectTransform)).GetComponent<RectTransform>();
            topBar.SetParent(_safeAreaRoot, false);
            topBar.anchorMin = new Vector2(0, 1);
            topBar.anchorMax = Vector2.one;
            topBar.offsetMin = new Vector2(16, -12 - TopBarHeight);
            topBar.offsetMax = new Vector2(-16, -12);
            SetupTopBar(topBar, font);
            // Build and map in a corner, so every screenshot says what it runs.
            var buildInfo = CreateLabel(_safeAreaRoot, font, 13, UiTheme.TextMuted, TextAnchor.LowerRight);
            var infoRect = buildInfo.rectTransform;
            infoRect.anchorMin = infoRect.anchorMax = infoRect.pivot = new Vector2(1f, 0f);
            infoRect.anchoredPosition = new Vector2(-8f, 4f);
            var build = Resources.Load<TextAsset>("XCityBuild");
            var map = _worldV2?.City.Map ?? WorldTerrain.Current;
            buildInfo.text = $"{(build != null ? build.text.Trim() : "dev")} · " +
                $"{UiText.MapStyleName((int)map.Style)} #{map.Seed}";
            // A small pill under the top bar. While a fire burns, tapping it flies the camera there.
            var hintPill = CreatePanel(_safeAreaRoot, "HintPill", new Vector2(0.32f, 1), new Vector2(0.68f, 1),
                new Vector2(0, -110), new Vector2(0, -78), UiTheme.HudSurface);
            UiTheme.Round(hintPill.GetComponent<Image>(), UiTheme.HudButtonRadius);
            hintPill.AddComponent<Button>().onClick.AddListener(FocusActiveFire);
            var statusObj = new GameObject("StatusText");
            statusObj.transform.SetParent(hintPill.transform, false);
            var statusRect = statusObj.AddComponent<RectTransform>();
            statusRect.anchorMin = Vector2.zero;
            statusRect.anchorMax = Vector2.one;
            statusRect.offsetMin = new Vector2(14, 0);
            statusRect.offsetMax = new Vector2(-14, 0);
            _hudStatusText = statusObj.AddComponent<Text>();
            _hudStatusText.font = font;
            _hudStatusText.fontSize = UiTheme.TinySize + 1;
            _hudStatusText.color = UiTheme.TextSoft;
            _hudStatusText.alignment = TextAnchor.MiddleCenter;
            _hudStatusText.raycastTarget = false;
            _hudStatusText.resizeTextForBestFit = true;
            _hudStatusText.resizeTextMinSize = UiTheme.TinySize;
            _hudStatusText.resizeTextMaxSize = UiTheme.TinySize + 1;


            SetupBuildBar();
            SetupUXToolbar(_topButtons);
            SetupRotateButtons();
            SetupCameraVerticalSticks();
            SetupCurvatureControls();
            SetupInfoView();
            SetupTutorial();
            SelectTool(BuildTool.Pan);
            RefreshHUD();
        }


        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private static Button CreateHudButton(Transform parent, Font font, string label, string name)
        {
            var btnObj = new GameObject(name);
            btnObj.transform.SetParent(parent, false);
            var img = btnObj.AddComponent<Image>();
            img.color = UiTheme.Button;
            UiTheme.Round(img, 12f, outline: false);
            var btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;

            var txtObj = new GameObject("Label");
            txtObj.transform.SetParent(btnObj.transform, false);
            var tr = txtObj.AddComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;
            var txt = txtObj.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = UiTheme.BodySize;
            txt.text = label;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;

            UiAudio.Wire(btn);
            return btn;
        }

        private void Update()
        {
            UpdateSafeArea();
            if (SettingsOpen) RefreshCrashLogCount();
            if (MainMenuOpen)
            {
                UpdateCityNameKeyboardLayout();
                OrbitMenuCamera();
                UpdateToasts();
                UpdateFpsCounter();
                return;
            }
            if (_worldV2 != null) { UpdateWorldV2(); return; }

        }

        private void UpdateSafeArea()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            Rect area = Screen.safeArea;
            if (size == _lastScreenSize && area == _lastSafeArea) return;

            _lastScreenSize = size;
            _lastSafeArea = area;
            _safeAreaRoot.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            _safeAreaRoot.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
            FitBuildPicker();
            FitBudgetPanel();
            FitInfoPanel();
            if (MainMenuOpen) FitMenuWindow(_menuActions.activeSelf);
        }

        private void HandleInput()
        {
            if ((_worldMapPanel != null && _worldMapPanel.activeSelf) || SettingsOpen) return;
            if (Input.touchCount > 0)
            {
                HandleTouch();
                return;
            }

            if (_waitForTouchRelease || _activeFingerId >= 0)
            {
                CancelGesture();
                _waitForTouchRelease = false;
                _pinchFirstId = -1;
                _pinchSecondId = -1;
                return;
            }

            if (Input.GetMouseButtonDown(0)) BeginGesture(Input.mousePosition);
            else if (Input.GetMouseButtonUp(0)) EndGesture(Input.mousePosition);
            else if (Input.GetMouseButton(0)) ContinueGesture(Input.mousePosition);

            float scroll = Input.mouseScrollDelta.y;
            if (!_driverView && Mathf.Abs(scroll) > 0.01f && !IsPointerOverUI(Input.mousePosition))
            {
                float step = Mathf.Max(3f, _camDistance * 0.12f);
                _camDistance = Mathf.Clamp(_camDistance - scroll * step, MinCamDistance, MaxCamDistance);
                UpdateCameraTransform();
            }
        }

        private void HandleTouch()
        {
            int joystickTouchId = _cameraJoystick?.ActivePointerId ?? int.MinValue;
            int heightTouchId = _cameraHeightStick?.ActivePointerId ?? int.MinValue;
            int zoomTouchId = _cameraZoomStick?.ActivePointerId ?? int.MinValue;
            int activeCount = 0;
            Touch first = default, second = default;
            Touch singleEndedOrCanceled = default;
            bool hasSingleEnded = false;

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId == joystickTouchId || touch.fingerId == heightTouchId ||
                    touch.fingerId == zoomTouchId) continue;
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    if (touch.fingerId == _activeFingerId)
                    {
                        singleEndedOrCanceled = touch;
                        hasSingleEnded = true;
                    }
                    continue;
                }
                if (activeCount == 0) first = touch;
                else if (activeCount == 1) second = touch;
                activeCount++;
            }

            if (activeCount >= 2)
            {
                _waitForTouchRelease = true;
                bool continuing = first.fingerId == _pinchFirstId && second.fingerId == _pinchSecondId;
                if (!continuing && (IsPointerOverUI(first.position) || IsPointerOverUI(second.position)))
                {
                    _pinchFirstId = -1;
                    _pinchSecondId = -1;
                    return;
                }

                CancelGesture();
                if (continuing)
                    ContinueTwoFingerGesture(first, second);
                else
                    BeginTwoFingerGesture(first, second);

                _pinchFirstId = first.fingerId;
                _pinchSecondId = second.fingerId;
                return;
            }

            _pinchFirstId = -1;
            _pinchSecondId = -1;

            if (activeCount == 0)
            {
                if (hasSingleEnded && _isDragging && !_waitForTouchRelease)
                {
                    if (singleEndedOrCanceled.phase == TouchPhase.Canceled) CancelGesture();
                    else EndGesture(singleEndedOrCanceled.position);
                }
                else if (_isDragging)
                {
                    CancelGesture();
                }
                _waitForTouchRelease = false;
                _activeFingerId = -1;
                return;
            }

            if (_waitForTouchRelease)
            {
                if (PanToolV2)
                {
                    // Seamless handoff from two-finger pan+zoom down to one-finger pan without jumping.
                    _waitForTouchRelease = false;
                    _activeFingerId = first.fingerId;
                    _isDragging = true;
                    _panMoved = true;
                    _gestureStart = first.position;
                    _lastPointerPos = first.position;
                    StopCameraInertia();
                }
                return;
            }

            if (first.phase == TouchPhase.Began)
            {
                _activeFingerId = first.fingerId;
                BeginGesture(first.position);
                _activeFingerId = _isDragging ? first.fingerId : -1;
            }
            else if (first.fingerId == _activeFingerId && first.phase == TouchPhase.Moved)
            {
                ContinueGesture(first.position);
            }
        }

        private void BeginGesture(Vector2 position) => BeginWorldGestureV2(position);

        private void ContinueGesture(Vector2 position) => ContinueWorldGestureV2(position);

        private bool PanMapGesture(Vector2 position)
        {
            if (!_panMoved && !IsPanMovement(position)) return false;
            _panMoved = true;
            ClearFollow();
            Vector2 delta = position - _lastPointerPos;
            PanCamera(delta);
            TrackPanVelocity(delta);
            UpdateCameraTransform();
            return true;
        }

        private bool IsPanMovement(Vector2 position)
        {
            float threshold = (_activeTool == BuildTool.UnifiedRamp ? 14f : 8f) * Screen.height / 720f;
            return (position - _gestureStart).sqrMagnitude > threshold * threshold;
        }

        private void EndGesture(Vector2 position) => EndWorldGestureV2(position);

        private void CancelGesture()
        {
            CancelWorldGestureV2();
            _isDragging = false;
            _activeFingerId = -1;
        }

        private bool IsPointerOverUI(Vector2 position)
        {
            _hudPointer.position = position;
            _hudHits.Clear();
            _hudRaycaster.Raycast(_hudPointer, _hudHits);
            return _hudHits.Count > 0;
        }

        private CellType StrokeType => _activeTool switch
        {
            BuildTool.Road => CellType.Road,
            BuildTool.Rail => CellType.Rail,
            BuildTool.Residential => CellType.Residential,
            BuildTool.Commercial => CellType.Commercial,
            BuildTool.Industrial => CellType.Industrial,
            BuildTool.PowerPlant => CellType.PowerPlant,
            BuildTool.School or BuildTool.CivicService or BuildTool.RailFreightStation => BuildingCatalog.Get(_activeBuildingModel).Type,
            _ => CellType.Empty
        };


        private void UndoBuild()
        {
            CancelWorldGestureV2();
            if (UndoWorldV2()) _audio?.PlayUndo();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                CancelGesture();
                SaveSettings();
                SaveCity();
            }
        }

        private void OnApplicationQuit()
        {
            SaveSettings();
            SaveCity();
        }

        // Autosaves run in the background; pausing or quitting saves synchronously so iOS cannot suspend mid-write.
        private bool SaveCity(bool background = false, bool force = false)
        {
            if (_worldV2 != null)
            {
                if (_activeSaveSlot == 0 || _previewOutput != null) return true;
                _nextAutosave = Time.unscaledTime + 15f;
                _worldV2.City.Clock = new V2.SavedGameClock { Speed = Mathf.RoundToInt(_simSpeed), TickRemainder = _worldV2.TickRemainder };
                return WriteV2(_storeV2, _worldV2.City, _activeCityName);
            }
            return true;
        }

        private WorldView LocalView => new WorldView(Mathf.FloorToInt(_camTarget.x / CellSize), Mathf.FloorToInt(_camTarget.z / CellSize));

        private void LateUpdate()
        {
            FitBuildBar();
            if (_worldV2 != null) DrawWorldV2();
        }

        private void OnDestroy()
        {
            ClearRoadGhostV2();
            if (_ghostMaterialV2 != null) Destroy(_ghostMaterialV2);
            _worldV2?.Dispose();
            _cityRenderer?.Dispose();
            _construction?.Dispose();
            _industrialSmoke?.Dispose();
            _buildingRenderer?.Dispose();
            _vehicles?.DisposeFreightVisuals();
            _vehicles?.Dispose();
            _helicopters?.Dispose();
            _watercraft?.Dispose();
            _citizens?.Dispose();
            DisposeWeather();
            DisposeUXSystems();
            Destroy(_vertexColorMat);
            Destroy(_waterMat);
            Destroy(_worldMapTexture);
            Destroy(_roadMat);
            Destroy(_buildingMaterial);
            // DontSave survives the "new city" scene reload, so it must be freed by hand.
            if (_skyMat != null) Destroy(_skyMat);
        }

        private string _lastHudText;

        private void RefreshHUD()
        {
            if (_worldV2 != null) RefreshHudV2();
        }
    }
}
