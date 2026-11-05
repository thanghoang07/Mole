using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DonDia;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Use software rendering before WPF creates the first window.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);
    }
}
