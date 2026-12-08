using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly CityPolicy[] Policies =
        {
            CityPolicy.TaxIncentive,
            CityPolicy.Recycling,
            CityPolicy.NoHeavyTraffic,
            CityPolicy.FreePublicTransit,
            CityPolicy.HighTechFocus,
            CityPolicy.GreenConservation,
            CityPolicy.HighRiseBan,
            CityPolicy.SmallBusinessBoost
        };
        private const string GlobalPoliciesLabel = "Toàn thành phố";
        private readonly List<V2.EntityId> _policyIds = new List<V2.EntityId>();
        private readonly List<(Button Button, VisualElement Color, Label Name)> _policyRows =
            new List<(Button, VisualElement, Label)>();
        private readonly Segmented[] _policyToggles = new Segmented[Policies.Length];
        private VisualElement _districtPolicies;
        private ScrollView _policyDistrictList;
        private Button _policyGlobalRow;
        private Label _policyDistrictHeading, _policyDistrictEmpty;
        private V2.EntityId _selectedPolicyDistrict;
        private bool _policyGlobalSelected = true;
        private V2.DistrictManagerV2 _policyManager;
        private int _policyDistrictRevision = -1;

        private void BuildPolicyPage(VisualElement page)
        {
            page.AddToClassList("x-policies");
            var selector = PanelKit.Box("x-policies__districts");
            PanelKit.Section(selector, UiText.District);
            _policyDistrictList = PanelKit.Scroll("x-list");
            selector.Add(_policyDistrictList);
            _policyGlobalRow = XUi.Styled(new Button(() =>
            {
                _policyGlobalSelected = true;
                _selectedPolicyDistrict = default;
                _policyDistrictRevision = -1;
                RefreshPolicyPage();
            }), "x-district");
            var globalColor = PanelKit.Box("x-swatch");
            globalColor.style.backgroundColor = new Color(0.24f, 0.72f, 0.94f, 1f);
            var globalName = XUi.Text(GlobalPoliciesLabel, XUi.Body);
            globalName.AddToClassList("x-district__name");
            globalName.AddToClassList("x-ellipsis");
            _policyGlobalRow.Add(globalColor);
            _policyGlobalRow.Add(globalName);
            _policyDistrictList.Add(_policyGlobalRow);
            _policyDistrictEmpty = PanelKit.Line(_policyDistrictList, UiText.NoPolicyDistricts, XUi.Secondary);
            page.Add(selector);

            var detail = PanelKit.Scroll("x-policies__detail");
            page.Add(detail);
            _districtPolicies = detail;
            _policyDistrictHeading = PanelKit.Line(detail, "", XUi.Title);
            AddPolicyCard(detail, 0, UiText.TaxIncentive, UiText.TaxIncentiveDescription, UiText.TaxIncentiveFee);
            AddPolicyCard(detail, 1, UiText.RecyclingPolicy, UiText.RecyclingPolicyDescription, UiText.RecyclingPolicyFee);
            AddPolicyCard(detail, 2, UiText.NoHeavyTrafficPolicy, UiText.NoHeavyTrafficDescription, UiText.NoHeavyTrafficFee);
            AddPolicyCard(detail, 3, UiText.FreePublicTransitPolicy, UiText.FreePublicTransitDescription, UiText.FreePublicTransitFee);
            AddPolicyCard(detail, 4, UiText.HighTechFocusPolicy, UiText.HighTechFocusDescription, UiText.HighTechFocusFee);
            AddPolicyCard(detail, 5, UiText.GreenConservationPolicy, UiText.GreenConservationDescription, UiText.GreenConservationFee);
            AddPolicyCard(detail, 6, UiText.HighRiseBanPolicy, UiText.HighRiseBanDescription, UiText.HighRiseBanFee);
            AddPolicyCard(detail, 7, UiText.SmallBusinessBoostPolicy, UiText.SmallBusinessBoostDescription, UiText.SmallBusinessBoostFee);
        }

        private void AddPolicyCard(VisualElement parent, int index, string name, string description, string fee)
        {
            var card = PanelKit.Box("x-card", "x-policy");
            var head = PanelKit.Box("x-policy__head");
            var titles = PanelKit.Box("x-policy__titles");
            titles.Add(XUi.Text(name, XUi.Title));
            titles.Add(XUi.Text(fee, XUi.Secondary));
            head.Add(titles);
            head.Add(_policyToggles[index] = PanelKit.Choices(UiText.OffOn, on =>
            {
                if (PolicyEnabled(index) != (on == 1)) TogglePolicy(index);
            }));
            card.Add(head);
            PanelKit.Line(card, description, XUi.Secondary);
            parent.Add(card);
        }

        private bool PolicyEnabled(int index)
        {
            if (_policyGlobalSelected)
                return (_worldV2.City.Economy.GlobalPolicies & Policies[index]) != 0;
            return _worldV2.City.Districts.TryGetSummary(_selectedPolicyDistrict, out var district) &&
                (district.PolicyFlags & (uint)Policies[index]) != 0;
        }

        private void TogglePolicy(int index)
        {
            if (_policyGlobalSelected)
            {
                _worldV2.City.Economy.GlobalPolicies ^= Policies[index];
            }
            else
            {
                var manager = _worldV2.City.Districts;
                if (!manager.TryGetSummary(_selectedPolicyDistrict, out var district)) return;
                manager.UpdateMetadata(district.Id, district.Name, district.ColorIndex, district.PolicyFlags ^ (uint)Policies[index]);
            }
            _policyDistrictRevision = -1;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void RefreshPolicyPage()
        {
            var manager = _worldV2.City.Districts;
            if (_policyManager == manager && _policyDistrictRevision == manager.Version) return;
            bool managerChanged = _policyManager != manager;
            if (managerChanged)
            {
                _selectedPolicyDistrict = default;
                _policyGlobalSelected = false;
            }
            _policyManager = manager;
            _policyDistrictRevision = manager.Version;
            manager.CopyDistrictIds(_policyIds);
            while (_policyRows.Count < _policyIds.Count)
            {
                int row = _policyRows.Count;
                var button = XUi.Styled(new Button(() =>
                {
                    _policyGlobalSelected = false;
                    _selectedPolicyDistrict = _policyIds[row];
                    _policyDistrictRevision = -1;
                    RefreshPolicyPage();
                }), "x-district");
                var color = PanelKit.Box("x-swatch");
                var name = XUi.Text("", XUi.Body);
                name.AddToClassList("x-district__name");
                name.AddToClassList("x-ellipsis");
                button.Add(color);
                button.Add(name);
                _policyDistrictList.Add(button);
                _policyRows.Add((button, color, name));
            }
            V2.DistrictPolygon selected = default;
            if (!_policyGlobalSelected && !manager.TryGetSummary(_selectedPolicyDistrict, out selected))
            {
                if (_policyIds.Count > 0 && manager.TryGetSummary(_policyIds[0], out selected))
                    _selectedPolicyDistrict = selected.Id;
                else
                {
                    _policyGlobalSelected = true;
                    _selectedPolicyDistrict = default;
                }
            }
            _policyGlobalRow?.EnableInClassList("x-district--selected", _policyGlobalSelected);
            for (int i = 0; i < _policyRows.Count; i++)
            {
                var row = _policyRows[i];
                PanelKit.Show(row.Button, i < _policyIds.Count);
                if (i >= _policyIds.Count || !manager.TryGetSummary(_policyIds[i], out var district)) continue;
                row.Name.text = district.Name;
                row.Color.style.backgroundColor = (Color)DistrictPalette.DistrictColor(district.ColorIndex);
                row.Button.EnableInClassList("x-district--selected", !_policyGlobalSelected && district.Id == _selectedPolicyDistrict);
            }
            PanelKit.Show(_policyDistrictEmpty, _policyIds.Count == 0);
            PanelKit.Show(_districtPolicies, true);
            if (_policyGlobalSelected)
            {
                _policyDistrictHeading.text = GlobalPoliciesLabel;
                var globalFlags = _worldV2.City.Economy.GlobalPolicies;
                for (int i = 0; i < Policies.Length; i++)
                    _policyToggles[i].Selected = (globalFlags & Policies[i]) != 0 ? 1 : 0;
            }
            else
            {
                _policyDistrictHeading.text = selected.Name;
                for (int i = 0; i < Policies.Length; i++)
                    _policyToggles[i].Selected = (selected.PolicyFlags & (uint)Policies[i]) != 0 ? 1 : 0;
            }
        }
    }
}
