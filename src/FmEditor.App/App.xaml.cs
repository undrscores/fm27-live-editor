using System.Windows;
using System.Windows.Threading;

namespace FmEditor.App;

public partial class App : Application
{
    public App() => DispatcherUnhandledException += OnUnhandled;

    // Last line of defence: a failed read or write should show a message, not close the editor and lose its Revert data.
    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "FM27 Live Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
