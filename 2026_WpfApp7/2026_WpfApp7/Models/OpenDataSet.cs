using System;
using System.Text.RegularExpressions;

namespace _2026_WpfApp7.Models
{
    /// <summary>
    /// 一份已載入的開放資料集：欄位名稱 + 資料列 + 來源說明。
    /// </summary>
    public sealed class OpenDataSet
    {
        public OpenDataSet(DatasetInfo info)
        {
            Info = info;
        }

        public DatasetInfo Info { get; }

        public List<string> Columns { get; } = new();

        public List<string[]> Rows { get; } = new();

        /// <summary>資料來源說明（即時下載 / 離線備援 / 存檔載入）。</summary>
        public string Source { get; set; } = string.Empty;

        public DateTime LoadedAt { get; set; } = DateTime.Now;

        public string RawText { get; set; } = string.Empty;

        /// <summary>
        /// 取得「統計期」的所有分組（例如 108、109 或 85、86），
        /// 由新到舊自動排序。沒有統計期欄位時回傳空清單。
        /// </summary>
        public List<string> GetPeriodGroups()
        {
            var result = new List<string>();

            if (Info.PeriodColumnIndex < 0)
                return result;

            foreach (var row in Rows)
            {
                if (Info.PeriodColumnIndex >= row.Length) continue;
                var group = PeriodHelper.ExtractGroup(row[Info.PeriodColumnIndex]);
                if (group != null && !result.Contains(group))
                    result.Add(group);
            }

            // 85、86…115 或 2020、2021…2026，都以數字大小排序
            result.Sort((a, b) =>
            {
                int na = int.TryParse(a, out var x) ? x : int.MaxValue;
                int nb = int.TryParse(b, out var y) ? y : int.MaxValue;
                return na.CompareTo(nb);
            });

            return result;
        }
    }

    /// <summary>
    /// 統計期字串的處理工具：把「85年」「115年 9月」「2020」轉成同一個年分群組。
    /// </summary>
    public static class PeriodHelper
    {
        private static readonly Regex YearRegex =
            new(@"(?<y>\d{2,4})\s*年", RegexOptions.Compiled);

        private static readonly Regex LeadingYearRegex =
            new(@"^\s*(?<y>\d{4})", RegexOptions.Compiled);

        /// <summary>取得年分群組（回傳原始數字字串，例如 "115" 或 "2020"）。</summary>
        public static string? ExtractGroup(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;

            var match = YearRegex.Match(value);
            if (match.Success) return match.Groups["y"].Value;

            match = LeadingYearRegex.Match(value);
            if (match.Success) return match.Groups["y"].Value;

            return null;
        }

        /// <summary>把群組數字轉成友善的顯示文字。</summary>
        public static string FormatGroup(string group)
        {
            if (int.TryParse(group, out int year) && year < 1000)
                return $"民國 {year} 年";

            return $"{group} 年";
        }
    }
}
