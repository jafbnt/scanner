using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using NAPS2.Scan;

namespace Scanner;

/// <summary>
/// Traz a UI nativa do scanner para a frente uma vez, quando ela aparecer.
/// Só considera janelas do worker NAPS2 / processo do agente — nunca o IDE
/// (o título do Grok/Cursor costuma conter "scanner" por causa da pasta do projeto).
/// </summary>
internal static class NativeUiFocus
{
    private const int SwRestore = 9;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNotopmost = new(-2);
    private const uint SwpNosize = 0x0001;
    private const uint SwpNomove = 0x0002;
    private const uint SwpShowwindow = 0x0040;
    private const uint AsfwAny = 0xFFFFFFFF;

    private static readonly string[] AllowedProcessNames =
    [
        "naps2.worker",
        "naps2.worker.win32",
        "gedwebscanner",
    ];

    private static readonly string[] BlockedProcessNames =
    [
        "cursor",
        "code",
        "devenv",
        "idea64",
        "chrome",
        "msedge",
        "firefox",
        "explorer",
    ];

    public static IDisposable Attach(ScanOptions options)
    {
        if (!OperatingSystem.IsWindows() || !options.UseNativeUI)
            return Empty.Instance;

        AllowSetForegroundWindow(AsfwAny);

        var cts = new CancellationTokenSource();
        var watch = Task.Run(() => WatchOnce(cts.Token), CancellationToken.None);

        return new Scope(() =>
        {
            cts.Cancel();
            try { watch.Wait(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }
            cts.Dispose();
        });
    }

    private static void WatchOnce(CancellationToken ct)
    {
        var raised = new HashSet<nint>();
        for (var i = 0; i < 50 && !ct.IsCancellationRequested; i++)
        {
            try
            {
                AllowSetForegroundWindow(AsfwAny);
                foreach (var hwnd in FindScannerUiWindows())
                {
                    if (!raised.Add(hwnd))
                        continue;

                    ForceToFront(hwnd);
                    Thread.Sleep(250);
                    if (!ct.IsCancellationRequested && GetForegroundWindow() != hwnd && IsWindowVisible(hwnd))
                        ForceToFront(hwnd);

                    return;
                }
            }
            catch
            {
                // best-effort
            }

            Thread.Sleep(200);
        }
    }

    private static List<nint> FindScannerUiWindows()
    {
        var found = new List<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
                return true;

            GetWindowThreadProcessId(hwnd, out var pid);
            string procName;
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                procName = (proc.ProcessName ?? "").ToLowerInvariant();
            }
            catch
            {
                return true;
            }

            if (BlockedProcessNames.Any(b => procName.Contains(b, StringComparison.Ordinal)))
                return true;

            // Somente processos do agente / worker TWAIN — evita IDE, browser, etc.
            if (!AllowedProcessNames.Any(a => procName.Contains(a, StringComparison.Ordinal)))
                return true;

            // Ignora a janela “vazia” sem título do próprio agente; a UI do driver tem título.
            var title = GetWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title))
                return true;
            if (title.Contains("Ged Web Scanner", StringComparison.OrdinalIgnoreCase))
                return true;

            found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void ForceToFront(nint hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
            return;

        ShowWindow(hwnd, SwRestore);
        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpShowwindow);
        SetWindowPos(hwnd, HwndNotopmost, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpShowwindow);
        BringWindowToTop(hwnd);
        SetForegroundWindow(hwnd);
    }

    private static string GetWindowTitle(nint hwnd)
    {
        var len = GetWindowTextLength(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        _ = GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private sealed class Scope(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    private sealed class Empty : IDisposable
    {
        public static readonly Empty Instance = new();
        public void Dispose() { }
    }

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(nint hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);
}
