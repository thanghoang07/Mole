using System.Windows.Controls;

namespace DonDia.Views;

public partial class PurgePage : UserControl
{
    public PurgePage()
    {
        InitializeComponent();
    }

    private void ScrollLogToEnd(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();
}
