using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViaVerba.Ai;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Nastavenia → AI → Whisper v PC: model, inštalácia (stiahnutie), grafická karta, test rýchlosti.</summary>
public partial class SettingsWindow
{
    private bool _localTested;
    private CancellationTokenSource? _dl;

    private void BuildLocalWhisper(StackPanel h)
    {
        var ai = Result.Ai;
        h.Children.Add(new TextBlock { Text = "Whisper v PC (lokálne, zadarmo, zvuk neopustí počítač)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
        h.Children.Add(Note("Model sa stiahne raz (z Hugging Face, ggerganov/whisper.cpp) do priečinka %LOCALAPPDATA%\\ViaVerba\\whisper. Rýchlosť závisí od počítača: s grafickou kartou NVIDIA je prepis rýchly, na procesore 3-minútový diktát trvá zvyčajne 1 až 5 minút."));

        var state = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
        var bar = new ProgressBar { Height = 8, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed, Foreground = AiBrush };
        var barText = new TextBlock { FontSize = 11.5, Foreground = (Brush)FindResource("Mut"), Visibility = Visibility.Collapsed };

        // model
        h.Children.Add(Label("Model"));
        var models = LocalWhisperComponents.Models;
        var cmb = new ComboBox();
        foreach (var m in models) cmb.Items.Add(m.Title);
        cmb.SelectedIndex = Math.Max(0, Array.FindIndex(models, m => m.Id == ai.WhisperLocalModel));
        h.Children.Add(cmb);
        string ModelId() => models[Math.Max(0, cmb.SelectedIndex)].Id;
        _commit.Add(() => { if (ai.WhisperLocalModel != ModelId()) { ai.WhisperLocalModel = ModelId(); if (!_localTested) ai.VerifiedWhisperLocal = false; LocalWhisperEngine.Unload(); } });

        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        Button B(string t, string tip) { var b = new Button { Content = t, ToolTip = tip, Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), Margin = new Thickness(0, 0, 6, 4) }; row.Children.Add(b); return b; }
        var install = B("⇩ Inštalovať model", "Stiahne zvolený model (raz)");
        var gpuBtn = B("⇩ Stiahnuť GPU súčasti", "Knižnice pre grafickú kartu NVIDIA (≈ 150 MB, raz)");
        var test = B("▶ Test (30 s)", "Načíta model a prepíše 30 s z poslednej nahrávky; ukáže rýchlosť. Úspešný test službu overí.");
        var cancel = B("✕ Zrušiť sťahovanie", ""); cancel.Visibility = Visibility.Collapsed;
        var remove = B("Odstrániť model", "Uvoľní miesto na disku");
        h.Children.Add(row);
        h.Children.Add(bar); h.Children.Add(barText);
        h.Children.Add(state);

        // GPU
        bool nvidia = LocalWhisperComponents.HasNvidiaDriver();
        int? cuda = LocalWhisperComponents.DetectCudaMajor();
        var gpu = Check(h, "Použiť grafickú kartu NVIDIA (CUDA), ak je k dispozícii", ai.WhisperLocalGpu, v => ai.WhisperLocalGpu = v);
        h.Children.Add(Note(!nvidia ? "Grafická karta NVIDIA sa nenašla: prepis pôjde cez procesor."
            : cuda == null ? "Karta NVIDIA je, ale chýba NVIDIA CUDA Toolkit (12.4 alebo novší). Bez neho pôjde prepis cez procesor."
            : $"Karta NVIDIA a CUDA {cuda} nájdené. Zmena CPU/GPU sa prejaví po reštarte programu."));

        void Refresh()
        {
            var id = ModelId();
            bool inst = LocalWhisperComponents.IsModelInstalled(id);
            bool gpuInst = LocalWhisperComponents.IsGpuRuntimeInstalled();
            bool busy = _dl != null;
            install.Visibility = inst ? Visibility.Collapsed : Visibility.Visible;
            remove.Visibility = inst ? Visibility.Visible : Visibility.Collapsed;
            gpuBtn.Visibility = nvidia && cuda != null && !gpuInst ? Visibility.Visible : Visibility.Collapsed;
            install.IsEnabled = gpuBtn.IsEnabled = test.IsEnabled = remove.IsEnabled = cmb.IsEnabled = !busy;
            test.IsEnabled = !busy && inst;
            cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            bool verified = _localTested || (ai.VerifiedWhisperLocal && inst && id == ai.WhisperLocalModel);
            state.Text = !inst ? $"Nenastavené: model {LocalWhisperComponents.Model(id).Id} nie je stiahnutý."
                : verified ? "✓ Overené" + (ai.WhisperLocalBenchmark != null ? $" · {ai.WhisperLocalBenchmark}" : "")
                : "Model je stiahnutý. Neoverené: stlačte Test.";
            state.Foreground = !inst ? (Brush)FindResource("Mut") : verified ? OkBrush : (Brush)FindResource("Accent");
            if (gpuInst && nvidia) state.Text += " · GPU súčasti stiahnuté";
        }

        async Task Download(Func<IProgress<(long, long?)>, CancellationToken, Task> work, string what)
        {
            _dl = new CancellationTokenSource();
            bar.Visibility = barText.Visibility = Visibility.Visible; bar.IsIndeterminate = true;
            Refresh();
            var prog = new Progress<(long Done, long? Total)>(p =>
            {
                if (p.Total is long t && t > 0) { bar.IsIndeterminate = false; bar.Maximum = t; bar.Value = p.Done; barText.Text = $"{what}: {p.Done / 1048576} / {t / 1048576} MB"; }
                else barText.Text = $"{what}: {p.Done / 1048576} MB";
            });
            try { await work(prog, _dl.Token); barText.Text = what + ": hotovo."; }
            catch (OperationCanceledException) { barText.Text = what + ": zrušené."; }
            catch (Exception ex) { barText.Text = what + " sa nepodarilo: " + ex.Message; barText.Foreground = BadBrush; }
            finally { _dl.Dispose(); _dl = null; bar.Visibility = Visibility.Collapsed; Refresh(); }
        }

        install.Click += async (_, _) => { var id = ModelId(); await Download((p, ct) => LocalWhisperComponents.DownloadModelAsync(id, p, ct), "Model " + id); };
        gpuBtn.Click += async (_, _) => await Download((p, ct) => LocalWhisperComponents.InstallGpuRuntimeAsync(cuda ?? 12, p, ct), "GPU súčasti");
        cancel.Click += (_, _) => _dl?.Cancel();
        remove.Click += (_, _) =>
        {
            var id = ModelId();
            if (MessageBox.Show(this, $"Odstrániť model {id} z disku? Dá sa znova stiahnuť.", "Whisper v PC", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            LocalWhisperEngine.Unload();
            try { File.Delete(LocalWhisperComponents.ModelPath(id)); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            if (id == ai.WhisperLocalModel) { ai.VerifiedWhisperLocal = false; _localTested = false; }
            Refresh();
        };
        test.Click += async (_, _) =>
        {
            foreach (var c in _commit) c();
            if (LocalWhisperEngine.NeedsRestartFor(ai.WhisperLocalGpu)) state.Text = "Zmena CPU/GPU sa prejaví po reštarte programu; test beží s pôvodnou voľbou.";
            _dl = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            Refresh();
            bar.Visibility = Visibility.Visible; bar.IsIndeterminate = true; barText.Visibility = Visibility.Visible;
            barText.Foreground = (Brush)FindResource("Mut"); barText.Text = "Načítavam model a prepisujem 30 s…";
            try
            {
                var engine = new LocalWhisperEngine(ai);
                var (took, rt, text) = await engine.BenchmarkAsync(SampleWav(), _dl.Token);
                _localTested = true;
                ai.WhisperLocalBenchmark = $"30 s zvuku za {took.TotalSeconds:0} s ({(rt.StartsWith("Cuda") ? "GPU" : "procesor")})";
                barText.Text = string.IsNullOrWhiteSpace(text) ? "Test prebehol (vzorka bez reči)." : "Ukážka: " + (text.Length > 160 ? text[..160] + "…" : text);
            }
            catch (Exception ex) { _localTested = false; barText.Text = "✗ " + (ex is AiServiceException a ? a.UserText : ex.Message); barText.Foreground = BadBrush; }
            finally { _dl?.Dispose(); _dl = null; bar.Visibility = Visibility.Collapsed; Refresh(); }
        };
        cmb.SelectionChanged += (_, _) => { _localTested = false; Refresh(); };
        Closing += (_, e) =>
        {
            if (_dl == null) return;
            if (MessageBox.Show(this, "Sťahovanie ešte beží. Zrušiť ho a zavrieť?", "Whisper v PC", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            _dl.Cancel();
        };
        Refresh();
    }

    /// <summary>Posledná nahrávka (na test rýchlosti), ak nejaká je.</summary>
    private string? SampleWav()
    {
        try
        {
            return new[] { Result.FinishedPath, Result.FolderAPath, Result.FolderBPath, Result.PrepisInputPath }
                .Where(Directory.Exists)
                .SelectMany(d => Directory.EnumerateFiles(d, "*.wav", SearchOption.AllDirectories))
                .Select(f => new FileInfo(f)).Where(f => f.Length > 64000)
                .OrderByDescending(f => f.LastWriteTime).FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }
}
