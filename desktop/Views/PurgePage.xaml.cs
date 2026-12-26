using System.Windows;
using System.Windows.Controls;

namespace DonDia.Views;

public partial class PurgePage : UserControl
{
    private const double MinDriveSectionPageHeight = 420d;

    public PurgePage()
    {
        InitializeComponent();
        SizeChanged += OnPageSizeChanged;
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        DriveSection.Visibility = e.NewSize.Height >= MinDriveSectionPageHeight
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ScrollLogToEnd(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();
}
