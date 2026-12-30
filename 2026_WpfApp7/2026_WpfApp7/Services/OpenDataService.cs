using System.IO;
using System.Net.Http;
using _2026_WpfApp7.Models;

namespace _2026_WpfApp7.Services
{
    /// <summary>
    /// 開放資料讀取服務：優先「即時」從資料網址下載，
    /// 失敗時自動退回專案內建的 CSV（離線備援）。
    /// </summary>
    public static class OpenDataService
    {
        private static readonly HttpClient Client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        public static string LocalDataFolder => Path.Combine(AppContext.BaseDirectory, "Data");

        /// <summary>
        /// 讀取指定資料集。url 可被使用者修改，因此每次都以傳入網址為準。
        /// </summary>
        public static async Task<OpenDataSet> LoadAsync(DatasetInfo info, string url)
        {
            var failures = new List<string>();

            // 1. 即時下載
            if (!string.IsNullOrWhiteSpace(url))
            {
                try
                {
                    byte[] bytes = await Client.GetByteArrayAsync(url);
                    string text = CsvParser.Decode(bytes);
                    string host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "網路";

                    var downloaded = CsvParser.BuildDataSet(info, text, $"即時下載（{host}）");
                    if (downloaded.Rows.Count > 0 && downloaded.Columns.Count > 0)
                        return downloaded;

                    failures.Add("下載內容不是有效的 CSV");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException)
                {
                    failures.Add($"網路失敗：{ex.Message}");
                }
            }

            // 2. 離線備援
            string localPath = Path.Combine(LocalDataFolder, info.LocalFileName);
            if (File.Exists(localPath))
            {
                byte[] bytes = await File.ReadAllBytesAsync(localPath);
                string text = CsvParser.Decode(bytes);
                var local = CsvParser.BuildDataSet(info, text, $"離線備援（{info.LocalFileName}）");
                if (local.Rows.Count > 0)
                    return local;

                failures.Add("離線檔內容為空");
            }
            else
            {
                failures.Add($"找不到離線檔：{localPath}");
            }

            throw new FileNotFoundException(
                $"「{info.Title}」讀取失敗。\n" + string.Join("\n", failures));
        }
    }
}
