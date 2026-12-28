using System.Threading;
using System.Windows.Forms;

namespace PatiDesk;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Build icon asset CLI helper
        int icoIdx = Array.IndexOf(args, "--make-icon");
        if (icoIdx >= 0 && icoIdx + 1 < args.Length)
        {
            IconBuilder.SaveMultiSizeIco(args[icoIdx + 1]);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => LogCrash("UIThread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash("AppDomain", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

        int testIdx = Array.IndexOf(args, "--selftest");
        if (testIdx >= 0)
        {
            string outDir = testIdx + 1 < args.Length
                ? args[testIdx + 1]
                : Path.Combine(Path.GetTempPath(), "patidesk_selftest");
            SelfTest.RunAll(outDir);
            return;
        }

        var settings = PatiSettings.Load();
        PatiTheme.ApplyTheme(settings.AppTheme);
        if (args.Contains("--settings"))
        {
            using var form = new SettingsForm(settings, world: null, () => { });
            Application.Run(form);
            return;
        }

        using var mutex = new Mutex(true, "Local\\PatiDesk_SingleInstance_v1", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "PatiDesk zaten çalışıyor. Sistem tepsisindeki (saat yanı) kedi simgesine tıklayarak ayarları açabilirsiniz.",
                "PatiDesk",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.Run(new TrayAppContext(settings));
    }

    private static void LogCrash(string source, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(PatiSettings.SettingsDir);
            File.AppendAllText(PatiSettings.CrashLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {ex}\n\n");
            MessageBox.Show($"Bir hata oluştu ve kaydedildi:\n{ex.Message}", "PatiDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch { }
    }
}
