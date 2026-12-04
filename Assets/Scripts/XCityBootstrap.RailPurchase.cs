using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _railOrderBuy, _railOrderSlot;
        private GameObject _railOrderPanel;
        private Text _railOrderEngineLabel, _railOrderWagonLabel, _railOrderQuoteLabel;
        private Text _railOrderSlotLabel, _railOrderBuyLabel;
        private int _railOrderWagons = 2;
        private bool _railOrderSecond;
        private RailEngine _railOrderEngine = RailEngine.Light;

        private void OpenRailPurchase()
        {
            _railOrderSecond = false;
            _railOrderEngine = RailEngine.Light;
            _railOrderWagons = 2;
            EnsureRailPurchasePanel();
            _railOrderPanel.SetActive(true);
            RefreshRailPurchase();
        }

        private void EnsureRailPurchasePanel()
        {
            if (_railOrderPanel != null) return;
            _railOrderPanel = CreatePanel(_safeAreaRoot, "RailPurchase", Vector2.one, Vector2.one,
                new Vector2(-356, -464), new Vector2(-12, -92), UiTheme.Panel);
            Transform panel = _railOrderPanel.transform;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 4;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var header = BuildRect(panel, "Header", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            FixHeight(header.gameObject, UiTheme.MinTouch);
            BuildLabel(header, UiText.RailBuy, UiTheme.BodySize, Vector2.zero, Vector2.one,
                Vector2.zero, new Vector2(-UiTheme.MinTouch, 0), TextAnchor.MiddleLeft);
            var close = BuildButton(header, "Close", Vector2.right, Vector2.one,
                new Vector2(-UiTheme.MinTouch, 0), Vector2.zero);
            BuildLabel(close.transform, "×", UiTheme.BodySize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            close.onClick.AddListener(() => SelectTool(BuildTool.Pan));

            Add(UiText.RailChooseDestination, CloseRailPurchase, out _);
            _railOrderSlot = Add("", () =>
            {
                _railOrderSecond = !_railOrderSecond;
                RefreshRailPurchase();
            }, out _railOrderSlotLabel);
            Add("", () =>
            {
                _railOrderEngine = _railOrderEngine == RailEngine.Heavy ? RailEngine.Light : (RailEngine)((int)_railOrderEngine + 1);
                _railOrderWagons = Mathf.Min(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
                RefreshRailPurchase();
            }, out _railOrderEngineLabel);
            Add("", () =>
            {
                _railOrderWagons = _railOrderWagons % TransportRules.RailWagonLimit(_railOrderEngine) + 1;
                RefreshRailPurchase();
            }, out _railOrderWagonLabel);
            _railOrderQuoteLabel = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.MiddleLeft);
            FixHeight(_railOrderQuoteLabel.gameObject, 64);
            _railOrderBuy = Add(UiText.RailBuy, ConfirmRailPurchase, out _railOrderBuyLabel);

            static void FixHeight(GameObject item, float height)
            {
                var size = item.AddComponent<LayoutElement>();
                size.minHeight = size.preferredHeight = height;
            }

            Button Add(string label, UnityEngine.Events.UnityAction action, out Text text)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                FixHeight(button.gameObject, UiTheme.MinTouch);
                text = BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(4, 2), new Vector2(-4, -2));
                button.onClick.AddListener(action);
                return button;
            }
        }

        private void RefreshRailPurchase()
        {
            if (_railOrderPanel == null || !_railOrderPanel.activeSelf) return;
            var quote = _worldV2.City.QuotePassengerTrain(_actionOwnerV2, _destinationV2, _railOrderEngine,
                _railOrderWagons, _railOrderSecond, out var engine);
            _railOrderEngineLabel.text = UiText.RailEngineName(_railOrderEngine);
            _railOrderWagonLabel.text = UiText.PassengerWagons(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
            _railOrderSlotLabel.text = UiText.RailConsistLabel(_railOrderSecond, engine);
            _railOrderBuyLabel.text = UiText.RailBuyAction(_railOrderSecond, engine);
            _railOrderQuoteLabel.text = UiText.PassengerQuote(quote);
            _railOrderBuy.interactable = quote.Issue == RailPurchaseIssue.Ready;
        }

        private void ConfirmRailPurchase()
        {
            var city = _worldV2.City;
            if (!city.TryBuyPassengerTrain(_actionOwnerV2, _destinationV2, _railOrderEngine, _railOrderWagons, _railOrderSecond))
            {
                RefreshRailPurchase();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBuild();
            SelectTool(BuildTool.Pan);
            if (city.Buildings.TryGet(_actionOwnerV2, out var station)) InspectV2(station.Footprint.Center);
            RefreshHUD();
        }

        private void CloseRailPurchase()
        {
            if (_railOrderPanel != null) _railOrderPanel.SetActive(false);
        }
    }
}
