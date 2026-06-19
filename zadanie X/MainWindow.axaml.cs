using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Input;

namespace zadanie_X
{
    public record FastaRecord(string Header, string Sequence);
}

namespace zadanie_X
{
    public partial class MainWindow : Window
    {
        private List<FastaRecord> records = new();

        public MainWindow()
        {
            InitializeComponent();

            LoadButton.Click += async (_, __) => await OnLoadFiles();
            SeqList.SelectionChanged += (_, __) => ShowSelected();
            ExportCsvButton.Click += async (_, __) => await ExportCsv();
            ExportJsonButton.Click += async (_, __) => await ExportJson();
            SaveButton.Click += (_, __) => SaveEditedSequence();
            ReloadButton.Click += (_, __) => ReloadOriginalSequence();
            SaveToFileButton.Click += async (_, __) => await SaveSequenceToFile();
        }

        private async Task OnLoadFiles()
        {
            var storageProvider = this.StorageProvider;
            if (storageProvider == null)
            {
                StatusText.Text = "Brak StorageProvider";
                return;
            }
            var options = new FilePickerOpenOptions
            {
                AllowMultiple = true,
                FileTypeFilter = new[] { new FilePickerFileType("FASTA") { Patterns = new[] { "*.fa", "*.fasta", "*.txt" } } }
            };
            var res = await storageProvider.OpenFilePickerAsync(options);
            if (res == null || !res.Any())
                return;

            records.Clear();
            foreach (var file in res)
            {
                try
                {
                    using var stream = await file.OpenReadAsync();
                    using var sr = new StreamReader(stream, Encoding.UTF8);
                    var text = await sr.ReadToEndAsync();
                    var parsed = ParseFasta(text);
                    records.AddRange(parsed);
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"Błąd wczytywania: {ex.Message}";
                }
            }

            var display = records.Select(r => r.Header + " (" + r.Sequence.Length + " nt)");
            var itemsList = SeqList.Items as System.Collections.IList;
            if (itemsList != null)
            {
                itemsList.Clear();
                foreach (var it in display)
                    itemsList.Add(it);
            }
            StatusText.Text = $"Wczytano {records.Count} sekwencji";
        }

        private void ShowSelected()
        {
            var idx = SeqList.SelectedIndex;
            if (idx < 0 || idx >= records.Count)
            {
                InfoText.Text = string.Empty;
                SequenceBox.Text = string.Empty;
                return;
            }

            var r = records[idx];
            var counts = CountBases(r.Sequence);
            var gc = (counts["G"] + counts["C"]) * 100.0 / r.Sequence.Length;
            InfoText.Text = $"Nagłówek: {r.Header}\nDługość: {r.Sequence.Length} nt\nGC%: {gc:F2}\nA:{counts["A"]} T:{counts["T"]} G:{counts["G"]} C:{counts["C"]} N:{counts["N"]}";
            SequenceBox.Text = r.Sequence;
            DrawLengthChart();
        }

        private void DrawLengthChart()
        {
            // Improved bar chart with Y axis, grid, labels and interactivity
            ChartCanvas.Children.Clear();
            if (records.Count == 0) return;

            double axisOffset = 60; // space for Y axis labels
            double widthPerBar = 36;
            double gap = 10;
            double maxBarHeight = 160;
            double maxLen = Math.Max(1, records.Max(r => r.Sequence.Length));
            ChartCanvas.Width = axisOffset + records.Count * (widthPerBar + gap) + 40;

            // Y axis grid and labels
            int ticks = 5;
            for (int t = 0; t <= ticks; t++)
            {
                double value = maxLen * t / ticks;
                double y = 10 + maxBarHeight - (value / maxLen) * maxBarHeight;

                var line = new Line
                {
                    StartPoint = new Avalonia.Point(axisOffset, y),
                    EndPoint = new Avalonia.Point(ChartCanvas.Width - 10, y),
                    Stroke = Brushes.LightGray,
                    StrokeThickness = 1
                };
                ChartCanvas.Children.Add(line);

                var lbl = new TextBlock { Text = ((int)value).ToString(), FontSize = 11 };
                Canvas.SetLeft(lbl, 4);
                Canvas.SetTop(lbl, y - 8);
                ChartCanvas.Children.Add(lbl);
            }

            // Bars
            for (int i = 0; i < records.Count; i++)
            {
                var len = records[i].Sequence.Length;
                double h = (len / maxLen) * maxBarHeight;
                double left = axisOffset + i * (widthPerBar + gap);
                double top = 10 + (maxBarHeight - h);

                var isSelected = (i == SeqList.SelectedIndex);
                var rect = new Rectangle
                {
                    Width = widthPerBar,
                    Height = Math.Max(1, h),
                    Fill = isSelected ? Brushes.OrangeRed : Brushes.SteelBlue,
                    Stroke = Brushes.Black,
                    StrokeThickness = isSelected ? 2 : 1,
                    Opacity = 0.95
                };
                Canvas.SetLeft(rect, left);
                Canvas.SetTop(rect, top);

                // Interaction: click to select sequence
                int idx = i; // capture
                rect.PointerPressed += (_, __) =>
                {
                    SeqList.SelectedIndex = idx;
                    ShowSelected();
                };
                // show tooltip with header and length
                ToolTip.SetTip(rect, $"{records[idx].Header} — {len} nt");

                ChartCanvas.Children.Add(rect);

                // value label above bar
                var valLbl = new TextBlock { Text = len.ToString(), FontSize = 11 };
                Canvas.SetLeft(valLbl, left + (widthPerBar - 24) / 2);
                Canvas.SetTop(valLbl, top - 18);
                ChartCanvas.Children.Add(valLbl);

                // header label under bar (trim to fit)
                var head = records[i].Header.Length > 20 ? records[i].Header.Substring(0, 17) + "..." : records[i].Header;
                var headLbl = new TextBlock { Text = head, FontSize = 10, TextAlignment = Avalonia.Media.TextAlignment.Center };
                headLbl.Width = widthPerBar + 4;
                Canvas.SetLeft(headLbl, left - 2);
                Canvas.SetTop(headLbl, 10 + maxBarHeight + 6);
                ChartCanvas.Children.Add(headLbl);
            }
        }

        private void SaveEditedSequence()
        {
            var idx = SeqList.SelectedIndex;
            if (idx < 0 || idx >= records.Count) return;
            // Update the in-memory record with edited sequence
            var seq = SequenceBox.Text?.Trim() ?? string.Empty;
            records[idx] = new FastaRecord(records[idx].Header, seq);
            StatusText.Text = "Zmieniono sekwencję lokalnie";
            // Update list display length
            var itemsList = SeqList.Items as System.Collections.IList;
            if (itemsList != null && idx < itemsList.Count)
            {
                itemsList[idx] = records[idx].Header + " (" + records[idx].Sequence.Length + " nt)";
            }
            ShowSelected();
        }

        private void ReloadOriginalSequence()
        {
            var idx = SeqList.SelectedIndex;
            if (idx < 0 || idx >= records.Count) return;
            // In current implementation original sequence is same as stored; nothing external saved.
            SequenceBox.Text = records[idx].Sequence;
            StatusText.Text = "Przywrócono (lokalnie)";
        }

        private async Task SaveSequenceToFile()
        {
            var idx = SeqList.SelectedIndex;
            if (idx < 0 || idx >= records.Count) return;
            // Ask user where to save single sequence as FASTA
            var storageProvider = this.StorageProvider;
            if (storageProvider == null)
            {
                StatusText.Text = "Brak StorageProvider";
                return;
            }
            var opts = new FilePickerSaveOptions
            {
                SuggestedFileName = SanitizeFileName(records[idx].Header) + ".fa",
                FileTypeChoices = new[] { new FilePickerFileType("FASTA") { Patterns = new[] { "*.fa", "*.fasta" } } }
            };
            var file = await storageProvider.SaveFilePickerAsync(opts);
            if (file == null) return;

            var seq = SequenceBox.Text ?? string.Empty;
            var fasta = $">{records[idx].Header}\n{seq}\n";
            using var outStream = await file.OpenWriteAsync();
            using var sw = new StreamWriter(outStream, Encoding.UTF8);
            await sw.WriteAsync(fasta);
            StatusText.Text = "Zapisano sekwencję do pliku";
        }

        private static string SanitizeFileName(string name)
        {
            foreach (var c in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name;
        }

        private async Task ExportCsv()
        {
            if (records.Count == 0)
            {
                StatusText.Text = "Brak danych do eksportu";
                return;
            }
            var storageProvider = this.StorageProvider;
            if (storageProvider == null)
            {
                StatusText.Text = "Brak StorageProvider";
                return;
            }
            var opts = new FilePickerSaveOptions
            {
                SuggestedFileName = "sequences.csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } }
            };
            var file = await storageProvider.SaveFilePickerAsync(opts);
            if (file == null) return;
            using var outStream = await file.OpenWriteAsync();
            if (outStream == null) return;
            using var sw = new StreamWriter(outStream, Encoding.UTF8);
            sw.WriteLine("Header,Length,Sequence");
            foreach (var r in records)
                sw.WriteLine($"\"{r.Header}\",{r.Sequence.Length},\"{r.Sequence}\"");
            StatusText.Text = "Wyeksportowano CSV";
        }

        private async Task ExportJson()
        {
            if (records.Count == 0)
            {
                StatusText.Text = "Brak danych do eksportu";
                return;
            }
            var storageProvider = this.StorageProvider;
            if (storageProvider == null)
            {
                StatusText.Text = "Brak StorageProvider";
                return;
            }
            var opts = new FilePickerSaveOptions
            {
                SuggestedFileName = "sequences.json",
                FileTypeChoices = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } }
            };
            var file = await storageProvider.SaveFilePickerAsync(opts);
            if (file == null) return;

            var json = System.Text.Json.JsonSerializer.Serialize(records);
            using var outStream = await file.OpenWriteAsync();
            using var sw2 = new StreamWriter(outStream, Encoding.UTF8);
            await sw2.WriteAsync(json);
            StatusText.Text = "Wyeksportowano JSON";
        }

        private static List<FastaRecord> ParseFasta(string text)
        {
            var lines = Regex.Split(text, "\r?\n").Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            var result = new List<FastaRecord>();
            string? header = null;
            var seq = new System.Text.StringBuilder();
            foreach (var line in lines)
            {
                if (line.StartsWith(">"))
                {
                    if (header != null)
                    {
                        result.Add(new FastaRecord(header, seq.ToString().ToUpperInvariant()));
                        seq.Clear();
                    }
                    header = line.Substring(1).Trim();
                }
                else
                {
                    seq.Append(line.Trim());
                }
            }
            if (header != null)
                result.Add(new FastaRecord(header, seq.ToString().ToUpperInvariant()));

            return result;
        }

        private static Dictionary<string, int> CountBases(string seq)
        {
            var dict = new Dictionary<string, int>{{"A",0},{"T",0},{"G",0},{"C",0},{"N",0}};
            foreach (var c in seq)
            {
                var uc = char.ToUpperInvariant(c);
                switch (uc)
                {
                    case 'A': dict["A"]++; break;
                    case 'T': dict["T"]++; break;
                    case 'G': dict["G"]++; break;
                    case 'C': dict["C"]++; break;
                    default: dict["N"]++; break;
                }
            }
            return dict;
        }
    }
}