using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using _2026_WpfApp7.Models;

namespace _2026_WpfApp7.Services
{
    /// <summary>存檔紀錄中的一筆檔案。</summary>
    public sealed class ArchiveItem
    {
        public ArchiveItem(string filePath)
        {
            FilePath = filePath;
        }

        public string FilePath { get; }

        public string FileName => Path.GetFileName(FilePath);

        public string Format => Path.GetExtension(FilePath).TrimStart('.').ToUpperInvariant();

        public string SizeText
        {
            get
            {
                try
                {
                    long size = new FileInfo(FilePath).Length;
                    return size < 1024 ? $"{size} B" : $"{size / 1024.0:F1} KB";
                }
                catch
                {
                    return "-";
                }
            }
        }

        public string TimeText
        {
            get
            {
                try { return File.GetLastWriteTime(FilePath).ToString("yyyy-MM-dd HH:mm"); }
                catch { return "-"; }
            }
        }

        public override string ToString() => $"{FileName}    （{Format}，{SizeText}，{TimeText}）";
    }

    /// <summary>
    /// 存檔服務：把「目前篩選後 + 勾選欄位」的資料匯出成 CSV / JSON，
    /// 並可列出、載入、刪除歷史存檔。
    /// </summary>
    public static class ArchiveService
    {
        /// <summary>存檔根目錄（位於執行檔旁邊的「存檔資料」資料夾）。</summary>
        public static string Root
        {
            get
            {
                string dir = Path.Combine(AppContext.BaseDirectory, "存檔資料");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string DatasetFolder(string key)
        {
            string safeKey = string.IsNullOrWhiteSpace(key) ? "其他" : key;
            string dir = Path.Combine(Root, safeKey);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string BuildFilePath(string key, string extension, string? customName)
        {
            string folder = DatasetFolder(key);
            string baseName;

            if (!string.IsNullOrWhiteSpace(customName))
            {
                baseName = string.Concat(customName!.Trim()
                    .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            }
            else
            {
                baseName = $"{key}_{DateTime.Now:yyyyMMdd_HHmmss}";
            }

            string path = Path.Combine(folder, baseName + extension);
            int index = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(folder, $"{baseName}_{index}{extension}");
                index++;
            }

            return path;
        }

        /// <summary>匯出 CSV（UTF-8 BOM，Excel 可直接開啟中文）。</summary>
        public static string SaveCsv(string key, IReadOnlyList<string> headers,
            IReadOnlyList<string[]> rows, string? customName)
        {
            string path = BuildFilePath(key, ".csv", customName);
            var sb = new StringBuilder();

            sb.AppendLine(string.Join(",", headers.Select(CsvParser.Escape)));
            foreach (var row in rows)
                sb.AppendLine(string.Join(",", row.Select(CsvParser.Escape)));

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }

        /// <summary>匯出 JSON（數字欄位會輸出成真正的數字）。</summary>
        public static string SaveJson(string key, string title, IReadOnlyList<string> headers,
            IReadOnlyList<string[]> rows, string? customName)
        {
            string path = BuildFilePath(key, ".json", customName);

            var list = new List<Dictionary<string, object?>>();
            foreach (var row in rows)
            {
                var item = new Dictionary<string, object?>();
                for (int c = 0; c < headers.Count; c++)
                {
                    string raw = c < row.Length ? row[c] : string.Empty;
                    item[headers[c]] = double.TryParse(raw, out double number) ? number : raw;
                }
                list.Add(item);
            }

            var payload = new Dictionary<string, object?>
            {
                ["資料集"] = title,
                ["匯出時間"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["筆數"] = list.Count,
                ["資料"] = list
            };

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            File.WriteAllText(path, JsonSerializer.Serialize(payload, options), new UTF8Encoding(false));
            return path;
        }

        /// <summary>列出所有存檔（新到舊）。</summary>
        public static List<ArchiveItem> ListAll()
        {
            var items = new List<ArchiveItem>();
            if (!Directory.Exists(Root)) return items;

            foreach (var file in Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".csv" || ext == ".json")
                    items.Add(new ArchiveItem(file));
            }

            return items.OrderByDescending(i => i.TimeText).ToList();
        }

        public static void Delete(string filePath)
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
        }

        public static void OpenFolder(string folder)
        {
            if (Directory.Exists(folder))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }

        public static void OpenFile(string filePath)
        {
            if (File.Exists(filePath))
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
        }

        /// <summary>讀取存檔（CSV 或 JSON）並自動偵測欄位，還原成 OpenDataSet。</summary>
        public static OpenDataSet Load(string filePath)
        {
            string text = CsvParser.Decode(File.ReadAllBytes(filePath));
            var columns = new List<string>();
            var rows = new List<string[]>();

            if (Path.GetExtension(filePath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                using var document = JsonDocument.Parse(text);
                JsonElement root = document.RootElement;

                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("資料", out var inner))
                {
                    root = inner;
                }

                if (root.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("JSON 存檔格式不正確（最外層應為陣列）。");

                foreach (var element in root.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object) continue;

                    if (columns.Count == 0)
                    {
                        foreach (var property in element.EnumerateObject())
                            columns.Add(property.Name);
                    }

                    var cells = new string[columns.Count];
                    for (int c = 0; c < columns.Count; c++)
                    {
                        cells[c] = element.TryGetProperty(columns[c], out var value)
                            ? value.ToString()
                            : string.Empty;
                    }

                    rows.Add(cells);
                }
            }
            else
            {
                var parsed = CsvParser.Parse(text);
                int start = 0;
                while (start < parsed.Count && parsed[start].All(string.IsNullOrWhiteSpace)) start++;

                if (start < parsed.Count)
                {
                    columns.AddRange(parsed[start].Select(h => h.Replace("\uFEFF", string.Empty).Trim()));
                    for (int i = start + 1; i < parsed.Count; i++)
                    {
                        if (parsed[i].All(string.IsNullOrWhiteSpace)) continue;
                        var cells = new string[columns.Count];
                        for (int c = 0; c < columns.Count; c++)
                            cells[c] = c < parsed[i].Length ? parsed[i][c].Trim() : string.Empty;
                        rows.Add(cells);
                    }
                }
            }

            var info = DatasetInfoFactory.AutoDetect(Path.GetFileNameWithoutExtension(filePath), columns, rows);
            var data = new OpenDataSet(info) { Source = $"存檔載入（{Path.GetFileName(filePath)}）", RawText = text };
            data.Columns.AddRange(columns);
            data.Rows.AddRange(rows);
            return data;
        }
    }
}
