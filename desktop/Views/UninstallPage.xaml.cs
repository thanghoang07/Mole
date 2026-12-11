using System.Windows.Controls;

namespace DonDia.Views;

public partial class UninstallPage : UserControl
{
    public UninstallPage()
    {
        InitializeComponent();
    }

    private void ScrollLogToEnd(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();
}
