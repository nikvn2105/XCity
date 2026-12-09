# Handoff: 4/6-lane street bug (2026-12-09)

Owner language: Vietnamese. Merge only when the owner asks. Never commit LFS images under
`docs/road-join-validation/`, `docs/v2-review/`, `Assets/Resources/BuildCardArt/build-card-art-{0,1,2}.png`.
Before a PR, run twice: `python3 .github/scripts/verify-unity-meta.py`,
`dotnet build Tests/XCity.CompileCheck --no-incremental` (also with `-p:CapturePreview=true`),
`dotnet test Tests/XCity.Simulation.Tests`.

## Symptom (iPhone only)
Street lane switch 4↔6 keeps the first custom choice: picture, price and lane count. The inspector
title (from `RoadProfile.LaneCountOf`) shows the chosen count; the profile (`RoadProfile.Get`) does not.
2 lanes always works (default profile, skips the cache). Unity Editor (EditMode CI) and .NET are correct.

## Evidence
- Device probe `[LaneProbe]` (PR #357, merged): `quote Street lane=0x06 … expect=6 profile=4`;
  after picking 6 first and switching to 4: `lane=0x04 … expect=4 profile=6`.
- So `RoadProfile.Get(kind, laneFlags, editFlags)` returns the first entry ever put in `CustomCache`
  for streets, whatever the key (`Assets/Scripts/Simulation/V2/RoadProfile.cs`, `Get`).

## In flight: PR #359 (branch `claude/trusting-einstein-1p5whu`, CI was running, not merged)
- `Get` now accepts a cache hit only if `cached._customSpec == (kind, count, options)`; else rebuilds.
- Temporary `RoadProfile.LastLaneTrace` (key / want / got / cache size) shown after `|` in the probe toast.
- EditMode test `SwitchingLaneCountsBackAndForthReturnsTheRequestedProfile`.
- `build-ios-codemagic.yml` gets input `clean_library` (skip the cached Unity `Library`).
- One local run had 1 failing simulation test while two test runs overlapped; 3 clean reruns passed.
  If CI shows a failure, find the test name before blaming the change.

## Next steps
1. Watch PR #359 CI; fix if red. Owner merges.
2. Owner runs Actions → "Build XCity iOS via Codemagic (.ipa)" on `main` with `clean_library` ticked,
   then switches 6→4→6 lanes with the panel.
3. Read the result:
   - Lanes correct, no toast → stale Unity `Library` cache was the cause; consider changing the iOS
     cache key in `build-ios-ipa.yml`, `build-ios-codemagic.yml`, `demo-release.yml`.
   - Lanes correct, toast shows `key=… want=… got=…` → the dictionary returns the wrong entry on IL2CPP;
     the trace says whether keys collide (same `key`) or lookup is broken.
4. Once the cause is known, remove the probe: `ProbeLaneCountV2` + `_laneProbeLastV2`
   (`XCityBootstrap.Gridless.cs`), its call in `XCityBootstrap.InfoView.cs` (road inspector),
   and `LastLaneTrace` in `RoadProfile.cs`. Keep the spec check and tests.

## Other open work (not started)
- Build bar collapsing to a tool row while placing (deferred from PR #348).
- Bug report 2026-12-08: 11 items in 7 PRs (A–G), waiting on owner decisions.
