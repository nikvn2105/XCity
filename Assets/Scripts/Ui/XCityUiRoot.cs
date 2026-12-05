using System;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#endif

namespace XCity
{
    // Hosts the UI Toolkit panel: one unit per iPhone point, content kept inside the safe area.
    internal sealed class XCityUiRoot : MonoBehaviour
    {
        internal const string PanelAsset = "XCityUiPanel";
        internal const string ThemeAsset = "UI/XCityTheme";

        private PanelSettings _settings;
        private Camera _camera;
        private bool _blurAllowed;
        private UiBlur _blur;
        private int _width, _height;
        private float _dpi;
        private Rect _safeArea;

        // Full screen: dialogs and their scrims.
        internal VisualElement Root { get; private set; }
        // Inside the safe area: HUD and panels.
        internal VisualElement Safe { get; private set; }
        // Full-screen and safe-area layers above the UI Toolkit HUD, for dialogs, menus and toasts.
        internal VisualElement Top { get; private set; }
        internal VisualElement TopSafe { get; private set; }
        internal float PixelsPerUnit { get; private set; } = 1f;
        // Raised for every UI Toolkit button click, so one place plays the click sound (UiAudio does it for uGUI).
        internal event Action ButtonClicked;

        internal static XCityUiRoot Create(Camera camera, Transform parent)
        {
            var host = new GameObject("XCityUi");
            host.SetActive(false);
            host.transform.SetParent(parent, false);
            var ui = host.AddComponent<XCityUiRoot>();
            ui._camera = camera;
            ui._settings = LoadPanelSettings();
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = ui._settings;
            host.SetActive(true);

            // Keep both layers in one visual tree so drawing and picking follow the same sibling order.
            var root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
            root.RegisterCallback<ClickEvent>(ui.OnClick);
            (ui.Root, ui.Safe) = Layer(root, "HUD");
            (ui.Top, ui.TopSafe) = Layer(root, "Screens");
            ui.Fit();
            return ui;
        }

        private static (VisualElement Root, VisualElement Safe) Layer(VisualElement document, string name)
        {
            var root = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            root.style.position = Position.Absolute;
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
            var safe = new VisualElement { name = "Safe", pickingMode = PickingMode.Ignore };
            safe.style.position = Position.Absolute;
            root.Add(safe);
            document.Add(root);
            return (root, safe);
        }

        private static PanelSettings LoadPanelSettings()
        {
            PanelSettings settings = null;
#if !UNITY_EDITOR
            // XCityUiBuildResources saves this copy at build time so the Player keeps the UI Toolkit shaders.
            settings = Resources.Load<PanelSettings>(PanelAsset);
            if (settings == null) Debug.LogError("XCity could not load the UI Toolkit panel settings.");
#endif
            if (settings == null) settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeAsset);
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.clearColor = false;
            return settings;
        }

        // Blur costs a few blits per frame, so it runs only at High graphics and while glass is on screen.
        internal void SetBlur(bool allowed) => _blurAllowed = allowed;

        private void Update()
        {
            Fit();
            bool wanted = _blurAllowed && GlassBackdrop.AnyAttached && _camera != null;
            if (wanted == (_blur != null)) return;
            if (wanted)
            {
                _blur = _camera.gameObject.AddComponent<UiBlur>();
                _blur.Changed += OnBlurChanged;
            }
            else
            {
                Destroy(_blur);
                _blur = null;
                GlassBackdrop.Source = null;
            }
        }

        private void OnClick(ClickEvent evt)
        {
            for (var element = evt.target as VisualElement; element != null; element = element.parent)
            {
                if (element is not Button) continue;
                ButtonClicked?.Invoke();
                return;
            }
        }

        private void OnBlurChanged() => GlassBackdrop.Source = _blur.Texture;

        private void Fit()
        {
            Rect safe = Screen.safeArea;
            float dpi = Screen.dpi;
            if (Screen.width == _width && Screen.height == _height && dpi == _dpi && safe == _safeArea) return;
            _width = Screen.width;
            _height = Screen.height;
            _dpi = dpi;
            _safeArea = safe;
            int nativeLongSide = Mathf.Max(Display.main.systemWidth, Display.main.systemHeight);
            PixelsPerUnit = UiScale.PixelsPerUnit(_width, _height, nativeLongSide, dpi, Application.isMobilePlatform);
            _settings.scale = PixelsPerUnit;
            var (left, top, right, bottom) = UiScale.SafeInsets(
                safe.x, safe.y, safe.width, safe.height, _width, _height, PixelsPerUnit);
            foreach (var area in new[] { Safe, TopSafe })
            {
                area.style.left = left;
                area.style.top = top;
                area.style.right = right;
                area.style.bottom = bottom;
            }
        }

        // screenPosition has its origin at the bottom left, like Input and uGUI.
        internal bool Covers(Vector2 screenPosition) => Covers(Root, screenPosition);

        private static bool Covers(VisualElement layer, Vector2 screenPosition)
        {
            IPanel panel = layer?.panel;
            if (panel == null) return false;
            var point = RuntimePanelUtils.ScreenToPanel(panel,
                new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            return panel.Pick(point) != null;
        }
    }

#if UNITY_EDITOR
    // A PanelSettings made with CreateInstance finds its shaders by name, which fails in a Player that never
    // referenced them. Saving one as an asset serializes the shader references so the build includes them.
    internal sealed class XCityUiBuildResources : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string PanelPath = "Assets/Resources/" + XCityUiRoot.PanelAsset + ".asset";
        private const string ThemePath = "Assets/Resources/" + XCityUiRoot.ThemeAsset + ".tss";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            // Replace any copy left behind by an interrupted build.
            if (AssetDatabase.LoadMainAssetAtPath(PanelPath) != null) AssetDatabase.DeleteAsset(PanelPath);
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (settings.themeStyleSheet == null)
                throw new BuildFailedException($"XCity UI theme is missing: {ThemePath}");
            AssetDatabase.CreateAsset(settings, PanelPath);
            AssetDatabase.SaveAssets();

            bool hasShader = false;
            var property = new SerializedObject(settings).GetIterator();
            while (property.Next(true))
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is Shader)
                    hasShader = true;
            if (!hasShader)
                throw new BuildFailedException("XCity UI panel settings saved no shader references.");
        }

        public void OnPostprocessBuild(BuildReport report) => AssetDatabase.DeleteAsset(PanelPath);
    }
#endif
}
