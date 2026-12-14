using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Win11Md3.Services;

namespace Win11Md3;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private ShellCoordinator? _coordinator;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Fail-safe hooks so the normal Windows taskbar is ALWAYS restored on crash, exit, or logoff
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        SystemEvents.SessionEnding += OnSessionEnding;

        bool allowMulti = e.Args.Any(a => a.Equals("--allow-multi", StringComparison.OrdinalIgnoreCase));
        if (!allowMulti)
        {
            _singleInstanceMutex = new Mutex(true, "Windows11MD3_DesktopCompanion_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "Windows 11 MD3 is already running. Use the System Tray icon or bottom-right overflow chevron (^) to open Settings or Exit.",
                    "Windows 11 MD3",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }
        }

        _coordinator = new ShellCoordinator();
        _coordinator.Start(e.Args);
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        RestoreNativeTaskbarSafe();
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        RestoreNativeTaskbarSafe();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        RestoreNativeTaskbarSafe();
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        RestoreNativeTaskbarSafe();
    }

    private void RestoreNativeTaskbarSafe()
    {
        try
        {
            if (_coordinator?.NativeTaskbar.IsHiddenByUs == true)
            {
                _coordinator.NativeTaskbar.RestoreTaskbar();
            }
        }
        catch
        {
            NativeTaskbarService.RestoreAllTaskbarsStatic();
        }

        try
        {
            if (_coordinator?.WorkArea.IsActive == true)
            {
                _coordinator.WorkArea.RestoreWorkAreas(resizeExistingWindows: false);
            }
            else
            {
                DesktopWorkAreaService.RestoreOriginalWorkAreasStatic();
            }
        }
        catch
        {
            DesktopWorkAreaService.RestoreOriginalWorkAreasStatic();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionEnding -= OnSessionEnding;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        DispatcherUnhandledException -= OnDispatcherUnhandledException;

        _coordinator?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
