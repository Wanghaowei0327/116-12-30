using System;

namespace _2026_WpfApp7.Models
{
    /// <summary>
    /// 一個可以畫成圖表的數值欄位（記錄它在 CSV 中的欄位序號）。
    /// </summary>
    public sealed class NumericField
    {
        public NumericField(int columnIndex, string displayName, string unit = "", string? shortName = null)
        {
            ColumnIndex = columnIndex;
            DisplayName = displayName;
            Unit = unit;
            ShortName = shortName ?? displayName;
        }

        /// <summary>在 CSV 中的欄位索引（從 0 開始）。</summary>
        public int ColumnIndex { get; }

        /// <summary>給使用者看的欄位名稱，例如「進站人次」。</summary>
        public string DisplayName { get; }

        /// <summary>單位，例如「人次」。</summary>
        public string Unit { get; }

        /// <summary>圖例上使用的短名稱。</summary>
        public string ShortName { get; }

        /// <summary>顯示名稱（含單位）。</summary>
        public string DisplayNameWithUnit =>
            string.IsNullOrWhiteSpace(Unit) ? DisplayName : $"{DisplayName}（{Unit}）";
    }

    /// <summary>
    /// 資料集中繼資料：標題、來源網址、標籤欄位、可繪圖欄位等。
    /// 每一筆開放資料集都對應一個 DatasetInfo。
    /// </summary>
    public sealed class DatasetInfo
    {
        public string Key { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string Publisher { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;

        /// <summary>data.gov.tw / data.taipei 的下載網址（可即時讀取）。</summary>
        public string DefaultUrl { get; init; } = string.Empty;

        /// <summary>離線備援檔名（放在輸出目錄的 Data 資料夾）。</summary>
        public string LocalFileName { get; init; } = string.Empty;

        /// <summary>X 軸標籤所在的欄位索引；-1 表示改用 LabelBuilder 組合。</summary>
        public int LabelColumnIndex { get; init; } = -1;

        /// <summary>自訂標籤組法（例如 YouBike 用「年/月」）。</summary>
        public Func<string[], string>? LabelBuilder { get; init; }

        /// <summary>統計期欄位索引（用來產生「年度」下拉篩選）；-1 表示沒有。</summary>
        public int PeriodColumnIndex { get; init; } = -1;

        /// <summary>預設顯示筆數（0 表示全部）。</summary>
        public int DefaultTopN { get; init; }

        /// <summary>Y 軸標題。</summary>
        public string YAxisTitle { get; init; } = "數值";

        public List<NumericField> NumericFields { get; init; } = new();

        /// <summary>依資料列取得圖表 X 軸標籤。</summary>
        public string BuildLabel(string[] row)
        {
            if (LabelBuilder != null)
            {
                try { return LabelBuilder(row); }
                catch { /* 欄位數不足時退回下列邏輯 */ }
            }

            if (LabelColumnIndex >= 0 && LabelColumnIndex < row.Length)
                return row[LabelColumnIndex];

            return row.Length > 0 ? row[0] : string.Empty;
        }

        /// <summary>讓 ComboBox 等控制項直接顯示資料集名稱。</summary>
        public override string ToString() => Title;
    }
}
