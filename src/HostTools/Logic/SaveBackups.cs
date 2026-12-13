using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HostTools
{
    /// <summary>Names and retention of the save backups (no file system, so it is testable).</summary>
    public static class SaveBackups
    {
        public const string Prefix = "BoardSaves_";
        public const string Extension = ".pps";
        private const string TimeFormat = "yyyyMMdd-HHmmss";

        /// <summary>e.g. BoardSaves_20261128-213005_Zug07.pps ("Zug" = turn, 1-based like in the load dialog).</summary>
        public static string FileName(DateTime time, int turnNumberZeroBased) =>
            $"{Prefix}{time.ToString(TimeFormat, CultureInfo.InvariantCulture)}_Zug{turnNumberZeroBased + 1:00}{Extension}";

        /// <summary>Time from a backup name, null for other files.</summary>
        public static DateTime? ParseTime(string fileName)
        {
            if (fileName == null || !fileName.StartsWith(Prefix, StringComparison.Ordinal) ||
                !fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                return null;
            string rest = fileName.Substring(Prefix.Length);
            if (rest.Length < TimeFormat.Length)
                return null;
            return DateTime.TryParseExact(rest.Substring(0, TimeFormat.Length), TimeFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t)
                ? t
                : (DateTime?)null;
        }

        /// <summary>
        /// Which backups get deleted: everything above <paramref name="keepCount"/> (oldest first) and everything
        /// older than <paramref name="maxAgeDays"/>. 0 = no limit. Other files are never deleted.
        /// The newest backup is always kept.
        /// </summary>
        public static List<string> SelectToDelete(IEnumerable<string> fileNames, int keepCount, int maxAgeDays, DateTime now)
        {
            var backups = fileNames
                .Select(n => new { Name = n, Time = ParseTime(n) })
                .Where(b => b.Time.HasValue)
                .OrderByDescending(b => b.Time.Value)
                .ThenByDescending(b => b.Name, StringComparer.Ordinal)
                .ToList();
            var delete = new List<string>();
            for (int i = 1; i < backups.Count; i++) // i = 0: the newest stays
            {
                bool tooMany = keepCount > 0 && i >= keepCount;
                bool tooOld = maxAgeDays > 0 && (now - backups[i].Time.Value).TotalDays > maxAgeDays;
                if (tooMany || tooOld)
                    delete.Add(backups[i].Name);
            }
            return delete;
        }
    }
}
