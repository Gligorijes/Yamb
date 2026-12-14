using System.Windows;

namespace Yamb.Presentation.Wpf.Views;

public partial class CrashDialog : Window
{
    private readonly string _report;

    public CrashDialog(string title, string message, string report)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        DetailsBox.Text = report;
        _report = report;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_report);
            CopyStatus.Text = Localization.Text("L.Crash.Copied");
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            CopyStatus.Text = Localization.Text("L.Crash.CopyError");
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
