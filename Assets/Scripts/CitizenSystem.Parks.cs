using System;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CitizenSystem
    {
        private static readonly Vector2[] PlazaStops =
        {
            new Vector2(-.58f, .64f), new Vector2(.55f, .69f), new Vector2(.67f, -.35f)
        };

        private readonly struct ParkCandidate
        {
            internal readonly int Gate;
            internal readonly BuildingModel Model;
            internal readonly RoadConnections Side;
            internal readonly CustomPark Layout;

            internal ParkCandidate(int gate, BuildingModel model, RoadConnections side, CustomPark layout)
            {
                Gate = gate;
                Model = model;
                Side = side;
                Layout = layout;
            }

            internal int Target(float minutes) => ParkVisitorRules.Target(Layout?.Tiles.Length ??
                (Model == BuildingModel.LargePark ? 8 : 1), Model == BuildingModel.Plaza, minutes);
        }

        private sealed class ParkVisitor
        {
            internal readonly Citizen Actor = new Citizen();
            internal readonly Vector3[] Points = new Vector3[CitySimulation.MaxCustomParkArea + 2];
            internal ParkCandidate Park;
            internal int Slot, Count, From;
            internal float Progress, Dwell;
            internal bool Leaving;
            internal Vector3 Position, Tangent;
        }

        private readonly List<ParkCandidate> _parkCandidates = new List<ParkCandidate>(96);
        private readonly List<ParkVisitor> _parkVisitors = new List<ParkVisitor>(ParkVisitorRules.MaxVisitors);
        private readonly Stack<ParkVisitor> _parkVisitorPool = new Stack<ParkVisitor>(ParkVisitorRules.MaxVisitors);
        private readonly System.Random _parkRandom = new System.Random(7019);
        private int _parkVisitorLimit = ParkVisitorRules.MaxVisitors;
        private float _parkSpawnDelay;

        internal int PrewarmParkVisitors(float minutes, float seconds)
        {
            while (_parkVisitors.Count > 0) ReleaseParkVisitor(_parkVisitors.Count - 1);
            SyncClock(minutes);
            Recount();
            for (float elapsed = 0; elapsed < seconds; elapsed += .1f)
            {
                _animTime += .1f;
                UpdateParkVisitors(.1f);
            }
            RenderCitizens();
            return _parkVisitors.Count;
        }

        internal void SetParkVisitorQuality(int level)
        {
            _parkVisitorLimit = level <= 0 ? ParkVisitorRules.LowQualityVisitors :
                level == 1 ? 10 : ParkVisitorRules.MaxVisitors;
            for (int i = _parkVisitors.Count - 1; i >= _parkVisitorLimit; i--) ReleaseParkVisitor(i);
        }

        private bool TryParkCandidate(int x, int z, CityCell cell, out ParkCandidate candidate)
        {
            candidate = default;
            if (cell.Model is not (BuildingModel.SmallPark or BuildingModel.LargePark or BuildingModel.Plaza)) return false;
            CustomPark park = _city.CustomParkAt(x, z);
            int gate = CitySimulation.CellIndex(x, z);
            RoadConnections side;
            if (park != null) side = park.GateSide;
            else
            {
                int facing = _city.FindAdjacentBuildingFacing(x, z);
                if (facing < 0) return false;
                side = facing switch
                {
                    1 => RoadConnections.East, 2 => RoadConnections.South,
                    3 => RoadConnections.West, _ => RoadConnections.North
                };
            }
            if (!HasParkEntrance(x, z, side)) return false;
            candidate = new ParkCandidate(gate, cell.Model, side, park);
            return true;
        }

        private bool HasParkEntrance(int x, int z, RoadConnections side)
        {
            var (dx, dz) = RoadGraph.Offset(side);
            return IsRoad(x + dx, z + dz) && (_city.Roads.GetAccess(x, z) & side) != 0;
        }

        private bool ParkIsVisible(ParkVisitor visitor)
        {
            int x = visitor.Park.Gate / CitySimulation.GridSize, z = visitor.Park.Gate % CitySimulation.GridSize;
            return _view.Contains(x, z) && _view.Contains(Mathf.FloorToInt(visitor.Position.x / _cellSize),
                Mathf.FloorToInt(visitor.Position.z / _cellSize)) &&
                _city.GetCell(x, z).Model == visitor.Park.Model &&
                ReferenceEquals(_city.CustomParkAt(x, z), visitor.Park.Layout) &&
                HasParkEntrance(x, z, visitor.Park.Side);
        }

        private void CullParkVisitors()
        {
            for (int i = _parkVisitors.Count - 1; i >= 0; i--)
                if (!ParkIsVisible(_parkVisitors[i])) ReleaseParkVisitor(i);
        }

        private void ReleaseParkVisitor(int index)
        {
            ParkVisitor visitor = _parkVisitors[index];
            _parkVisitors.RemoveAt(index);
            visitor.Park = default;
            _parkVisitorPool.Push(visitor);
            _topologyDirty = true;
        }

        private void UpdateParkVisitors(float dt)
        {
            for (int i = _parkVisitors.Count - 1; i >= 0; i--)
            {
                ParkVisitor visitor = _parkVisitors[i];
                if (!ParkIsVisible(visitor) || !AdvanceParkVisitor(visitor, dt)) ReleaseParkVisitor(i);
            }

            if (_parkVisitors.Count >= _parkVisitorLimit || _parkCandidates.Count == 0) return;
            _parkSpawnDelay -= dt;
            if (_parkSpawnDelay > 0f) return;
            _parkSpawnDelay = .68f;
            TrySpawnParkVisitor();
        }

        private bool AdvanceParkVisitor(ParkVisitor visitor, float dt)
        {
            Citizen actor = visitor.Actor;
            if (actor.PauseTimer > 0f)
            {
                actor.PauseTimer -= dt;
                if (actor.PauseTimer <= 0f) visitor.Leaving = true;
                return true;
            }

            float distance = dt * actor.Template.WalkSpeed * .78f;
            actor.Phase += dt * actor.Template.StrideFreq * .78f;
            int direction = visitor.Leaving ? -1 : 1;
            while (distance > 0f)
            {
                Vector3 from = visitor.Points[visitor.From], to = visitor.Points[visitor.From + direction];
                Vector3 tangent = to - from;
                float length = tangent.magnitude;
                float remaining = length - visitor.Progress;
                if (distance < remaining)
                {
                    visitor.Progress += distance;
                    visitor.Position = from + tangent * (visitor.Progress / length);
                    visitor.Tangent = tangent;
                    return true;
                }

                distance -= remaining;
                visitor.From += direction;
                visitor.Progress = 0f;
                visitor.Position = to;
                visitor.Tangent = tangent;
                if (visitor.Leaving && visitor.From == 0) return false;
                if (!visitor.Leaving && visitor.From == visitor.Count - 1)
                {
                    actor.PauseTimer = visitor.Dwell;
                    return true;
                }
            }
            return true;
        }

        private void TrySpawnParkVisitor()
        {
            int first = _parkRandom.Next(_parkCandidates.Count);
            for (int i = 0; i < _parkCandidates.Count; i++)
            {
                ParkCandidate park = _parkCandidates[(first + i) % _parkCandidates.Count];
                int target = park.Target(_clockMinutes);
                if (target == 0 || !CanSpawnAt(park, target, out int slot)) continue;

                ParkVisitor visitor = _parkVisitorPool.Count > 0 ? _parkVisitorPool.Pop() : new ParkVisitor();
                visitor.Park = park;
                visitor.Slot = slot;
                visitor.Count = park.Layout != null ? MakeCustomParkWalk(visitor) : MakeCatalogParkWalk(visitor);
                visitor.From = 0;
                visitor.Progress = 0;
                visitor.Leaving = false;
                visitor.Position = visitor.Points[0];
                visitor.Tangent = visitor.Points[1] - visitor.Points[0];
                visitor.Dwell = 3.2f + (float)_parkRandom.NextDouble() * 4f;
                Citizen actor = visitor.Actor;
                actor.Template = CitizenMeshFactory.PickLeisure(_parkRandom);
                actor.Phase = actor.SeedPhase = (float)_parkRandom.NextDouble() * (Mathf.PI * 2f);
                actor.PauseTimer = 0;
                _parkVisitors.Add(visitor);
                _topologyDirty = true;
                return;
            }
        }

        private bool CanSpawnAt(ParkCandidate park, int target, out int slot)
        {
            slot = 0;
            int x = park.Gate / CitySimulation.GridSize, z = park.Gate % CitySimulation.GridSize;
            if (_city.GetCell(x, z).Model != park.Model || !ReferenceEquals(_city.CustomParkAt(x, z), park.Layout) ||
                !HasParkEntrance(x, z, park.Side)) return false;

            int usedSlots = 0, present = 0;
            foreach (ParkVisitor visitor in _parkVisitors)
            {
                if (visitor.Park.Gate != park.Gate) continue;
                usedSlots |= 1 << visitor.Slot;
                present++;
                // Space out arrivals at the gate.
                if (visitor.From == 0 && visitor.Progress < .5f) return false;
            }
            while ((usedSlots & (1 << slot)) != 0) slot++;
            return present < target;
        }

        private Vector3 ParkCenter(int tile)
        {
            int x = tile / CitySimulation.GridSize, z = tile % CitySimulation.GridSize;
            return new Vector3((x + .5f) * _cellSize, WorldTerrain.SurfaceY(x, z) + .061f, (z + .5f) * _cellSize);
        }

        private int MakeCustomParkWalk(ParkVisitor visitor)
        {
            CustomPark park = visitor.Park.Layout;
            bool plaza = park.Model == BuildingModel.Plaza;
            int destination = park.Tiles[(visitor.Slot * 3 + park.Tiles.Length / 2) % park.Tiles.Length];
            bool feature = park.FeatureTile >= 0 && visitor.Slot < (plaza ? PlazaStops.Length : 1);
            if (feature) destination = park.FeatureTile;
            Span<int> path = stackalloc int[CitySimulation.MaxCustomParkArea];
            int length = ParkVisitorRules.FindPath(park, destination, path);
            var (dx, dz) = RoadGraph.Offset(park.GateSide);
            visitor.Points[0] = ParkCenter(park.Gate) + new Vector3(dx, 0f, dz) * (_cellSize * .5f - .045f);
            for (int i = 0; i < length; i++) visitor.Points[i + 1] = ParkCenter(path[i]);

            Vector2 stop, look;
            if (plaza && feature && (park.Tiles.Length > 1 || visitor.Slot != 0))
            {
                stop = PlazaStops[visitor.Slot];
                look = Vector2.zero;
            }
            else
            {
                var (sx, sz) = BuildingChunkRenderer.CustomParkDecoration(park, destination, _city.Map.Seed);
                float corner = _cellSize * .31f;
                stop = feature && !plaza
                    ? new Vector2(sx * (corner - .57f), -sz * (corner - .47f))
                    : new Vector2(-sx * (corner - .32f), sz * (corner - .52f));
                if (destination == park.Gate && visitor.Slot > 0) stop *= -.55f;
                look = feature && !plaza ? new Vector2(sx * corner, -sz * corner) : new Vector2(-sx * corner, sz * corner);
            }
            visitor.Points[length + 1] = ParkCenter(destination) + new Vector3(stop.x, 0f, stop.y);
            visitor.Actor.PauseYaw = Mathf.Atan2(look.x - stop.x, look.y - stop.y) * Mathf.Rad2Deg;
            return length + 2;
        }

        private int MakeCatalogParkWalk(ParkVisitor visitor)
        {
            var (dx, dz) = RoadGraph.Offset(visitor.Park.Side);
            Vector3 forward = new Vector3(dx, 0f, dz);
            Vector3 right = new Vector3(dz, 0f, -dx);
            int tile = visitor.Park.Gate, x = tile / CitySimulation.GridSize, z = tile % CitySimulation.GridSize;
            Vector3 center = ParkCenter(tile);
            center.y = CityChunkRenderer.LotTopY(x, z) + .063f;
            bool alternate = (visitor.Slot & 1) != 0;
            int variant = BuildingMeshFactory.CatalogVariant(x, z);
            Vector2 approach, stop, look;
            if (visitor.Park.Model == BuildingModel.Plaza)
            {
                float side = alternate ? .56f : -.56f;
                approach = new Vector2(side * .55f, 1.27f);
                stop = new Vector2(side, 1.02f);
                look = new Vector2(0f, .24f);
            }
            else if (variant == 1)
            {
                // This layout has an east-west path and its bench is on the right.
                approach = new Vector2(.32f, .14f);
                stop = new Vector2(alternate ? .53f : .83f, .26f);
                look = new Vector2(1.06f, .55f);
            }
            else
            {
                bool farBench = alternate && visitor.Park.Model == BuildingModel.LargePark;
                approach = new Vector2(0f, farBench ? -.73f : .79f);
                stop = new Vector2(farBench ? .62f : alternate ? -.35f : -.69f, approach.y);
                look = farBench ? new Vector2(.71f, -1.04f) : new Vector2(-.71f, 1.04f);
            }

            visitor.Points[0] = center + forward * (_cellSize * .5f - .045f);
            visitor.Points[1] = center + forward * 1.37f;
            visitor.Points[2] = center + right * approach.x + forward * approach.y;
            visitor.Points[3] = center + right * stop.x + forward * stop.y;
            Vector3 facing = right * (look.x - stop.x) + forward * (look.y - stop.y);
            visitor.Actor.PauseYaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            return 4;
        }
    }
}
