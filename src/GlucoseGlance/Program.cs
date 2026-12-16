namespace GlucoseGlance;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // One copy per Windows session: a second launch exits quietly.
        using var instance = new Mutex(initiallyOwned: true, $@"Local\{AppInfo.DataName}.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

        using var app = new GlanceApp();
        return app.Run();
    }
}
