using System;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed class FireVfx : IDisposable
    {
        private const int SiteCapacity = 64;
        private const int WindowsPerSite = 8, RoofSources = 4, FlamesPerSource = 8;
        // 96 flames + 60 smoke + 24 embers + 64 steam particles at full detail.
        private const int SmokePerSite = 60, EmbersPerSite = 24, WaterContacts = 4, SteamPerContact = 16;
        private const float MaxDistance = 1200f, SootSeconds = 180f, SmolderSeconds = 12f;
        private const float SteamLifetime = 1.9f, WaterFade = .55f;
        // WeatherSystem exposes rain and cloud cover, but no wind vector.
        private static readonly Vector3 Wind = new Vector3(1.85f, 0f, .95f);

        private static readonly Color Hot = new Color(1f, .92f, .59f);
        private static readonly Color Orange = new Color(1f, .34f, .035f);
        private static readonly Color Red = new Color(.65f, .046f, .016f);
        private static readonly Color ThinSmoke = new Color(.59f, .58f, .57f);
        private static readonly Color BlackSmoke = new Color(.14f, .13f, .13f);
        private static readonly Color WhiteSmoke = new Color(.88f, .87f, .85f);

        private sealed class Site
        {
            internal EntityId Id;
            internal int Frame;
            internal uint Seed;
            internal float LastBurn, Growth, Roof, Work, PeakSoot, PeakGrowth;
            internal bool RoofPreview;
            internal readonly WaterHit[] Water = new WaterHit[WaterContacts];
        }

        private struct WaterHit
        {
            internal Vector3 Point, SteamOrigin;
            internal float Strength, First, Last;
        }

        private readonly Site[] _sites = new Site[SiteCapacity];
        private readonly BuildingManagerV2 _buildings;
        private readonly FireVfxRenderers _render;
        private int _frame;
        private float _time;

        internal FireVfx(BuildingManagerV2 buildings, Transform parent)
        {
            _buildings = buildings;
            for (int i = 0; i < _sites.Length; i++) _sites[i] = new Site();
            _render = new FireVfxRenderers(parent, SiteCapacity * (WindowsPerSite + RoofSources) * FlamesPerSource,
                SiteCapacity * (SmokePerSite + WaterContacts * SteamPerContact), SiteCapacity * EmbersPerSite,
                SiteCapacity * WindowsPerSite * 2);
        }

        internal void BeginFrame(float time)
        {
            _time = time;
            _frame++;
        }

        internal void Register(EntityId id, float elapsed, float work, bool roofPreview)
        {
            if (!_render.IsReady) return;
            var site = GetSite(id, _time);
            if (site == null) return;
            site.Frame = _frame;
            site.LastBurn = _time;
            site.Growth = Smooth(.04f, .56f, elapsed);
            site.Roof = roofPreview ? Mathf.Max(.77f, site.Growth) : Smooth(.42f, .72f, elapsed);
            site.Work = Mathf.Clamp01(work);
            site.PeakGrowth = Mathf.Max(site.PeakGrowth, site.Growth);
            site.PeakSoot = Mathf.Max(site.PeakSoot, Mathf.Clamp01(.65f * site.Growth + .37f * (1f - work)));
            site.RoofPreview = roofPreview;
        }

        internal void ApplyWater(EntityId id, Vector3 point, float strength, float time)
        {
            if (!_render.IsReady) return;
            var site = GetSite(id, time);
            if (site == null) return;

            int closest = -1, oldest = 0;
            float distance = 2f * 2f;
            for (int i = 0; i < site.Water.Length; i++)
            {
                ref var hit = ref site.Water[i];
                float separation = (hit.SteamOrigin - point).sqrMagnitude;
                if (hit.Strength > 0f && time - hit.Last <= WaterFade && separation < distance)
                {
                    closest = i;
                    distance = separation;
                }
                if (hit.Strength == 0f || hit.Last < site.Water[oldest].Last) oldest = i;
            }

            if (closest < 0)
            {
                ref var fresh = ref site.Water[oldest];
                fresh.First = time - .23f;
                fresh.Point = fresh.SteamOrigin = point;
                fresh.Strength = strength;
                fresh.Last = time;
                return;
            }
            ref var current = ref site.Water[closest];
            current.Point = point;
            current.Strength = current.Last == time ? Mathf.Max(current.Strength, strength) : strength;
            current.Last = time;
        }

        internal void Draw(Vector3 view, float detailDistance)
        {
            if (!_render.IsReady) return;
            _render.BeginFrame();
            float lightDistance = detailDistance * detailDistance;
            Vector3 lightPosition = default;
            float lightRange = 0f, lightIntensity = 0f;
            for (int i = 0; i < _sites.Length; i++)
            {
                var site = _sites[i];
                if (!site.Id.IsValid) continue;
                float sinceFire = site.Frame == _frame ? 0f : _time - site.LastBurn;
                if (sinceFire >= SootSeconds || !_buildings.IsAlive(site.Id))
                {
                    site.Id = default;
                    continue;
                }
                ref var building = ref _buildings.GetSimulationRef(site.Id);
                if (building.Collapsed)
                {
                    site.Id = default;
                    continue;
                }
                var footprint = building.Footprint;
                float height = Mathf.Max(1f, building.Height);
                var origin = new Vector3(footprint.Center.X, building.Position.Y, footprint.Center.Z);
                float distance = (origin + Vector3.up * (height * .65f) - view).sqrMagnitude;
                if (distance > MaxDistance * MaxDistance) continue;

                float scale = Mathf.Clamp(Mathf.Min(footprint.HalfWidth, footprint.HalfDepth) * .29f, .65f, 3f);
                bool near = distance <= detailDistance * detailDistance;
                bool burning = site.Frame == _frame;
                float heat = burning ? Smooth(.13f, .85f, site.Work) : 0f;
                float smolder = burning ? 1f : 1f - Smooth(1f, SmolderSeconds, sinceFire);
                var right = new Vector3(footprint.Cos, 0f, footprint.Sin);
                var forward = new Vector3(-footprint.Sin, 0f, footprint.Cos);
                Window(site.Seed, 0, footprint, height, origin, right, forward, out var first, out _, out _);
                var roof = origin + Vector3.up * (height + .25f);
                Vector3 chimney = Vector3.Lerp(first, roof, Mathf.Max(site.Growth * .57f, site.Roof));
                Vector3 lampPosition = chimney;
                float strongestFlame = 0f;

                if (near)
                {
                    for (int window = 0; window < WindowsPerSite; window++)
                    {
                        Window(site.Seed, window, footprint, height, origin, right, forward,
                            out var point, out var normal, out var tangent);
                        float ignition = WindowHeat(site.Growth, window);
                        float localHeat = heat * ignition * (1f - Wetness(site, point) * .98f);
                        float charred = site.PeakSoot * Mathf.Lerp(.72f, 1f, WindowHeat(site.PeakGrowth, window));
                        charred *= (1f - Smooth(145f, SootSeconds, sinceFire)) *
                            (window == 0 ? 1f : WindowHeat(site.PeakGrowth, window));
                        DrawWindow(site.Seed, window, point, normal, tangent, scale, localHeat, charred);
                        if (localHeat > strongestFlame)
                        {
                            strongestFlame = localHeat;
                            lampPosition = point + normal * .7f;
                        }
                    }

                    for (int source = 0; source < RoofSources && heat * site.Roof > .02f; source++)
                    {
                        float u = (source & 1) == 0 ? -.31f : .31f;
                        float v = source < 2 ? -.34f : .34f;
                        var point = roof + right * (footprint.HalfWidth * u) + forward * (footprint.HalfDepth * v);
                        float localHeat = heat * site.Roof * (1f - Wetness(site, point) * .98f);
                        DrawFlames(site.Seed, WindowsPerSite + source, point, Vector3.up, scale * 1.3f, localHeat, FlamesPerSource);
                        if (localHeat > strongestFlame)
                        {
                            strongestFlame = localHeat;
                            lampPosition = point + Vector3.up * scale;
                        }
                    }
                    if (strongestFlame > .08f)
                        DrawEmbers(site.Seed, lampPosition, scale, strongestFlame);
                    DrawSteam(site, scale);
                }
                else if (site.Growth * heat > .48f || site.RoofPreview && heat > .1f)
                    DrawFlames(site.Seed, WindowsPerSite, chimney, Vector3.up, scale * 1.4f,
                        heat * (1f - Wetness(site, chimney)), 2);

                if (smolder > .015f)
                    DrawSmoke(site, chimney, scale, heat, smolder, near);

                if (distance <= lightDistance && strongestFlame > .05f)
                {
                    lightDistance = distance;
                    lightPosition = lampPosition;
                    lightRange = 7f + scale * 3.3f;
                    lightIntensity = strongestFlame * (1.25f + Flicker(site.Seed, 0) * .95f);
                }
            }
            _render.EndFrame(lightPosition, lightRange, lightIntensity);
        }

        private Site GetSite(EntityId id, float time)
        {
            Site available = null, oldest = null;
            for (int i = 0; i < _sites.Length; i++)
            {
                var site = _sites[i];
                if (site.Id == id) return site;
                if (!site.Id.IsValid) available = site;
                else if (site.Frame != _frame && (oldest == null || site.LastBurn < oldest.LastBurn)) oldest = site;
            }
            var slot = available ?? oldest;
            if (slot == null) return null;
            slot.Id = id;
            slot.Seed = (uint)id.Index * 0x9E3779B9u ^ id.Generation * 0x85EBCA6Bu;
            slot.Frame = -1;
            slot.LastBurn = time;
            slot.Growth = slot.Roof = slot.Work = slot.PeakGrowth = slot.PeakSoot = 0f;
            slot.RoofPreview = false;
            Array.Clear(slot.Water, 0, slot.Water.Length);
            return slot;
        }

        private static float WindowHeat(float growth, int window) => window == 0
            ? Smooth(.06f, .31f, growth)
            : Smooth(window * .095f, window * .095f + .24f, growth);

        private static void Window(uint seed, int index, Obb2D box, float height, Vector3 origin, Vector3 right, Vector3 forward,
            out Vector3 point, out Vector3 normal, out Vector3 tangent)
        {
            int side = ((int)(seed & 3u) + index) & 3;
            bool alongWidth = (side & 1) == 0;
            normal = (alongWidth ? forward : right) * (side < 2 ? 1f : -1f);
            tangent = alongWidth ? right : forward;
            float wall = alongWidth ? box.HalfDepth : box.HalfWidth;
            float halfSpan = alongWidth ? box.HalfWidth : box.HalfDepth;
            float u = index < 4 ? -.28f : .28f;
            u += (Hash(seed + (uint)index * 17u) - .5f) * .22f;
            float y = height * Mathf.Lerp(.57f, .81f, Hash(seed + (uint)index * 53u + 1u));
            point = origin + normal * (wall + .035f) + tangent * (halfSpan * u) + Vector3.up * y;
        }

        private void DrawWindow(uint seed, int index, Vector3 point, Vector3 normal, Vector3 tangent,
            float scale, float heat, float soot)
        {
            if (soot > .012f)
                _render.AddFacade(point + Vector3.up * (scale * .49f), tangent * (scale * 1.08f), scale * 1.3f,
                    new Color(.047f, .040f, .035f, soot * .86f), false);
            if (heat <= .018f) return;
            float flicker = Flicker(seed, index);
            Color glow = Color.Lerp(Orange, Hot, flicker);
            glow.a = heat * Mathf.Lerp(.54f, .98f, flicker);
            _render.AddFacade(point + normal * .02f, tangent * (scale * .41f), scale * .46f, glow, true);
            DrawFlames(seed, index, point + normal * (scale * .29f), normal, scale, heat, FlamesPerSource);
        }

        private void DrawFlames(uint seed, int source, Vector3 point, Vector3 direction, float scale, float heat, int count)
        {
            if (heat <= .018f) return;
            scale *= Mathf.Lerp(.52f, 1f, Mathf.Sqrt(heat));
            for (int lane = 0; lane < count; lane++)
            {
                uint stream = seed + (uint)(source * 149 + lane * 31);
                float phase = _time * Mathf.Lerp(1.15f, 1.7f, Hash(stream)) + (lane + Hash(stream + 1u)) / count;
                float age = Phase(phase, ref stream);
                var variation = Offset(stream);
                Vector3 position = point + variation * (scale * (.21f + age * .46f)) +
                    direction * (age * scale * .55f) + Vector3.up * (scale * (.22f + age * 1.65f));
                Color color = age < .45f ? Color.Lerp(Hot, Orange, age / .45f) : Color.Lerp(Orange, Red, (age - .45f) / .55f);
                color.a = heat * Fade(age, 7f) * (.72f + Hash(stream + 5u) * .28f);
                float size = scale * Mathf.Lerp(1.72f, .55f, age) * Mathf.Lerp(.69f, 1.25f, Hash(stream + 6u));
                _render.Flames.Add(position, size, color, (Hash(stream + 7u) - .5f) * 38f, age);
            }
        }

        private void DrawSmoke(Site site, Vector3 origin, float scale, float heat, float amount, bool near)
        {
            float strength = Mathf.Max(site.Growth, site.Roof);
            float damp = Mathf.Max(1f - site.Work, Wetness(site, origin) * .8f);
            bool smoldering = heat <= .015f && (site.Frame != _frame || site.Work < .15f);
            int count = near ? Mathf.RoundToInt(Mathf.Lerp(8f, SmokePerSite, strength * (1f - .6f * damp))) : 6;
            if (smoldering) count = near ? 6 : 3;
            float seconds = smoldering ? 3.5f : Mathf.Lerp(3.8f, 8f, strength);
            float rise = Mathf.Lerp(3.5f, 18f + scale * 4.5f, strength) * (smoldering ? .24f : 1f);
            float width = scale * (smoldering ? .45f : Mathf.Lerp(.68f, 1.9f, strength));
            float opacity = amount * Mathf.Lerp(.22f, near ? .42f : .74f, strength);
            Color baseColor = Color.Lerp(Color.Lerp(ThinSmoke, BlackSmoke, strength), WhiteSmoke, smoldering ? 1f : damp);
            for (int i = 0; i < count; i++)
            {
                uint stream = site.Seed + (uint)i * 107u + 9409u;
                float age = Phase(_time / seconds + LaneOffset(site.Seed, i), ref stream);
                var wind = Wind * (seconds * age * age * .64f);
                var drift = Offset(stream) * (width * (.24f + age * .65f));
                Vector3 point = origin + wind + drift + Vector3.up * (rise * age * (2f - age));
                Color color = Color.Lerp(baseColor * .83f, baseColor, Hash(stream + 4u));
                color.a = opacity * Fade(age, 8f);
                float size = width * (.85f + age * 2.48f) * Mathf.Lerp(.8f, 1.25f, Hash(stream + 5u));
                _render.Plumes.Add(point, size, color, Hash(stream + 6u) * 360f + 42f * age);
            }
        }

        private void DrawEmbers(uint seed, Vector3 origin, float scale, float heat)
        {
            int count = Mathf.RoundToInt(EmbersPerSite * heat);
            for (int i = 0; i < count; i++)
            {
                uint stream = seed + (uint)i * 71u + 4799u;
                float age = Phase(_time * .64f + LaneOffset(seed, i), ref stream);
                float angle = Hash(stream + 4u) * Mathf.PI * 2f + age * 7f;
                float radius = scale * (.24f + age) * Hash(stream + 2u);
                var orbit = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                var point = origin + orbit + Wind * (age * age * .65f) + Vector3.up * (age * (3f + scale * 1.6f));
                Color color = Color.Lerp(Hot, Orange, age);
                color.a = Fade(age, 12f) * heat * (.67f + .33f * Mathf.Sin(age * 33f + angle));
                _render.Sparks.Add(point, Mathf.Lerp(.055f, .19f, Hash(stream + 6u)) * (1f - age * .5f), color, 0f);
            }
        }

        private void DrawSteam(Site site, float scale)
        {
            for (int contact = 0; contact < site.Water.Length; contact++)
            {
                ref var hit = ref site.Water[contact];
                if (hit.Strength <= 0f || _time - hit.Last > SteamLifetime + .15f) continue;
                float lifeScale = Mathf.Lerp(.7f, 1.25f, hit.Strength);
                for (int i = 0; i < SteamPerContact; i++)
                {
                    uint stream = site.Seed + (uint)(contact * 1601 + i * 23) + 7919u;
                    float age = Phase((_time - hit.First) / SteamLifetime + i / (float)SteamPerContact, ref stream);
                    float birth = _time - age * SteamLifetime;
                    if (birth < hit.First || birth > hit.Last + .14f) continue;
                    Vector3 point = hit.SteamOrigin + Offset(stream) * (lifeScale * (.28f + age * 1.65f)) +
                        Vector3.up * (age * (2.6f + scale * 1.12f)) + Wind * (.9f * age * age);
                    Color color = WhiteSmoke;
                    color.a = Mathf.Sqrt(hit.Strength) * Fade(age, 12f) * .63f;
                    _render.Plumes.Add(point, lifeScale * (.74f + age * (2f + scale * .42f)),
                        color, Hash(stream + 10u) * 360f);
                }
            }
        }

        private float Wetness(Site site, Vector3 point)
        {
            float wetness = 0f;
            for (int i = 0; i < site.Water.Length; i++)
            {
                ref var hit = ref site.Water[i];
                if (hit.Strength <= 0f || _time - hit.Last >= WaterFade) continue;
                float distance = (point - hit.Point).sqrMagnitude;
                float falloff = 1f - Smooth(9f, 36f, distance);
                float linger = 1f - Smooth(.12f, WaterFade, _time - hit.Last);
                wetness = Mathf.Max(wetness, hit.Strength * falloff * linger);
            }
            return wetness;
        }

        private float Flicker(uint seed, int source)
        {
            float time = _time * 13f;
            int frame = Mathf.FloorToInt(time);
            uint key = seed + (uint)source * 2017u + (uint)frame * 977u;
            return Mathf.Lerp(Hash(key), Hash(key + 977u), time - frame);
        }

        private static Vector3 Offset(uint seed) => new Vector3(Hash(seed + 2u) * 2f - 1f, 0f, Hash(seed + 3u) * 2f - 1f);

        private static float LaneOffset(uint seed, int lane) => Mathf.Repeat(Hash(seed) + lane * .618034f, 1f);

        private static float Phase(float phase, ref uint seed)
        {
            int cycle = Mathf.FloorToInt(phase);
            seed += unchecked((uint)cycle * 1583u);
            return phase - cycle;
        }

        private static float Hash(uint value)
        {
            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;
            return (value & 0x00FFFFFFu) * (1f / 16777216f);
        }

        private static float Fade(float age, float start) => Mathf.Min(age * start, 1f) * (1f - age) * (1f - age);

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        public void Dispose() => _render.Dispose();
    }
}
