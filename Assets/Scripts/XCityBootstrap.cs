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

        private CitySimulation _city;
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
        private const int PreviewPoolCapacity = 256;
        private readonly List<Vector2Int> _stroke = new List<Vector2Int>(PreviewPoolCapacity);
        private readonly HashSet<Vector2Int> _strokeCells = new HashSet<Vector2Int>(PreviewPoolCapacity);
        private readonly List<MeshRenderer> _roadMarkers = new List<MeshRenderer>(PreviewPoolCapacity);
        private readonly HashSet<int> _quotedFarmTiles = new HashSet<int>(PreviewPoolCapacity);
        private readonly HashSet<int> _quotedBridges = new HashSet<int>(PreviewPoolCapacity);
        private Material _roadPreviewMat;
        private Material _invalidPreviewMat;
        private Material _bulldozePreviewMat;
        private int _strokeCost;
        private int _strokeBudget;
        private bool _strokeOverBudget;
        private Text _strokeCostLabel;
        private readonly Text[] _strokeCostDigits = new Text[13];
        private static readonly string[] CostSymbols = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "," };
        private int _shownStrokeCost = -1;
        private const string StrokeCostPrefix = UiText.StrokeCost;
        private const string OverBudgetPrefix = UiText.StrokeOverBudget;
        private float _strokeCostPrefixWidth;
        private float _overBudgetPrefixWidth;
        private bool _shownStrokeOverBudget;
        private Vector2Int? _bridgeStart;
        private OverpassQuote _overpassQuote;
        private bool _pickedOverpassUpper;
        private bool BuildingOverpass => _activeTool is BuildTool.Overpass or BuildTool.AvenueOverpass;
        private bool BuildingAvenueOverpass => _activeTool == BuildTool.AvenueOverpass;
        private Vector2Int _bridgeEnd;
        private BridgeQuote _bridgeQuote;
        private Vector2Int _lastStrokeSample;
        private float _slopeWarningUntil;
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
#if XCITY_CAPTURE_PREVIEW
            if (UsingLegacyCapture)
            {
                _city = OpenStartupCity();
                _city.DeferTraffic = true;
                CrashLog.SetMap(_city.Map);
            }
#endif
            _nextAutosave = Time.unscaledTime + 15f;
            CreateMaterials();
            SetupEnvironment();
            LoadDisplaySettings();
            SetupCamera();
            _weather = new WeatherSystem(_cam.transform, transform);
            SyncWeatherAndClock();
            SetupHUD();
            if (_city != null && _city.DroppedCellsOnLoad > 0)
                ShowToast(string.Format(UiText.DroppedOnLoad, _city.DroppedCellsOnLoad), UiTheme.Warning, UiIcon.Info);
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
            if (!UsingLegacyCapture)
            {
                var city = ReadMenuWorldV2();
                _worldV2 = new V2.CityWorldV2(city, transform, _vertexColorMat, _waterMat);
                _simSpeed = Mathf.Clamp(city.Clock.Speed, 0, 3);
                _audio = new XCityAudioSystem(transform, _previewOutput != null);
                CrashLog.SetMap(city.Map);
                return;
            }
#if XCITY_CAPTURE_PREVIEW
            _legacyWorldRoot = new GameObject("Legacy city visual layers").transform;
            _legacyWorldRoot.SetParent(transform, false);
            float worldSpan = GridSize * CellSize;
            AddLandscapeBase("Ocean", worldSpan, worldSpan + 800f, BridgeProfile.WaterSurface, 0.2f, _waterMat);
            _cityRenderer = new CityChunkRenderer(_city, CellSize, _vertexColorMat, _waterMat, _legacyWorldRoot);
            _buildingMaterial = new Material(vc);
            _buildingMaterial.EnableKeyword("XCITY_ARCHITECTURE");
            _buildingRenderer = new BuildingChunkRenderer(_city, CellSize, _buildingMaterial, _vertexColorMat, _legacyWorldRoot);
            _chunkScheduler = new ChunkRenderScheduler(_cityRenderer, _buildingRenderer, CellSize);
            _construction = new ConstructionSystem(_city, _buildingRenderer, CellSize, _vertexColorMat, _legacyWorldRoot);
            _industrialSmoke = new IndustrialSmokeSystem(_city, _construction, _buildingRenderer, CellSize, _vertexColorMat, _legacyWorldRoot);
            _vehicles = new VehicleSystem(_city, CellSize, _vertexColorMat, _legacyWorldRoot);
            _trains = new TrainSystem(_city, CellSize, _vertexColorMat, _legacyWorldRoot);
            _vehicles.SetNightParking(NightParkingEnabled);
            _buildingRenderer.HasOvernightCars = _vehicles.HasOvernightCars;
            _vehicles.NightLotOccupancyChanged += _buildingRenderer.RefreshParkingLot;
            _helicopters = new HelicopterSystem(_city, CellSize, _vertexColorMat, _legacyWorldRoot);
            _watercraft = new WatercraftSystem(_city, CellSize, _vertexColorMat, _legacyWorldRoot);
            _citizens = new CitizenSystem(_city, CellSize, _vertexColorMat, _legacyWorldRoot);
            _citizens.SetParkVisitorQuality(_graphicsLevel);
            _vehicles.SignalPedestrians = _citizens;
            SetupUXSystems();
#endif
        }

        private void AddLandscapeBase(string name, float worldSpan, float size, float top, float depth, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(_legacyWorldRoot, false);
            block.transform.localPosition = new Vector3(worldSpan * 0.5f, top - depth * 0.5f, worldSpan * 0.5f);
            block.transform.localScale = new Vector3(size, depth, size);
            var collider = block.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var renderer = block.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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

            // An empty city starts over its map's guaranteed buildable start area.
            if (_worldV2 != null)
            {
                var terrain = _worldV2.City.Terrain;
                var start = terrain.StartPosition;
                _camTarget = new Vector3(start.X, terrain.SampleHeight(start.X, start.Z), start.Z);
            }
            else
            {
                _camTarget = new Vector3((WorldTerrain.Start.X + 0.5f) * CellSize, WorldTerrain.SurfaceY(WorldTerrain.Start.X, WorldTerrain.Start.Z), (WorldTerrain.Start.Z + 0.5f) * CellSize);
                foreach (int index in _city.OccupiedIndices)
                {
                    float x = (index / GridSize + 0.5f) * CellSize, z = (index % GridSize + 0.5f) * CellSize;
                    _camTarget = new Vector3(x, FocusSurfaceY(x, z), z);
                    break;
                }
            }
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
            _roadPreviewMat = MakeMat(_roadMat.shader, new Color(0.30f, 0.94f, 0.42f));
            _invalidPreviewMat = MakeMat(_roadMat.shader, new Color(1f, 0.16f, 0.18f));
            _bulldozePreviewMat = MakeMat(_roadMat.shader, new Color(1f, 0.68f, 0.12f));
            if (UsingLegacyCapture)
                for (int i = 0; i < PreviewPoolCapacity; i++) CreateStreetMarker();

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
            SetupStrokeCost(statusRect, font);


            SetupBuildBar();
            if (UsingLegacyCapture) SetupWorldMap();
            SetupUXToolbar(_topButtons);
            SetupRotateButtons();
            SetupCameraVerticalSticks();
            SetupCurvatureControls();
            SetupInfoView();
            SetupTutorial();
            if (UsingLegacyCapture)
            {
                SetupBusPanel();
                SetupMetroPanel();
                SetupRailPanel();
                SetupFerryPanel();
            }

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
            if ((_worldMapPanel != null && _worldMapPanel.activeSelf) || _bankruptPanel != null || SettingsOpen) return;
            if (Input.touchCount > 0)
            {
                HandleTouch();
                return;
            }

            if (_waitForTouchRelease || _activeFingerId >= 0)
            {
                CancelGesture(preserveFreeRamp: true);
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

                CancelGesture(preserveFreeRamp: true);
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
                    if (singleEndedOrCanceled.phase == TouchPhase.Canceled) CancelGesture(preserveFreeRamp: true);
                    else EndGesture(singleEndedOrCanceled.position);
                }
                else if (_isDragging)
                {
                    CancelGesture(preserveFreeRamp: true);
                }
                _waitForTouchRelease = false;
                _activeFingerId = -1;
                return;
            }

            if (_waitForTouchRelease)
            {
                if (_buildViewOnly || IsFerryRouteTool || IsRailRouteTool || _activeTool is BuildTool.Pan or BuildTool.BusRoute or BuildTool.MetroRoute or BuildTool.TrafficLight or BuildTool.RoadEdit)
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

        private BuildingFootprint ActiveFootprint => IsGrowableZoneTool && _activeZoneLotSize > 1
            ? new BuildingFootprint(_activeZoneLotSize, _activeZoneLotSize) : BuildingCatalog.Footprint(_activeBuildingModel);
        private LotIssue _lotIssue;
        private int _lotPreviewMarkers;

        private bool IsSinglePlacement => !IsTerraformAction(_activeTool) && ActiveFootprint.IsMultiTile ||
            _activeTool is BuildTool.PowerPlant or BuildTool.School or BuildTool.CivicService or BuildTool.RailFreightStation || UsingContainerYard;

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
            float threshold = (UsingFreeRamp ? 14f : 8f) * Screen.height / 720f;
            return (position - _gestureStart).sqrMagnitude > threshold * threshold;
        }

        private void EndGesture(Vector2 position) => EndWorldGestureV2(position);

        private void CancelGesture(bool preserveFreeRamp = false)
        {
            if (_worldV2 != null) CancelWorldGestureV2();
            _isDragging = false;
            _activeFingerId = -1;
            if (_buildViewOnly || preserveFreeRamp && _pendingBuild != PendingBuild.None) return;
            ClearPlacementGesture(preserveFreeRamp);
        }

        private void ClearPlacementGesture(bool preserveFreeRamp = false)
        {
            ClearBuildReview();
            ClearPresetRampPreview();
            if (!preserveFreeRamp) ClearFreeRampPreview();
            ClearDiamondPreview();
            CancelRoadEditSweep();
            _lastParkTile = null;
            _lastSidewalkTile = null;
            _bridgeStart = null;
            _curvePreviewEnd = null;
            _curvePreviewPath = null;
            _streetEnd = null;
            ResetRoadSnap();
            if (_stroke.Count == 0 && _lotPreviewMarkers == 0 && _avenuePreviewCount == 0) return;
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _quotedBridges.Clear();
            _quotedFarmTiles.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            _strokeCostLabel.gameObject.SetActive(false);
            _shownStrokeCost = -1;
            RefreshHUD();
        }

        private bool IsPointerOverUI(Vector2 position)
        {
            _hudPointer.position = position;
            _hudHits.Clear();
            _hudRaycaster.Raycast(_hudPointer, _hudHits);
            return _hudHits.Count > 0;
        }

        private bool TryGetCell(Vector2 position, out Vector2Int cell, bool includeBridgeDeck = false, bool allowWater = false)
        {
            cell = default;
            _pickedElevatedHighway = 0;
            _pickedOverpassUpper = false;
            Ray ray = _cam.ScreenPointToRay(position);
            Plane water = new Plane(Vector3.up, new Vector3(0f, BridgeProfile.WaterSurface, 0f));
            if (!water.Raycast(ray, out float distance)) return false;
            bool found = TryPickTerrain(ray, distance, out cell, out float surfaceDistance);
            if ((_activeTool == BuildTool.Bulldoze || _activeTool == BuildTool.UnifiedRamp) && TryPickPresetRamp(ray, Mathf.Min(distance, surfaceDistance), out var rampCell))
            {
                cell = rampCell;
                return true;
            }
            if ((_activeTool == BuildTool.Bulldoze || UsingPresetRamp || UsingFreeRamp && CanPickFreeRampHighway) &&
                TryPickElevatedHighway(ray, Mathf.Min(distance, surfaceDistance), out _pickedElevatedHighway, out var deckCell))
            {
                cell = deckCell;
                return true;
            }
            if ((includeBridgeDeck || _activeTool is BuildTool.Bulldoze or BuildTool.RoadEdit) &&
                TryPickBridge(ray, distance, out var bridge, out float bridgeDistance) &&
                bridgeDistance < surfaceDistance)
            {
                cell = bridge;
                CityCell picked = _city.GetCell(bridge.x, bridge.y);
                _pickedOverpassUpper = picked.OverpassAxis != RoadConnections.None || picked.AvenueOverpassStep != 0;
                return true;
            }
            return found && (allowWater || _activeTool != BuildTool.Pan || WorldTerrain.IsLand(cell.x, cell.y));
        }

        private bool TryPickTerrain(Ray ray, float waterDistance, out Vector2Int cell, out float nearest)
        {
            var selected = default(Vector2Int);
            float closest = float.PositiveInfinity;
            float vertical = ray.direction.y;
            int topTier = WorldTerrain.HasTerraces ? 3 : 0;
            for (int tier = 0; tier <= topTier; tier++)
            {
                float y = tier * WorldTerrain.TerraceStep;
                TestPlane(y, tier, true);
                TestPlane(y + BridgeProfile.WaterSurface, tier, false);
            }

            // Even Classic has sloped banks between its flat land and the sea plane.
            {
                Vector3 low = ray.GetPoint(waterDistance);
                Vector3 high = ray.GetPoint(Mathf.Max(0f, waterDistance +
                    (topTier * WorldTerrain.TerraceStep + CityChunkRenderer.RoadY - BridgeProfile.WaterSurface) / vertical));
                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(low.x, high.x) / CellSize), 0, GridSize - 1);
                int maxX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.x, high.x) / CellSize), 0, GridSize - 1);
                int minZ = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(low.z, high.z) / CellSize), 0, GridSize - 1);
                int maxZ = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.z, high.z) / CellSize), 0, GridSize - 1);
                System.Span<FreshWaterOutline.Point> wet = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
                System.Span<FreshWaterOutline.Point> bank = stackalloc FreshWaterOutline.Point[FreshWaterOutline.MaxPolygonPoints];
                for (int x = minX; x <= maxX; x++)
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (!WorldTerrain.IsLand(x, z))
                    {
                        bool fresh = WorldTerrain.IsFreshWater(x, z);
                        FreshWaterPatch water = FreshWaterProfile.ShoreWaterAt(x, z);
                        var outline = fresh ? FreshWaterOutline.SurfaceAt(x, z, water) : FreshWaterOutline.At(x, z);
                        if (fresh || outline.PatchCount > 1)
                        {
                            TerrainPatch lip = FreshWaterProfile.LandLipAt(x, z);
                            for (int i = 0; i < outline.PatchCount; i++)
                            {
                                outline.Patch(i, wet, bank, out int wetCount, out int bankCount);
                                if (fresh) TestWater(wet.Slice(0, wetCount), dry: false);
                                TestWater(bank.Slice(0, bankCount), dry: true);
                            }

                            void TestWater(System.ReadOnlySpan<FreshWaterOutline.Point> polygon, bool dry)
                            {
                                for (int i = 2; i < polygon.Length; i++)
                                    TestTriangle(x, z, WaterPoint(polygon[0], dry), WaterPoint(polygon[i - 1], dry), WaterPoint(polygon[i], dry));
                            }

                            Vector3 WaterPoint(FreshWaterOutline.Point p, bool dry) =>
                                new Vector3((x + p.U) * CellSize,
                                    dry ? FreshWaterProfile.BankY(water, lip, p) : water.Sample(p.U, p.V), (z + p.V) * CellSize);
                        }
                        continue;
                    }
                    TerrainPatch surface = WorldTerrain.GetSurface(x, z);
                    // At irregular boundaries a patch can be flat at an intermediate height.
                    // Only nominal tier surfaces were already checked by TestPlane.
                    if (!surface.IsSlope && surface.Sample(0.5f, 0.5f) == WorldTerrain.Tier(x, z) * WorldTerrain.TerraceStep)
                        continue;
                    CityCell tile = _city.GetCell(x, z);
                    bool road = tile.Type == CellType.Road;
                    if (surface.IsSlope && !road && tile.Type != CellType.Empty)
                    {
                        float t = (surface.MaxY - ray.origin.y) / vertical;
                        if (t >= 0f && t < closest)
                        {
                            Vector3 hit = ray.GetPoint(t);
                            const float halfWidth = CityChunkRenderer.SlopeFoundationWidth * 0.5f;
                            if (Mathf.Abs(hit.x / CellSize - (x + 0.5f)) <= halfWidth &&
                                Mathf.Abs(hit.z / CellSize - (z + 0.5f)) <= halfWidth)
                            {
                                closest = t;
                                selected = new Vector2Int(x, z);
                            }
                        }
                    }
                    int subdivisions = !surface.IsSlope ? 1 : road ? 4 : TerrainPatch.GroundSubdivisions;
                    for (int ix = 0; ix < subdivisions; ix++)
                    for (int iz = 0; iz < subdivisions; iz++)
                    {
                        float x0 = Cut(ix), x1 = Cut(ix + 1), z0 = Cut(iz), z1 = Cut(iz + 1);
                        Vector3 a = Point(x0, z0), b = Point(x0, z1), c = Point(x1, z1), d = Point(x1, z0);
                        TestTriangle(x, z, a, b, c);
                        TestTriangle(x, z, a, c, d);
                    }

                    float Cut(int index) => road && surface.IsSlope ? CityChunkRenderer.RoadBoundary(index, tile.RoadType)
                        : index / (float)subdivisions;
                    Vector3 Point(float u, float v) => new Vector3((x + u) * CellSize,
                        surface.Sample(u, v) + (road ? CityChunkRenderer.RoadY : 0.007f), (z + v) * CellSize);
                }
            }

            cell = selected;
            nearest = closest;
            return !float.IsPositiveInfinity(nearest);

            void TestTriangle(int x, int z, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                float denom = Vector3.Dot(normal, ray.direction);
                if (Mathf.Abs(denom) < 0.0001f) return;
                float t = Vector3.Dot(normal, a - ray.origin) / denom;
                if (t < 0f || t >= closest) return;
                Vector3 hit = ray.GetPoint(t);
                if (Vector3.Dot(Vector3.Cross(b - a, hit - a), normal) < 0f ||
                    Vector3.Dot(Vector3.Cross(c - b, hit - b), normal) < 0f ||
                    Vector3.Dot(Vector3.Cross(a - c, hit - c), normal) < 0f) return;
                closest = t;
                selected = new Vector2Int(x, z);
            }

            void TestPlane(float y, int tier, bool land)
            {
                float distance = (y - ray.origin.y) / vertical;
                if (distance < 0f || distance >= closest) return;
                Vector3 hit = ray.GetPoint(distance);
                int x = Mathf.FloorToInt(hit.x / CellSize), z = Mathf.FloorToInt(hit.z / CellSize);
                if ((uint)x >= GridSize || (uint)z >= GridSize || WorldTerrain.Tier(x, z) != tier ||
                    WorldTerrain.IsLand(x, z) != land || (!land && WorldTerrain.IsFreshWater(x, z)) ||
                    (land && (WorldTerrain.IsSlope(x, z) || WorldTerrain.SurfaceY(x, z) != y))) return;
                closest = distance;
                selected = new Vector2Int(x, z);
            }
        }

        private bool TryPickBridge(Ray ray, float planeDistance, out Vector2Int tile, out float nearest)
        {
            tile = default;
            nearest = float.PositiveInfinity;
            Vector3 low = ray.GetPoint(planeDistance);
            Vector3 high = ray.GetPoint(Mathf.Max(0f, planeDistance -
                (WorldTerrain.MaxSurfaceY + CitySimulation.OverpassRise + 0.40f) / Mathf.Max(0.001f, -ray.direction.y)));
            int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(low.x, high.x) / CellSize) - 1, 0, GridSize - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.x, high.x) / CellSize) + 1, 0, GridSize - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(low.z, high.z) / CellSize) - 1, 0, GridSize - 1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(low.z, high.z) / CellSize) + 1, 0, GridSize - 1);
            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    if (!_city.TryGetBridgeProfile(x, z, out BridgeProfile bridge) &&
                        !_city.TryGetOverpassProfile(x, z, out bridge) &&
                        !_city.TryGetAvenueOverpassProfile(x, z, out bridge)) continue;
                    bool alongX = bridge.Axis == CitySimulation.BridgeAlongX;
                    var median = _city.GetCell(x, z).AvenueOverpassMedian;
                    float width = median == RoadConnections.None ? CellSize * .94f : CellSize;
                    var size = new Vector3(alongX ? CellSize : width, 0f, alongX ? width : CellSize);
                    float lower = Mathf.Min(bridge.Start, bridge.End) - BridgeProfile.DeckThickness;
                    float upper = Mathf.Max(bridge.Middle, Mathf.Max(bridge.Start, bridge.End)) + 0.30f;
                    size.y = upper - lower;
                    var bounds = new Bounds(new Vector3((x + 0.5f) * CellSize, (lower + upper) * 0.5f,
                        (z + 0.5f) * CellSize), size);
                    if (!bounds.IntersectRay(ray, out float distance) || distance >= nearest) continue;
                    var (minAcross, maxAcross) = median switch
                    {
                        RoadConnections.East or RoadConnections.North => (.5f, 1f),
                        RoadConnections.West or RoadConnections.South => (0f, .5f),
                        _ => (.03f, .97f)
                    };
                    if (bridge.IsOverpass &&
                        !TryPickOverpassDeck(ray, x, z, bridge, nearest, out distance, minAcross, maxAcross)) continue;
                    nearest = distance;
                    tile = new Vector2Int(x, z);
                }
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private static bool TryPickOverpassDeck(Ray ray, int x, int z, BridgeProfile profile, float limit, out float nearest,
            float minAcross, float maxAcross)
        {
            bool alongX = profile.Axis == CitySimulation.BridgeAlongX;
            float alongStart = alongX ? ray.origin.x / CellSize - x : ray.origin.z / CellSize - z;
            float acrossStart = alongX ? ray.origin.z / CellSize - z : ray.origin.x / CellSize - x;
            float alongSpeed = (alongX ? ray.direction.x : ray.direction.z) / CellSize;
            float acrossSpeed = (alongX ? ray.direction.z : ray.direction.x) / CellSize;
            const int slices = BridgeProfile.OverpassSlices;
            nearest = limit;
            float startY = profile.Start + CityChunkRenderer.RoadY;
            for (int i = 0; i < slices; i++)
            {
                float from = i / (float)slices, to = (i + 1f) / slices;
                float endY = profile.HeightAt(to) + CityChunkRenderer.RoadY;
                float slope = (endY - startY) * slices;
                float denominator = ray.direction.y - alongSpeed * slope;
                if (Mathf.Abs(denominator) > 0.0001f)
                {
                    float distance = (startY + (alongStart - from) * slope - ray.origin.y) / denominator;
                    if (distance >= 0f && distance < nearest)
                    {
                        float along = alongStart + distance * alongSpeed;
                        float across = acrossStart + distance * acrossSpeed;
                        if (along >= from - 0.00001f && along <= to + 0.00001f && across >= minAcross && across <= maxAcross)
                            nearest = distance;
                    }
                }
                startY = endY;
            }
            return nearest < limit;
        }

        private bool BlocksBuildingOnSlope =>
            _activeTool != BuildTool.Pan && _activeTool != BuildTool.Road &&
            _activeTool != BuildTool.Bridge && !BuildingOverpass && _activeTool != BuildTool.Bulldoze &&
            _activeTool != BuildTool.TrafficLight && _activeTool != BuildTool.RoadEdit && !IsTerraformAction(_activeTool);

        private bool IsSteepLot(Vector2Int cell) => WorldTerrain.IsLand(cell.x, cell.y) &&
            !CitySimulation.IsBuildable(cell.x, cell.y, StrokeType);

        private bool PreviewUsesFoundation(Vector2Int cell) =>
            WorldTerrain.IsSlope(cell.x, cell.y) &&
            (BlocksBuildingOnSlope && CitySimulation.IsBuildable(cell.x, cell.y, StrokeType) ||
             _activeTool == BuildTool.Bulldoze && _city.GetCell(cell.x, cell.y).Type is not (CellType.Empty or CellType.Road));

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

        private Material QuoteStrokeMarker(Vector2Int cell)
        {
            int bridge = -1;
            bool quoted = IsZoneBuildTool(_activeTool)
                ? _city.TryQuoteZoneBuilding(cell.x, cell.y, StrokeType, _activeBuildingModel, out int cost)
                : _city.TryQuoteCell(cell.x, cell.y, StrokeType, _activeBuildingModel, out cost, out bridge, _strokeBudget);
            if (!quoted) return _invalidPreviewMat;

            if (_activeTool == BuildTool.Bulldoze)
            {
                int group = bridge;
                if (bridge >= 0 && bridge < GridSize * GridSize)
                {
                    int x = bridge / GridSize, z = bridge % GridSize;
                    CityCell school = _city.GetCell(x, z);
                    if (CitySimulation.IsFarm(school.Model))
                    {
                        cost = _city.QuoteFarmDemolition(bridge, CitySimulation.CellIndex(cell.x, cell.y), _strokeBudget, _quotedFarmTiles);
                        _strokeCost += cost;
                        _strokeBudget -= cost;
                        return _bulldozePreviewMat;
                    }
                    if (school.HasSchoolWing)
                    {
                        if (_quotedBridges.Contains(bridge)) return _bulldozePreviewMat;
                        int wingGroup = -2 - bridge;
                        if (CitySimulation.IsSchoolWingTile(school, cell.x, cell.y))
                            group = wingGroup;
                        else if (_quotedBridges.Contains(wingGroup))
                            cost = _city.CoreSchoolDemolitionCost(x, z, _strokeBudget);
                    }
                }
                if (group == -1 || _quotedBridges.Add(group))
                {
                    _strokeCost += cost;
                    _strokeBudget -= cost;
                }
                return _bulldozePreviewMat;
            }

            _strokeCost += cost;

            // The simulation applies eligible cells in stroke order and skips cells it cannot afford.
            if (cost <= _strokeBudget)
            {
                _strokeBudget -= cost;
                return _roadPreviewMat;
            }
            _strokeOverBudget = true;
            return _invalidPreviewMat;
        }

        private void ShowBuildingLotPreview(Vector2Int anchor)
        {
            _lotIssue = _city.QuoteBuildingLot(anchor.x, anchor.y, StrokeType, _activeBuildingModel,
                ActiveFootprint, out BuildingLot lot, out _strokeCost, _activeZoneLotDensity);
            Material material = _lotIssue == LotIssue.None ? _roadPreviewMat : _invalidPreviewMat;
            float rise = 0f;
            for (int x = Mathf.Max(0, lot.MinX); x <= Mathf.Min(GridSize - 1, lot.MaxX); x++)
            for (int z = Mathf.Max(0, lot.MinZ); z <= Mathf.Min(GridSize - 1, lot.MaxZ); z++)
                rise = Mathf.Max(rise, WorldTerrain.GetSurface(x, z).MaxY);
            float left = lot.MinX * CellSize, right = (lot.MaxX + 1) * CellSize;
            float bottom = lot.MinZ * CellSize, top = (lot.MaxZ + 1) * CellSize;
            const float line = 0.12f;
            Mark(0, (left + right) * 0.5f, bottom, right - left, line);
            Mark(1, (left + right) * 0.5f, top, right - left, line);
            Mark(2, left, (bottom + top) * 0.5f, line, top - bottom);
            Mark(3, right, (bottom + top) * 0.5f, line, top - bottom);
            _lotPreviewMarkers = 4;

            if (CitySimulation.IsMarinePort(_activeBuildingModel))
            {
                bool super = _activeBuildingModel == BuildingModel.CargoPort &&
                    _city.TryPortApproach(anchor.x, anchor.y, _activeBuildingModel, lot.QuarterTurns, true, out _, out _);
                HarborWater water = _city.PortWater(anchor.x, anchor.y, _activeBuildingModel, lot.QuarterTurns, super);
                rise = BridgeProfile.WaterSurface - 0.04f;
                left = water.MinX * CellSize;
                right = (water.MaxX + 1) * CellSize;
                bottom = water.MinZ * CellSize;
                top = (water.MaxZ + 1) * CellSize;
                Mark(4, (left + right) * 0.5f, bottom, right - left, line);
                Mark(5, (left + right) * 0.5f, top, right - left, line);
                Mark(6, left, (bottom + top) * 0.5f, line, top - bottom);
                Mark(7, right, (bottom + top) * 0.5f, line, top - bottom);
                _lotPreviewMarkers = 8;
            }

            void Mark(int index, float x, float z, float width, float depth)
            {
                MeshRenderer marker = _roadMarkers[index];
                marker.sharedMaterial = material;
                marker.transform.SetLocalPositionAndRotation(new Vector3(x, rise + 0.17f, z), Quaternion.identity);
                marker.transform.localScale = new Vector3(width, 0.06f, depth);
                marker.gameObject.SetActive(true);
            }
        }

        private void RefreshStrokePreview()
        {
            if (IsTerraformAction(_activeTool)) return;
            if (UsingDeepZoning)
            {
                RefreshDeepZonePreview();
                return;
            }
            if (IsRailBuildTool)
            {
                RefreshRailStroke();
                return;
            }
            if (UsingContainerYard && _stroke.Count > 0)
            {
                PreviewContainerYard(_stroke[0]);
                return;
            }
            if (_activeBuildingModel == BuildingModel.RailStation && _stroke.Count > 0)
            {
                RefreshRailStationPreview(_stroke[0]);
                return;
            }
            if (ActiveFootprint.IsMultiTile && _stroke.Count > 0)
            {
                ShowBuildingLotPreview(_stroke[0]);
                return;
            }
            _strokeBudget = _city.Money;
            _strokeCost = 0;
            _strokeOverBudget = false;
            _quotedBridges.Clear();
            _quotedFarmTiles.Clear();
            for (int i = 0; i < _stroke.Count; i++)
                _roadMarkers[i].sharedMaterial = QuoteStrokeMarker(_stroke[i]);
        }

        private float PreviewRise(Vector2Int cell)
        {
            if (_activeTool == BuildTool.Bulldoze && _city.TryGetBridgeProfile(cell.x, cell.y, out BridgeProfile bridge))
                return Mathf.Max(bridge.Middle, Mathf.Max(bridge.Start, bridge.End));
            if (_city.TryGetBridgeProfile(cell.x, cell.y, out BridgeProfile deck)) return deck.Middle;
            if (WorldTerrain.IsFreshWater(cell.x, cell.y))
                return FreshWaterProfile.At(cell.x, cell.y).Sample(0.5f, 0.5f);
            if (!WorldTerrain.IsLand(cell.x, cell.y))
                return WorldTerrain.SurfaceY(cell.x, cell.y) + BridgeProfile.WaterSurface;
            return PreviewUsesFoundation(cell) ? CityChunkRenderer.LotTopY(cell.x, cell.y) : WorldTerrain.SurfaceY(cell.x, cell.y);
        }

        private void UpdateBridgePreview(Vector2Int pointer)
        {
            if (!_bridgeStart.HasValue) return;
            Vector2Int start = _bridgeStart.Value;
            Vector2Int delta = pointer - start;
            bool alongX = Mathf.Abs(delta.x) >= Mathf.Abs(delta.y);
            var end = !BuildingOverpass ? pointer : alongX ? new Vector2Int(pointer.x, start.y) : new Vector2Int(start.x, pointer.y);
            bool diagonal = !BuildingOverpass && end.x != start.x && end.y != start.y;
            RoadSegment diagonalSpan = default;
            BridgeQuote quote = default;
            OverpassQuote overpass = default;
            int cost;
            RoadConnections median = RoadConnections.None;
            if (BuildingAvenueOverpass)
            {
                median = _city.AvenueSeam(start.x, start.y);
                overpass = _city.QuoteAvenueOverpass(start.x, start.y, end.x, end.y, out cost, out var validMedian);
                if (validMedian != RoadConnections.None) median = validMedian;
            }
            else if (BuildingOverpass) overpass = _city.QuoteOverpass(start.x, start.y, end.x, end.y, out cost);
            else if (diagonal) quote = _city.QuoteDiagonalBridge(start.x, start.y, end.x, end.y, _activeRoadType, out cost,
                out diagonalSpan, out _);
            else quote = _city.QuoteBridge(start.x, start.y, end.x, end.y, out cost, _activeRoadType);
            bool ready = BuildingOverpass ? overpass == OverpassQuote.Ready : quote == BridgeQuote.Ready;
            bool overBudget = BuildingOverpass ? overpass == OverpassQuote.Funds : quote == BridgeQuote.InsufficientFunds;
            bool sameQuote = _stroke.Count > 0 && (BuildingOverpass ? overpass == _overpassQuote : quote == _bridgeQuote);
            if (sameQuote && end == _bridgeEnd && cost == _strokeCost) return;
            bool hintChanged = !sameQuote && (BuildingOverpass || !(HasBridgePrice && (ready || overBudget)));
            _bridgeEnd = end;
            _bridgeQuote = quote;
            _overpassQuote = overpass;
            _strokeCost = cost;
            _strokeOverBudget = overBudget;
            HideStreetPreview();
            _stroke.Clear();
            if (diagonal)
            {
                _stroke.Add(start);
                ShowDiagonalBridgeGhost(diagonalSpan, ready);
                if (hintChanged) RefreshHUD();
                else if (HasBridgePrice) UpdateStrokeCost();
                return;
            }
            if (_constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
            int span = alongX ? delta.x : delta.y;
            int direction = System.Math.Sign(span);
            int previews = Mathf.Min(Mathf.Abs(span) + 1, CitySimulation.MaxBridgeWaterTiles + 2);
            var step = alongX ? new Vector2Int(direction, 0) : new Vector2Int(0, direction);
            for (int i = 0; i < previews; i++)
            {
                Vector2Int tile = start + step * i;
                _stroke.Add(tile);
                float rise = i > 0 && i < Mathf.Abs(span)
                    ? BridgeProfile.TerrainDeck(i - 0.5f, Mathf.Abs(span) - 1,
                        CitySimulation.BridgeBankY(start.x, start.y, step.x, step.y),
                        CitySimulation.BridgeBankY(end.x, end.y, -step.x, -step.y))
                    : WorldTerrain.SurfaceY(tile.x, tile.y);
                if (BuildingOverpass)
                    rise = WorldTerrain.SurfaceY(tile.x, tile.y) +
                        (i > 0 && i < Mathf.Abs(span) && Mathf.Abs(span) == CitySimulation.OverpassLength
                            ? BridgeProfile.OverpassGrade(i - 0.5f) : 0f);
                Material material = ready ? _roadPreviewMat : _invalidPreviewMat;
                ShowStreetPreview(_stroke.Count - 1, tile, material, rise, median);
                if (BuildingAvenueOverpass && median != RoadConnections.None)
                {
                    var (mx, mz) = RoadGraph.Offset(median);
                    var twin = tile + new Vector2Int(mx, mz);
                    _stroke.Add(twin);
                    ShowStreetPreview(_stroke.Count - 1, twin, material, rise, RoadGraph.Opposite(median));
                }
            }
            if (hintChanged) RefreshHUD();
            else if (HasBridgePrice) UpdateStrokeCost();
        }

        private bool HasBridgePrice => _bridgeStart.HasValue &&
            (BuildingOverpass ? _overpassQuote is OverpassQuote.Ready or OverpassQuote.Funds :
                _bridgeQuote is BridgeQuote.Ready or BridgeQuote.InsufficientFunds);

        private void HideStreetPreview()
        {
            int markers = Mathf.Max(_lotPreviewMarkers, Mathf.Max(_avenuePreviewCount, _stroke.Count));
            int count = Mathf.Min(_roadMarkers.Count, Mathf.Max(markers, Mathf.Max(_rampMarkers, _diamondPreviewCount)));
            for (int i = 0; i < count; i++)
                _roadMarkers[i].gameObject.SetActive(false);
            _avenuePreviewCount = 0;
            _lotPreviewMarkers = 0;
        }

        private void CreateStreetMarker()
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "StreetPreview";
            marker.transform.SetParent(transform, false);
            marker.GetComponent<Collider>().enabled = false;
            Destroy(marker.GetComponent<Collider>());
            var renderer = marker.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _roadPreviewMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.transform.localScale = new Vector3(CellSize * 0.98f, 0.06f, CellSize * 0.98f);
            marker.SetActive(false);
            _roadMarkers.Add(renderer);
        }

        private void ShowStreetPreview(int index, Vector2Int cell, Material material, float rise = 0f,
            RoadConnections median = RoadConnections.None)
        {
            if (index == _roadMarkers.Count) CreateStreetMarker();
            MeshRenderer preview = _roadMarkers[index];
            if (preview.sharedMaterial != material) preview.sharedMaterial = material;
            TerrainPatch surface = WorldTerrain.GetSurface(cell.x, cell.y);
            bool onGrade = surface.IsSlope && !PreviewUsesFoundation(cell);
            preview.transform.rotation = onGrade ? TerrainRotation(surface) : Quaternion.identity;
            float markerWidth = CellSize * (onGrade ? 0.40f : 0.98f);
            preview.transform.localScale = new Vector3(markerWidth, 0.06f, markerWidth);
            preview.transform.position = new Vector3((cell.x + 0.5f) * CellSize, 0.15f + rise, (cell.y + 0.5f) * CellSize);
            if (median != RoadConnections.None)
            {
                var (mx, mz) = RoadGraph.Offset(median);
                preview.transform.localScale = new Vector3(mx == 0 ? markerWidth : markerWidth * .5f, .06f,
                    mz == 0 ? markerWidth : markerWidth * .5f);
                preview.transform.position += new Vector3(mx, 0f, mz) * (CellSize * .25f);
            }
            preview.gameObject.SetActive(true);
        }

        private static Quaternion TerrainRotation(TerrainPatch surface)
        {
            if (!surface.IsSlope) return Quaternion.identity;
            var slope = surface.SlopeAt(0.5f, 0.5f);
            return Quaternion.FromToRotation(Vector3.up, new Vector3(-slope.X, CellSize, -slope.Z));
        }

        private bool ApplyBuildStroke()
        {
            if (_activeTool == BuildTool.Bulldoze && !ConfirmGroundHighwayStroke()) return false;
            CellType type = StrokeType;
            bool applied = type == CellType.Rail ? BuildRailStroke()
                : UsingDeepZoning ? ApplyDeepZone()
                : IsGrowableZoneTool && _activeZoneLotSize > 1 ? _stroke.Count > 0 &&
                    _city.TryBuildLot(_stroke[0].x, _stroke[0].y, type, BuildingModel.Default, ActiveFootprint,
                        _activeBuildingStyle, _activeZoneLotDensity)
                : IsZoneBuildTool(_activeTool) ? _city.TryBuildZoneStroke(GetStrokeCells(), type, _activeBuildingModel, _activeBuildingStyle)
                : _city.TryApplyBuild(GetStrokeCells(), type, _activeBuildingModel);
            if (!applied)
            {
                if (IsZoneBuildTool(_activeTool) && !UsingResidentialBrush)
                    ShowToast(_strokeOverBudget ? UiText.BuildingLotIssue(LotIssue.Funds) :
                        UsingDeepZoning ? UiText.DeepZoneNoFrontage :
                        ActiveFootprint.IsMultiTile && _lotIssue != LotIssue.None ? UiText.BuildingLotIssue(_lotIssue) : UiText.ZoneNeedsRoad,
                        UiTheme.Warning, UiIcon.Info);
                return false;
            }
            _cityDirty = true;
            if (_activeTool == BuildTool.Bulldoze) _audio?.PlayBulldoze();
            else _audio?.PlayBuild();
            return true;
        }

        private IEnumerable<(int X, int Z)> GetStrokeCells()
        {
            foreach (Vector2Int point in _stroke)
                yield return (point.x, point.y);
        }

        private void UndoBuild()
        {
            if (_worldV2 != null)
            {
                CancelWorldGestureV2();
                if (UndoWorldV2()) _audio?.PlayUndo();
                return;
            }
            CancelGesture();
            ClearRoadAnchor();
            if (_city.TryUndoBuild())
            {
                _cityDirty = true;
                _audio?.PlayUndo();
            }
            RefreshHUD();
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

        private void RefreshSceneDetail(int budget)
        {
            _chunkScheduler.Refresh(_cam, budget);
            bool visible = _chunkScheduler.ShowEffects;
            _construction.SetVisible(visible);
            _industrialSmoke.SetVisible(visible);
            _vehicles.SetVisible(visible);
            _helicopters.SetVisible(visible);
            _watercraft.SetVisible(visible);
            _citizens.SetVisible(visible);
            _emergencies?.SetVisible(visible);
            if (!visible) return;
            var view = LocalView;
            _industrialSmoke.SetView(view);
            _vehicles.SetView(view);
            _helicopters.SetView(view);
            _watercraft.SetView(view);
            _citizens.SetView(view);
            UpdateUXInView(view);
        }

        private void LateUpdate()
        {
            FitBuildBar();
            if (_worldV2 != null) { DrawWorldV2(); return; }
#if XCITY_CAPTURE_PREVIEW
            RotateBuildCardArtwork(Time.unscaledTime);
            PositionTerrainDelta();
            PositionRoadJoinAngle();
            _city.SignalClock = _city.TickCount * (double)TickInterval + _simulationTimer.Remainder;
            UpdateTrafficLightVisuals();
            RefreshSceneDetail(2);
            _cityRenderer.RebuildDirtyChunks(1);
            float fadeDuration = _graphicsLevel <= 0 ? 0.20f : 0.35f;
            float fadeDt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (MainMenuOpen)
            {
                _buildingRenderer.RebuildDirtyChunks(1);
                _cityRenderer.UpdateFades(fadeDt, fadeDuration);
                _buildingRenderer.UpdateFades(fadeDt, fadeDuration);
                _industrialSmoke.DrawWindRotors();
                SyncWeatherAndClock();
                UpdateCityAudio(cityActive: false, streetVisible: false);
                return;
            }
            _overlays.UpdateZoneBuild();
            bool visible = _chunkScheduler.ShowEffects;
            float simDt = Time.deltaTime * _simSpeed;
            _trains.Update(simDt);
            _construction.Update(simDt, visible, LocalView);
            SyncWeatherAndClock();
            _vehicles.SyncClock(_dayNight.ClockMinutes);
            _citizens.SyncClock(_dayNight.ClockMinutes);
            _buildingRenderer.SetDaytimeParking(_vehicles.ShowDaytimeParking);
            _buildingRenderer.RebuildDirtyChunks(1);
            _cityRenderer.UpdateFades(fadeDt, fadeDuration);
            _buildingRenderer.UpdateFades(fadeDt, fadeDuration);

            _emergencies?.Update(simDt);
            _helicopters.Update(simDt);
            if (!visible)
            {
                if (FollowingRoadVehicle) _vehicles.Update(simDt);
                else
                {
                    _vehicles.UpdateHiddenBusRoutes(simDt);
                    _vehicles.UpdateFreightMissions(simDt);
                }
                LateUpdateUX();
                UpdateCityAudio(cityActive: true, streetVisible: false);
                return;
            }
            Shader.SetGlobalFloat("_XCityTime", Time.time);
            _industrialSmoke.Update(simDt);
            _industrialSmoke.DrawWindRotors();
            _vehicles.Update(simDt);
            _watercraft.Update(simDt);
            _citizens.Update(simDt);
            LateUpdateUX();
            UpdateCityAudio(cityActive: true, streetVisible: true);
#endif
        }

        private void OnDestroy()
        {
            ClearRoadGhostV2();
            if (_ghostMaterialV2 != null) Destroy(_ghostMaterialV2);
            _worldV2?.Dispose();
            _city?.CancelTrafficWork();
            if (_roadSnapHighlightMesh != null) Destroy(_roadSnapHighlightMesh);
            foreach (Mesh guide in _roadGuideMeshes)
                if (guide != null) Destroy(guide);
            _trafficLightRenderer?.Dispose();
            _cityRenderer?.Dispose();
            _construction?.Dispose();
            _industrialSmoke?.Dispose();
            _buildingRenderer?.Dispose();
            _vehicles?.DisposeFreightVisuals();
            _vehicles?.Dispose();
            _metroOverlay?.Dispose();
            _trains?.Dispose();
            _railOverlay?.Dispose();
            _helicopters?.Dispose();
            _watercraft?.Dispose();
            _citizens?.Dispose();
            DisposeWeather();
            DisposeUXSystems();
            DisposeTerrainGhost();
            Destroy(_vertexColorMat);
            if (_freeRampMesh != null) Destroy(_freeRampMesh);
            if (_freeRampMaterial != null) Destroy(_freeRampMaterial);
            if (_constructionGhostMaterial != null) Destroy(_constructionGhostMaterial);
            if (_buildingGhostMaterial != null) Destroy(_buildingGhostMaterial);
            if (_buildingGhostDepth != null) Destroy(_buildingGhostDepth);
            if (_constructionGhostMesh != null) Destroy(_constructionGhostMesh);
            if (_busArrowMesh != null) Destroy(_busArrowMesh);
            if (_farmDeliveryArrowMesh != null) Destroy(_farmDeliveryArrowMesh);
            if (_roadEditHighlight != null) Destroy(_roadEditHighlight);
            if (_busLineMaterial != null) Destroy(_busLineMaterial);
            Destroy(_waterMat);
            Destroy(_worldMapTexture);
            Destroy(_roadMat);
            Destroy(_roadPreviewMat);
            Destroy(_invalidPreviewMat);
            Destroy(_bulldozePreviewMat);
            Destroy(_buildingMaterial);
            // DontSave survives the "new city" scene reload, so it must be freed by hand.
            if (_skyMat != null) Destroy(_skyMat);
        }

        private string _lastHudText;

        private string GetBridgeHint()
        {
            if (!_bridgeStart.HasValue) return UiText.ReviewBridgeStart;
            return _bridgeQuote switch
            {
                BridgeQuote.Ready => UiText.ReviewBridgeReady,
                BridgeQuote.InsufficientFunds => "Thiếu ngân sách",
                BridgeQuote.TooLong => UiText.BridgeMaximumSpan(CitySimulation.MaxBridgeWaterTiles),
                BridgeQuote.SpanObstructed => "Cần một nhịp nước trống giữa hai đầu cầu",
                BridgeQuote.Slope => "Dốc cầu quá lớn · Kéo dài đường dẫn",
                BridgeQuote.Clearance => "Gầm cầu quá thấp cho luồng tàu",
                _ => "Kéo tiếp đến đất ở bờ đối diện"
            };
        }

        private string GetShoreHint()
        {
            bool harbor = _activeBuildingModel == BuildingModel.Harbor;
            if (Time.unscaledTime < _shoreWarningUntil)
                return harbor ? "Cảng cần một ô biển liền kề" : "Không giáp nước — chọn ô sát bờ";
            return harbor ? "Đặt sát mép nước (một cạnh giáp biển)" : "Đặt sát mép nước, cạnh đường có điện";
        }

        private GameObject _bankruptPanel;

        private void ShowBankruptcy()
        {
            if (_bankruptPanel != null) return;
            CancelGesture();
            _bankruptPanel = CreateUiModal(_safeAreaRoot, new Vector2(.22f, .25f), new Vector2(.78f, .75f),
                out Transform panel);
            _bankruptPanel.name = "Bankruptcy";
            AddMenuColumn(panel, UiTheme.SpaceLarge, UiTheme.SpaceMedium);
            AddMenuLabel(panel, UiText.BankruptcyTitle, UiTheme.TitleSize, 48f, UiTheme.Text).fontStyle = FontStyle.Bold;
            AddMenuLabel(panel, UiText.BankruptcySummary(CitySimulation.BankruptcyTicks, _city.Population),
                UiTheme.BodySize, 64f, UiTheme.TextSoft);
            Flexible(AddMenuGroup(panel, "DialogSpace", horizontal: false));
            GameObject row = AddMenuActionRow(panel, "DialogActions");
            var spacer = AddMenuGroup(row.transform, "Spacer", horizontal: false);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var restart = CreateUiPrimaryButton(row.transform, UiText.NewCity, OpenNewCityFromBankruptcy);
            restart.name = "NewCity";
        }


        private void SetupStrokeCost(RectTransform parent, Font font)
        {
            _strokeCostLabel = CreateStrokeCostText(parent, font, "StrokeCost", 0f, 400f);
            _strokeCostLabel.text = StrokeCostPrefix;
            _strokeCostPrefixWidth = _strokeCostLabel.preferredWidth;
            _strokeCostLabel.text = OverBudgetPrefix;
            _overBudgetPrefixWidth = _strokeCostLabel.preferredWidth;
            for (int i = 0; i < _strokeCostDigits.Length; i++)
                _strokeCostDigits[i] = CreateStrokeCostText(_strokeCostLabel.rectTransform, font, "CostDigit", 0f, 12f);
            _strokeCostLabel.gameObject.SetActive(false);
        }

        private static Text CreateStrokeCostText(RectTransform parent, Font font, string name, float x, float width)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, -11f);
            rect.sizeDelta = new Vector2(width, 22f);
            var label = obj.AddComponent<Text>();
            label.font = font;
            label.fontSize = 16;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private void UpdateStrokeCost()
        {
            string issue = null;
            if (_lotPreviewMarkers > 0)
                issue = UsingResidentialBrush ? ResidentialPreviewIssue() :
                    _lotIssue != LotIssue.None ? UiText.BuildingLotIssue(_lotIssue) : null;
            if (issue != null)
            {
                _strokeCostLabel.text = issue;
                _strokeCostLabel.gameObject.SetActive(true);
                _shownStrokeCost = -1;
                foreach (Text digit in _strokeCostDigits) digit.enabled = false;
                return;
            }
            int cost = _strokeCost;
            bool layoutChanged = _shownStrokeCost < 0 || _shownStrokeOverBudget != _strokeOverBudget;
            if (!layoutChanged && _shownStrokeCost == cost) return;

            if (layoutChanged)
                _strokeCostLabel.text = _strokeOverBudget ? OverBudgetPrefix : StrokeCostPrefix;
            _strokeCostLabel.gameObject.SetActive(true);
            _shownStrokeCost = cost;
            _shownStrokeOverBudget = _strokeOverBudget;

            int length = 0;
            int remaining = cost;
            do
            {
                if (length == 3 || length == 7 || length == 11) length++;
                length++;
                remaining /= 10;
            } while (remaining > 0);

            // Reuse immutable one-character labels because uGUI Text needs a string for each update.
            float start = _strokeOverBudget ? _overBudgetPrefixWidth : _strokeCostPrefixWidth;
            int digits = 0;
            for (int i = length - 1; i >= 0; i--)
            {
                bool separator = digits == 3;
                Text digit = _strokeCostDigits[i];
                digit.rectTransform.anchoredPosition = new Vector2(start + i * 10f, -11f);
                digit.text = CostSymbols[separator ? 10 : cost % 10];
                if (separator) digits = 0;
                else
                {
                    digits++;
                    cost /= 10;
                }
            }
            for (int i = 0; i < _strokeCostDigits.Length; i++)
                if (_strokeCostDigits[i].enabled != (i < length)) _strokeCostDigits[i].enabled = i < length;
        }

        private void RefreshHUD()
        {
            if (_worldV2 != null)
            {
                RefreshHudV2();
                return;
            }
            RefreshRoadEdit();
            RefreshBuildBar();
            RefreshInfoViewHUD();
            if (_schoolWingOwner.HasValue) RefreshSchoolWingPreview();
            if (ToolControlsVisible && IsCustomParkTool(_activeTool)) RefreshCustomParkPreview();
            if (ToolControlsVisible && UsingSidewalkTool) RefreshSidewalkPreview();
            RefreshCurvatureControls();

            if (_undoButton != null) _undoButton.interactable = _worldV2 != null ? CanUndoV2 : _city.CanUndoBuild;
            RefreshTopBar();
            RefreshBudgetPanel();
            RefreshBusPanel();
            RefreshMetroPanel();
            RefreshRailPanel();
            RefreshFerryPanel();
            UpdateTutorialProgress();
            if (_hudStatusText != null)
            {

                bool reviewing = _pendingBuild != PendingBuild.None;
                string hint = _buildViewOnly ? UiText.BuildViewHint :
                    _pendingBuild == PendingBuild.Terrain ? UiText.ReviewTerrainHint :
                    reviewing ? UiText.ReviewBuildHint : _activeTool switch
                {
                    BuildTool.Pan => _trafficRoad >= 0 ? UiText.TrafficTapRoad : SelectedOverlay == CityOverlayMode.FarmSoil ? UiText.FarmSoilLegend : UiText.PanHintV2,
                    BuildTool.Road => RoadHint,
                    BuildTool.Bridge => GetBridgeHint(),
                    BuildTool.FreeExitRamp or BuildTool.FreeEntranceRamp or BuildTool.UnifiedRamp => FreeRampHint,
                    BuildTool.ExitRamp or BuildTool.EntranceRamp => _rampAnchor.HasValue ? _rampQuote == RampQuote.Ready ? UiText.RampPrice(_rampCost) : UiText.RampError(_rampQuote) : UiText.RampHint,
                    BuildTool.Diamond => _diamondAnchor.HasValue ? UiText.DiamondError(_diamondQuote) : UiText.DiamondHint,
                    BuildTool.Overpass => !_bridgeStart.HasValue ? UiText.OverpassHint : UiText.OverpassStatus(_overpassQuote),
                    BuildTool.AvenueOverpass => !_bridgeStart.HasValue || _overpassQuote == OverpassQuote.Endpoints ?
                        UiText.AvenueOverpassHint : UiText.OverpassStatus(_overpassQuote),
                    BuildTool.TrafficLight => UiText.TrafficLightHint,
                    BuildTool.RoadEdit => _sidewalkRoad.HasValue ? UiText.SidewalkWidenHint : UiText.RoadEditHint,
                    BuildTool.Sidewalk => UiText.SidewalkDrawHint,
                    BuildTool.District => UiText.DistrictHint,
                    BuildTool.CustomPark or BuildTool.CustomPlaza => UiText.CustomParkHint,
                    BuildTool.BusRoute => UiText.BusRouteHint,
                    BuildTool.MetroRoute => UiText.MetroRouteHint,
                    BuildTool.Rail => _curveRails ? CurveHint : UiText.RailTrackHint,
                    BuildTool.RailYard => UiText.RailYardHint,
                    BuildTool.PortYard => UiText.PortYardHint,
                    BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute => UiText.RailRouteHint,
                    BuildTool.FerryRoute => UiText.FerryHint,
                    BuildTool.RaiseTerrain or BuildTool.LowerTerrain => UiText.TerraformHint,
                    BuildTool.LevelTerrain => UiText.LevelTerrainHint,
                    BuildTool.SlopeTerrain => UiText.SlopeTerrainHint,
                    BuildTool.SoftenTerrain => UiText.SoftenTerrainHint,
                    // A gas plant gets its name and price appended below, like other catalog buildings.
                    BuildTool.PowerPlant => _activeBuildingModel == BuildingModel.Default
                        ? $"Chạm đặt nhà máy · {CitySimulation.PowerPlantCost:N0}" : "Chạm đặt nhà máy",
                    BuildTool.Bulldoze => "Kéo qua các ô cần phá bỏ",
                    BuildTool.CivicService when _activeBuildingModel == BuildingModel.BusDepot => UiText.BusDepotHint,
                    BuildTool.CivicService when _activeBuildingModel == BuildingModel.ParkingLot => UiText.ParkingLotHint,
                    BuildTool.CivicService when _activeBuildingModel == BuildingModel.BusStop => UiText.BusStopHint,
                    BuildTool.CivicService when _activeBuildingModel == BuildingModel.MetroStation => UiText.MetroStationHint,
                    BuildTool.CivicService or BuildTool.RailFreightStation when _activeBuildingModel == BuildingModel.RailStation => UiText.RailStationHint,
                    BuildTool.School or BuildTool.CivicService or BuildTool.RailFreightStation => BuildingCatalog.NeedsShore(_activeBuildingModel)
                        ? GetShoreHint() : "Chạm để đặt công trình",
                    _ => UsingDeepZoning ? UiText.DeepZoneHint : "Chạm hoặc kéo để phân khu"
                };
                if (!_buildViewOnly && !reviewing && _activeBuildingModel != BuildingModel.Default)
                {
                    var item = BuildingCatalog.Get(_activeBuildingModel);
                    hint = _city.Money < item.Cost && Time.unscaledTime >= _shoreWarningUntil
                        ? $"Thiếu ngân sách · {item.Name} · ${item.Cost:N0}"
                        : $"{hint} · {item.Name} · ${item.Cost:N0}";
                }
                bool isBridge = _activeTool == BuildTool.Bridge || BuildingOverpass;
                bool hasCurvePreview = !reviewing && _curvePreviewEnd.HasValue;
                bool showStrokeCost = !reviewing && (hasCurvePreview ? _curvePreviewPath?.Count > 0
                    : isBridge ? HasBridgePrice : _stroke.Count > 0);
                if (showStrokeCost)
                {
                    if (!isBridge && !hasCurvePreview) RefreshStrokePreview();
                    UpdateStrokeCost();
                }
                else if (_strokeCostLabel.gameObject.activeSelf)
                {
                    _strokeCostLabel.gameObject.SetActive(false);
                    _shownStrokeCost = -1;
                }
                if (!reviewing && !UsingResidentialBrush && BlocksBuildingOnSlope && (Time.unscaledTime < _slopeWarningUntil ||
                    (_stroke.Count > 0 && IsSteepLot(_lastStrokeSample))))
                    hint = UiText.SlopeRoadOnly;
                string uxPrefix = GetUXStatusPrefix();
                if (uxPrefix != null) hint = $"{uxPrefix}  |  {hint}";
                if (_simSpeed <= 0f) hint = $"Đang tạm dừng  |  {hint}";
                if (_city.TicksInDebt > 0 && !_city.IsBankrupt)
                    hint = $"Cảnh báo phá sản: còn {CitySimulation.BankruptcyTicks - _city.TicksInDebt} lượt · Vay hoặc cắt giảm chi phí  |  {hint}";
                if (_city.IsBankrupt) ShowBankruptcy();
                string text = showStrokeCost ? "\u00a0" : hint;
                if (text == _lastHudText) return;
                _lastHudText = text;
                _hudStatusText.text = text;
            }
        }
    }
}
