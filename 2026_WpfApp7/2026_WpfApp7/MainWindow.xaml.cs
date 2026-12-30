using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LiveChartsCore;
using LiveChartsCore.Kernel.Sketches;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using _2026_WpfApp7.Models;
using _2026_WpfApp7.Services;

namespace _2026_WpfApp7
{
    /// <summary>
    /// 主視窗：即時讀取臺北市開放資料（data.taipei / data.gov.tw），
    /// 以 LiveCharts2 呈現圖表，並可把「目前檢視」的資料存檔。
    /// </summary>
    public partial class MainWindow : Window
    {
        // LiveCharts2 系列配色
        private static readonly SKColor[] Palette =
        {
            new SKColor(0x19, 0x76, 0xD2), new SKColor(0xEF, 0x53, 0x50),
            new SKColor(0x43, 0xA0, 0x47), new SKColor(0xFF, 0xA0, 0x00),
            new SKColor(0x7B, 0x1F, 0xA2), new SKColor(0x00, 0xAC, 0xC1),
            new SKColor(0x8D, 0x6E, 0x63), new SKColor(0xD8, 0x1B, 0x60),
            new SKColor(0x55, 0x8B, 0x2F), new SKColor(0x3F, 0x51, 0xB5),
            new SKColor(0xF4, 0x51, 0x1E), new SKColor(0x00, 0x96, 0x88)
        };

        private readonly List<DatasetInfo> _datasets = new();
        private readonly List<string> _periodGroups = new();
        private readonly List<CheckBox> _fieldBoxes = new();

        private OpenDataSet? _data;
        private DataTable? _table;
        private List<string[]> _viewRows = new();

        private string _chartType = "Column";
        private bool _ready;      // 建構完成後才處理 UI 事件
        private bool _suppress;   // 程式設定控制項時暫停事件

        public MainWindow()
        {
            InitializeComponent();

            BuildDatasets();

            DatasetCombo.ItemsSource = _datasets;
            DatasetCombo.DisplayMemberPath = nameof(DatasetInfo.Title);
            DatasetCombo.SelectionChanged += DatasetCombo_SelectionChanged;

            TopNCombo.ItemsSource = new[] { "全部", "10", "20", "50", "100" };
            TopNCombo.SelectedIndex = 0;

            _ready = true;

            DatasetCombo.SelectedIndex = 0;   // 啟動後自動讀取第一個資料集
            RefreshArchiveList();
        }

        /// <summary>四個開放資料集的中繼資料（網址、欄位、X 軸與統計期）。</summary>
        private void BuildDatasets()
        {
            // 1. 臺北市 YouBike 每月使用量
            _datasets.Add(new DatasetInfo
            {
                Key = "youbike",
                Title = "1. 臺北市 YouBike 每月使用量",
                Publisher = "臺北市政府交通局",
                Description = "臺北市 YouBike 各月份租借使用次數",
                DefaultUrl = "https://data.taipei/api/dataset/d8cefb03-aba2-41ca-9996-d8774313cdc6/resource/8f690548-61bc-4bff-8baa-01d465eb672c/download",
                LocalFileName = "youbike.csv",
                LabelColumnIndex = -1,
                LabelBuilder = row => row.Length > 2 ? $"{row[1]}/{row[2].PadLeft(2, '0')}" : (row.Length > 1 ? row[1] : ""),
                PeriodColumnIndex = 1,
                DefaultTopN = 0,
                YAxisTitle = "使用次數",
                NumericFields = new List<NumericField>
                {
                    new(5, "YouBike 使用量", "次", "使用量")
                }
            });

            // 2. 臺北捷運各站進出站人次
            _datasets.Add(new DatasetInfo
            {
                Key = "mrt",
                Title = "2. 臺北捷運各站進出站人次",
                Publisher = "臺北大眾捷運股份有限公司",
                Description = "臺北捷運各車站每年進站、出站人次",
                DefaultUrl = "https://tsis.dbas.gov.taipei/statis/webMain.aspx?sys=220&ymf=8500&kind=21&type=0&funid=a05023601&cycle=4&outmode=12&compmode=0&outkind=3&deflst=2&nzo=1",
                LocalFileName = "mrt.csv",
                LabelColumnIndex = 1,
                PeriodColumnIndex = 0,
                DefaultTopN = 20,
                YAxisTitle = "人次",
                NumericFields = new List<NumericField>
                {
                    new(2, "進站人次", "人次", "進站"),
                    new(3, "出站人次", "人次", "出站"),
                    new(4, "進站增減率", "%", "進站增減率"),
                    new(5, "出站增減率", "%", "出站增減率")
                }
            });

            // 3. 臺北市聯營公車營運統計
            _datasets.Add(new DatasetInfo
            {
                Key = "bus",
                Title = "3. 臺北市聯營公車營運統計",
                Publisher = "臺北市政府交通局",
                Description = "聯營公車每月路線數、車輛數、客運人次與收入",
                DefaultUrl = "https://tsis.dbas.gov.taipei/statis/webMain.aspx?sys=220&ymf=8701&kind=21&type=0&funid=a04002501&cycle=1&outmode=12&compmode=0&outkind=3&deflst=2&nzo=1",
                LocalFileName = "bus.csv",
                LabelColumnIndex = 0,
                PeriodColumnIndex = 0,
                DefaultTopN = 0,
                YAxisTitle = "數值",
                NumericFields = new List<NumericField>
                {
                    new(1, "路線數（聯營）", "線", "聯營路線"),
                    new(2, "路線數（小型）", "線", "小型路線"),
                    new(3, "行駛車輛數", "輛", "車輛數"),
                    new(4, "每車每日行駛次數", "次", "每日次數"),
                    new(5, "每車每日行駛公里", "公里", "每日公里"),
                    new(6, "平均每日客運人次", "人次", "客運人次"),
                    new(7, "平均每車車次客運人次", "人次", "每車車次人次"),
                    new(8, "客運收入", "千元", "客運收入")
                }
            });

            // 4. 臺北市停車場資訊
            _datasets.Add(new DatasetInfo
            {
                Key = "parking",
                Title = "4. 臺北市停車場資訊",
                Publisher = "臺北市停車管理工程處",
                Description = "臺北市各停車場位置與汽車、機車、自行車格位數",
                DefaultUrl = "https://data.taipei/api/dataset/49222b97-aeac-4113-9831-6341535caa36/resource/74cfc01d-242f-428d-bc2f-caf5edd6e404/download",
                LocalFileName = "parking.csv",
                LabelColumnIndex = 1,
                PeriodColumnIndex = -1,
                DefaultTopN = 20,
                YAxisTitle = "格位數",
                NumericFields = new List<NumericField>
                {
                    new(4, "小汽車格位", "格", "小汽車"),
                    new(5, "機車格位", "格", "機車"),
                    new(6, "自行車格位", "格", "自行車")
                }
            });
        }

        // ===================== 讀取資料 =====================

        private async void DatasetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || DatasetCombo.SelectedItem is not DatasetInfo info) return;

            UrlTextBox.Text = info.DefaultUrl;

            _suppress = true;
            TopNCombo.SelectedItem = info.DefaultTopN <= 0 ? "全部" : info.DefaultTopN.ToString();
            _suppress = false;

            await LoadCurrentAsync();
        }

        private async void GetButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadCurrentAsync();
        }

        private async Task LoadCurrentAsync()
        {
            if (DatasetCombo.SelectedItem is not DatasetInfo info) return;

            SetBusy(true, $"正在讀取「{info.Title}」…");
            try
            {
                var data = await OpenDataService.LoadAsync(info, UrlTextBox.Text.Trim());
                ApplyData(data);
                Status($"✔ 已載入「{info.Title}」：{data.Rows.Count:N0} 筆 × {data.Columns.Count} 欄（來源：{data.Source}）");
            }
            catch (Exception ex)
            {
                _data = null;
                RawTextBox.Text = ex.ToString();
                RawInfoText.Text = "讀取失敗";
                _viewRows.Clear();
                ClearChart("讀取失敗，請確認網路或資料網址");
                Status("✖ " + ex.Message.Replace("\r", " ").Replace("\n", "  "));
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>一次更新四個資料集，最後再顯示目前選取的資料集。</summary>
        private async void LoadAllButton_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "正在更新全部資料集…");
            var report = new List<string>();

            try
            {
                foreach (var info in _datasets)
                {
                    BusyText.Text = $"正在讀取「{info.Title}」…";
                    try
                    {
                        var data = await OpenDataService.LoadAsync(info, info.DefaultUrl);
                        report.Add($"✔ {info.Title}\n     {data.Rows.Count:N0} 筆 × {data.Columns.Count} 欄｜{data.Source}");
                    }
                    catch (Exception ex)
                    {
                        report.Add($"✖ {info.Title}\n     {ex.Message.Split('\n')[0]}");
                    }
                }
            }
            finally
            {
                SetBusy(false);
            }

            MessageBox.Show(string.Join("\n\n", report), "資料集更新結果",
                MessageBoxButton.OK, MessageBoxImage.Information);

            await LoadCurrentAsync();
        }

        /// <summary>把讀取結果套用到整個畫面。</summary>
        private void ApplyData(OpenDataSet data)
        {
            _data = data;
            _viewRows.Clear();

            RawTextBox.Text = data.RawText;
            RawTextBox.ScrollToHome();
            RawInfoText.Text = $"{data.Source}｜{data.Rows.Count:N0} 筆 × {data.Columns.Count} 欄｜載入時間 {data.LoadedAt:HH:mm:ss}";

            BuildFieldBoxes();
            BuildPeriodCombo();
            BuildTable();
            RenderChart();
        }

        private void BuildFieldBoxes()
        {
            FieldPanel.Children.Clear();
            _fieldBoxes.Clear();
            if (_data == null) return;

            _suppress = true;
            var fields = _data.Info.NumericFields;
            for (int i = 0; i < fields.Count; i++)
            {
                var checkbox = new CheckBox
                {
                    Content = fields[i].DisplayNameWithUnit,
                    Tag = fields[i],
                    Margin = new Thickness(0, 2, 22, 2),
                    IsChecked = i < 2
                };
                checkbox.Checked += FieldCheckBox_Changed;
                checkbox.Unchecked += FieldCheckBox_Changed;

                FieldPanel.Children.Add(checkbox);
                _fieldBoxes.Add(checkbox);
            }
            _suppress = false;
        }

        private void BuildPeriodCombo()
        {
            _periodGroups.Clear();

            _suppress = true;
            PeriodCombo.Items.Clear();
            PeriodCombo.Items.Add("全部");

            if (_data != null)
            {
                foreach (var group in _data.GetPeriodGroups())
                {
                    _periodGroups.Add(group);
                    PeriodCombo.Items.Add(PeriodHelper.FormatGroup(group));
                }
            }

            PeriodCombo.IsEnabled = _periodGroups.Count > 0;

            // 預設顯示「最新」的統計期
            PeriodCombo.SelectedIndex = _periodGroups.Count > 0 ? _periodGroups.Count : 0;
            _suppress = false;
        }

        private void BuildTable()
        {
            if (_data == null)
            {
                DataGrid1.ItemsSource = null;
                TableInfoText.Text = "尚未載入資料";
                return;
            }

            var table = new DataTable();
            var used = new HashSet<string>();

            foreach (var column in _data.Columns)
            {
                string name = string.IsNullOrWhiteSpace(column) ? "欄位" : column;
                string unique = name;
                int index = 2;
                while (!used.Add(unique))
                {
                    unique = $"{name}_{index}";
                    index++;
                }
                table.Columns.Add(unique, typeof(string));
            }

            foreach (var row in _data.Rows)
            {
                var cells = new object[table.Columns.Count];
                for (int c = 0; c < cells.Length; c++)
                    cells[c] = c < row.Length ? row[c] : string.Empty;

                table.Rows.Add(cells);
            }

            _table = table;
            DataGrid1.ItemsSource = table.DefaultView;
            TableInfoText.Text = $"{_data.Info.Title}　共 {table.Rows.Count:N0} 筆 × {table.Columns.Count} 欄（{_data.Source}）";
        }

        // ===================== 篩選與繪圖 =====================

        private void PeriodCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || _suppress || _data == null) return;

            RenderChart();
            Status($"統計期：{PeriodCombo.SelectedItem}（目前檢視 {_viewRows.Count:N0} 筆）");
        }

        private void TopNCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || _suppress || _data == null) return;

            RenderChart();
            Status($"顯示筆數：{TopNCombo.SelectedItem}（目前檢視 {_viewRows.Count:N0} 筆）");
        }

        private void ChartType_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton radio || radio.Tag is not string type) return;
            _chartType = type;

            if (!_ready) return;

            RenderChart();
            Status($"圖表類型：{radio.Content}");
        }

        private void FieldCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready || _suppress || _data == null) return;

            RenderChart();
            Status($"已勾選欄位：{string.Join("、", GetSelectedFields().Select(f => f.DisplayName))}");
        }

        private List<NumericField> GetSelectedFields()
        {
            var result = new List<NumericField>();
            foreach (var box in _fieldBoxes)
            {
                if (box.IsChecked == true && box.Tag is NumericField field)
                    result.Add(field);
            }
            return result;
        }

        private int GetTopN()
        {
            if (TopNCombo.SelectedItem is not string text || text == "全部") return 0;
            return int.TryParse(text, out int value) ? value : 0;
        }

        /// <summary>套用「統計期」與「顯示筆數」條件後的資料列。</summary>
        private List<string[]> GetFilteredRows()
        {
            if (_data == null) return new List<string[]>();

            IEnumerable<string[]> query = _data.Rows;

            int periodColumn = _data.Info.PeriodColumnIndex;
            int selected = PeriodCombo.SelectedIndex;

            if (periodColumn >= 0 && _periodGroups.Count > 0 && selected > 0 && selected <= _periodGroups.Count)
            {
                string target = _periodGroups[selected - 1];
                query = query.Where(row =>
                    periodColumn < row.Length &&
                    PeriodHelper.ExtractGroup(row[periodColumn]) == target);
            }

            var rows = query.ToList();

            int topN = GetTopN();
            var fields = GetSelectedFields();

            if (topN > 0)
            {
                if (fields.Count > 0)
                    rows = rows.OrderByDescending(r => ToNumber(r, fields[0].ColumnIndex)).ToList();

                if (rows.Count > topN)
                    rows = rows.Take(topN).ToList();
            }

            return rows;
        }

        private void RenderChart()
        {
            if (_data == null)
            {
                ClearChart("請先按「取得資料」載入資料");
                return;
            }

            var rows = GetFilteredRows();
            _viewRows = rows;

            var fields = GetSelectedFields();

            UpdateSummary(rows, fields);
            UpdateSaveScope(rows, fields);
            StatusCount.Text = $"目前檢視 {rows.Count:N0} 筆／全部 {_data.Rows.Count:N0} 筆";

            if (fields.Count == 0)
            {
                ClearChart("請至少勾選一個欄位");
                return;
            }

            if (rows.Count == 0)
            {
                ClearChart("目前條件下沒有資料，請調整統計期或筆數");
                return;
            }

            var labels = rows.Select(r => ShortLabel(_data.Info.BuildLabel(r))).ToArray();

            if (_chartType == "Pie")
            {
                RenderPie(rows, fields[0], labels);
                return;
            }

            MainChart.Visibility = Visibility.Visible;
            PieChartControl.Visibility = Visibility.Collapsed;
            EmptyHint.Visibility = Visibility.Collapsed;

            var series = new List<ISeries>();
            for (int i = 0; i < fields.Count; i++)
            {
                var values = rows.Select(r => ToNumber(r, fields[i].ColumnIndex)).ToArray();
                series.Add(BuildSeries(fields[i], values, i));
            }

            MainChart.Series = series;
            MainChart.XAxes = new ICartesianAxis[]
            {
                new Axis
                {
                    Labels = labels,
                    LabelsRotation = labels.Length > 12 ? -40 : 0,
                    TextSize = 11,
                    SeparatorsPaint = new SolidColorPaint(SKColors.Gainsboro, 0.6f)
                }
            };
            MainChart.YAxes = new ICartesianAxis[]
            {
                new Axis
                {
                    Name = _data.Info.YAxisTitle,
                    TextSize = 11,
                    MinLimit = _chartType == "Scatter" ? (double?)null : 0,
                    Labeler = value => value.ToString("N0"),
                    SeparatorsPaint = new SolidColorPaint(SKColors.Gainsboro, 0.6f)
                }
            };
        }

        private ISeries BuildSeries(NumericField field, double[] values, int index)
        {
            SKColor color = Palette[index % Palette.Length];

            switch (_chartType)
            {
                case "Line":
                    return new LineSeries<double>
                    {
                        Name = field.ShortName,
                        Values = values,
                        Fill = null,
                        Stroke = new SolidColorPaint(color, 2.4f),
                        GeometrySize = 7,
                        GeometryStroke = new SolidColorPaint(color, 2f),
                        GeometryFill = new SolidColorPaint(SKColors.White),
                        LineSmoothness = 0.3
                    };

                case "StackedColumn":
                    return new StackedColumnSeries<double>
                    {
                        Name = field.ShortName,
                        Values = values,
                        Fill = new SolidColorPaint(color),
                        Stroke = null
                    };

                case "Scatter":
                    return new ScatterSeries<double>
                    {
                        Name = field.ShortName,
                        Values = values,
                        Fill = new SolidColorPaint(color),
                        Stroke = null,
                        GeometrySize = 10
                    };

                default:
                    return new ColumnSeries<double>
                    {
                        Name = field.ShortName,
                        Values = values,
                        Fill = new SolidColorPaint(color),
                        Stroke = null
                    };
            }
        }

        /// <summary>圓餅圖：以第一個勾選欄位繪製，最多顯示 10 大項目。</summary>
        private void RenderPie(List<string[]> rows, NumericField field, string[] labels)
        {
            MainChart.Visibility = Visibility.Collapsed;
            PieChartControl.Visibility = Visibility.Visible;
            EmptyHint.Visibility = Visibility.Collapsed;

            int take = Math.Min(10, rows.Count);
            var series = new List<ISeries>();

            var values = rows.Take(take).Select(r => ToNumber(r, field.ColumnIndex)).ToArray();

            for (int i = 0; i < take; i++)
            {
                series.Add(new PieSeries<double>
                {
                    Name = $"{labels[i]}（{values[i]:N0}）",
                    Values = new[] { values[i] },
                    Fill = new SolidColorPaint(Palette[i % Palette.Length]),
                    Stroke = null,
                    DataLabelsPaint = null
                });
            }

            PieChartControl.Series = series;
        }

        private void ClearChart(string hint)
        {
            MainChart.Series = Array.Empty<ISeries>();
            MainChart.Visibility = Visibility.Visible;
            PieChartControl.Series = Array.Empty<ISeries>();
            PieChartControl.Visibility = Visibility.Collapsed;

            EmptyHint.Text = hint;
            EmptyHint.Visibility = Visibility.Visible;

            SummaryText.Text = "—";
            StatusCount.Text = _data == null ? "" : $"目前檢視 0 筆／全部 {_data.Rows.Count:N0} 筆";
        }

        private void UpdateSummary(List<string[]> rows, List<NumericField> fields)
        {
            if (_data == null || rows.Count == 0 || fields.Count == 0)
            {
                SummaryText.Text = "—";
                return;
            }

            var builder = new StringBuilder();

            foreach (var field in fields.Take(3))
            {
                var values = rows.Select(r => ToNumber(r, field.ColumnIndex)).ToArray();

                int maxIndex = 0, minIndex = 0;
                for (int i = 1; i < values.Length; i++)
                {
                    if (values[i] > values[maxIndex]) maxIndex = i;
                    if (values[i] < values[minIndex]) minIndex = i;
                }

                builder.AppendLine(
                    $"{field.DisplayName}：筆數 {values.Length:N0}　總和 {values.Sum():N0}　平均 {values.Average():N1}　" +
                    $"最大 {values[maxIndex]:N0}（{_data.Info.BuildLabel(rows[maxIndex])}）　" +
                    $"最小 {values[minIndex]:N0}（{_data.Info.BuildLabel(rows[minIndex])}）");
            }

            if (fields.Count > 3)
                builder.Append($"（僅列出前 3 個欄位，共勾選 {fields.Count} 個）");

            SummaryText.Text = builder.ToString().TrimEnd();
        }

        private void UpdateSaveScope(List<string[]> rows, List<NumericField> fields)
        {
            if (_data == null)
            {
                SaveScopeText.Text = "存檔範圍：—";
                return;
            }

            var columns = GetExportColumns(fields);
            var names = columns.Select(c => _data.Columns[c]).ToList();

            SaveScopeText.Text =
                $"資料集：{_data.Info.Title}\n" +
                $"筆數：{rows.Count:N0} 筆\n" +
                $"欄位（{names.Count}）：{string.Join("、", names)}";
        }

        /// <summary>要匯出的欄位：保留所有文字欄位，數值欄位只留勾選的。</summary>
        private List<int> GetExportColumns(List<NumericField> fields)
        {
            var keep = new List<int>();
            if (_data == null) return keep;

            for (int c = 0; c < _data.Columns.Count; c++)
            {
                bool isNumeric = _data.Info.NumericFields.Any(f => f.ColumnIndex == c);
                if (!isNumeric || fields.Any(f => f.ColumnIndex == c))
                    keep.Add(c);
            }

            return keep;
        }

        // ===================== 存檔功能 =====================

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_data == null)
            {
                MessageBox.Show("目前沒有資料，請先按「取得資料」。", "尚未載入資料",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var rows = _viewRows.Count > 0 ? _viewRows : GetFilteredRows();
            var fields = GetSelectedFields();

            if (rows.Count == 0)
            {
                MessageBox.Show("目前檢視沒有資料列，請調整統計期或筆數。", "沒有可存檔的資料",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var columns = GetExportColumns(fields);
                var headers = columns.Select(c => _data.Columns[c]).ToList();
                var cells = rows
                    .Select(r => columns.Select(c => c < r.Length ? r[c] : string.Empty).ToArray())
                    .ToList();

                string customName = SaveNameBox.Text.Trim();
                string format = (FormatCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "CSV";

                string path = format == "JSON"
                    ? ArchiveService.SaveJson(_data.Info.Key, _data.Info.Title, headers, cells, customName)
                    : ArchiveService.SaveCsv(_data.Info.Key, headers, cells, customName);

                RefreshArchiveList();
                Status($"✔ 已存檔 {rows.Count:N0} 筆：{path}");

                if (AutoOpenCheck.IsChecked == true)
                    ArchiveService.OpenFolder(Path.GetDirectoryName(path)!);

                MessageBox.Show(
                    $"已存檔 {rows.Count:N0} 筆、{headers.Count} 個欄位。\n\n{path}",
                    "存檔完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("存檔失敗：" + ex.Message, "錯誤",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RefreshArchiveList()
        {
            ArchiveList.ItemsSource = ArchiveService.ListAll();
        }

        private void RefreshArchive_Click(object sender, RoutedEventArgs e)
        {
            RefreshArchiveList();
            Status($"已重新整理存檔清單，共 {ArchiveList.Items.Count} 筆。");
        }

        private void LoadArchive_Click(object sender, RoutedEventArgs e)
        {
            if (ArchiveList.SelectedItem is not ArchiveItem item)
            {
                MessageBox.Show("請先在清單中選擇一筆存檔。", "尚未選擇",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var data = ArchiveService.Load(item.FilePath);
                ApplyData(data);
                Status($"✔ 已載入存檔「{item.FileName}」：{data.Rows.Count:N0} 筆");
            }
            catch (Exception ex)
            {
                MessageBox.Show("載入存檔失敗：" + ex.Message, "錯誤",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenArchiveFile_Click(object sender, RoutedEventArgs e)
        {
            if (ArchiveList.SelectedItem is ArchiveItem item)
                ArchiveService.OpenFile(item.FilePath);
        }

        private void DeleteArchive_Click(object sender, RoutedEventArgs e)
        {
            if (ArchiveList.SelectedItem is not ArchiveItem item) return;

            var answer = MessageBox.Show($"確定要刪除「{item.FileName}」嗎？", "刪除存檔",
                MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes) return;

            try
            {
                ArchiveService.Delete(item.FilePath);
                RefreshArchiveList();
                Status($"已刪除存檔：{item.FileName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show("刪除失敗：" + ex.Message, "錯誤",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            ArchiveService.OpenFolder(ArchiveService.Root);
        }

        // ===================== 其他小工具 =====================

        private void CopyCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_data == null)
            {
                MessageBox.Show("尚未載入資料。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var rows = _viewRows.Count > 0 ? _viewRows : GetFilteredRows();
            var builder = new StringBuilder();
            builder.AppendLine(string.Join(",", _data.Columns.Select(CsvParser.Escape)));

            foreach (var row in rows)
                builder.AppendLine(string.Join(",", row.Select(CsvParser.Escape)));

            try
            {
                Clipboard.SetText(builder.ToString());
                Status($"✔ 已複製 {rows.Count:N0} 筆資料到剪貼簿（可直接貼到 Excel）。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("複製失敗：" + ex.Message, "錯誤", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SetBusy(bool busy, string? message = null)
        {
            if (busy)
            {
                BusyText.Text = message ?? "處理中…";
                BusyOverlay.Visibility = Visibility.Visible;
                GetButton.IsEnabled = false;
                LoadAllButton.IsEnabled = false;
                DatasetCombo.IsEnabled = false;
            }
            else
            {
                BusyOverlay.Visibility = Visibility.Collapsed;
                GetButton.IsEnabled = true;
                LoadAllButton.IsEnabled = true;
                DatasetCombo.IsEnabled = true;
            }

            // 強制重繪，讓遮罩與進度條先顯示再進行下載
            Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        }

        private void Status(string message)
        {
            StatusText.Text = message;
        }

        private static double ToNumber(string[] row, int index)
        {
            if (row == null || index < 0 || index >= row.Length) return 0;

            return double.TryParse(row[index], NumberStyles.Any, CultureInfo.InvariantCulture, out double value)
                ? value
                : 0;
        }

        private static string ShortLabel(string? label)
        {
            if (string.IsNullOrWhiteSpace(label)) return "（未命名）";

            string text = label.Trim();
            return text.Length <= 14 ? text : text.Substring(0, 14) + "…";
        }
    }
}
