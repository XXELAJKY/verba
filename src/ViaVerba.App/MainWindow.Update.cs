using System.Windows;
using ViaVerba.Services;

namespace ViaVerba;

/// <summary>Automatické aktualizácie z GitHubu: tlačidlo v stavovom riadku (Nainštalovať) a spúšťanie kontroly.</summary>
public partial class MainWindow
{
    private UpdateService? _updates;

    private void InitUpdates()
    {
        _updates = new UpdateService(() => S.CheckUpdates);
        _updates.Changed += RefreshUpdateUi;
        _updates.Start();
    }

    private void RefreshUpdateUi()
    {
        if (_updates == null) return;
        bool ready = _updates.State == UpdateState.Ready;
        BtnUpdate.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (!ready) return;
        var v = (_updates.Version ?? "").Replace("-", " ");
        BtnUpdate.Content = UpdateService.IsInstalled ? $"⬇ Nová verzia {v} · Nainštalovať" : $"⬇ Nová verzia {v} · Stiahnuť";
        BtnUpdate.ToolTip = _updates.Message;
    }

    private void BtnUpdate_Click(object s, RoutedEventArgs e)
    {
        if (_updates == null || _updates.State != UpdateState.Ready) return;
        if (!UpdateService.IsInstalled) { _updates.OpenReleasesPage(); return; }
        if (IsRecording) { Msg("Najprv ukončite diktát, potom nainštalujte aktualizáciu."); return; }
        if (!Prepis.ConfirmLeave()) return;
        var v = (_updates.Version ?? "").Replace("-", " ");
        if (MessageBox.Show(this, $"Nainštalovať verziu {v}?\n\nProgram sa zavrie, aktualizuje a sám sa znova spustí. Diktáty a nastavenia ostanú.",
                "Aktualizácia Via.Verba", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (_updates.InstallNow()) Close();
        else Msg(_updates.Message);
    }
}
