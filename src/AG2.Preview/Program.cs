namespace AG2.Preview;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length == 0) return;
        Application.Run(new PreviewWindow(args[0], args.Skip(1).FirstOrDefault(arg => !arg.StartsWith("--")), args.Contains("--smoke")));
    }
}
