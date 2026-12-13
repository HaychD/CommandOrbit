using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommandOrbit.Core;
using CommandOrbit.UI;
using WF = System.Windows.Forms;

namespace CommandOrbit;

public partial class App : Application
{
    private const string InstanceMutexName = @"Local\CommandOrbit.Instance";
    private const string ShowEventName = @"Local\CommandOrbit.Show";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private GlobalHotkey? _hotkey;
    private HotkeyGesture _gesture;
    private WF.NotifyIcon? _tray;
    private LauncherWindow? _launcher;
    private EditorWindow? _editor;
    private SettingsWindow? _settingsWindow;

    public static App Instance => (App)Current;
    public static AppSettings Settings { get; private set; } = new();
    public FeatureStore Store { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        if(e.Args.Length == 2 && e.Args[0] == "--memtest")
        {
            File.WriteAllText(e.Args[1], SelfTest.MemoryProfile());
            Shutdown();
            return;
        }

        if(e.Args.Length == 2 && e.Args[0] == "--selftest")
        {
            var report = SelfTest.Run();

            try
            {
                var temp = Directory.CreateTempSubdirectory("orbit-selftest").FullName;
                var editor = new EditorWindow(new FeatureStore(temp), null, "Test");
                editor.Show();
                editor.UpdateLayout();
                report += editor.SelfTestJump();
                report += editor.SelfTestIndent();
                report += editor.SelfTestHighlight();
                report += editor.SelfTestTyping();
                report += editor.SelfTestCommit();
                report += editor.SelfTestZoom();
                report += ImageData.SelfTest();
                editor.Close();
                var settings = new SettingsWindow();
                settings.Show();
                settings.UpdateLayout();
                var splash = new SplashWindow(totalSteps: 2);
                splash.Show();
                splash.UpdateLayout();
                splash.Begin("Step one");
                splash.Complete("done");
                splash.Begin("Step two");
                splash.Complete("careful", warning: true);
                splash.Close();
                report += "PASS  Splash screen steps\n";
                var favStore = new FeatureStore(Directory.CreateTempSubdirectory("orbit-fav").FullName);
                favStore.Save(null, "Alpha", "", [], SampleFeatures.NewFeatureTemplate, null, false);
                var beta = favStore.Save(null, "Beta", "", [], SampleFeatures.NewFeatureTemplate, null, false);
                favStore.RecordRun(favStore.FindByName("Alpha")!);
                favStore.SetFavorite(beta, true);
                favStore.Reload();

                bool favOk = favStore.Search("", favoritesOnTop: true)[0].Name == "Beta"
                             && favStore.Search("", favoritesOnTop: false)[0].Name == "Alpha"
                             && favStore.Search("alp", favoritesOnTop: true)[0].Name == "Alpha";

                var con = favStore.Save(null, "Con", "", [], SampleFeatures.NewFeatureTemplate, null, false);
                var lpt = favStore.Save(null, "lpt1.backup", "", [], SampleFeatures.NewFeatureTemplate, null, false);

                bool reservedOk = Path.GetFileName(con.Folder) == "Con_" && Path.GetFileName(lpt.Folder) == "lpt1_.backup"
                                  && FeatureStore.SafeFolderName("Console") == "Console" && File.Exists(con.CodePath);

                Directory.Delete(favStore.Root, true);
                report += $"{(favOk ? "PASS" : "FAIL")}  Favourites ordering\n";
                report += $"{(reservedOk ? "PASS" : "FAIL")}  Reserved Windows names as feature names\n";
                var stars = new Starfield { Width = 400, Height = 300, IsAnimated = true };
                var host = new Window { Content = stars, Width = 420, Height = 340, ShowInTaskbar = false };
                host.Show();
                host.UpdateLayout();
                int withFx = 0;
                var deadline = DateTime.UtcNow.AddSeconds(8);

                while(withFx == 0 && DateTime.UtcNow < deadline)
                {
                    var frame = new DispatcherFrame();
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
                    Dispatcher.PushFrame(frame);
                    Thread.Sleep(20);
                    withFx = System.Windows.Media.VisualTreeHelper.GetChildrenCount(stars);
                }

                host.Hide();
                int hidden = System.Windows.Media.VisualTreeHelper.GetChildrenCount(stars);
                host.Close();
                report += $"{(withFx > 0 && hidden == 0 ? "PASS" : "FAIL")}  Starfield animations: {withFx} effects while visible, {hidden} after hiding\n";
                settings.Close();
                Directory.Delete(temp, true);
                report += "PASS  Editor + settings windows load\n";
            }
            catch(Exception ex)
            {
                report += $"FAIL  windows: {ex}\n";
            }

            if(report.Contains("\nFAIL ", StringComparison.Ordinal) && report.StartsWith("ALL PASSED", StringComparison.Ordinal))
                report = "SOME FAILED" + report["ALL PASSED".Length..];

            File.WriteAllText(e.Args[1], report);
            Shutdown();
            return;
        }

        _instanceMutex = new Mutex(true, InstanceMutexName, out bool isFirst);

        if(!isFirst)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }

            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

        new Thread(() =>
        {
            while(_showEvent.WaitOne()) Dispatcher.BeginInvoke(() => { if(!FocusEditor()) _launcher?.ShowLauncher(); });
        }) { IsBackground = true, Name = "Show listener" }.Start();

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if(args.ExceptionObject is Exception ex) AppPaths.Log(ex, "Unhandled exception on a background thread");
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppPaths.Log(args.Exception, "Unobserved task exception");
            args.SetObserved();
        };

        bool firstRun = AppPaths.Ensure();
        bool settingsExisted = File.Exists(AppPaths.SettingsFile);
        Settings = SettingsStore.Load();

        try { SettingsStore.Save(Settings); }
        catch(Exception ex) { AppPaths.Log(ex, "Save settings at startup"); }

        GpuActive = Settings.GpuRendering;

        // Software rendering uses about 100 MB less than Direct3D for a UI this simple.
        if(!GpuActive)
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        _ = StartAsync(e.Args, firstRun, settingsExisted);
    }

    public static bool GpuActive { get; private set; }

    private async Task StartAsync(string[] args, bool firstRun, bool settingsExisted)
    {
        bool splashOn = Settings.ShowSplash && !args.Contains("--autostart");
        var boot = new BootSteps(splashOn ? new SplashWindow(totalSteps: firstRun ? 7 : 6) : null);

        try
        {
            boot.Show();

            await boot.Begin("Reading settings");
            await boot.Done(settingsExisted ? "settings.json" : "defaults");

            Store = new FeatureStore(AppPaths.Features);

            if(firstRun)
            {
                await boot.Begin("Installing sample features");
                await Task.Run(Store.SeedSamples);
                await boot.Done($"{SampleFeatures.All.Length} added");
            }

            await boot.Begin("Loading features");
            await Task.Run(Store.Reload);
            int count = Store.All.Count;
            int favorites = Store.All.Count(f => f.Manifest.Favorite);
            await boot.Done(favorites > 0 ? $"{count} found, {favorites} favourite" : $"{count} found");

            await boot.Begin("Checking compiled builds");
            var features = Store.All.ToList();
            int ready = await Task.Run(() => FeatureLoader.PruneCache(features));
            int stale = Math.Max(0, count - ready);
            await boot.Done(stale == 0 ? $"{ready} ready" : $"{ready} ready, {stale} compile on first run");

            await boot.Begin("Preparing the launcher");
            var launcher = new LauncherWindow(Store);
            _launcher = launcher;
            await boot.Done();

            await boot.Begin("Registering the shortcut");
            _hotkey = new GlobalHotkey();
            _hotkey.Pressed += OnHotkey;
            string? hotkeyError = RegisterHotkey(Settings.Hotkey);
            await boot.Done(hotkeyError is null ? _gesture.ToString() : "unavailable", warning: hotkeyError is not null);

            await boot.Begin("Starting the tray icon");
            CreateTrayIcon();

            if(Settings.StartWithWindows)
            {
                try { SettingsStore.ApplyStartWithWindows(true); }
                catch(Exception ex) { AppPaths.Log(ex, "Refresh start-with-Windows entry"); }
            }

            await boot.Done();

            await boot.FinishAsync();
            IdleTrim.Schedule();

            if(hotkeyError is not null)
                Balloon(hotkeyError + " Change it in Settings (right-click the tray icon).", warning: true);
            else if(firstRun)
                Balloon($"CommandOrbit is running in the background. Press {_gesture} to open it.");

            if(args.Contains("--new")) OpenEditor(null, null);
            else if(args.Contains("--settings")) OpenSettings();
            else if(firstRun || args.Contains("--show")) launcher.ShowLauncher();
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Startup failed");
            boot.Abort();

            MessageBox.Show($"CommandOrbit couldn't start:\n\n{ex.Message}\n\nDetails are in {AppPaths.LogFile}",
                "CommandOrbit", MessageBoxButton.OK, MessageBoxImage.Error);

            Shutdown();
        }
    }

    public void Restart(string args = "")
    {
        if(Environment.ProcessPath is not { } exe) return;

        _hotkey?.Dispose();
        _hotkey = null;

        if(_tray is not null) _tray.Visible = false;

        try { _instanceMutex?.ReleaseMutex(); } catch(ApplicationException) { }

        _instanceMutex?.Dispose();
        _instanceMutex = null;
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Dispose();

        if(_tray is not null)
        {
            _tray.Visible = false;
            _tray.ContextMenuStrip?.Dispose();
            _tray.Icon?.Dispose();
            _tray.Dispose();
        }

        _showEvent?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private string? RegisterHotkey(string text)
    {
        if(!HotkeyGesture.TryParse(text, out var gesture))
            return $"\"{text}\" isn't a valid shortcut.";

        _gesture = gesture;
        return _hotkey!.Register(gesture) ? null : $"{gesture} is already used by another program.";
    }

    public void SuspendHotkey(bool suspend)
    {
        if(suspend) _hotkey?.Unregister();
        else if(_gesture.Key != System.Windows.Input.Key.None) _hotkey?.Register(_gesture);
    }

    public string? ApplySettings(AppSettings updated)
    {
        var previousGesture = _gesture;
        var error = RegisterHotkey(updated.Hotkey);

        if(error is not null)
        {
            _gesture = previousGesture;
            SuspendHotkey(false);
            return error;
        }

        try
        {
            if(updated.StartWithWindows != Settings.StartWithWindows)
                SettingsStore.ApplyStartWithWindows(updated.StartWithWindows);

            SettingsStore.Save(updated);
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Save settings");
            return $"Couldn't save settings: {ex.Message}";
        }

        Settings = updated;
        _launcher?.ApplySettings();

        foreach(var w in Windows) if(w is EditorWindow editor) editor.ApplySettings();

        if(_tray is not null) _tray.Text = $"CommandOrbit ({_gesture})";

        return null;
    }

    public void ShowLauncher() => _launcher?.ShowLauncher();

    private void OnHotkey()
    {
        if(!FocusEditor()) _launcher?.Toggle();
    }

    private bool FocusEditor()
    {
        if(_editor is null) return false;

        if(_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;

        _editor.Activate();
        return true;
    }

    public void OpenEditor(Feature? feature, string? suggestedName)
    {
        if(_editor is not null)
        {
            _editor.Activate();
            return;
        }

        _editor = new EditorWindow(Store, feature, suggestedName);
        _editor.Closed += (_, _) =>
        {
            _editor = null;
            IdleTrim.Schedule();
        };

        _editor.RunRequested += f =>
        {
            _launcher!.ShowLauncher();
            _ = _launcher.RunFeatureAsync(f);
        };

        _editor.Show();
        _editor.Activate();
    }

    public void OpenSettings()
    {
        _launcher?.HideLauncher();

        if(_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow();
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            IdleTrim.Schedule();
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppPaths.Log(e.Exception, "Unhandled UI exception");
        Balloon($"Something went wrong: {e.Exception.Message} (see error.log)", warning: true);
        e.Handled = true;
    }
}
