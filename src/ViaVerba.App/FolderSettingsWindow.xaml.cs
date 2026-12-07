using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using ViaVerba.Models;
using ViaVerba.Services;

namespace ViaVerba;

public partial class FolderSettingsWindow : Window
{
    public AppSettings ResultSettings { get; private set; }

    public FolderSettingsWindow(AppSettings current)
    {
        InitializeComponent();
        ResultSettings = new AppSettings
        {
            MainDictationPath = current.MainDictationPath,
            FolderAPath = current.FolderAPath,
            FolderBPath = current.FolderBPath,
            FinishedPath = current.FinishedPath,
            ArchivePath = current.ArchivePath,
            TrashPath = current.TrashPath,
            RetentionDays = current.RetentionDays,
            SeekStepSeconds = current.SeekStepSeconds,
            SelectedMicModel = current.SelectedMicModel,
            DefaultAuthor = current.DefaultAuthor,
            SampleRate = current.SampleRate,
            Channels = current.Channels
        };
        TxtFolderA.Text = ResultSettings.FolderAPath;
        TxtFolderB.Text = ResultSettings.FolderBPath;
        TxtFinished.Text = ResultSettings.FinishedPath;
        TxtArchive.Text = ResultSettings.ArchivePath;
        TxtRetention.Text = ResultSettings.RetentionDays.ToString();
        TxtSeekStep.Text = ResultSettings.SeekStepSeconds.ToString();
    }

    private void DiscoverOdms_Click(object sender, RoutedEventArgs e)
    {
        var res = OdmsConfigDiscovery.DiscoverFromSystem();
        TxtDiscoveryInfo.Text = res.SummaryMessage;
        LstDiscovered.ItemsSource = res.CandidateFolders;
        LstDiscovered.Visibility = res.CandidateFolders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LstDiscovered_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstDiscovered.SelectedItem is string p) TxtFolderA.Text = p;
    }

    private static string? PickFolder(string init)
    {
        var d = new OpenFolderDialog { InitialDirectory = init };
        return d.ShowDialog() == true ? d.FolderName : null;
    }

    private void BrowseFolderA_Click(object sender, RoutedEventArgs e) { var p = PickFolder(TxtFolderA.Text); if (p != null) TxtFolderA.Text = p; }
    private void BrowseFolderB_Click(object sender, RoutedEventArgs e) { var p = PickFolder(TxtFolderB.Text); if (p != null) TxtFolderB.Text = p; }
    private void BrowseFinished_Click(object sender, RoutedEventArgs e) { var p = PickFolder(TxtFinished.Text); if (p != null) TxtFolderB.Text = p; }
    private void BrowseArchive_Click(object sender, RoutedEventArgs e) { var p = PickFolder(TxtArchive.Text); if (p != null) TxtArchive.Text = p; }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultSettings.FolderAPath = TxtFolderA.Text.Trim();
        ResultSettings.FolderBPath = TxtFolderB.Text.Trim();
        ResultSettings.FinishedPath = TxtFinished.Text.Trim();
        ResultSettings.ArchivePath = TxtArchive.Text.Trim();
        if (int.TryParse(TxtRetention.Text, out int r)) ResultSettings.RetentionDays = r;
        if (int.TryParse(TxtSeekStep.Text, out int s) && s > 0) ResultSettings.SeekStepSeconds = s;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
}
