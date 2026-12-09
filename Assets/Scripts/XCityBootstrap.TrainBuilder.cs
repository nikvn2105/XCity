using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    // Train Builder modal ("Ráp tàu"): select a locomotive, add/remove mode-filtered cars, review live platform/cost
    // constraints, and purchase/dispatch a new SavedTrainConsist onto a rail route.
    public partial class XCityBootstrap
    {
        private static readonly RailStockId[] TrainBuilderLocomotives =
        {
            RailStockId.LocomotiveShunter,
            RailStockId.LocomotiveDiesel,
            RailStockId.LocomotiveElectric
        };

        private static readonly RailStockId[] TrainBuilderPassengerCars =
        {
            RailStockId.PassengerHardSeat,
            RailStockId.PassengerSoftAc,
            RailStockId.PassengerSleeper
        };

        private static readonly RailStockId[] TrainBuilderFreightCars =
        {
            RailStockId.FreightOpen,
            RailStockId.FreightTanker,
            RailStockId.FreightContainer
        };

        private sealed class TrainBuilderLocoCard
        {
            public RailStockId StockId;
            public Button Root;
            public Label Title;
            public Label Meta;
        }

        private sealed class TrainBuilderCarRow
        {
            public RailStockId StockId;
            public VisualElement Root;
            public Label Title;
            public Label Meta;
            public Button MinusButton;
            public Label CountLabel;
            public Button PlusButton;
        }

        private ModalScreen _trainBuilderScreen;
        private Label _tbRouteSubtitle;
        private readonly TrainBuilderLocoCard[] _tbLocoCards = new TrainBuilderLocoCard[TrainBuilderLocomotives.Length];
        private readonly TrainBuilderCarRow[] _tbCarRows = new TrainBuilderCarRow[3];
        private Label _tbSummaryLength;
        private Label _tbSummaryCost;
        private Label _tbSummaryUpkeep;
        private Label _tbSummaryCapacity;
        private Label _tbSummaryCars;
        private Label _tbReasonLabel;
        private Button _tbBackButton;
        private Button _tbBuyButton;

        private EntityId _tbRouteId;
        private TransitModeV2 _tbRouteMode;
        private string _tbRouteName = "";
        private RailStockId _tbSelectedLoco = RailStockId.LocomotiveDiesel;
        private readonly List<RailStockId> _tbCars = new List<RailStockId>(RailStockCatalog.MaxCarsPerTrain);
        private readonly StringBuilder _railConsistSb = new StringBuilder(96);
        private bool _tbReturnToInspectorRoute;

        private bool TrainBuilderOpen => _trainBuilderScreen != null && _trainBuilderScreen.Shown;

        private string FormatConsistCarBreakdown(IReadOnlyList<RailStockId> cars)
        {
            if (cars == null || cars.Count == 0) return "";
            Span<int> counts = stackalloc int[RailStockCatalog.ModelCount];
            for (int i = 0; i < cars.Count; i++)
            {
                int idx = (int)cars[i];
                if ((uint)idx < (uint)counts.Length) counts[idx]++;
            }
            _railConsistSb.Clear();
            bool first = true;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= 0) continue;
                if (!first) _railConsistSb.Append(", ");
                _railConsistSb.Append(UiText.RailConsistCarSegment(counts[i], (RailStockId)i));
                first = false;
            }
            return _railConsistSb.ToString();
        }

        private void OpenTrainBuilder(EntityId routeId, bool returnToInspectorRoute = false)
        {
            if (_worldV2 == null) return;
            var transit = _worldV2.City.Transit;
            if (!transit.TryGetRoute(routeId, out var route)) return;
            var mode = (TransitModeV2)route.Mode;
            if (!IsRailRouteMode(mode)) return;

            if (_trainBuilderScreen == null) BuildTrainBuilderScreen();

            _tbRouteId = routeId;
            _tbRouteMode = mode;
            _tbRouteName = string.IsNullOrEmpty(route.Name) ? UiText.RouteName(mode, 1) : route.Name;
            _tbReturnToInspectorRoute = returnToInspectorRoute;
            _tbSelectedLoco = RailStockId.LocomotiveDiesel;
            _tbCars.Clear();

            // Pre-select a sensible starter car matching route mode so the player sees a ready consist immediately.
            var defaultCar = mode == TransitModeV2.RailFreight
                ? RailStockId.FreightOpen
                : RailStockId.PassengerHardSeat;
            _tbCars.Add(defaultCar);

            ConfigureTrainBuilderCarsForMode(mode);
            RefreshTrainBuilderView();

            if (!TrainBuilderOpen) _trainBuilderScreen.Show();
            _audio?.PlayPanel(true);
            _toastRoot?.BringToFront();
        }

        private void CloseTrainBuilder()
        {
            if (!TrainBuilderOpen) return;
            _trainBuilderScreen.Hide();
            _audio?.PlayPanel(false);
            if (_tbReturnToInspectorRoute && _worldV2 != null &&
                _worldV2.City.Transit.TryGetRoute(_tbRouteId, out var route))
            {
                string name = string.IsNullOrEmpty(route.Name)
                    ? UiText.RouteName((TransitModeV2)route.Mode, 1)
                    : route.Name;
                ShowRouteInfoV2(route, name);
            }
            else if (BudgetOpen && _budgetPage == TransitPage)
            {
                RefreshTransitManagerPage(force: true);
            }
        }

        private void BuildTrainBuilderScreen()
        {
            _trainBuilderScreen = new ModalScreen(_ui, "x-train-builder", CloseTrainBuilder);
            var panel = _trainBuilderScreen.Panel;

            var titleWrap = PanelKit.Box("x-tb__title-wrap");
            titleWrap.Add(XUi.Text(UiText.RailTrainBuilderTitle, XUi.Title));
            _tbRouteSubtitle = XUi.Text("", XUi.Secondary);
            _tbRouteSubtitle.AddToClassList("x-ellipsis");
            titleWrap.Add(_tbRouteSubtitle);
            panel.Add(PanelKit.Header(titleWrap, CloseTrainBuilder));

            var scroll = PanelKit.Scroll("x-train-builder__scroll");
            panel.Add(scroll);

            // Locomotive section
            PanelKit.Section(scroll, UiText.RailLocomotiveSection);
            var locoGrid = PanelKit.Box("x-tb__loco-grid");
            scroll.Add(locoGrid);
            for (int i = 0; i < TrainBuilderLocomotives.Length; i++)
            {
                var stockId = TrainBuilderLocomotives[i];
                ref readonly var spec = ref RailStockCatalog.Spec(stockId);
                var card = new TrainBuilderLocoCard { StockId = stockId };
                card.Root = XUi.Styled(new Button(() => SelectTrainBuilderLocomotive(stockId)), "x-tb-loco");
                card.Title = XUi.Text(UiText.RailStockName(stockId), XUi.Body);
                card.Title.AddToClassList("x-tb-loco__title");
                card.Meta = XUi.Text(
                    UiText.RailLocoCardMeta(spec.Cost, spec.MaxSpeedKmh, spec.MaxCars, spec.Upkeep),
                    XUi.Secondary);
                card.Meta.AddToClassList("x-tb-loco__meta");
                card.Root.Add(card.Title);
                card.Root.Add(card.Meta);
                locoGrid.Add(card.Root);
                _tbLocoCards[i] = card;
            }

            // Car section (strictly filtered by route mode)
            PanelKit.Section(scroll, UiText.RailCarsSection);
            var carList = PanelKit.Box("x-tb__car-list");
            scroll.Add(carList);
            for (int i = 0; i < _tbCarRows.Length; i++)
            {
                int slot = i;
                var row = new TrainBuilderCarRow();
                row.Root = PanelKit.Box("x-tb-car");

                var info = PanelKit.Box("x-tb-car__info");
                row.Title = XUi.Text("", XUi.Body);
                row.Title.AddToClassList("x-tb-car__title");
                row.Meta = XUi.Text("", XUi.Secondary);
                row.Meta.AddToClassList("x-tb-car__meta");
                info.Add(row.Title);
                info.Add(row.Meta);
                row.Root.Add(info);

                var controls = PanelKit.Box("x-tb-car__controls");
                row.MinusButton = XUi.Button(UiText.RailStepperMinus, () => AdjustTrainBuilderCar(slot, -1), ButtonKind.Secondary);
                row.MinusButton.AddToClassList("x-tb-stepper");
                row.CountLabel = XUi.Text("0", XUi.Number);
                row.CountLabel.AddToClassList("x-tb-car__count");
                row.PlusButton = XUi.Button(UiText.RailStepperPlus, () => AdjustTrainBuilderCar(slot, 1), ButtonKind.Secondary);
                row.PlusButton.AddToClassList("x-tb-stepper");
                controls.Add(row.MinusButton);
                controls.Add(row.CountLabel);
                controls.Add(row.PlusButton);
                row.Root.Add(controls);

                carList.Add(row.Root);
                _tbCarRows[i] = row;
            }

            // Fixed footer: live summary strip + validation reason + Back/Buy actions
            var footer = PanelKit.Box("x-tb__footer");
            panel.Add(footer);

            var summary = PanelKit.Box("x-tb__summary");
            _tbSummaryLength = AddSummaryPill(summary);
            _tbSummaryCars = AddSummaryPill(summary);
            _tbSummaryCapacity = AddSummaryPill(summary);
            _tbSummaryCost = AddSummaryPill(summary);
            _tbSummaryUpkeep = AddSummaryPill(summary);
            footer.Add(summary);

            _tbReasonLabel = XUi.Text("", XUi.Secondary);
            _tbReasonLabel.AddToClassList("x-tb__reason");
            _tbReasonLabel.AddToClassList("x-text--warning");
            footer.Add(_tbReasonLabel);

            var actions = PanelKit.Box("x-tb__actions");
            _tbBackButton = XUi.Button(UiText.RailBackButton, CloseTrainBuilder, ButtonKind.Secondary);
            _tbBackButton.AddToClassList("x-tb__action-btn");
            _tbBuyButton = XUi.Button(UiText.RailBuyTrainButton(0), PurchaseTrainBuilderConsist, ButtonKind.Primary);
            _tbBuyButton.AddToClassList("x-tb__action-btn");
            actions.Add(_tbBackButton);
            actions.Add(_tbBuyButton);
            footer.Add(actions);

            static Label AddSummaryPill(VisualElement parent)
            {
                var label = XUi.Text("", XUi.Caption);
                label.AddToClassList("x-tb__pill");
                parent.Add(label);
                return label;
            }
        }

        private void ConfigureTrainBuilderCarsForMode(TransitModeV2 mode)
        {
            var allowed = mode == TransitModeV2.RailFreight ? TrainBuilderFreightCars : TrainBuilderPassengerCars;
            for (int i = 0; i < _tbCarRows.Length; i++)
            {
                var row = _tbCarRows[i];
                var stockId = allowed[i];
                row.StockId = stockId;
                ref readonly var spec = ref RailStockCatalog.Spec(stockId);
                row.Title.text = UiText.RailStockName(stockId);
                row.Meta.text = mode == TransitModeV2.RailFreight
                    ? UiText.RailFreightCarMeta(spec.Length, spec.CargoCapacity, spec.Cost, spec.Upkeep)
                    : UiText.RailPassengerCarMeta(spec.Length, spec.PassengerCapacity, spec.FareMultiplier, spec.Cost, spec.Upkeep);
            }
        }

        private void SelectTrainBuilderLocomotive(RailStockId locoId)
        {
            if (_tbSelectedLoco == locoId) return;
            _tbSelectedLoco = locoId;
            RailStockCatalog.ClampCarsForLocomotive(locoId, _tbCars);
            _audio?.PlayBuild();
            RefreshTrainBuilderView();
        }

        private void AdjustTrainBuilderCar(int slotIndex, int delta)
        {
            if ((uint)slotIndex >= (uint)_tbCarRows.Length) return;
            var carId = _tbCarRows[slotIndex].StockId;
            if (!RailStockCatalog.IsCarAllowedForMode(_tbRouteMode, carId)) return;

            int maxCars = Math.Min(RailStockCatalog.MaxCarsPerTrain, RailStockCatalog.MaxCars(_tbSelectedLoco));
            if (delta > 0)
            {
                if (_tbCars.Count >= maxCars) return;
                _tbCars.Add(carId);
            }
            else if (delta < 0)
            {
                int removeIdx = -1;
                for (int i = _tbCars.Count - 1; i >= 0; i--)
                {
                    if (_tbCars[i] == carId)
                    {
                        removeIdx = i;
                        break;
                    }
                }
                if (removeIdx < 0) return;
                _tbCars.RemoveAt(removeIdx);
            }
            _audio?.PlayBuild();
            RefreshTrainBuilderView();
        }

        private void RefreshTrainBuilderView()
        {
            if (_worldV2 == null || _trainBuilderScreen == null) return;
            var transit = _worldV2.City.Transit;
            var economy = _worldV2.City.Economy;
            bool freight = _tbRouteMode == TransitModeV2.RailFreight;

            _tbRouteSubtitle.text = $"{_tbRouteName} · {UiText.TransitModeLabel(_tbRouteMode)}";

            int maxCars = Math.Min(RailStockCatalog.MaxCarsPerTrain, RailStockCatalog.MaxCars(_tbSelectedLoco));
            for (int i = 0; i < _tbLocoCards.Length; i++)
            {
                bool selected = _tbLocoCards[i].StockId == _tbSelectedLoco;
                _tbLocoCards[i].Root.EnableInClassList("x-tb-loco--selected", selected);
            }

            Span<int> counts = stackalloc int[RailStockCatalog.ModelCount];
            for (int i = 0; i < _tbCars.Count; i++)
            {
                int idx = (int)_tbCars[i];
                if ((uint)idx < (uint)counts.Length) counts[idx]++;
            }

            for (int i = 0; i < _tbCarRows.Length; i++)
            {
                var row = _tbCarRows[i];
                int count = counts[(int)row.StockId];
                row.CountLabel.text = count.ToString();
                row.MinusButton.SetEnabled(count > 0);
                row.PlusButton.SetEnabled(_tbCars.Count < maxCars);
            }

            float trainLen = RailStockCatalog.ComputeTrainLength(_tbSelectedLoco, _tbCars);
            float shortestPlatform = transit.ShortestPlatformLength(_tbRouteId);
            bool overPlatform = float.IsFinite(shortestPlatform) && trainLen > shortestPlatform;
            int cost = RailStockCatalog.ComputeTrainPrice(_tbSelectedLoco, _tbCars);
            int upkeep = RailStockCatalog.ComputeTrainUpkeep(_tbSelectedLoco, _tbCars);
            int capacity = freight
                ? RailStockCatalog.ComputeCargoCapacity(_tbCars)
                : RailStockCatalog.ComputePassengerCapacity(_tbCars);
            bool overBudget = economy.AvailableFunds < cost;

            _tbSummaryLength.text = UiText.RailSummaryLength(trainLen, shortestPlatform);
            _tbSummaryLength.EnableInClassList("x-text--danger", overPlatform);
            _tbSummaryLength.EnableInClassList("x-tb__pill--danger", overPlatform);

            _tbSummaryCars.text = UiText.RailSummaryCars(_tbCars.Count, maxCars);
            _tbSummaryCapacity.text = UiText.RailSummaryCapacity(capacity, freight);

            _tbSummaryCost.text = UiText.RailSummaryCost(cost);
            _tbSummaryCost.EnableInClassList("x-text--danger", overBudget);
            _tbSummaryCost.EnableInClassList("x-tb__pill--danger", overBudget);

            _tbSummaryUpkeep.text = UiText.RailSummaryUpkeep(upkeep);

            bool canBuy = economy.CanBuyTrainConsist(transit, _tbRouteId, _tbSelectedLoco, _tbCars, out _, out var issue);
            _tbBuyButton.text = UiText.RailBuyTrainButton(cost);
            _tbBuyButton.SetEnabled(canBuy);

            PanelKit.Show(_tbReasonLabel, !canBuy);
            if (!canBuy)
            {
                _tbReasonLabel.text = UiText.RailConsistIssueReason(issue, trainLen, shortestPlatform, maxCars, cost);
                _tbReasonLabel.EnableInClassList("x-text--danger",
                    issue == RailConsistIssue.ExceedsPlatformLength || issue == RailConsistIssue.InsufficientFunds);
            }
        }

        private void PurchaseTrainBuilderConsist()
        {
            if (_worldV2 == null) return;
            var transit = _worldV2.City.Transit;
            var economy = _worldV2.City.Economy;
            if (!economy.TryBuyTrainConsist(transit, _tbRouteId, _tbSelectedLoco, _tbCars, out _, out int cost, out var issue))
            {
                float trainLen = RailStockCatalog.ComputeTrainLength(_tbSelectedLoco, _tbCars);
                float shortestPlatform = transit.ShortestPlatformLength(_tbRouteId);
                int maxCars = Math.Min(RailStockCatalog.MaxCarsPerTrain, RailStockCatalog.MaxCars(_tbSelectedLoco));
                ShowToast(UiText.RailConsistIssueReason(issue, trainLen, shortestPlatform, maxCars, cost), ChipKind.Warning, UiIcon.Info);
                RefreshTrainBuilderView();
                return;
            }

            _cityDirty = true;
            _audio?.PlayBuild();
            XCityHaptics.Build();
            ShowToast(UiText.RailTrainBought(cost), ChipKind.Good, UiIcon.Info);
            CloseTrainBuilder();
            RefreshTopBarV2();
            RefreshHUD();
        }
    }
}
