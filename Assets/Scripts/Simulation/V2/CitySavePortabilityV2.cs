using System;
using System.IO;
using System.Text;

namespace XCity.V2
{
    public enum SavePortabilityStatus
    {
        Success,
        EmptyInput,
        InvalidJson,
        MissingSummaryOrCity,
        UnsupportedVersion,
        CorruptedCityData,
        IoError,
        UnsupportedLot
    }

    // Pure C# save JSON validation, export, and import utility compatible with CitySnapshotV2 and Unity JsonUtility.
    public static class CitySavePortabilityV2
    {
        public const string ExportFileExtension = ".xcity.json";
        public const string ExportFolderName = "Exports";

        [Serializable]
        public sealed class PortableSaveDocument
        {
            public CitySaveSummary summary;
            public CitySnapshotV2 city;
        }

        public static string ExportToJson(RestoredCityV2 city, string cityName, Func<object, string> encode)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (encode == null) throw new ArgumentNullException(nameof(encode));

            var snapshot = CitySnapshotV2.Capture(city);
            var document = new PortableSaveDocument
            {
                city = snapshot,
                summary = new CitySaveSummary
                {
                    FormatVersion = snapshot.FormatVersion,
                    name = string.IsNullOrWhiteSpace(cityName) ? "" : cityName.Trim(),
                    money = snapshot.Money,
                    population = snapshot.Statistics.Population,
                    day = 1 + (int)XCity.GameClock.TimeAt(snapshot.TickCount, 0),
                    savedUtcTicks = DateTime.UtcNow.Ticks
                }
            };
            return encode(document);
        }

        public static SavePortabilityStatus ValidateAndImport(
            string json,
            Func<string, Type, object> decode,
            out RestoredCityV2 city,
            out CitySaveSummary summary)
        {
            city = null;
            summary = null;

            if (decode == null) throw new ArgumentNullException(nameof(decode));
            if (string.IsNullOrWhiteSpace(json)) return SavePortabilityStatus.EmptyInput;

            string trimmed = json.Trim();
            if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[trimmed.Length - 1] != '}')
                return SavePortabilityStatus.InvalidJson;
            if (!trimmed.Contains("\"summary\"", StringComparison.Ordinal) ||
                !trimmed.Contains("\"city\"", StringComparison.Ordinal))
                return SavePortabilityStatus.MissingSummaryOrCity;

            PortableSaveDocument document;
            try
            {
                document = decode(trimmed, typeof(PortableSaveDocument)) as PortableSaveDocument;
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException)
            {
                return SavePortabilityStatus.InvalidJson;
            }
            catch (Exception ex) when (ex.GetType().Name.Contains("Json", StringComparison.OrdinalIgnoreCase))
            {
                return SavePortabilityStatus.InvalidJson;
            }

            if (document == null || document.summary == null || document.city == null)
                return SavePortabilityStatus.MissingSummaryOrCity;

            // Reject empty "{}" objects decoded by Unity JsonUtility (which default-constructs summary/city with FormatVersion 0).
            if (document.summary.FormatVersion == 0 && document.city.FormatVersion == 0)
                return SavePortabilityStatus.MissingSummaryOrCity;

            if (document.summary.FormatVersion < CitySnapshotV2.MinSupportedFormat ||
                document.summary.FormatVersion > CitySnapshotV2.CurrentFormat ||
                document.city.FormatVersion < CitySnapshotV2.MinSupportedFormat ||
                document.city.FormatVersion > CitySnapshotV2.CurrentFormat)
            {
                return SavePortabilityStatus.UnsupportedVersion;
            }

            if (document.city.BuildingScaleVersion > 1 ||
                document.city.TerrainRevision > RealTerrainCatalog.Revision)
            {
                return SavePortabilityStatus.UnsupportedVersion;
            }

            if (document.summary.FormatVersion != document.city.FormatVersion)
                return SavePortabilityStatus.CorruptedCityData;

            SnapshotLoadResult restoreResult;
            try
            {
                restoreResult = CitySnapshotV2.Restore(document.city, out city);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
            {
                city = null;
                return SavePortabilityStatus.CorruptedCityData;
            }

            if (restoreResult == SnapshotLoadResult.UnsupportedLot) return SavePortabilityStatus.UnsupportedLot;
            if (restoreResult == SnapshotLoadResult.Incompatible)
            {
                city = null;
                return SavePortabilityStatus.UnsupportedVersion;
            }
            if (restoreResult != SnapshotLoadResult.Success || city == null)
            {
                city = null;
                return SavePortabilityStatus.CorruptedCityData;
            }

            summary = new CitySaveSummary
            {
                FormatVersion = CitySnapshotV2.CurrentFormat,
                name = string.IsNullOrWhiteSpace(document.summary.name) ? "" : document.summary.name.Trim(),
                money = city.Economy.Money,
                population = city.Economy.Population,
                day = 1 + (int)XCity.GameClock.TimeAt(city.Economy.TickCount, 0),
                savedUtcTicks = document.summary.savedUtcTicks > 0 && document.summary.savedUtcTicks <= DateTime.MaxValue.Ticks
                    ? document.summary.savedUtcTicks
                    : DateTime.UtcNow.Ticks
            };
            return SavePortabilityStatus.Success;
        }

        public static string BuildExportFileName(string cityName, DateTime utcNow)
        {
            var sb = new StringBuilder(48);
            if (!string.IsNullOrWhiteSpace(cityName))
            {
                for (int i = 0; i < cityName.Length && sb.Length < 24; i++)
                {
                    char ch = cityName[i];
                    if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                        sb.Append(ch);
                    else if ((ch == ' ' || ch == '-' || ch == '_') && sb.Length > 0 && sb[sb.Length - 1] != '_')
                        sb.Append('_');
                }
            }
            if (sb.Length == 0) sb.Append("XCity");
            else if (sb[sb.Length - 1] == '_') sb.Length--;

            sb.Append('_');
            sb.Append(utcNow.ToString("yyyyMMdd_HHmmss"));
            sb.Append(ExportFileExtension);
            return sb.ToString();
        }

        public static SavePortabilityStatus ExportToFile(
            RestoredCityV2 city,
            string cityName,
            string exportsDirectory,
            Func<object, string> encode,
            out string writtenPath)
        {
            writtenPath = null;
            if (city == null || encode == null || string.IsNullOrWhiteSpace(exportsDirectory))
                return SavePortabilityStatus.IoError;

            try
            {
                string json = ExportToJson(city, cityName, encode);
                Directory.CreateDirectory(exportsDirectory);
                string fileName = BuildExportFileName(cityName, DateTime.UtcNow);
                string fullPath = Path.Combine(exportsDirectory, fileName);
                string tempPath = fullPath + ".tmp";
                try
                {
                    File.WriteAllText(tempPath, json, Encoding.UTF8);
                    if (File.Exists(fullPath)) File.Delete(fullPath);
                    File.Move(tempPath, fullPath);
                }
                finally
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                writtenPath = fullPath;
                return SavePortabilityStatus.Success;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                writtenPath = null;
                return SavePortabilityStatus.IoError;
            }
        }

        public static SavePortabilityStatus ImportFromFile(
            string filePath,
            Func<string, Type, object> decode,
            out RestoredCityV2 city,
            out CitySaveSummary summary)
        {
            city = null;
            summary = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return SavePortabilityStatus.IoError;

            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                return ValidateAndImport(json, decode, out city, out summary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return SavePortabilityStatus.IoError;
            }
        }

        public static string FindLatestExportFile(string exportsDirectory)
        {
            if (string.IsNullOrWhiteSpace(exportsDirectory) || !Directory.Exists(exportsDirectory))
                return null;

            try
            {
                string[] files = Directory.GetFiles(exportsDirectory, "*" + ExportFileExtension);
                if (files.Length == 0) return null;
                string latest = files[0];
                DateTime latestTime = File.GetLastWriteTimeUtc(latest);
                for (int i = 1; i < files.Length; i++)
                {
                    DateTime t = File.GetLastWriteTimeUtc(files[i]);
                    if (t > latestTime)
                    {
                        latestTime = t;
                        latest = files[i];
                    }
                }
                return latest;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
