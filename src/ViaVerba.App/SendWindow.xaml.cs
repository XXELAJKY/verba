using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using ViaVerba.Delivery;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

public partial class SendWindow : Window
{
    private readonly AppSettings _s;
    private readonly DictationStorageService _storage;
    private readonly List<DictationItem> _items;
    private readonly List<DeliveryTarget> _targets;

    public SendWindow(AppSettings s, DictationStorageService storage, List<DictationItem> items)
    {
        _s = s; _storage = storage; _items = items;
        InitializeComponent();
        TxtFiles.Text = string.Join("\n", items.Select(i => i.FileName));
        _targets = s.DeliveryTargets.Where(t => t.IsConfigured).ToList();
        foreach (var t in _targets) CmbTarget.Items.Add(t.Name);
        if (_targets.Count == 0) { TxtStatus.Text = "Nie je nastavený žiadny cieľ. Nastavte ho v Možnosti → Odoslanie a cloud."; BtnDo.IsEnabled = false; }
        else CmbTarget.SelectedIndex = 0;
        ChkEncrypt.IsChecked = s.EncryptOnSend;
    }

    private void Enc_Changed(object sender, RoutedEventArgs e)
    {
        if (PwdFile == null) return;
        PwdFile.IsEnabled = ChkEncrypt.IsChecked == true;
        LblPwd.Opacity = PwdFile.IsEnabled ? 1 : 0.4;
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (CmbTarget.SelectedIndex < 0) return;
        bool enc = ChkEncrypt.IsChecked == true;
        if (enc && PwdFile.Password.Length < 6) { TxtStatus.Text = "Heslo súboru musí mať aspoň 6 znakov."; return; }
        var target = _targets[CmbTarget.SelectedIndex];
        BtnDo.IsEnabled = false;
        var work = Path.Combine(Path.GetTempPath(), "ViaVerba_send_" + Guid.NewGuid().ToString("N"));
        int ok = 0;
        try
        {
            var sender2 = SenderFactory.Create(target, SecretStore.Get("target:" + target.Name));
            foreach (var it in _items)
            {
                TxtStatus.Text = $"Odosielam {it.FileName} ({++ok}/{_items.Count})…";
                if (string.IsNullOrEmpty(it.Sha256)) _storage.StampIntegrity(it);
                var meta = new DictationMetadata
                {
                    Id = it.Id, FileName = it.FileName, FolderKey = it.FolderKey, Status = it.Status, Priority = it.Priority, Author = it.Author,
                    RecordType = it.RecordType, Note = it.Note, SampleRate = _s.SampleRate, Channels = _s.Channels,
                    DurationSeconds = Math.Round(it.DurationSeconds, 2), CreatedAt = it.CreatedAt, IndexMarkersSec = it.IndexMarkersSec,
                    DeviceModel = it.DeviceModel, Sha256 = it.Sha256, History = it.History
                };
                var pkg = PackageBuilder.Build(it.FullWavPath, meta, work, enc ? PwdFile.Password : null, _s.IncludeXmlManifest);
                await sender2.SendAsync(pkg);
                it.AddHistory("Odoslané", target.Name + (enc ? " (šifrované)" : ""));
                _storage.SaveMetadata(it);
            }
            TxtStatus.Text = $"Odoslané: {_items.Count} ({target.Name}).";
        }
        catch (Exception ex) { TxtStatus.Text = "Odoslanie zlyhalo: " + ex.Message; }
        finally { try { Directory.Delete(work, true); } catch { } BtnDo.IsEnabled = true; }
    }
}
