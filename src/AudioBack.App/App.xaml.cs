using Microsoft.UI.Xaml;

namespace AudioBack.App;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Services.Log.Write(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        if (Environment.GetCommandLineArgs().Contains(Services.Startup.MinimizedArgument))
            _window.StartInBackground();
        else
            _window.Activate();
    }
}
