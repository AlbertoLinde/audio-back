using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace AudioBack.App;

public static class Program
{
    /// <summary>Set by a second launch to bring the first instance forward.</summary>
    public static EventWaitHandle ActivationRequested { get; private set; } = null!;

    [STAThread]
    private static void Main()
    {
        ActivationRequested = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AudioBack.Activate", out bool first);
        if (!first)
        {
            ActivationRequested.Set();
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
    }
}
