using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct BuildingTransferQuote
    {
        public readonly BuildingEntity Building;
        public readonly int Cost;
        public readonly BuildingPlacementFailure Failure;

        internal BuildingTransferQuote(BuildingEntity building, int cost, BuildingPlacementFailure failure)
        {
            Building = building;
            Cost = cost;
            Failure = failure;
        }
    }

    public sealed partial class BuildingManagerV2
    {
        private readonly List<BuildingEntity> _transferParts = new List<BuildingEntity>();
        private readonly List<BuildingEntity> _transferSources = new List<BuildingEntity>();
        private readonly List<EntityId> _transferIds = new List<EntityId>();

        internal event Action<EntityId> BuildingMoved;

        internal bool SupportsTransfer(EntityId id) =>
            _entities.TryGet(id, out var building) && !building.Collapsed && !building.OwnerParcel.IsValid &&
            !building.ParentBuildingId.IsValid && building.CustomPolygon == null &&
            building.Model != BuildingModel.Default && building.ExtensionKind == BuildingExtensionKind.None;

        public bool TryQuoteMove(EntityId id, Vec2 position, float yaw, out BuildingTransferQuote quote) =>
            QuoteTransfer(id, position, yaw, move: true, out quote);

        public bool TryQuoteDuplicate(EntityId source, Vec2 position, float yaw, out BuildingTransferQuote quote) =>
            QuoteTransfer(source, position, yaw, move: false, out quote);

        public bool TryMove(EntityId id, Vec2 position, float yaw, out BuildingPlacementUndo command) =>
            TryTransfer(id, position, yaw, move: true, out command);

        public bool TryDuplicate(EntityId source, Vec2 position, float yaw, out BuildingPlacementUndo command) =>
            TryTransfer(source, position, yaw, move: false, out command);

        internal bool QuoteTransfer(EntityId id, Vec2 position, float yaw, bool move,
            out BuildingTransferQuote quote, List<BuildingEntity> previewParts = null, bool oppositeSide = false)
        {
            _transferParts.Clear();
            _transferSources.Clear();
            previewParts?.Clear();
            if (!SupportsTransfer(id))
            {
                quote = new BuildingTransferQuote(default, 0, BuildingPlacementFailure.Unsupported);
                return false;
            }

            var source = _entities.GetRef(id);
            var target = move ? source : Create(source.Model,
                BuildingCatalog.IsStarterSewage(source.Model, source.Width, source.Depth));
            target.FreightStation = source.FreightStation;
            target.UpgradeStop = default;
            target.UtilityOutput = source.UtilityOutput;
            target.Access = default;
            _transferSources.Add(source);
            int cost = Cost(source);
            if (CountExtensions(id) > 0)
            {
                _entities.CopyAliveIds(_transferIds);
                foreach (var childId in _transferIds)
                {
                    var child = _entities.GetRef(childId);
                    if (child.ParentBuildingId != id) continue;
                    _transferSources.Add(child);
                    cost += Cost(child);
                }
            }
            if (move) cost /= 5;
            var ignored = move ? id : default;
            bool valid = TryQuoteSite(position, yaw, 1, ref target, out var failure, ignored, charge: false, oppositeSide: oppositeSide, extensionOwner: id);
            if (!valid && !target.Access.IsValid && float.IsFinite(position.X) && float.IsFinite(position.Z) && float.IsFinite(yaw))
            {
                SetPlacementPose(ref target, position, yaw);
                target.Position = new Vec3(position.X, Terrain.SampleHeight(position.X, position.Z), position.Z);
            }
            target.Style = source.Style;
            if (move) target.Height = source.Height;
            else if (target.Type == CellType.Residential) target.Height = ResidentialShellHeight(target);
            if (!move) target.HasUtilityModule = source.HasUtilityModule &&
                CountExtensions(id, BuildingExtensionKind.PumpModule) > 0;
            _transferParts.Add(target);
            for (int i = 1; i < _transferSources.Count; i++)
            {
                var part = TransferPart(_transferSources[i], source, target, move);
                if (valid && (!Fits(part, out _, ignored) || !move && OverlapsTransferPart(part)))
                {
                    failure = BuildingPlacementFailure.InvalidSite;
                    valid = false;
                }
                if (valid && PollutionViolation(part, out _, out _, out failure, ignored)) valid = false;
                _transferParts.Add(part);
            }
            if (move && target.Footprint.Equals(source.Footprint)) valid = false;
            if (valid && AvailableFunds < cost)
            {
                valid = false;
                failure = BuildingPlacementFailure.InsufficientFunds;
            }
            if (previewParts != null)
                for (int i = 1; i < _transferParts.Count; i++) previewParts.Add(_transferParts[i]);
            quote = new BuildingTransferQuote(target, cost, failure);
            return valid;
        }

        private bool OverlapsTransferPart(in BuildingEntity part)
        {
            var box = part.Footprint;
            var inner = new Obb2D(box.Center, Math.Max(0, box.HalfWidth - .01f), Math.Max(0, box.HalfDepth - .01f), box.Cos, box.Sin);
            foreach (var placed in _transferParts)
            {
                if (part.CustomPolygon != null && placed.CustomPolygon != null)
                {
                    if (Geometry2D.PolygonsOverlap(part.CustomPolygon, placed.CustomPolygon)) return true;
                }
                else if (part.CustomPolygon != null)
                {
                    if (Geometry2D.OverlapsPolygon(placed.Footprint, part.CustomPolygon)) return true;
                }
                else if (placed.CustomPolygon != null)
                {
                    if (Geometry2D.OverlapsPolygon(inner, placed.CustomPolygon)) return true;
                }
                else if (Geometry2D.Overlaps(inner, placed.Footprint)) return true;
            }
            return false;
        }

        private BuildingEntity TransferPart(in BuildingEntity part, in BuildingEntity source,
            in BuildingEntity target, bool move)
        {
            var next = move ? part : new BuildingEntity
            {
                Model = part.Model, Type = part.Type, ExtensionKind = part.ExtensionKind, SlotName = part.SlotName,
                ParentBuildingId = part.ParentBuildingId, Width = part.Width, Depth = part.Depth, Height = part.Height,
                Style = part.Style, Level = 1, UtilityOutput = part.UtilityOutput
            };
            var oldCenter = source.Footprint.Center;
            var newCenter = target.Footprint.Center;
            var oldAxis = source.Footprint.Axis;
            var newAxis = target.Footprint.Axis;
            Vec2 Transform(Vec2 point)
            {
                var relative = point - oldCenter;
                return newCenter + newAxis * Vec2.Dot(relative, oldAxis) +
                    newAxis.PerpLeft * Vec2.Dot(relative, oldAxis.PerpLeft);
            }

            Vec2 center = Transform(part.Footprint.Center);
            SetPlacementPose(ref next, center, part.YawRadians + target.YawRadians - source.YawRadians);
            if (!move && (target.Width != source.Width || target.Depth != source.Depth) && part.SlotName != null && CampusCatalog.TryLayout(target, out var layout))
            {
                foreach (var slot in layout.Slots)
                {
                    if (slot.Name != part.SlotName || !slot.Allows(part.ExtensionKind)) continue;
                    next.Footprint = slot.Footprint(CampusCatalog.Yard(target));
                    next.Width = slot.WidthM;
                    next.Depth = slot.DepthM;
                    center = next.Footprint.Center;
                    break;
                }
            }
            next.Position = new Vec3(center.X, Terrain.SampleHeight(center.X, center.Z), center.Z);
            next.Access = CampusCatalog.RoadsideShed(next) ? FindFrontageAccess(next) : target.Access;
            if (part.CustomPolygon != null)
            {
                next.CustomPolygon = new Vec2[part.CustomPolygon.Length];
                for (int i = 0; i < next.CustomPolygon.Length; i++)
                    next.CustomPolygon[i] = Transform(part.CustomPolygon[i]);
            }
            return next;
        }

        internal bool TryTransfer(EntityId id, Vec2 position, float yaw, bool move, out BuildingPlacementUndo command,
            bool oppositeSide = false)
        {
            command = null;
            if (!QuoteTransfer(id, position, yaw, move, out var quote, oppositeSide: oppositeSide)) return false;

            var destination = _transferParts.ToArray();
            var origin = move ? _transferSources.ToArray() : null;
            if (!move)
            {
                destination[0].Id = _entities.Allocate();
                for (int i = 1; i < destination.Length; i++)
                {
                    destination[i].Id = _entities.Allocate();
                    destination[i].ParentBuildingId = destination[0].Id;
                    if (destination[i].ExtensionKind == BuildingExtensionKind.PumpModule)
                        destination[0].HasUtilityModule = true;
                }
            }

            var edits = new List<HeightEdit>();
            var mergedEdits = new List<HeightEdit>();
            var editIndices = new Dictionary<int, int>();
            foreach (var building in destination)
            {
                edits.Clear();
                float margin = !building.ParentBuildingId.IsValid && BuildingRules.IsMarinePort(building.Model) ? 0f : 1f;
                TerrainCutAndFill.ApplyParcelGrading(Terrain, building.Footprint, building.Position.Y, margin, edits, building.CustomPolygon);
                foreach (var edit in edits)
                {
                    if (editIndices.TryGetValue(edit.VertexIndex, out int index))
                        mergedEdits[index] = new HeightEdit(edit.VertexIndex, mergedEdits[index].OldHeight, edit.NewHeight);
                    else
                    {
                        editIndices.Add(edit.VertexIndex, mergedEdits.Count);
                        mergedEdits.Add(edit);
                    }
                }
            }
            command = new BuildingPlacementUndo
            {
                Owner = this, Entity = destination[0], Cost = quote.Cost, Patch = new TerrainPatchDiff(mergedEdits),
                TransferOrigin = origin, TransferDestination = destination
            };
            if (move) ApplyMove(destination);
            else InsertCopy(destination, restore: false);
            ApplyOperatingResult(-command.Cost);
            NetConstructionSpending += command.Cost;
            _undo.Push(command);
            _redo.Clear();
            return true;
        }

        private void ApplyMove(BuildingEntity[] poses)
        {
            foreach (var pose in poses)
            {
                ref var building = ref _entities.GetRef(pose.Id);
                building.Position = pose.Position;
                building.YawRadians = pose.YawRadians;
                building.Footprint = pose.Footprint;
                building.CustomPolygon = pose.CustomPolygon;
                building.Access = pose.Access;
                building.NetworkId = 0;
                RefreshDistrict(ref building, _districts);
                _index.Update(pose.Id, pose.Footprint.GetBounds());
            }
            foreach (var pose in poses) Notify(pose.Id);
            BuildingMoved?.Invoke(poses[0].Id);
        }

        private void InsertCopy(BuildingEntity[] copy, bool restore)
        {
            foreach (var pose in copy)
            {
                var building = pose;
                RefreshDistrict(ref building, _districts);
                if (restore) _entities.RestoreAt(building.Id, building);
                else _entities.GetRef(building.Id) = building;
                TrackExtension(building, 1);
                _index.Insert(building.Id, building.Footprint.GetBounds());
            }
            foreach (var pose in copy) Notify(pose.Id);
        }

        private bool MatchesTransfer(BuildingEntity[] poses)
        {
            foreach (var pose in poses)
                if (!_entities.TryGet(pose.Id, out var building) || !building.Footprint.Equals(pose.Footprint)) return false;
            return CountExtensions(poses[0].Id) == poses.Length - 1;
        }

        private bool FitsTransfer(BuildingEntity[] poses, EntityId ignore)
        {
            foreach (var pose in poses)
                if (!Fits(pose, out _, ignore)) return false;
            var access = poses[0].Access;
            if (!access.IsValid) return true;
            if (!_roads.TryGetEdge(access.EdgeId, out var road) || road.Elevation != RoadElevationMode.Ground ||
                !RoadProfile.Get(road.Kind).AllowsZoning || access.Distance > road.Length) return false;
            var current = Access(road, access.Distance, access.Side);
            return Vec3.DistanceSq(current.RoadPoint, access.RoadPoint) <= 1e-6f &&
                Vec3.Dot(current.OutwardNormal, access.OutwardNormal) >= .99999f;
        }

        private bool UndoTransfer(BuildingPlacementUndo command)
        {
            var destination = command.TransferDestination;
            var origin = command.TransferOrigin;
            if (_undo.Count == 0 || _undo.Peek() != command || !command.Patch.Matches(Terrain, true) ||
                !MatchesTransfer(destination) || (origin != null && !FitsTransfer(origin, command.BuildingId))) return false;
            command.Patch.Revert(Terrain);
            if (origin != null) ApplyMove(origin);
            else
            {
                for (int i = destination.Length - 1; i >= 0; i--)
                {
                    var building = destination[i];
                    _index.Remove(building.Id);
                    TrackExtension(building, -1);
                    ReleaseBuilding(building.Id);
                    PlacementUndone?.Invoke(building.Id);
                    Notify(building.Id);
                }
            }
            ApplyOperatingResult(command.Cost);
            NetConstructionSpending -= command.Cost;
            _undo.Pop();
            _redo.Push(command);
            return true;
        }

        private bool RedoTransfer(BuildingPlacementUndo command)
        {
            var destination = command.TransferDestination;
            var origin = command.TransferOrigin;
            if (_redo.Count == 0 || _redo.Peek() != command || AvailableFunds < command.Cost ||
                !command.Patch.Matches(Terrain, false) ||
                !FitsTransfer(destination, origin == null ? default : command.BuildingId)) return false;
            if (origin != null)
            {
                if (!MatchesTransfer(origin)) return false;
            }
            else
            {
                foreach (var pose in destination)
                    if (_entities.IsIndexOccupied(pose.Id.Index)) return false;
            }
            command.Patch.Apply(Terrain);
            if (origin != null) ApplyMove(destination);
            else InsertCopy(destination, restore: true);
            ApplyOperatingResult(-command.Cost);
            NetConstructionSpending += command.Cost;
            _redo.Pop();
            _undo.Push(command);
            return true;
        }
    }
}
