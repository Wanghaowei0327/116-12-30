using System.Globalization;

namespace _2026_WpfApp7.Models
{
    /// <summary>
    /// 由「欄位 + 資料」自動推測 DatasetInfo。
    /// 主要用於載入存檔（存檔只有資料、沒有原始中繼資料）時重建圖表設定。
    /// </summary>
    public static class DatasetInfoFactory
    {
        public static DatasetInfo AutoDetect(string key, IReadOnlyList<string> columns, IReadOnlyList<string[]> rows)
        {
            var numericFields = new List<NumericField>();

            for (int c = 0; c < columns.Count; c++)
            {
                int nonEmpty = 0, numeric = 0;
                foreach (var row in rows)
                {
                    if (c >= row.Length || string.IsNullOrWhiteSpace(row[c])) continue;
                    nonEmpty++;
                    if (double.TryParse(row[c], NumberStyles.Any, CultureInfo.InvariantCulture, out _))
                        numeric++;
                }

                if (nonEmpty > 0 && numeric >= nonEmpty * 0.8)
                    numericFields.Add(new NumericField(c, columns[c], shortName: columns[c]));
            }

            bool IsNumericColumn(int c) => numericFields.Any(f => f.ColumnIndex == c);

            // 統計期欄位：值裡常出現「xx年」的欄位
            int periodColumn = -1;
            for (int c = 0; c < columns.Count; c++)
            {
                if (IsNumericColumn(c)) continue;

                int total = 0, matched = 0;
                foreach (var row in rows)
                {
                    if (c >= row.Length || string.IsNullOrWhiteSpace(row[c])) continue;
                    total++;
                    if (PeriodHelper.ExtractGroup(row[c]) != null) matched++;
                }

                if (total > 0 && matched >= total * 0.5)
                {
                    periodColumn = c;
                    break;
                }
            }

            // 標籤欄位：非數值、非統計期欄位中，相異值最多者
            int labelColumn = -1;
            int bestDistinct = 0;
            for (int c = 0; c < columns.Count; c++)
            {
                if (IsNumericColumn(c) || c == periodColumn) continue;

                var distinct = new HashSet<string>();
                foreach (var row in rows)
                {
                    if (c < row.Length && !string.IsNullOrWhiteSpace(row[c]))
                        distinct.Add(row[c]);
                }

                if (distinct.Count > bestDistinct)
                {
                    bestDistinct = distinct.Count;
                    labelColumn = c;
                }
            }

            if (labelColumn < 0) labelColumn = periodColumn >= 0 ? periodColumn : 0;

            return new DatasetInfo
            {
                Key = key,
                Title = key,
                Publisher = "存檔資料",
                Description = "由存檔還原的資料集",
                DefaultUrl = string.Empty,
                LocalFileName = string.Empty,
                LabelColumnIndex = labelColumn,
                PeriodColumnIndex = periodColumn,
                YAxisTitle = "數值",
                NumericFields = numericFields
            };
        }
    }
}
