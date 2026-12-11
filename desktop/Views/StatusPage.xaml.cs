using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace DonDia.Views;

public partial class StatusPage : UserControl
{
    public StatusPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is StatusViewModel old) old.PropertyChanged -= OnModelChanged;
            if (e.NewValue is StatusViewModel model) model.PropertyChanged += OnModelChanged;
        };
    }

    // Sparklines depend on the canvas size, so the view draws them from the model's history.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not StatusViewModel model) return;
        if (e.PropertyName == nameof(StatusViewModel.CpuHistory))
            Draw(CpuSparkline, CpuSparkCanvas, model.CpuHistory);
        else if (e.PropertyName == nameof(StatusViewModel.RamHistory))
            Draw(RamSparkline, RamSparkCanvas, model.RamHistory);
    }

    private static void Draw(Polyline line, Canvas canvas, System.Collections.Generic.IReadOnlyList<double> history) =>
        line.Points = Sparkline.Build(history, canvas.ActualWidth, canvas.ActualHeight);
}
