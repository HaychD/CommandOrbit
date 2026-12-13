using System.Runtime.InteropServices;
using System.Windows;
using CommandOrbit.Core;
using CommandOrbit.Sdk;

namespace CommandOrbit.UI;

public partial class LauncherWindow
{
    public async Task RunFeatureAsync(Feature feature)
    {
        if(IsRunning)
        {
            SetStatus($"“{_runningName}” is still running. Press Esc to cancel it.", warn: true);
            return;
        }

        string query = SearchBox.Text;
        HideOutput();
        _runCts = new CancellationTokenSource();
        _runningName = feature.Name;
        _mode = Mode.Running;
        Glyph.Busy = true;
        SetQueryAndRefresh("");
        Placeholder.Text = $"Running {feature.Name}…";
        SetStatus($"Preparing {feature.Name}…");

        _notice = null;
        bool shownOutput = false;

        void OnShown() => shownOutput = true;

        OutputShown += OnShown;

        try
        {
            LoadedFeature loaded;

            try
            {
                var build = await Task.Run(() => FeatureLoader.GetBuild(feature));

                if(!build.Success)
                {
                    var lines = build.Diagnostics.Where(d => d.IsError).Select(d => d.ToString());

                    ShowOutput($"“{feature.Name}” has {build.ErrorCount} compile error(s). Ctrl+E to fix it",
                        string.Join(Environment.NewLine, lines), error: true);

                    SetStatus("Not run: the code isn't valid.", error: true);
                    BringToFront();
                    return;
                }

                loaded = FeatureLoader.Load(build);
            }
            catch(Exception ex)
            {
                AppPaths.Log(ex, $"Build {feature.Name}");
                ShowOutput($"Couldn't build “{feature.Name}”", ex.Message, error: true);
                BringToFront();
                return;
            }

            _store.RecordRun(feature);
            SetStatus($"Running {feature.Name}…");

            var ctx = new OrbitContext(this, query, feature.Folder, _runCts.Token);
            var error = await FeatureRunner.RunAsync(loaded, ctx, feature.Name);

            switch(error)
            {
                case null when _notice is not null:
                    break;
                case null when shownOutput:
                    SetStatus($"{feature.Name} finished.");
                    break;
                case null:
                    SetStatus($"{feature.Name} finished.");
                    HideLauncher();
                    break;
                case OperationCanceledException when _runCts.IsCancellationRequested:
                    SetStatus($"{feature.Name} was cancelled.", warn: true);
                    break;
                default:
                    AppPaths.Log(error, $"Feature {feature.Name}");
                    ShowOutput($"{feature.Name} failed: {error.GetType().Name}", error.Message, error: true);
                    SetStatus("The feature threw an exception (details in error.log).", error: true);
                    BringToFront();
                    break;
            }
        }
        finally
        {
            OutputShown -= OnShown;
            _runCts.Dispose();
            _runCts = null;
            _runningName = null;
            Glyph.Busy = false;

            if(_prompt is not null) CompletePrompt(null);

            _mode = Mode.Search;
            Placeholder.Text = "Search features";
            _store.Reload();
            SetQueryAndRefresh("");
        }
    }

    private async void RequestCancel()
    {
        var cts = _runCts;

        if(cts is null || cts.IsCancellationRequested) return;

        cts.Cancel();
        SetStatus("Cancel requested…");
        await Task.Delay(5000);

        if(_runCts == cts && _prompt is null)
            SetStatus($"{_runningName} is ignoring the cancel. Exit CommandOrbit from the tray to stop it.", warn: true);
    }

    private event Action? OutputShown;

    private string? _notice;

    private TaskCompletionSource<string?> BeginPrompt(Mode mode, string prompt, string? initial, IReadOnlyList<string> options)
    {
        _prompt?.TrySetResult(null);
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _prompt = tcs;
        _mode = mode;
        _options = options;

        PromptLabel.Text = string.IsNullOrEmpty(_runningName) ? prompt : $"{_runningName}  ›  {prompt}";
        PromptLabel.Visibility = Visibility.Visible;
        Placeholder.Text = mode == Mode.Ask ? "Type and press Enter…" : "Filter options…";
        SetQuery(initial ?? "");
        SearchBox.SelectAll();
        RefreshResults();
        SetStatus(mode == Mode.Ask ? "Waiting for input…" : "Pick an option…");
        BringToFront();
        return tcs;
    }

    private void CompletePrompt(string? value)
    {
        var tcs = _prompt;
        _prompt = null;
        _options = [];
        _mode = IsRunning ? Mode.Running : Mode.Search;
        PromptLabel.Visibility = Visibility.Collapsed;
        Placeholder.Text = IsRunning ? $"Running {_runningName}…" : "Search features";
        SetQueryAndRefresh("");

        if(IsRunning) SetStatus($"Running {_runningName}…");

        tcs?.TrySetResult(value);
    }

    private string? WaitForPrompt(Func<TaskCompletionSource<string?>> begin, CancellationToken ct)
    {
        var tcs = Dispatcher.Invoke(begin);

        using(ct.Register(() => Dispatcher.BeginInvoke(() =>
               {
                   if(_prompt == tcs) CompletePrompt(null);
               })))
        {
            return tcs.Task.GetAwaiter().GetResult();
        }
    }

    string? IOrbitHost.Ask(string prompt, string? defaultValue, CancellationToken ct) =>
        WaitForPrompt(() => BeginPrompt(Mode.Ask, prompt, defaultValue, []), ct);

    string? IOrbitHost.Choose(string prompt, IReadOnlyList<string> options, CancellationToken ct) =>
        options.Count == 0 ? null : WaitForPrompt(() => BeginPrompt(Mode.Choose, prompt, null, options), ct);

    void IOrbitHost.Show(string text, string? title) => Dispatcher.Invoke(() =>
    {
        ShowOutput(title ?? _runningName ?? "Result", text);
        OutputShown?.Invoke();
        BringToFront();
    });

    void IOrbitHost.Notify(string message) => Dispatcher.Invoke(() =>
    {
        _notice = message;
        SetStatus(message, notice: true);

        if(!IsVisible) App.Instance.Balloon(message);
    });

    string IOrbitHost.GetClipboard() => Dispatcher.Invoke(() =>
    {
        for(int i = 0; i < 5; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch(COMException) { Thread.Sleep(30); }
        }

        return "";
    });

    void IOrbitHost.SetClipboard(string text) => Dispatcher.Invoke(() => TrySetClipboard(text));

    bool IOrbitHost.ShowImage(byte[] image, string? title)
    {
        if(ImageData.TryDecode(image) is not { } decoded) return false;

        Dispatcher.Invoke(() =>
        {
            string name = title ?? _runningName ?? "Image";
            ShowImageOutput(decoded, $"{name} · {decoded.Width} × {decoded.Height} {decoded.Format}");
            OutputShown?.Invoke();
            BringToFront();
        });

        return true;
    }

    bool IOrbitHost.SetClipboardImage(byte[] image) =>
        ImageData.TryCreateClipboardData(image) is { } data && Dispatcher.Invoke(() => TrySetClipboard(data));

    private static bool TrySetClipboard(object data)
    {
        for(int i = 0; i < 5; i++)
        {
            try
            {
                Clipboard.SetDataObject(data ?? "", copy: true);
                return true;
            }
            catch(COMException) { Thread.Sleep(30); }
        }

        return false;
    }
}
