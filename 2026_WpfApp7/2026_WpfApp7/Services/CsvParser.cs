using System.Text;
using _2026_WpfApp7.Models;

namespace _2026_WpfApp7.Services
{
    /// <summary>
    /// CSV 解析工具：自動判斷編碼（UTF-8 / UTF-8 BOM / UTF-16 / Big5），
    /// 並以狀態機解析「有引號、欄位內含逗號或換行」的標準 CSV。
    /// </summary>
    public static class CsvParser
    {
        static CsvParser()
        {
            // 註冊 CodePages 提供者，才能使用 Big5（950）
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        /// <summary>依位元組內容自動判斷編碼並轉成字串。</summary>
        public static string Decode(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);

            try
            {
                // 嚴格模式：只要不是合法 UTF-8 就會丟出例外，改用 Big5 解讀
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(950).GetString(bytes);
            }
        }

        /// <summary>把 CSV 文字解析成「列 → 欄位」清單。</summary>
        public static List<string[]> Parse(string text)
        {
            var result = new List<string[]>();
            var field = new StringBuilder();
            var row = new List<string>();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];

                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(ch);
                    }
                }
                else
                {
                    switch (ch)
                    {
                        case '"':
                            inQuotes = true;
                            break;
                        case ',':
                            row.Add(field.ToString());
                            field.Clear();
                            break;
                        case '\r':
                            break;
                        case '\n':
                            row.Add(field.ToString());
                            field.Clear();
                            result.Add(row.ToArray());
                            row.Clear();
                            break;
                        default:
                            field.Append(ch);
                            break;
                    }
                }
            }

            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                result.Add(row.ToArray());
            }

            return result;
        }

        /// <summary>把原始文字包成 OpenDataSet（第一列非空白列視為表頭）。</summary>
        public static OpenDataSet BuildDataSet(DatasetInfo info, string text, string source)
        {
            var rows = Parse(text);
            var data = new OpenDataSet(info) { RawText = text, Source = source };

            int start = 0;
            while (start < rows.Count && rows[start].All(c => string.IsNullOrWhiteSpace(c)))
                start++;

            if (start >= rows.Count)
                return data;

            var header = rows[start]
                .Select(h => h.Replace("\uFEFF", string.Empty).Trim())
                .ToList();

            data.Columns.AddRange(header);

            for (int i = start + 1; i < rows.Count; i++)
            {
                var raw = rows[i];
                if (raw.All(string.IsNullOrWhiteSpace))
                    continue;

                var cells = new string[header.Count];
                for (int c = 0; c < header.Count; c++)
                    cells[c] = c < raw.Length ? raw[c].Trim() : string.Empty;

                data.Rows.Add(cells);
            }

            return data;
        }

        /// <summary>把欄位內容寫成 CSV 的一格（必要時補上雙引號）。</summary>
        public static string Escape(string? value)
        {
            value ??= string.Empty;
            bool needQuote = value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r');
            if (!needQuote) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
