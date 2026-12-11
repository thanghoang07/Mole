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
        CpuSparkCanvas.SizeChanged += (_, _) => DrawCpu();
        RamSparkCanvas.SizeChanged += (_, _) => DrawRam();
    }

    // Sparklines depend on the canvas size, so the view draws them from the model's history.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StatusViewModel.CpuHistory)) DrawCpu();
        else if (e.PropertyName == nameof(StatusViewModel.RamHistory)) DrawRam();
    }

    private void DrawCpu()
    {
        if (DataContext is StatusViewModel model) Draw(CpuSparkline, CpuSparkCanvas, model.CpuHistory);
    }

    private void DrawRam()
    {
        if (DataContext is StatusViewModel model) Draw(RamSparkline, RamSparkCanvas, model.RamHistory);
    }

    private static void Draw(Polyline line, Canvas canvas, System.Collections.Generic.IReadOnlyList<double> history) =>
        line.Points = Sparkline.Build(history, canvas.ActualWidth, canvas.ActualHeight);
}
