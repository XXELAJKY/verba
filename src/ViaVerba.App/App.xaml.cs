using System;
using System.Windows;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ViaVerba;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    /// <summary>Spustenie: uvodny banner s priebehom, potom hlavne okno (banner aspon 1,5 s).</summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var started = DateTime.Now;
        string? licensedTo = null;
        try { licensedTo = new ViaVerba.Services.SettingsService().Current.LicensedTo; } catch { }
        var splash = new SplashWindow(licensedTo);
        splash.Show();
        async Task Step(string text, int pct, int ms) { splash.Report(text, pct); await Task.Delay(ms); }

        await Step("Načítavam nastavenia…", 15, 150);
        await Step("Kontrolujem priečinky…", 35, 150);
        await Step("Pripájam mikrofón…", 55, 150);
        await Step("Otváram diktáty…", 75, 50);
        MainWindow main;
        try { main = new MainWindow(); }
        catch (Exception ex)
        {
            splash.Close();
            MessageBox.Show(ex.ToString(), "Via.Verba - Chyba pri spustení", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1); return;
        }
        await Step("Hotovo", 100, 0);
        var rest = TimeSpan.FromSeconds(1.5) - (DateTime.Now - started);
        if (rest > TimeSpan.Zero) await Task.Delay(rest);

        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
        splash.Close();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.ToString(), "Via.Verba - Chyba aplikacie", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.ExceptionObject?.ToString() ?? "Neznama chyba", "Via.Verba - Kriticka chyba", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
