using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Keeps one running game per data directory. A second launch wakes the first
/// window through a named event instead of opening the same SQLite/JSON files
/// twice. Test and screenshot runs use their own data directory, so they are
/// independent of the player's normal instance.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private readonly bool _ownsMutex;
    private readonly EventWaitHandle? _activation;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task? _listener;

    public bool IsFirstInstance { get; }

    private SingleInstanceGuard(
        Mutex mutex,
        bool ownsMutex,
        EventWaitHandle? activation,
        bool isFirstInstance,
        Action onActivate)
    {
        _mutex = mutex;
        _ownsMutex = ownsMutex;
        _activation = activation;
        IsFirstInstance = isFirstInstance;

        if (isFirstInstance && activation is not null)
            _listener = Task.Run(() => Listen(activation, onActivate));
    }

    public static SingleInstanceGuard Create(string dataDirectory, Action onActivate)
    {
        string key = DirectoryKey(dataDirectory);
        string mutexName = $@"Local\Yamb.SingleInstance.{key}";
        string eventName = $@"Local\Yamb.Activate.{key}";

        var mutex = new Mutex(initiallyOwned: true, mutexName, out bool createdNew);
        if (createdNew)
        {
            var activation = new EventWaitHandle(false, EventResetMode.AutoReset, eventName, out _);
            return new SingleInstanceGuard(mutex, ownsMutex: true, activation, isFirstInstance: true, onActivate);
        }

        try
        {
            if (EventWaitHandle.TryOpenExisting(eventName, out var existing))
            {
                existing.Set();
                existing.Dispose();
            }
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            // The other instance may be closing; starting a second copy is
            // still less harmful than failing to start at all.
        }

        return new SingleInstanceGuard(mutex, ownsMutex: false, activation: null, isFirstInstance: false, onActivate);
    }

    private void Listen(EventWaitHandle activation, Action onActivate)
    {
        var handles = new WaitHandle[] { activation, _cts.Token.WaitHandle };
        while (true)
        {
            int index;
            try
            {
                index = WaitHandle.WaitAny(handles);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (index != 0) return;

            try
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (System.Windows.Application.Current.MainWindow is not { } window) return;
                    if (window.WindowState == WindowState.Minimized)
                        window.WindowState = WindowState.Normal;
                    window.Show();
                    window.Activate();
                    window.Topmost = true;
                    window.Topmost = false;
                    window.Focus();
                });
            }
            catch (InvalidOperationException)
            {
                return;
            }
        }
    }

    private static string DirectoryKey(string dataDirectory)
    {
        string normalized = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash)[..16];
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _activation?.Set(); } catch (ObjectDisposedException) { }
        try { _listener?.Wait(TimeSpan.FromSeconds(1)); } catch (AggregateException) { }
        _activation?.Dispose();
        _cts.Dispose();

        if (_ownsMutex)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        }

        _mutex.Dispose();
    }
}
