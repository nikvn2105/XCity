using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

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
        WaterSource,
        BusRoute,
        TrafficLight,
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
        SchoolExtensionV2, FarmExtensionV2, CampusExtensionV2,
        WaterPipe, PowerLine, Roundabout, TrumpetInterchange, CloverleafInterchange,
        MetroTunnel
    }

    public partial class XCityBootstrap : MonoBehaviour
    {
        private const int GridSize = CityBuildRules.GridSize;
        private const float CellSize = CityBuildRules.MetersPerCell;
        private const float TickInterval = GameClock.TickSeconds;
#if !XCITY_CAPTURE_PREVIEW
        private static string _previewOutput => null;
        private static bool OpeningPreview => false;
#endif

        private float _nextAutosave;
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

        private BuildingModel _activeBuildingModel;

        private Material _roadMat;
        private Material _waterMat;
        private Material _vertexColorMat;
        private Material _buildingMaterial;

        private Vector2 _gestureStart;
        private bool _panMoved;
        private Vector2 _lastPointerPos;
        private bool _isDragging;
        private bool _waitForTouchRelease;
        private int _activeFingerId = -1;
        private int _pinchFirstId = -1;
        private int _pinchSecondId = -1;
        private XCityUiRoot _ui;
        private float _visualTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
#if XCITY_CAPTURE_PREVIEW
            if (V2.RoadRibbonPreviewV2.TryStart()) return;
#endif
            if (HasActiveObject<XCityBootstrap>()) return;
            var host = new GameObject("XCityBootstrap");
            DontDestroyOnLoad(host);
            host.AddComponent<XCityBootstrap>();
        }

        private static bool HasActiveObject<T>() where T : UnityEngine.Object
        {
#if UNITY_6000_0_OR_NEWER
            return FindAnyObjectByType<T>() != null;
#else
            return FindObjectOfType<T>() != null;
#endif
        }

        private void Awake()
        {
#if XCITY_CAPTURE_PREVIEW
            _previewOutput = GetPreviewOutputArg();
#endif
            _nextAutosave = Time.unscaledTime + 15f;
            InstallRealTerrainCatalog();
            CreateMaterials();
            SetupEnvironment();
            LoadDisplaySettings();
            SetupCamera();
            _weather = new WeatherSystem(_cam.transform, transform);
            _timelapse = new CityTimelapseSystem();
            if (_worldV2 != null) _timelapse.RestoreFromCity(_worldV2.City);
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
            else if (CrashLog.TakeStartupNotice()) ShowCrashLogToast(UiText.CrashLogPreviousSession, ChipKind.Warning);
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
            _worldV2.VehicleBudget = int.MaxValue;
            _worldV2.GraphicsLevel = _graphicsLevel;
            _worldV2.DetailDistance = _detailDistance;
            _simSpeed = Mathf.Clamp(city.Clock.Speed, 0, 3);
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
            var listener = camObj.AddComponent<AudioListener>();
            _audio = new XCityAudioSystem(transform, listener, _previewOutput != null);
            _audio.SetFestivalWorld(_worldV2);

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
            bool following = IsFollowing;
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
            float maxBound = CameraWorldSpan;
            if (worldX < 0f || worldZ < 0f || worldX > maxBound || worldZ > maxBound)
                return WaterSurface.SeaLevel;
            if (_worldV2 != null) return Mathf.Max(0, _worldV2.City.Terrain.SampleHeight(worldX, worldZ));
            return Mathf.Max(WaterSurface.SeaLevel, 0f);
        }

        private void SetupHUD()
        {
            if (!HasActiveObject<EventSystem>())
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
            _ui = XCityUiRoot.Create(_cam, transform);
            _ui.SetBlur(_graphicsLevel >= 2);
            _ui.ButtonClicked += () => _audio?.PlayClick();

            SetupHudLayer();
            SetupBuildBar();
            SetupCameraCluster();
            SetupCurvatureControls();
            SetupInfoView();
            SetupTutorial();
            SelectTool(BuildTool.Pan);
            RefreshHUD();
        }


        private void Update()
        {
            if (SettingsOpen) RefreshCrashLogCount();
            if (MainMenuOpen)
            {
                UpdateMainMenu();
                OrbitMenuCamera();
                UpdateToasts();
                UpdateFpsCounter();
                return;
            }
            if (_worldV2 != null) { UpdateWorldV2(); return; }

        }

        private bool _mouseOrbiting;
        private Vector2 _mouseOrbitLastPos;
        private float _lastNonZeroSimSpeed = 1f;

        private bool IsTextFieldFocused()
        {
            var focused = _ui?.Top?.panel?.focusController?.focusedElement as VisualElement;
            if (focused == null) return false;
            return focused is TextField || focused.GetFirstAncestorOfType<TextField>() != null;
        }

        private bool WorldInputModalOpen
        {
            get
            {
                if (_timelapsePlayerOpen) return true;
                // ModalScreen and the world map attach their scrims directly to the top layer.
                var top = _ui?.Top;
                if (top == null) return false;
                for (int i = 0; i < top.childCount; i++)
                    if (top[i].ClassListContains("x-scrim")) return true;
                return false;
            }
        }

        private void HandleInput()
        {
            if (WorldInputModalOpen)
            {
                _mouseOrbiting = false;
                if (_isDragging || _activeFingerId >= 0) CancelGesture();
                _pinchFirstId = _pinchSecondId = -1;
                StopCameraInertia();
                return;
            }
            if (Input.touchCount > 0)
            {
                _mouseOrbiting = false;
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

            if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
            {
                if (!IsPointerOverUI(Input.mousePosition))
                {
                    _mouseOrbiting = true;
                    _mouseOrbitLastPos = Input.mousePosition;
                    StopCameraInertia();
                }
            }
            else if (_mouseOrbiting && (Input.GetMouseButton(1) || Input.GetMouseButton(2)))
            {
                Vector2 now = Input.mousePosition;
                Vector2 delta = now - _mouseOrbitLastPos;
                _mouseOrbitLastPos = now;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    float sens = 0.25f * _cameraSensitivity / 100f;
                    TurnInPlace(delta.x * sens, -delta.y * sens);
                }
            }
            else if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2))
            {
                _mouseOrbiting = false;
            }

            if (!_mouseOrbiting)
            {
                if (Input.GetMouseButtonDown(0)) BeginGesture(Input.mousePosition);
                else if (Input.GetMouseButtonUp(0)) EndGesture(Input.mousePosition);
                else if (Input.GetMouseButton(0)) ContinueGesture(Input.mousePosition);
                else if (Input.mousePresent && _transferSourceV2.IsValid && !_transferPinnedV2 && !IsPointerOverUI(Input.mousePosition))
                    PreviewTransferAtScreenV2(Input.mousePosition);
            }

            float scroll = Input.mouseScrollDelta.y;
            if (!_driverView && Mathf.Abs(scroll) > 0.01f && !IsPointerOverUI(Input.mousePosition))
            {
                float step = Mathf.Max(3f, _camDistance * 0.12f);
                _camDistance = Mathf.Clamp(_camDistance - scroll * step, MinCamDistance, MaxCamDistance);
                UpdateCameraTransform();
            }

            HandleDesktopKeyboardShortcuts();
        }

        private void HandleDesktopKeyboardShortcuts()
        {
            if (MainMenuOpen || IsTextFieldFocused()) return;

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            if (ctrl) return;

            float dt = Time.unscaledDeltaTime;
            if (!_driverView && dt > 0f)
            {
                float kx = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
                float ky = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
                if (kx != 0f || ky != 0f)
                {
                    ClearFollow();
                    StopCameraInertia();
                    float panPx = 420f * dt;
                    PanCamera(new Vector2(-kx * panPx, -ky * panPx));
                    UpdateCameraTransform();
                }

                float rot = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
                if (rot != 0f)
                {
                    StopCameraInertia();
                    TurnInPlace(rot * 90f * dt, 0f);
                }
            }

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (_simSpeed > 0f)
                {
                    _lastNonZeroSimSpeed = _simSpeed;
                    SetSimSpeed(0f);
                }
                else
                {
                    SetSimSpeed(_lastNonZeroSimSpeed > 0f ? _lastNonZeroSimSpeed : 1f);
                }
            }
            else if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                _lastNonZeroSimSpeed = 1f;
                SetSimSpeed(1f);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                _lastNonZeroSimSpeed = 2f;
                SetSimSpeed(2f);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                _lastNonZeroSimSpeed = 3f;
                SetSimSpeed(3f);
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_extraBuildTool != ExtraBuildBarTool.None) DeactivateExtraBuildTool();
                else if (CityFeedOpen) ToggleCityFeed();
                else if (_openBuildCategory != null) CloseBuildPicker();
                else if (_transferSourceV2.IsValid) CancelWorldGestureV2();
                else if (_infoOpen) CloseInfoView();
                else if (_activeTool != BuildTool.Pan)
                {
                    CancelWorldGestureV2();
                    SelectTool(BuildTool.Pan);
                }
            }
            else if (Input.GetKeyDown(KeyCode.B))
            {
                SelectTool(_activeTool == BuildTool.Bulldoze ? BuildTool.Pan : BuildTool.Bulldoze);
            }
            else if (Input.GetKeyDown(KeyCode.I))
            {
                ToggleBuildPicker(_overlayCategory);
            }
        }

        private void HandleTouch()
        {
            int joystickTouchId = _cameraRing?.FingerId ?? int.MinValue;
            int heightTouchId = _cameraHeightSlider?.FingerId ?? int.MinValue;
            int zoomTouchId = _cameraZoomSlider?.FingerId ?? int.MinValue;
            int activeCount = 0;
            Touch first = default, second = default;
            Touch? singleEndedOrCanceled = null;

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId == joystickTouchId || touch.fingerId == heightTouchId ||
                    touch.fingerId == zoomTouchId) continue;
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    if (touch.fingerId == _activeFingerId)
                        singleEndedOrCanceled = touch;
                    continue;
                }
                if (activeCount == 0) first = touch;
                else if (activeCount == 1) second = touch;
                activeCount++;
            }

            HandleWorldTouches(activeCount, first, second, singleEndedOrCanceled);
        }

        private void HandleWorldTouches(int activeCount, Touch first, Touch second, Touch? singleEndedOrCanceled)
        {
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

                if (_transferSourceV2.IsValid)
                {
                    _isDragging = false;
                    _activeFingerId = -1;
                }
                else CancelGesture();
                if (continuing)
                    ContinueTwoFingerGesture(first, second);
                else
                    BeginTwoFingerGesture(first, second);

                _pinchFirstId = first.fingerId;
                _pinchSecondId = second.fingerId;
                return;
            }

            bool remainingPinchFinger = first.phase != TouchPhase.Began &&
                (first.fingerId == _pinchFirstId || first.fingerId == _pinchSecondId);
            _pinchFirstId = -1;
            _pinchSecondId = -1;

            if (activeCount == 0)
            {
                if (singleEndedOrCanceled is Touch ended && _isDragging && !_waitForTouchRelease)
                {
                    if (ended.phase == TouchPhase.Canceled) CancelGesture();
                    else EndGesture(ended.position);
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
                if (PanToolV2 && remainingPinchFinger)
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
            Vector2 delta = position - _lastPointerPos;
            if (_driverView)
            {
                float limit = FirstPersonLookYawLimit;
                _driverLookYaw = Mathf.Clamp(_driverLookYaw + delta.x * 0.18f, -limit, limit);
                return true;
            }
            ClearFollow();
            PanCamera(delta);
            TrackPanVelocity(delta);
            UpdateCameraTransform();
            return true;
        }

        private bool IsPanMovement(Vector2 position)
        {
            float threshold = 8f * Screen.height / 720f;
            return (position - _gestureStart).sqrMagnitude > threshold * threshold;
        }

        private void EndGesture(Vector2 position) => EndWorldGestureV2(position);

        private void CancelGesture()
        {
            CancelWorldGestureV2();
            _isDragging = false;
            _activeFingerId = -1;
        }

        private bool IsPointerOverUI(Vector2 position) => _ui.Covers(position);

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
                if (!MainMenuOpen || !_worldV2.City.Camera.Valid)
                    _worldV2.City.Camera = CaptureSavedCamera();
                _timelapse?.SyncToCity(_worldV2.City);
                if (!background) return WriteV2(_storeV2, _worldV2.City, _activeCityName);
                WriteV2InBackground(_storeV2, _worldV2.City, _activeCityName);
            }
            return true;
        }

        private V2.SavedCamera CaptureSavedCamera()
        {
            float worldSize = CameraWorldSpan;
            Vector3 target = _camTarget;
            if (!float.IsFinite(target.x) || !float.IsFinite(target.z))
            {
                V2.Vec2 start = _worldV2 != null ? _worldV2.City.Terrain.StartPosition : default;
                if (start.LengthSq == 0) start = new V2.Vec2(595f, 500f);
                target = new Vector3(start.X, FocusSurfaceY(start.X, start.Z), start.Z);
            }
            else
            {
                target.x = Mathf.Clamp(target.x, 0f, worldSize);
                target.z = Mathf.Clamp(target.z, 0f, worldSize);
                float surfaceY = FocusSurfaceY(target.x, target.z);
                target.y = float.IsFinite(target.y) ? Mathf.Max(target.y, surfaceY) : surfaceY;
            }

            float yaw = float.IsFinite(_camYaw) ? Mathf.Repeat(_camYaw, 360f) : 45f;
            float pitch = float.IsFinite(_camPitch) ? Mathf.Clamp(_camPitch, MinCamPitch, MaxCamPitch) : 48f;
            float distance = float.IsFinite(_camDistance) ? Mathf.Clamp(_camDistance, MinCamDistance, MaxCamDistance) : 42f;
            return V2.SavedCamera.Create(new V2.Vec3(target.x, target.y, target.z), yaw, pitch, distance);
        }


        private void LateUpdate()
        {
            if (_previewOutput == null)
            {
                if (_simSpeed > 0f || MainMenuOpen) _visualTime += Time.deltaTime;
                Shader.SetGlobalFloat("_XCityTime", _visualTime);
            }
            SyncHud();
            SyncBuildingStylePickerVisibility();
            SyncRoadQuickToolbarVisibilityV2();
            if (!MainMenuOpen) UpdateAgentFollowV2();
            if (_worldV2 != null) DrawWorldV2();
            if (_settingsOpen && _settingsTab == 2) RefreshAudioMoodLabel();
        }

        private void OnDestroy()
        {
            DisposeBuildingTransferV2();
            ClearRoadGhostV2();
            if (_ghostMaterialV2 != null) Destroy(_ghostMaterialV2);
            _zonePreviewV2?.Dispose();
            _terrainGhostV2?.Dispose();
            if (_annexMesh != null) Destroy(_annexMesh);
            if (_campusGuideMaterial != null) Destroy(_campusGuideMaterial);
            if (_reviewGuideMaterialV2 != null) Destroy(_reviewGuideMaterialV2);
            if (_buildingGhostMaterialV2 != null) Destroy(_buildingGhostMaterialV2);
            if (_buildingGhostMeshV2 != null) Destroy(_buildingGhostMeshV2);
            _worldV2?.Dispose();
            _timelapse?.Dispose();
            DisposeWeather();
            _audio?.Dispose();
            Destroy(_vertexColorMat);
            Destroy(_waterMat);
            Destroy(_worldMapTexture);
            Destroy(_roadMat);
            Destroy(_buildingMaterial);
            // DontSave survives the "new city" scene reload, so it must be freed by hand.
            if (_skyMat != null) Destroy(_skyMat);
        }


        private void RefreshHUD()
        {
            if (_worldV2 != null) RefreshHudV2();
        }
    }
}
