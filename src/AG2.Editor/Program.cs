using System.Windows;

namespace AG2.Editor;
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) => { MessageBox.Show(e.Exception.Message, "AG2 Editor"); e.Handled = true; };
        app.Run(new MainWindow(args.FirstOrDefault()));
    }
}
