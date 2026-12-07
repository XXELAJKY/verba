using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ViaVerba;

/// <summary>Okno Autor: autori, podpora vyvoja (QR), kontakt, licencia programu a licencie pouzitych kniznic.</summary>
public class AboutWindow : Window
{
    private const int QrSize = 33;
    private const string QrPath = "M0,0h1v1h-1zM1,0h1v1h-1zM2,0h1v1h-1zM3,0h1v1h-1zM4,0h1v1h-1zM5,0h1v1h-1zM6,0h1v1h-1zM8,0h1v1h-1zM9,0h1v1h-1zM10,0h1v1h-1zM14,0h1v1h-1zM15,0h1v1h-1zM18,0h1v1h-1zM19,0h1v1h-1zM20,0h1v1h-1zM21,0h1v1h-1zM23,0h1v1h-1zM24,0h1v1h-1zM26,0h1v1h-1zM27,0h1v1h-1zM28,0h1v1h-1zM29,0h1v1h-1zM30,0h1v1h-1zM31,0h1v1h-1zM32,0h1v1h-1zM0,1h1v1h-1zM6,1h1v1h-1zM8,1h1v1h-1zM9,1h1v1h-1zM10,1h1v1h-1zM11,1h1v1h-1zM13,1h1v1h-1zM14,1h1v1h-1zM16,1h1v1h-1zM17,1h1v1h-1zM18,1h1v1h-1zM24,1h1v1h-1zM26,1h1v1h-1zM32,1h1v1h-1zM0,2h1v1h-1zM2,2h1v1h-1zM3,2h1v1h-1zM4,2h1v1h-1zM6,2h1v1h-1zM8,2h1v1h-1zM9,2h1v1h-1zM10,2h1v1h-1zM11,2h1v1h-1zM12,2h1v1h-1zM13,2h1v1h-1zM14,2h1v1h-1zM16,2h1v1h-1zM21,2h1v1h-1zM22,2h1v1h-1zM23,2h1v1h-1zM24,2h1v1h-1zM26,2h1v1h-1zM28,2h1v1h-1zM29,2h1v1h-1zM30,2h1v1h-1zM32,2h1v1h-1zM0,3h1v1h-1zM2,3h1v1h-1zM3,3h1v1h-1zM4,3h1v1h-1zM6,3h1v1h-1zM9,3h1v1h-1zM10,3h1v1h-1zM13,3h1v1h-1zM18,3h1v1h-1zM20,3h1v1h-1zM22,3h1v1h-1zM23,3h1v1h-1zM24,3h1v1h-1zM26,3h1v1h-1zM28,3h1v1h-1zM29,3h1v1h-1zM30,3h1v1h-1zM32,3h1v1h-1zM0,4h1v1h-1zM2,4h1v1h-1zM3,4h1v1h-1zM4,4h1v1h-1zM6,4h1v1h-1zM11,4h1v1h-1zM16,4h1v1h-1zM17,4h1v1h-1zM18,4h1v1h-1zM19,4h1v1h-1zM23,4h1v1h-1zM26,4h1v1h-1zM28,4h1v1h-1zM29,4h1v1h-1zM30,4h1v1h-1zM32,4h1v1h-1zM0,5h1v1h-1zM6,5h1v1h-1zM8,5h1v1h-1zM9,5h1v1h-1zM10,5h1v1h-1zM13,5h1v1h-1zM14,5h1v1h-1zM16,5h1v1h-1zM18,5h1v1h-1zM19,5h1v1h-1zM20,5h1v1h-1zM21,5h1v1h-1zM22,5h1v1h-1zM26,5h1v1h-1zM32,5h1v1h-1zM0,6h1v1h-1zM1,6h1v1h-1zM2,6h1v1h-1zM3,6h1v1h-1zM4,6h1v1h-1zM5,6h1v1h-1zM6,6h1v1h-1zM8,6h1v1h-1zM10,6h1v1h-1zM12,6h1v1h-1zM14,6h1v1h-1zM16,6h1v1h-1zM18,6h1v1h-1zM20,6h1v1h-1zM22,6h1v1h-1zM24,6h1v1h-1zM26,6h1v1h-1zM27,6h1v1h-1zM28,6h1v1h-1zM29,6h1v1h-1zM30,6h1v1h-1zM31,6h1v1h-1zM32,6h1v1h-1zM8,7h1v1h-1zM9,7h1v1h-1zM11,7h1v1h-1zM12,7h1v1h-1zM13,7h1v1h-1zM21,7h1v1h-1zM22,7h1v1h-1zM23,7h1v1h-1zM2,8h1v1h-1zM3,8h1v1h-1zM4,8h1v1h-1zM6,8h1v1h-1zM8,8h1v1h-1zM9,8h1v1h-1zM10,8h1v1h-1zM12,8h1v1h-1zM14,8h1v1h-1zM15,8h1v1h-1zM16,8h1v1h-1zM17,8h1v1h-1zM19,8h1v1h-1zM24,8h1v1h-1zM25,8h1v1h-1zM26,8h1v1h-1zM27,8h1v1h-1zM30,8h1v1h-1zM31,8h1v1h-1zM32,8h1v1h-1zM0,9h1v1h-1zM1,9h1v1h-1zM2,9h1v1h-1zM3,9h1v1h-1zM7,9h1v1h-1zM8,9h1v1h-1zM12,9h1v1h-1zM13,9h1v1h-1zM15,9h1v1h-1zM16,9h1v1h-1zM18,9h1v1h-1zM23,9h1v1h-1zM25,9h1v1h-1zM26,9h1v1h-1zM29,9h1v1h-1zM30,9h1v1h-1zM31,9h1v1h-1zM32,9h1v1h-1zM1,10h1v1h-1zM3,10h1v1h-1zM4,10h1v1h-1zM5,10h1v1h-1zM6,10h1v1h-1zM7,10h1v1h-1zM14,10h1v1h-1zM15,10h1v1h-1zM16,10h1v1h-1zM17,10h1v1h-1zM19,10h1v1h-1zM20,10h1v1h-1zM21,10h1v1h-1zM25,10h1v1h-1zM26,10h1v1h-1zM27,10h1v1h-1zM31,10h1v1h-1zM0,11h1v1h-1zM2,11h1v1h-1zM5,11h1v1h-1zM7,11h1v1h-1zM8,11h1v1h-1zM9,11h1v1h-1zM12,11h1v1h-1zM14,11h1v1h-1zM15,11h1v1h-1zM17,11h1v1h-1zM20,11h1v1h-1zM21,11h1v1h-1zM22,11h1v1h-1zM23,11h1v1h-1zM25,11h1v1h-1zM29,11h1v1h-1zM30,11h1v1h-1zM32,11h1v1h-1zM2,12h1v1h-1zM4,12h1v1h-1zM6,12h1v1h-1zM8,12h1v1h-1zM10,12h1v1h-1zM11,12h1v1h-1zM13,12h1v1h-1zM17,12h1v1h-1zM18,12h1v1h-1zM22,12h1v1h-1zM23,12h1v1h-1zM24,12h1v1h-1zM25,12h1v1h-1zM27,12h1v1h-1zM28,12h1v1h-1zM2,13h1v1h-1zM4,13h1v1h-1zM5,13h1v1h-1zM8,13h1v1h-1zM11,13h1v1h-1zM14,13h1v1h-1zM15,13h1v1h-1zM20,13h1v1h-1zM23,13h1v1h-1zM26,13h1v1h-1zM32,13h1v1h-1zM0,14h1v1h-1zM1,14h1v1h-1zM2,14h1v1h-1zM3,14h1v1h-1zM6,14h1v1h-1zM7,14h1v1h-1zM10,14h1v1h-1zM12,14h1v1h-1zM15,14h1v1h-1zM22,14h1v1h-1zM25,14h1v1h-1zM26,14h1v1h-1zM29,14h1v1h-1zM30,14h1v1h-1zM31,14h1v1h-1zM5,15h1v1h-1zM8,15h1v1h-1zM10,15h1v1h-1zM11,15h1v1h-1zM13,15h1v1h-1zM18,15h1v1h-1zM19,15h1v1h-1zM20,15h1v1h-1zM21,15h1v1h-1zM22,15h1v1h-1zM24,15h1v1h-1zM26,15h1v1h-1zM27,15h1v1h-1zM28,15h1v1h-1zM29,15h1v1h-1zM30,15h1v1h-1zM32,15h1v1h-1zM2,16h1v1h-1zM5,16h1v1h-1zM6,16h1v1h-1zM9,16h1v1h-1zM10,16h1v1h-1zM12,16h1v1h-1zM13,16h1v1h-1zM15,16h1v1h-1zM16,16h1v1h-1zM17,16h1v1h-1zM18,16h1v1h-1zM19,16h1v1h-1zM25,16h1v1h-1zM27,16h1v1h-1zM28,16h1v1h-1zM4,17h1v1h-1zM11,17h1v1h-1zM13,17h1v1h-1zM18,17h1v1h-1zM19,17h1v1h-1zM23,17h1v1h-1zM24,17h1v1h-1zM26,17h1v1h-1zM27,17h1v1h-1zM32,17h1v1h-1zM1,18h1v1h-1zM2,18h1v1h-1zM3,18h1v1h-1zM4,18h1v1h-1zM5,18h1v1h-1zM6,18h1v1h-1zM8,18h1v1h-1zM10,18h1v1h-1zM11,18h1v1h-1zM14,18h1v1h-1zM16,18h1v1h-1zM18,18h1v1h-1zM19,18h1v1h-1zM20,18h1v1h-1zM22,18h1v1h-1zM25,18h1v1h-1zM26,18h1v1h-1zM30,18h1v1h-1zM31,18h1v1h-1zM0,19h1v1h-1zM1,19h1v1h-1zM4,19h1v1h-1zM7,19h1v1h-1zM8,19h1v1h-1zM12,19h1v1h-1zM13,19h1v1h-1zM15,19h1v1h-1zM18,19h1v1h-1zM21,19h1v1h-1zM22,19h1v1h-1zM23,19h1v1h-1zM24,19h1v1h-1zM25,19h1v1h-1zM29,19h1v1h-1zM30,19h1v1h-1zM32,19h1v1h-1zM2,20h1v1h-1zM3,20h1v1h-1zM6,20h1v1h-1zM7,20h1v1h-1zM8,20h1v1h-1zM9,20h1v1h-1zM12,20h1v1h-1zM13,20h1v1h-1zM16,20h1v1h-1zM17,20h1v1h-1zM19,20h1v1h-1zM20,20h1v1h-1zM22,20h1v1h-1zM24,20h1v1h-1zM25,20h1v1h-1zM27,20h1v1h-1zM28,20h1v1h-1zM29,20h1v1h-1zM31,20h1v1h-1zM0,21h1v1h-1zM3,21h1v1h-1zM4,21h1v1h-1zM5,21h1v1h-1zM9,21h1v1h-1zM11,21h1v1h-1zM14,21h1v1h-1zM17,21h1v1h-1zM18,21h1v1h-1zM23,21h1v1h-1zM26,21h1v1h-1zM29,21h1v1h-1zM30,21h1v1h-1zM32,21h1v1h-1zM0,22h1v1h-1zM6,22h1v1h-1zM9,22h1v1h-1zM10,22h1v1h-1zM11,22h1v1h-1zM12,22h1v1h-1zM13,22h1v1h-1zM14,22h1v1h-1zM15,22h1v1h-1zM16,22h1v1h-1zM18,22h1v1h-1zM20,22h1v1h-1zM22,22h1v1h-1zM29,22h1v1h-1zM30,22h1v1h-1zM31,22h1v1h-1zM0,23h1v1h-1zM2,23h1v1h-1zM3,23h1v1h-1zM5,23h1v1h-1zM7,23h1v1h-1zM8,23h1v1h-1zM10,23h1v1h-1zM11,23h1v1h-1zM12,23h1v1h-1zM15,23h1v1h-1zM16,23h1v1h-1zM17,23h1v1h-1zM18,23h1v1h-1zM19,23h1v1h-1zM20,23h1v1h-1zM21,23h1v1h-1zM22,23h1v1h-1zM24,23h1v1h-1zM27,23h1v1h-1zM28,23h1v1h-1zM29,23h1v1h-1zM30,23h1v1h-1zM32,23h1v1h-1zM0,24h1v1h-1zM2,24h1v1h-1zM6,24h1v1h-1zM7,24h1v1h-1zM8,24h1v1h-1zM13,24h1v1h-1zM14,24h1v1h-1zM15,24h1v1h-1zM16,24h1v1h-1zM17,24h1v1h-1zM18,24h1v1h-1zM20,24h1v1h-1zM22,24h1v1h-1zM24,24h1v1h-1zM25,24h1v1h-1zM26,24h1v1h-1zM27,24h1v1h-1zM28,24h1v1h-1zM29,24h1v1h-1zM31,24h1v1h-1zM8,25h1v1h-1zM9,25h1v1h-1zM11,25h1v1h-1zM12,25h1v1h-1zM18,25h1v1h-1zM21,25h1v1h-1zM22,25h1v1h-1zM24,25h1v1h-1zM28,25h1v1h-1zM29,25h1v1h-1zM30,25h1v1h-1zM32,25h1v1h-1zM0,26h1v1h-1zM1,26h1v1h-1zM2,26h1v1h-1zM3,26h1v1h-1zM4,26h1v1h-1zM5,26h1v1h-1zM6,26h1v1h-1zM10,26h1v1h-1zM12,26h1v1h-1zM13,26h1v1h-1zM15,26h1v1h-1zM18,26h1v1h-1zM20,26h1v1h-1zM21,26h1v1h-1zM23,26h1v1h-1zM24,26h1v1h-1zM26,26h1v1h-1zM28,26h1v1h-1zM29,26h1v1h-1zM30,26h1v1h-1zM31,26h1v1h-1zM0,27h1v1h-1zM6,27h1v1h-1zM9,27h1v1h-1zM10,27h1v1h-1zM13,27h1v1h-1zM14,27h1v1h-1zM18,27h1v1h-1zM20,27h1v1h-1zM21,27h1v1h-1zM22,27h1v1h-1zM23,27h1v1h-1zM24,27h1v1h-1zM28,27h1v1h-1zM29,27h1v1h-1zM30,27h1v1h-1zM31,27h1v1h-1zM32,27h1v1h-1zM0,28h1v1h-1zM2,28h1v1h-1zM3,28h1v1h-1zM4,28h1v1h-1zM6,28h1v1h-1zM8,28h1v1h-1zM10,28h1v1h-1zM11,28h1v1h-1zM12,28h1v1h-1zM14,28h1v1h-1zM15,28h1v1h-1zM17,28h1v1h-1zM18,28h1v1h-1zM21,28h1v1h-1zM24,28h1v1h-1zM25,28h1v1h-1zM26,28h1v1h-1zM27,28h1v1h-1zM28,28h1v1h-1zM31,28h1v1h-1zM32,28h1v1h-1zM0,29h1v1h-1zM2,29h1v1h-1zM3,29h1v1h-1zM4,29h1v1h-1zM6,29h1v1h-1zM8,29h1v1h-1zM10,29h1v1h-1zM11,29h1v1h-1zM12,29h1v1h-1zM18,29h1v1h-1zM19,29h1v1h-1zM20,29h1v1h-1zM21,29h1v1h-1zM23,29h1v1h-1zM25,29h1v1h-1zM28,29h1v1h-1zM30,29h1v1h-1zM32,29h1v1h-1zM0,30h1v1h-1zM2,30h1v1h-1zM3,30h1v1h-1zM4,30h1v1h-1zM6,30h1v1h-1zM8,30h1v1h-1zM10,30h1v1h-1zM11,30h1v1h-1zM15,30h1v1h-1zM16,30h1v1h-1zM17,30h1v1h-1zM20,30h1v1h-1zM22,30h1v1h-1zM24,30h1v1h-1zM25,30h1v1h-1zM26,30h1v1h-1zM29,30h1v1h-1zM30,30h1v1h-1zM0,31h1v1h-1zM6,31h1v1h-1zM12,31h1v1h-1zM13,31h1v1h-1zM14,31h1v1h-1zM18,31h1v1h-1zM19,31h1v1h-1zM21,31h1v1h-1zM25,31h1v1h-1zM27,31h1v1h-1zM29,31h1v1h-1zM30,31h1v1h-1zM0,32h1v1h-1zM1,32h1v1h-1zM2,32h1v1h-1zM3,32h1v1h-1zM4,32h1v1h-1zM5,32h1v1h-1zM6,32h1v1h-1zM11,32h1v1h-1zM13,32h1v1h-1zM14,32h1v1h-1zM18,32h1v1h-1zM19,32h1v1h-1zM22,32h1v1h-1zM23,32h1v1h-1zM24,32h1v1h-1zM25,32h1v1h-1zM31,32h1v1h-1z";
    private const string Bmc = "https://buymeacoffee.com/viaimagia";

    public AboutWindow()
    {
        Title = "O programe " + AppVersion.Display; Width = 760; Height = 720; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White; ShowInTaskbar = false;
        var root = new DockPanel { Margin = new Thickness(16) };
        var close = new Button { Content = "Zavrieť", Style = (Style)FindResource("PrimaryBtn"), HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true, IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);
        var sp = new StackPanel();

        // Autori
        var authors = Card("AUTORI", "© 2026 VIAIMAGIA.COM, Claude & Gemini", out var a);
        var people = new WrapPanel { Margin = new Thickness(14, 12, 14, 12) };
        people.Children.Add(Person("VI", "VIAIMAGIA.COM", "Návrh, vývoj a nasadenie"));
        people.Children.Add(Person("C", "Claude", "Spoluautor návrhu a kódu · AI asistent od Anthropic"));
        people.Children.Add(Person("G", "Gemini", "Spoluautor návrhu · AI asistent od Google"));
        a.Children.Add(people);

        var sup = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEA)) };
        var qr = new Grid { Width = 112, Height = 112 };
        qr.Children.Add(new Viewbox { Child = new Canvas { Width = QrSize, Height = QrSize, Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse(QrPath), Fill = Brushes.Black } } } });
        qr.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xDD, 0x00)), BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Child = new TextBlock { Text = "☕", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var qrBox = new Border { Child = qr, Background = Brushes.White, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(8), Margin = new Thickness(14) };
        DockPanel.SetDock(qrBox, Dock.Left); sup.Children.Add(qrBox);
        var st = new StackPanel { Margin = new Thickness(0, 14, 14, 14) };
        st.Children.Add(new TextBlock { Text = "PODPORIŤ VÝVOJ", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Mut") });
        st.Children.Add(new TextBlock { Text = "Via.Verba je vyvíjaná vo voľnom čase. Ak vám pomáha, môžete jej vývoj podporiť kávou.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) });
        var bmc = new Button { Content = "☕  buymeacoffee.com/viaimagia", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 7, 14, 7), FontWeight = FontWeights.SemiBold,
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xDD, 0x00)), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand };
        bmc.Click += (_, _) => Open(Bmc);
        st.Children.Add(bmc);
        st.Children.Add(new TextBlock { Text = "Naskenujte QR kód telefónom alebo kliknite na odkaz (otvorí sa v prehliadači).", FontSize = 11, Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
        sup.Children.Add(st);
        a.Children.Add(sup);
        sp.Children.Add(authors);

        // Podpora
        var podpora = Card("PODPORA", null, out var p);
        var tb = new TextBlock { Margin = new Thickness(14, 10, 14, 10) };
        tb.Inlines.Add("Kontakt: ");
        var link = new Hyperlink(new Run("https://viaimagia.com")) { NavigateUri = new Uri("https://viaimagia.com") };
        link.RequestNavigate += (_, e) => Open(e.Uri.AbsoluteUri);
        tb.Inlines.Add(link);
        p.Children.Add(tb);
        sp.Children.Add(podpora);

        // Licencia programu
        var lic = Card("LICENCIA PROGRAMU", null, out var l);
        var row = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        var lbl = new TextBlock { Text = "Licencia pre:", VerticalAlignment = VerticalAlignment.Center, Width = 110, Foreground = (Brush)FindResource("Mut") };
        DockPanel.SetDock(lbl, Dock.Left); row.Children.Add(lbl);
        row.Children.Add(new TextBox { IsReadOnly = true, Text = "", Padding = new Thickness(5, 4, 5, 4), ToolTip = "Údaje licencie sa doplnia neskôr" });
        l.Children.Add(row);
        sp.Children.Add(lic);

        // Kniznice
        var libs = Card("POUŽITÉ KNIŽNICE A LICENCIE", null, out var k);
        var g = new Grid { Margin = new Thickness(14, 6, 14, 6) };
        foreach (var w in new[] { 2.2, 0.7, 1.4, 2.2 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        string[][] rows =
        {
            new[] { "Komponent", "Verzia", "Licencia", "Na čo" },
            new[] { ".NET 8 (runtime, WPF)", "8.0", "MIT", "beh programu, okná" },
            new[] { "NAudio", "2.2.1", "MIT", "nahrávanie a prehrávanie zvuku" },
            new[] { "SoundTouch.Net", "2.3.2", "LGPL-2.1-or-later", "rýchlosť bez zmeny výšky hlasu" },
            new[] { "HidSharp", "2.1.0", "Apache-2.0", "tlačidlá mikrofónu (HID)" },
            new[] { "System.Security.Cryptography.ProtectedData", "8.0.0", "MIT", "ochrana uložených hesiel" },
        };
        for (int r = 0; r < rows.Length; r++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < 4; c++)
            {
                var t = new TextBlock { Text = rows[r][c], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 8, 4), FontSize = 12 };
                if (r == 0) { t.FontWeight = FontWeights.SemiBold; t.Foreground = (Brush)FindResource("Mut"); }
                Grid.SetRow(t, r); Grid.SetColumn(t, c); g.Children.Add(t);
            }
        }
        k.Children.Add(g);
        var licDir = System.IO.Path.Combine(AppContext.BaseDirectory, "licenses");
        var foot = new DockPanel { Margin = new Thickness(14, 2, 14, 10) };
        var open = new Button { Content = "Otvoriť texty licencií", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), IsEnabled = Directory.Exists(licDir) };
        open.Click += (_, _) => Open(licDir);
        DockPanel.SetDock(open, Dock.Right); foot.Children.Add(open);
        foot.Children.Add(new TextBlock { Text = "Dekóder DSS/DS2 nie je súčasťou programu; ak sa pridá do priečinka tools, platí jeho vlastná licencia.", FontSize = 11, Foreground = (Brush)FindResource("Mut"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        k.Children.Add(foot);
        sp.Children.Add(libs);

        root.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    private Border Card(string title, string? right, out StackPanel body)
    {
        var outer = new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 12), ClipToBounds = true };
        body = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        if (right != null) { var rt = new TextBlock { Text = right, FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(rt, Dock.Right); head.Children.Add(rt); }
        head.Children.Add(new TextBlock { Text = title, FontSize = 11, Foreground = (Brush)FindResource("Mut") });
        body.Children.Add(head);
        body.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Line") });
        outer.Child = body;
        return outer;
    }

    private UIElement Person(string ini, string name, string role)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 4, 28, 4) };
        var c = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = (Brush)FindResource("BrandSoft"), Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock { Text = ini, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Brand"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(c, Dock.Left); dp.Children.Add(c);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
        t.Children.Add(new TextBlock { Text = role, FontSize = 12, Foreground = (Brush)FindResource("Mut") });
        dp.Children.Add(t);
        return dp;
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }
}
