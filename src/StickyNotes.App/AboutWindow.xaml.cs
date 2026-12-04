using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;

namespace StickyNotes.App;

/// <summary>Uygulama temasına uyan çerçevesiz "Hakkında" penceresi: sürüm, geliştirici, e-posta.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = (info ?? "?").Split('+')[0]; // "0.5.0+commit" -> "0.5.0"
        VersionText.Text = "Sürüm " + version;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Email_Navigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.Exception ex) { AppLog.Error("E-posta bağlantısı açılamadı", ex); }
        e.Handled = true;
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not System.Windows.Controls.Button)
        {
            try { DragMove(); } catch (System.InvalidOperationException) { }
        }
    }
}
