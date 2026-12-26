using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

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

    private void OnProjectSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProjectsList.SelectedItem is not { } item) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (ReferenceEquals(ProjectsList.SelectedItem, item))
                ProjectsList.ScrollIntoView(item);
        }));
    }

    private void ScrollLogToEnd(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();
}
