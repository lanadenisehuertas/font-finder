using System.Windows;
using System.Windows.Threading;
using FontFinder.App.Model;
using FontFinder.App.Ui;

namespace FontFinder.App;

public static class Program
{
    public static string DataFolder => Environment.GetEnvironmentVariable("FONTFINDER_DATA") is { Length: > 0 } f ? f : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Font Finder");

    /// <summary>Starts the same file as the limited process that reads font files, so the download is one file.</summary>
    public const string ReadFonts = "--read-fonts";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is not [ReadFonts]) return Open(args);
        Core.Index.IndexWorker.Run(Console.OpenStandardInput(), Console.OpenStandardOutput());
        return 0;
    }

    // Separate, so that a font reader never loads the interface.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Open(string[] args)
    {
        Bench.Reached("Main"); var folder = DataFolder; var id = "FontFinder." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..16];
        // One palette per data folder. A second start brings the first one forward.
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, id, out var first);
        if (!first) { signal.Set(); return 0; }

        // Work started before the message loop must still come back to this thread.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        // The library opens on another thread while Windows loads the interface; together they are most of a start.
        var ui = Dispatcher.CurrentDispatcher; var opening = Task.Run(() => new AppModel(folder, ui));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/FontFinder;component/Ui/Theme.xaml") });
        Bench.Reached("Theme"); AppModel model;
        try { model = opening.GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { MessageBox.Show($"Font Finder cannot use its data folder.\n\n{folder}\n\n{e.Message}", "Font Finder"); return 1; }
        app.DispatcherUnhandledException += (_, e) => { Report(folder, e.Exception); model.Say("Something went wrong. Details are in error.txt in the data folder."); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(folder, e.ExceptionObject as Exception);
        Theme.Apply(app.Resources, model.Library.Get("theme") ?? "System");
        Bench.Reached("Library open"); model.Preload(); var window = new PaletteWindow(model); Bench.Reached("Window built");
        if (args.Length > 1 && args[0] == "--bench") _ = new Bench(model, window, args[1], args.Contains("cold"));
        if (!args.Contains("--hidden")) window.Show(); else new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        if (model.Library.RecoveredFrom is { } damaged) model.Say("Your library file was damaged. The last automatic backup is in use.", "Show damaged file", () => Shell.Native.Reveal(damaged));
        Bench.Reached("Window shown"); model.Start();
        var wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => app.Dispatcher.BeginInvoke(window.Bring), null, -1, false);
        app.Run(); wait.Unregister(null); model.Dispose();
        return 0;
    }

    /// <summary>Keeps the last error for support. Only the type and stack are written, never the sample text.</summary>
    private static void Report(string folder, Exception? e) { try { File.WriteAllText(Path.Combine(folder, "error.txt"), $"{DateTime.Now:s}\n{e?.GetType()}\n{e?.StackTrace}"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
