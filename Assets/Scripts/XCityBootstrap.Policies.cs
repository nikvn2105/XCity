using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly CityPolicy[] Policies = { CityPolicy.TaxIncentive, CityPolicy.Recycling };
        private readonly List<V2.EntityId> _policyIds = new List<V2.EntityId>();
        private readonly List<(Button Button, Image Color, Text Name)> _policyRows =
            new List<(Button, Image, Text)>();
        private readonly Button[] _policyToggles = new Button[Policies.Length];
        private readonly Text[] _policyToggleText = new Text[Policies.Length];
        private RectTransform _policyPage, _districtPolicies;
        private Transform _policyDistrictList;
        private Text _policyDistrictHeading, _policyDistrictEmpty;
        private V2.EntityId _selectedPolicyDistrict;
        private V2.DistrictManagerV2 _policyManager;
        private int _policyDistrictRevision = -1;

        private void BuildPolicyPage()
        {
            _policyPage = BuildRect(_budgetPanel.transform, "Policies", Vector2.zero, Vector2.one,
                new Vector2(20f, 16f), new Vector2(-20f, -110f));

            var selector = BuildRect(_policyPage, "DistrictSelector", Vector2.zero, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(207f, 0f));
            AddPolicyColumn(selector);
            PolicyHeading(selector, UiText.District);
            Transform districts = CreateDistrictList(selector, out _);
            _policyDistrictEmpty = PolicyHeading(districts, UiText.NoPolicyDistricts);
            _policyDistrictEmpty.color = UiTheme.TextMuted;
            _policyDistrictList = districts;

            RectTransform detail = BuildRect(_policyPage, "PolicyDetails", Vector2.zero, Vector2.one,
                new Vector2(223f, 0f), Vector2.zero);
            AddPolicyColumn(detail);
            _districtPolicies = BuildRect(detail, "DistrictPolicies", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            AddPolicyColumn(_districtPolicies);
            _policyDistrictHeading = AddPolicySection(_districtPolicies, "");
            _policyDistrictHeading.supportRichText = false;
        }

        private static void AddPolicyColumn(Transform parent)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 5f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
        }

        private static Text PolicyHeading(Transform parent, string name)
        {
            Text label = DistrictLabel(parent, name, 0f, UiTheme.SmallSize);
            label.alignment = TextAnchor.MiddleLeft;
            label.fontStyle = FontStyle.Bold;
            label.GetComponent<LayoutElement>().minHeight = 24f;
            return label;
        }

        private Text AddPolicySection(Transform parent, string heading)
        {
            Text label = PolicyHeading(parent, heading);
            AddPolicyRow(parent, 0, UiText.TaxIncentive, UiText.TaxIncentiveDescription,
                UiText.TaxIncentiveFee);
            AddPolicyRow(parent, 1, UiText.RecyclingPolicy, UiText.RecyclingPolicyDescription,
                UiText.RecyclingPolicyFee);
            return label;
        }

        private void AddPolicyRow(Transform parent, int index, string name, string description, string fee)
        {
            GameObject card = CreatePanel(parent, "Policy", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, UiTheme.Inset);
            UiTheme.Round(card.GetComponent<Image>(), outline: false);
            card.AddComponent<LayoutElement>().minHeight = 76f;

            Text heading = BuildLabel(card.transform, name, UiTheme.SmallSize, new Vector2(0f, 1f), Vector2.one,
                new Vector2(10f, -26f), new Vector2(-168f, -4f), TextAnchor.MiddleLeft);
            heading.fontStyle = FontStyle.Bold;
            Text cost = BuildLabel(card.transform, fee, UiTheme.TinySize, new Vector2(0f, 1f), Vector2.one,
                new Vector2(10f, -45f), new Vector2(-168f, -26f), TextAnchor.MiddleLeft);
            cost.color = UiTheme.TextSoft;
            Text detail = BuildLabel(card.transform, description, UiTheme.TinySize, Vector2.zero, Vector2.right,
                new Vector2(10f, 4f), new Vector2(-10f, 31f), TextAnchor.MiddleLeft);
            detail.color = UiTheme.TextSoft;
            detail.resizeTextForBestFit = false;
            detail.verticalOverflow = VerticalWrapMode.Overflow;

            Button toggle = DistrictButton(card.transform, "", () =>
            {
                var manager = _worldV2.City.Districts;
                if (!manager.TryGetSummary(_selectedPolicyDistrict, out var district)) return;
                manager.UpdateMetadata(district.Id, district.Name, district.ColorIndex, district.PolicyFlags ^ (uint)Policies[index]);
                _policyDistrictRevision = -1;
                _cityDirty = true;
                _audio?.PlayBuild();
                RefreshHUD();
            });
            Place((RectTransform)toggle.transform, Vector2.one, Vector2.one,
                new Vector2(-162f, -UiTheme.MinTouch - 3f), new Vector2(-6f, -3f));
            _policyToggles[index] = toggle;
            _policyToggleText[index] = toggle.GetComponentInChildren<Text>();
        }

        private void RefreshPolicyPage()
        {
            var manager = _worldV2.City.Districts;
            if (_policyManager == manager && _policyDistrictRevision == manager.Version) return;
            if (_policyManager != manager) _selectedPolicyDistrict = default;
            _policyManager = manager;
            _policyDistrictRevision = manager.Version;
            manager.CopyDistrictIds(_policyIds);
            while (_policyRows.Count < _policyIds.Count)
            {
                int row = _policyRows.Count;
                var button = AddDistrictChoice(_policyDistrictList, () =>
                {
                    _selectedPolicyDistrict = _policyIds[row];
                    _policyDistrictRevision = -1;
                    RefreshPolicyPage();
                }, out var color, out var name);
                _policyRows.Add((button, color, name));
            }
            if (!manager.TryGetSummary(_selectedPolicyDistrict, out var selected) && _policyIds.Count > 0)
            {
                _selectedPolicyDistrict = _policyIds[0];
                manager.TryGetSummary(_selectedPolicyDistrict, out selected);
            }
            for (int i = 0; i < _policyRows.Count; i++)
            {
                var row = _policyRows[i];
                row.Button.gameObject.SetActive(i < _policyIds.Count);
                if (i >= _policyIds.Count || !manager.TryGetSummary(_policyIds[i], out var district)) continue;
                row.Name.text = district.Name;
                row.Color.color = DistrictOverlayLayer.DistrictColor(district.ColorIndex);
                row.Button.image.color = district.Id == _selectedPolicyDistrict ? UiTheme.Active : UiTheme.Button;
            }
            _policyDistrictEmpty.gameObject.SetActive(_policyIds.Count == 0);
            _districtPolicies.gameObject.SetActive(_policyIds.Count > 0);
            if (_policyIds.Count == 0) return;
            _policyDistrictHeading.text = selected.Name;
            for (int i = 0; i < Policies.Length; i++)
            {
                bool enabled = (selected.PolicyFlags & (uint)Policies[i]) != 0;
                _policyToggles[i].image.color = enabled ? UiTheme.Active : UiTheme.Button;
                _policyToggleText[i].text = enabled ? UiText.PolicyOn : UiText.PolicyOff;
            }
        }
    }
}
