using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PrivateNotes.Poc04.Harness;

public partial class App : Application
{
    public App()
    {
        this.InitializeComponent();
    }

    protected Window? MainWindow { get; private set; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainWindow = new Window();
        MainWindow.Content = new Grid();
        MainWindow.Activate();

        // Defer so the dispatcher/window pipeline is up before touching the
        // editor control.
        MainWindow.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                Probe.Run(args.Arguments ?? string.Join(" ", Program.Args));
            }
            catch (Exception ex)
            {
                Probe.WriteResult(new { fatal = ex.ToString() });
            }
            finally
            {
                Environment.Exit(Probe.ExitCode);
            }
        });
    }
}
