using UnityEngine;

namespace XCity
{
    internal sealed partial class WatercraftSystem
    {
        private const int MaxServiceVessels = 18;
        private int _serviceFerryVersion = -1;

        private bool NearView(int x, int z) => !_hasView ||
            x >= _view.MinX - 10 && x <= _view.MaxX + 10 && z >= _view.MinZ - 10 && z <= _view.MaxZ + 10;

        private void RefreshServiceVessels()
        {
            var ferries = _city.FerryRoutes;
            _serviceFerryVersion = _city.FerryRouteVersion;
            int count = 0;
            for (int i = _vessels.Count - 1; i >= 0; i--)
            {
                Vessel vessel = _vessels[i];
                if (!vessel.Managed) continue;
                bool active = vessel.Ferry != null ? FerryIsCurrent(vessel) : HarborIsCurrent(vessel);
                if (active) count++;
                else
                {
                    _vessels.RemoveAt(i);
                    _topologyDirty = true;
                }
            }

            EnsureTemplates();
            foreach (FerryRoute line in ferries)
            {
                if (count >= MaxServiceVessels) return;
                if (line.Path == null) continue;
                bool exists = false;
                foreach (Vessel ship in _vessels)
                    if (ship.Ferry == line) { exists = true; break; }
                if (exists) continue;
                for (int i = 0; i < line.Path.Length; i++)
                {
                    int tile = line.Path[i];
                    if (!NearView(tile / CitySimulation.GridSize, tile % CitySimulation.GridSize)) continue;
                    Vessel ferry = NewVessel(VesselKind.Ferry, line.A ^ line.B);
                    ferry.Ferry = line;
                    ferry.FerryPath = line.Path;
                    ferry.PathIndex = i;
                    ferry.PathStep = i < line.Path.Length - 1 ? 1 : -1;
                    SetFerryLeg(ferry);
                    ferry.Position = ferry.Start;
                    ferry.Yaw = Bearing(ferry.End - ferry.Start);
                    count++;
                    break;
                }
            }

            foreach (int anchor in _city.MarinePorts)
            {
                if (count >= MaxServiceVessels) return;
                int x = anchor / CitySimulation.GridSize, z = anchor % CitySimulation.GridSize;
                if (!NearView(x, z) || _city.BuildingAccessRoad(x, z) < 0) continue;
                CityCell cell = _city.GetCell(x, z);
                if (cell.Model == BuildingModel.FerryTerminal) continue;
                bool exists = false;
                foreach (Vessel ship in _vessels)
                    if (ship.MarineAnchor == anchor && ship.Escort == null) { exists = true; break; }
                if (exists) continue;

                bool cargo = cell.Model == BuildingModel.CargoPort;
                bool super = cargo && ChooseSuperVisit(anchor, 0);
                if (!_city.TryPortApproach(x, z, cell.Model, cell.LotTurns, super, out HarborWater water, out int side))
                    continue;
                Vessel vessel = NewVessel(cargo ? super ? VesselKind.SuperContainer : VesselKind.CargoShip : VesselKind.Yacht, x ^ z);
                vessel.MarineAnchor = anchor;
                var (dx, dz) = CitySimulation.PortFacing(cell.LotTurns);
                Vector3 sea = new Vector3(dx, 0f, dz);
                Vector3 quay = new Vector3(dz, 0f, -dx);
                Vector3 anchorCenter = CellWaterCenter(x, z);
                if (cargo)
                {
                    SetCargoBerth(vessel, water, side, super, cell);
                }
                else
                {
                    // The yacht berth sits just past the short fingers, on the offshore alignment.
                    vessel.Dock = anchorCenter + sea * (_cellSize * 2.65f) + quay * _cellSize;
                    vessel.Approach = vessel.Dock + sea * (_cellSize * 1.55f);
                }
                vessel.DockYaw = Bearing(vessel.Dock - vessel.Approach);
                vessel.Yaw = vessel.DockYaw;
                SetLeg(vessel, vessel.Approach, vessel.Dock);
                vessel.Position = vessel.Start;
                count++;

                if (cargo && count < MaxServiceVessels)
                {
                    Vessel tug = NewVessel(VesselKind.Tugboat, x ^ z);
                    tug.MarineAnchor = anchor;
                    tug.Escort = vessel;
                    tug.Position = EscortPosition(vessel);
                    tug.Yaw = vessel.Yaw;
                    count++;
                }
            }

            bool FerryIsCurrent(Vessel vessel)
            {
                foreach (FerryRoute line in ferries)
                    if (line == vessel.Ferry) return line.Path == vessel.FerryPath && line.Path != null;
                return false;
            }

            bool HarborIsCurrent(Vessel vessel)
            {
                int x = vessel.MarineAnchor / CitySimulation.GridSize, z = vessel.MarineAnchor % CitySimulation.GridSize;
                if (!NearView(x, z) || _city.BuildingAccessRoad(x, z) < 0) return false;
                CityCell cell = _city.GetCell(x, z);
                VesselKind kind = vessel.Escort?.Template.Kind ?? vessel.Template.Kind;
                bool cargo = kind is VesselKind.CargoShip or VesselKind.SuperContainer;
                return cell.Model == (cargo ? BuildingModel.CargoPort : BuildingModel.Marina) &&
                    _city.TryPortApproach(x, z, cell.Model, cell.LotTurns, kind == VesselKind.SuperContainer, out _, out int side) &&
                    (!cargo || side == (vessel.Escort ?? vessel).ApproachSide);
            }
        }

        internal void PreviewDockedCargo(int anchor)
        {
            if (_waterDirty) RebuildWaterGraph();
            RefreshServiceVessels();
            SyncPortForklifts();
            foreach (Vessel ship in _vessels)
            {
                if (ship.MarineAnchor != anchor || ship.Escort != null) continue;
                ship.Returning = false;
                ship.Position = ship.Dock;
                ship.Yaw = ship.DockYaw;
                ship.PauseTimer = 5f;
                ship.CurrentSpeed = 0f;
                ship.CargoHandled = false;
                StartCargoHandling(ship);
            }
            foreach (Vessel tug in _vessels)
                if (tug.MarineAnchor == anchor && tug.Escort != null) UpdateServiceVessel(tug, 0f);
            RenderFleet();
        }

        private Vessel NewVessel(VesselKind kind, int variant)
        {
            var vessel = new Vessel { Id = ++_nextVesselId, Template = Template(kind, variant), Phase = (float)_rng.NextDouble() * 6.283f };
            _vessels.Add(vessel);
            _topologyDirty = true;
            return vessel;
        }

        private static Vector3 EscortPosition(Vessel ship)
        {
            float offset = ship.Template.Radius * 0.5f + 1.5f;
            return ship.Position + ship.Offshore * offset - (ship.Dock - ship.Approach).normalized * 3f;
        }

        private void UpdateServiceVessel(Vessel vessel, float dt)
        {
            if (vessel.Escort != null)
            {
                Vessel ship = vessel.Escort;
                vessel.Position = EscortPosition(ship);
                vessel.Yaw = ship.Yaw;
                vessel.CurrentSpeed = ship.CurrentSpeed;
                return;
            }

            if (vessel.PauseTimer > 0f)
            {
                if (!vessel.Returning && !vessel.CargoHandled) StartCargoHandling(vessel);
                vessel.PauseTimer -= dt;
                vessel.CargoTransfer?.Advance(dt, berthValid: ForkliftStillConnected(vessel), shipDocked: true);
                if (vessel.PauseTimer > 0f) return;
                vessel.CargoTransfer?.Cancel();
                if (vessel.Ferry != null)
                {
                    vessel.PathStep = -vessel.PathStep;
                    SetFerryLeg(vessel);
                }
                else
                {
                    vessel.Returning = !vessel.Returning;
                    if (!vessel.Returning && (vessel.Template.Kind is VesselKind.CargoShip or VesselKind.SuperContainer))
                        StartCargoVisit(vessel);
                    SetLeg(vessel, vessel.Returning ? vessel.Dock : vessel.Approach, vessel.Returning ? vessel.Approach : vessel.Dock);
                }
            }

            float target = vessel.Template.Speed;
            if (vessel.Ferry == null) target *= 0.55f + 0.45f * Mathf.Sin(vessel.Progress * Mathf.PI);
            vessel.CurrentSpeed = Mathf.MoveTowards(vessel.CurrentSpeed, target, dt * 3f);
            vessel.Progress = Mathf.Min(1f, vessel.Progress + vessel.CurrentSpeed * dt / vessel.Distance);
            vessel.Position = Vector3.Lerp(vessel.Start, vessel.End, vessel.Progress);
            if (vessel.Ferry != null) vessel.Yaw = Mathf.MoveTowardsAngle(vessel.Yaw, Bearing(vessel.End - vessel.Start), dt * 105f);
            if (vessel.Progress < 1f) return;

            if (vessel.Ferry != null)
            {
                vessel.PathIndex += vessel.PathStep;
                if (vessel.PathIndex > 0 && vessel.PathIndex < vessel.FerryPath.Length - 1)
                {
                    SetFerryLeg(vessel);
                    return;
                }
            }

            vessel.CurrentSpeed = 0f;
            vessel.PauseTimer = vessel.Ferry != null ? 4f : vessel.Returning ? 2f :
                vessel.Template.Kind is VesselKind.CargoShip or VesselKind.SuperContainer ? 9f : 6f;
            if (!vessel.Returning)
            {
                vessel.CargoHandled = false;
                StartCargoHandling(vessel);
            }
        }

        private bool ChooseSuperVisit(int anchor, int visit)
        {
            if (!_city.PortAcceptsSuperShip(anchor)) return false;
            HarborManifest manifest = _city.GetHarborManifest(anchor);
            int arrivals = manifest.StandardVisits + manifest.SuperVisits;
            return arrivals == 0 ? (visit & 1) == 0 : visit % arrivals < manifest.SuperVisits;
        }

        private void StartCargoVisit(Vessel vessel)
        {
            int x = vessel.MarineAnchor / CitySimulation.GridSize, z = vessel.MarineAnchor % CitySimulation.GridSize;
            CityCell cell = _city.GetCell(x, z);
            bool super = ChooseSuperVisit(vessel.MarineAnchor, ++vessel.Visit);
            if (!_city.TryPortApproach(x, z, cell.Model, cell.LotTurns, super, out HarborWater water, out int side)) return;
            vessel.Template = Template(super ? VesselKind.SuperContainer : VesselKind.CargoShip, (x ^ z) + vessel.Visit);
            SetCargoBerth(vessel, water, side, super, cell);
            vessel.Position = vessel.Approach;
            vessel.Yaw = vessel.DockYaw = Bearing(vessel.Dock - vessel.Approach);
            _topologyDirty = true;
        }

        private void SetCargoBerth(Vessel vessel, HarborWater water, int side, bool super, CityCell cell)
        {
            int x = vessel.MarineAnchor / CitySimulation.GridSize, z = vessel.MarineAnchor % CitySimulation.GridSize;
            var (dx, dz) = CitySimulation.PortFacing(cell.LotTurns);
            Vector3 sea = new Vector3(dx, 0f, dz), quay = new Vector3(dz, 0f, -dx);
            vessel.Dock = new Vector3((water.MinX + water.MaxX + 1) * _cellSize * 0.5f, WaterY,
                (water.MinZ + water.MaxZ + 1) * _cellSize * 0.5f) - sea * (_cellSize * 0.4f);
            vessel.Offshore = sea;
            vessel.Approach = vessel.Dock + quay * (side * _cellSize * (super ? 4.8f : 3.6f));
            vessel.ApproachSide = side;
            BuildingLot lot = _city.GetBuildingLot(x, z);
            vessel.Crane = new Vector3((lot.MinX + lot.Width * 0.5f) * _cellSize, lot.SurfaceTop() + 3.8f,
                (lot.MinZ + lot.Depth * 0.5f) * _cellSize) +
                sea * (BuildingCatalog.Footprint(cell.Model).Depth * _cellSize * 0.5f) + quay * (_cellSize * 0.68f);
        }

        private void StartCargoHandling(Vessel vessel)
        {
            if (vessel.Template.Kind is not (VesselKind.CargoShip or VesselKind.SuperContainer)) return;
            if (_city.HasPortYards(vessel.MarineAnchor))
            {
                if (_pendingForkliftHandoffs.Remove(vessel.MarineAnchor, out var pending))
                    StartCargoHandling(vessel, pending);
            }
            else StartCargoHandling(vessel, _city.GetHarborTrade(vessel.MarineAnchor));
        }

        private void StartCargoHandling(Vessel vessel, HarborTrade trade)
        {
            PortTransferDirection direction = trade.Exported > trade.Imported
                ? PortTransferDirection.Export
                : trade.Imported > trade.Exported
                    ? PortTransferDirection.Import
                    : (vessel.Visit & 1) == 0 ? PortTransferDirection.Export : PortTransferDirection.Import;

            Vector3 quay = new Vector3(vessel.Offshore.z, 0f, -vessel.Offshore.x);
            Vector3 pad = vessel.Crane - vessel.Offshore * 2.30f;
            float groundY = Mathf.Max(WaterY + .17f, vessel.Crane.y - 3.63f) + IntermodalContainerMesh.HalfHeight;
            pad.y = groundY;
            Vector3 yard = pad - quay * 4.4f - vessel.Offshore * 2.2f;
            Vector3 standby = pad - quay * 2.0f - vessel.Offshore * 3.4f;
            Vector3 ship = vessel.Crane + vessel.Offshore * 5.20f;
            ship.y = WaterY + (vessel.Template.Kind == VesselKind.SuperContainer ? 2.15f : 1.75f);

            vessel.CargoHandled = true;
            vessel.ForkliftPath = null;
            if (_portForklifts.TryGetValue(vessel.MarineAnchor, out var worker))
            {
                yard = standby = Vector(worker.Standby);
                pad = Vector(worker.Pad);
                vessel.ForkliftPath = worker.Path;
            }
            var transfer = vessel.CargoTransfer ??= new PortCargoTransfer();
            transfer.Start(direction, new PortTransferAnchors(Point(standby), Point(yard), Point(pad), Point(ship),
                vessel.Crane.y - .15f, vessel.Crane.y + .55f, vessel.ForkliftPath));
            vessel.PauseTimer = Mathf.Max(vessel.PauseTimer, transfer.Duration + .1f);
        }

        internal bool PreviewPortForkliftCarry(int port, out Vector3 position)
        {
            PreviewDockedCargo(port);
            if (!_portForklifts.ContainsKey(port))
                throw new System.InvalidOperationException($"The preview port {port} has no forklift at a connected yard.");

            Vessel cargo = null;
            foreach (var vessel in _vessels)
                if (vessel.MarineAnchor == port && vessel.Escort == null) { cargo = vessel; break; }
            if (cargo == null)
            {
                int x = port / CitySimulation.GridSize, z = port % CitySimulation.GridSize;
                var cell = _city.GetCell(x, z);
                if (!_city.TryPortApproach(x, z, cell.Model, cell.LotTurns, false, out var water, out int side))
                    throw new System.InvalidOperationException($"The preview port {port} has no berth.");
                cargo = NewVessel(VesselKind.CargoShip, x ^ z);
                cargo.MarineAnchor = port;
                SetCargoBerth(cargo, water, side, super: false, cell);
                cargo.DockYaw = cargo.Yaw = Bearing(cargo.Dock - cargo.Approach);
                cargo.Position = cargo.Dock;
                cargo.PauseTimer = 9f;
            }

            // The preview queues one import at a docked ship. Gameplay queues
            // the same handoff from the port economy tick.
            QueueForkliftHandoff(port, new HarborTrade(imported: 1, exported: 0));
            StartCargoHandling(cargo);
            var transfer = cargo.CargoTransfer;
            for (int i = 0; i < 600 && transfer.IsActive; i++)
            {
                UpdateServiceVessel(cargo, .05f);
                if (transfer.Stage != PortTransferStage.StackerTransport || transfer.StageProgress is < .32f or > .68f)
                    continue;
                position = Vector(transfer.ContainerPosition);
                RenderFleet();
                return true;
            }
            position = default;
            return false;
        }

        private void SetFerryLeg(Vessel ferry)
        {
            int a = ferry.FerryPath[ferry.PathIndex], b = ferry.FerryPath[ferry.PathIndex + ferry.PathStep];
            SetLeg(ferry, CellWaterCenter(a / CitySimulation.GridSize, a % CitySimulation.GridSize),
                CellWaterCenter(b / CitySimulation.GridSize, b % CitySimulation.GridSize));
        }

        private static void SetLeg(Vessel vessel, Vector3 start, Vector3 end)
        {
            vessel.Start = start;
            vessel.End = end;
            vessel.Progress = 0f;
            vessel.Distance = Mathf.Max(0.1f, Vector3.Distance(start, end));
        }

        private static float Bearing(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
    }
}
