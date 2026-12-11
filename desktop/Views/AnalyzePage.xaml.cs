using System.Windows.Controls;
using System.Windows.Input;

namespace DonDia.Views;

public partial class AnalyzePage : UserControl
{
    public AnalyzePage()
    {
        InitializeComponent();
    }

    private void Grid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is AnalyzeViewModel model)
            model.Open(((DataGrid)sender).SelectedItem as AnalyzeRow);
    }
}
