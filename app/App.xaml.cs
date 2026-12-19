using Microsoft.UI.Xaml;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Sator;

public partial class App : Application
{
    private const string PipeName = "Sator_SingleInstance_OpenTorrent_Pipe_v1";
    private Mutex? _instanceMutex;
    private MainWindow? _window;
    private CancellationTokenSource? _pipeCts;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    private const int ASFW_ANY = -1;

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint dwThreadId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformationW(IntPtr hObj, int nIndex, byte[] pvInfo, uint nLength, out uint lpnLengthNeeded);

    private static string GetDesktopScopedMutexName()
    {
        try
        {
            IntPtr desk = GetThreadDesktop(GetCurrentThreadId());
            byte[] buf = new byte[256];
            if (desk != IntPtr.Zero && GetUserObjectInformationW(desk, 2, buf, (uint)buf.Length, out uint needed) && needed > 2)
            {
                string name = Encoding.Unicode.GetString(buf, 0, (int)needed - 2).Trim('\0');
                if (!string.IsNullOrWhiteSpace(name))
                    return $"Local\\Sator_SingleInstance_{name}";
            }
        }
        catch { }
        return "Local\\Sator_SingleInstance_Mutex";
    }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            LogDiagnostic($"UnhandledException: {e.Message}\n{e.Exception}");
            e.Handled = true;
        };
    }

    internal static void LogDiagnostic(string message)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sator");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "sator.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                File.WriteAllText(path, string.Empty);
            File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] {message}\n");
        }
        catch { }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cliArgs = Environment.GetCommandLineArgs().Skip(1)
            .Where(a => !string.IsNullOrWhiteSpace(a) && !a.StartsWith("-", StringComparison.Ordinal))
            .ToList();

        _instanceMutex = new Mutex(true, GetDesktopScopedMutexName(), out bool createdNew);
        if (!createdNew)
        {
            AllowSetForegroundWindow(ASFW_ANY);
            var payload = cliArgs.Count > 0 ? cliArgs : new List<string> { "__ACTIVATE__" };
            SendArgumentsToExistingInstance(payload);
            SystemTrayIcon.NotifyExistingInstance();
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Exit();
            return;
        }

        try
        {
            // Overlap Rust engine initialization (DLL load + Tokio + librqbit Session) in parallel
            // with WinUI 3 MainWindow XAML parsing so startup finishes concurrently!
            var prestartedEngineInit = CoreBridge.InitAsync();

            // Activate the WinUI 3 window IMMEDIATELY; secondary pages are lazily instantiated UserControls.
            _window = new MainWindow(cliArgs, prestartedEngineInit);
            _window.Activate();
            StartPipeListener();
        }
        catch (Exception ex)
        {
            LogDiagnostic($"OnLaunched FATAL: {ex}");
            throw;
        }
    }

    private static void SendArgumentsToExistingInstance(IReadOnlyList<string> items)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1200);
            using var writer = new StreamWriter(client, Encoding.UTF8);
            foreach (var item in items)
                writer.WriteLine(item);
            writer.Flush();
        }
        catch { }
    }

    private void StartPipeListener()
    {
        _pipeCts = new CancellationTokenSource();
        var token = _pipeCts.Token;
        _ = Task.Run(async () =>
        {
            // Yield briefly so Frame 1 UI & engine startup get full CPU/ThreadPool priority
            try { await Task.Delay(200, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }

            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        PipeName, PipeDirection.In, 2, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    while (!reader.EndOfStream)
                    {
                        var line = await reader.ReadLineAsync(token);
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            var captured = line.Trim();
                            if (captured == "__ACTIVATE__")
                                _window?.DispatcherQueue.TryEnqueue(() => _window.BringToFront());
                            else
                                _window?.DispatcherQueue.TryEnqueue(() => _window.HandleExternalTorrentInput(captured));
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(300, token).ConfigureAwait(false); }
            }
        }, token);
    }

    internal void ShutdownApp()
    {
        try { _pipeCts?.Cancel(); } catch { }
        try { CoreBridge.Shutdown(); } catch { }
        try { _instanceMutex?.ReleaseMutex(); _instanceMutex?.Dispose(); } catch { }
        Exit();
    }
}
