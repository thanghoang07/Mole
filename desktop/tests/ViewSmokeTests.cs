using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using DonDia.Views;
using Xunit;

namespace DonDia.Tests;

/// <summary>
/// Renders every page with its view model so binding errors that WPF throws at layout
/// time (e.g. TwoWay on a read-only property) fail here instead of crashing the app.
/// Page activation is never called, so no CLI process starts.
/// </summary>
public class ViewSmokeTests
{
    [Fact]
    public void EveryPageRendersWithItsViewModel()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/DonDia;component/Ui/Styles.xaml")
                    });
                }

                var host = new FakeHost();
                var uninstall = new UninstallViewModel(host);
                uninstall.LoadJson("""[{"id":"reg:A","name":"Alpha","size_kb":10,"size_text":"10 KB"}]""");
                var analyze = new AnalyzeViewModel(host);
                analyze.LoadJson("""{"path":"C:\\x","total_size":10,"entries":[{"name":"a","path":"C:\\x\\a","size":10,"is_dir":true}]}""");
                var status = new StatusViewModel(host);
                status.ApplyJson("""{"host":"pc","cpu":{"usage":5},"memory":{"used_percent":40},"health_score":80,"disks":[{"mount":"C:","used_percent":50}],"network":[{"name":"eth"}],"top_processes":[{"pid":1,"name":"x"}]}""");

                var pages = new List<(UserControl View, object Model)>
                {
                    (new OverviewPage(), new OverviewViewModel(host)),
                    (new UninstallPage(), uninstall),
                    (new PurgePage(), new PurgeViewModel(host)),
                    (new OptimizePage(), new OptimizeViewModel(host, isAdministrator: false)),
                    (new AnalyzePage(), analyze),
                    (new StatusPage(), status),
                };
                foreach (var (view, model) in pages)
                {
                    view.DataContext = model;
                    var window = new Window { Content = view, Width = 1000, Height = 700, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -20000 };
                    window.Show();
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    window.Close();
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
