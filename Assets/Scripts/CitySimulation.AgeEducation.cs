using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct HomeEducationData
    {
        public int index;
        public byte level;
    }

    internal readonly struct AgeGroups
    {
        internal readonly int Children, Workers, Seniors;

        internal AgeGroups(int children, int workers, int seniors)
        {
            Children = children;
            Workers = workers;
            Seniors = seniors;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int MissingSchoolPenalty = 6;
        internal const int MissingHealthcarePenalty = 6;
        // Midnight promotion rates calibrated for 800-tick days in Metropolis.
        internal const float SecondaryEducationChance = 1.00f;
        internal const float UniversityEducationChance = 0.75f;
        private const int EducationSchemaVersion = 28;
        private const int UnrestrictedJobs = 0, SecondaryJobs = 1, UniversityJobs = 2;
        private readonly byte[] _homeEducation = new byte[GridSize * GridSize];
        private readonly byte[] _homeSchool = new byte[GridSize * GridSize];
        private readonly int[] _workersByEducation = new int[3];
        private readonly int[] _reachableJobsByEducation = new int[3];
        private readonly int[] _qualifiedFilled = new int[3];
        private List<HomeEducationData> _droppedEducation;
        private bool _peopleDirty = true;
        private int _staffingTrafficVersion = -1;
        private int _children, _seniors, _universityResidents, _officeWorkerSurplus;

        public int Children { get { RefreshPeople(); return _children; } }
        public int Seniors { get { RefreshPeople(); return _seniors; } }
        public int UniversityResidents { get { RefreshPeople(); return _universityResidents; } }
        public int OfficeDemand { get; private set; }
        private int WorkersTotal => _workersByEducation[0] + _workersByEducation[1] + _workersByEducation[2];
        public int Workers { get { RefreshPeople(); return WorkersTotal; } }

        internal static bool IsOffice(BuildingModel model) => model is BuildingModel.Office or BuildingModel.OfficeTower;

        internal static AgeGroups DivideAges(BuildingModel model, int residents, bool healthcare)
        {
            int childPercent = model switch
            {
                BuildingModel.RowHouse or BuildingModel.Villa => 30,
                BuildingModel.Apartment => 18,
                _ => StudentPercent
            };
            int seniorPercent = healthcare ? 20 : 15;
            // The remaining residents make up the workforce, so small homes still add up exactly.
            int children = residents * childPercent / 100;
            int seniors = (residents * seniorPercent + 50) / 100;
            return new AgeGroups(children, residents - children - seniors, seniors);
        }

        internal AgeGroups HomeAges(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            RefreshCoverage();
            return AgesAt(CellIndex(x, z), _cells[x, z]);
        }

        private AgeGroups AgesAt(int index, CityCell cell) => cell.Type == CellType.Residential ?
            DivideAges(cell.Model, BuildingCatalog.Residents(cell), (ZoneLotCoverage(index / GridSize, index % GridSize) & ServiceCoverage.Health) != 0) : default;

        internal int EducationAt(int x, int z) => IsInBounds(x, z) ? _homeEducation[CellIndex(x, z)] : 0;

        internal int AgeNeedsPenalty(int x, int z, ServiceCoverage coverage)
        {
            if (!IsInBounds(x, z)) return 0;
            int index = CellIndex(x, z);
            var ages = AgesAt(index, _cells[x, z]);
            return (_homeSchool[index] == 0 && ages.Children != 0 ? MissingSchoolPenalty : 0) +
                ((coverage & ServiceCoverage.Health) == 0 && ages.Seniors != 0 ? MissingHealthcarePenalty : 0);
        }

        private void RefreshPeople()
        {
            RefreshCoverage();
            if (!_peopleDirty) return;
            _peopleDirty = false;
            Array.Clear(_workersByEducation, 0, _workersByEducation.Length);
            _children = _seniors = _universityResidents = 0;
            foreach (int index in _orderedConsumers)
            {
                CityCell cell = _cells[index / GridSize, index % GridSize];
                if (cell.Type != CellType.Residential) continue;
                AgeGroups ages = AgesAt(index, cell);
                byte education = _homeEducation[index];
                _workersByEducation[education] += ages.Workers;
                _children += ages.Children;
                _seniors += ages.Seniors;
                if (education == 2) _universityResidents += BuildingCatalog.Residents(cell);
            }
        }

        private void AdvanceEducation()
        {
            bool changed = false;
            foreach (int index in _orderedConsumers)
            {
                byte level = _homeEducation[index];
                int school = _homeSchool[index] - 1;
                if (school != level + 1) continue;
                float chance = school == 1 ? SecondaryEducationChance : UniversityEducationChance;
                if (NextRandom() >= chance) continue;
                _homeEducation[index] = (byte)school;
                changed = true;
            }
            if (!changed) return;
            _coverageDirty = true;
            RefreshCoverage();
        }

        private static byte SchoolEducation(BuildingModel model) => model switch
        {
            BuildingModel.PrimarySchool or BuildingModel.HighSchool => 1,
            BuildingModel.University => 2,
            _ => 0
        };

        private static int JobEducation(CityCell cell) => cell.Type == CellType.Commercial ?
            IsOffice(cell.Model) ? UniversityJobs : SecondaryJobs : UnrestrictedJobs;

        private void RefreshQualifiedJobs()
        {
            RefreshPeople();
            Array.Clear(_reachableJobsByEducation, 0, _reachableJobsByEducation.Length);
            int officeJobs = 0;
            foreach (int index in _orderedConsumers)
            {
                int x = index / GridSize, z = index % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.Type == CellType.Residential) continue;
                int required = JobEducation(cell);
                int jobs = OperatingJobs(x, z, cell);
                if (required == UniversityJobs) officeJobs += jobs;
                // The traffic matcher already ruled out jobs that no worker can reach.
                _reachableJobsByEducation[required] += ReachableJobsAt(x, z, jobs, cell);
            }
            int university = _workersByEducation[2];
            int secondary = _workersByEducation[1];
            int unqualified = _workersByEducation[0];
            _officeWorkerSurplus = Math.Max(0, university - officeJobs);
            _qualifiedFilled[UniversityJobs] = Math.Min(university, _reachableJobsByEducation[UniversityJobs]);
            university -= _qualifiedFilled[UniversityJobs];
            _qualifiedFilled[SecondaryJobs] = Math.Min(university + secondary, _reachableJobsByEducation[SecondaryJobs]);
            _qualifiedFilled[UnrestrictedJobs] = Math.Min(university + secondary + unqualified -
                _qualifiedFilled[SecondaryJobs], _reachableJobsByEducation[UnrestrictedJobs]);
            OfficeDemand = Math.Min(100, _officeWorkerSurplus * 100 / Math.Max(20, _workersByEducation[2]));
            _staffingTrafficVersion = TrafficVersion;
            UpdateEmploymentPercent();
        }

        internal int QualificationFill(BuildingModel model, CellType type)
        {
            int required = JobEducation(new CityCell { Type = type, Model = model });
            int slots = _reachableJobsByEducation[required];
            if (slots == 0) return required == UnrestrictedJobs ? 100 : 0;
            return _qualifiedFilled[required] * 100 / slots;
        }

        private int QualifiedEmployed => Math.Min(_trafficResult?.FilledJobs ?? 0,
            _qualifiedFilled[0] + _qualifiedFilled[1] + _qualifiedFilled[2]);

        private void DropHomeEducation(int index)
        {
            if (_homeEducation[index] == 0) return;
            (_droppedEducation ??= new List<HomeEducationData>()).Add(
                new HomeEducationData { index = index, level = _homeEducation[index] });
            _homeEducation[index] = 0;
            _coverageDirty = true;
        }

        private List<HomeEducationData> TakeDroppedEducation()
        {
            var result = _droppedEducation;
            _droppedEducation = null;
            return result;
        }

        private void WriteHomeEducation(CitySnapshot snapshot)
        {
            int count = 0;
            foreach (int index in _utilityConsumers)
                if (_homeEducation[index] > 0) count++;
            if (count == 0) return;
            snapshot.homeEducation = new HomeEducationData[count];
            int offset = 0;
            foreach (int index in _utilityConsumers)
                if (_homeEducation[index] > 0)
                    snapshot.homeEducation[offset++] = new HomeEducationData { index = index, level = _homeEducation[index] };
        }

        private bool RestoreHomeEducation(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < EducationSchemaVersion || snapshot.homeEducation == null) return true;
            int previous = -1;
            foreach (var entry in snapshot.homeEducation)
            {
                if (entry.index <= previous || entry.index >= GridSize * GridSize || entry.level is < 1 or > 2) return false;
                CityCell cell = _cells[entry.index / GridSize, entry.index % GridSize];
                if (cell.Type == CellType.Residential && cell.Level != 0) _homeEducation[entry.index] = entry.level;
                previous = entry.index;
            }
            return true;
        }
    }
}
