using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommandOrbit.Core;
using CommandOrbit.Sdk;

namespace CommandOrbit.UI;

public partial class LauncherWindow : Window, IOrbitHost
{
    private enum Mode { Search, Ask, Choose, Running }

    private const double ItemHeight = 52;

    private readonly FeatureStore _store;
    private readonly ObservableCollection<LauncherItem> _items = [];

    private Mode _mode = Mode.Search;
    private TaskCompletionSource<string?>? _prompt;
    private IReadOnlyList<string> _options = [];
    private CancellationTokenSource? _runCts;
    private string? _runningName;
    private bool _suppressTextChanged;

    public LauncherWindow(FeatureStore store)
    {
        _store = store;
        InitializeComponent();
        Results.ItemsSource = _items;
        NativeChrome.Apply(this, resizable: false);
        UpdateHints();
    }

    private bool IsRunning => _runCts is not null;

    public void Toggle()
    {
        if(IsVisible && IsActive) HideLauncher();
        else ShowLauncher();
    }

    public void ShowLauncher(string? query = null)
    {
        if(_mode == Mode.Search)
        {
            _store.Reload();
            SetQuery(query ?? "");
            HideOutput();
            RefreshResults();
        }

        BringToFront();
    }

    private void BringToFront()
    {
        ApplySettings();

        if(!IsVisible)
        {
            PositionOnActiveScreen();
            Show();
            PositionOnActiveScreen();
        }

        Activate();
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
    }

    public void HideLauncher()
    {
        if(!IsVisible) return;

        if(_prompt is not null) CompletePrompt(null);

        Hide();
    }

    private double _budget = double.PositiveInfinity;
    private double _outputMax = 240;

    private void PositionOnActiveScreen()
    {
        var monitor = ScreenFit.UnderCursor();
        var room = monitor.WorkDips;
        Width = Math.Min(680, Math.Max(320, room.Width - 32));
        HintText.Visibility = Width < 520 ? Visibility.Collapsed : Visibility.Visible;
        double topFraction = room.Height < 720 ? 0.08 : 0.2;
        _budget = room.Height * (1 - topFraction) - 16;
        FitHeights();

        var area = monitor.WorkPixels;
        ScreenFit.MoveTo(this, area.Left + (area.Width - Width * monitor.Scale) / 2, area.Top + area.Height * topFraction);
    }

    private void FitHeights()
    {
        const double Chrome = 130;
        _outputMax = Math.Clamp((_budget - Chrome) * 0.45, 72, 240);
        OutputText.MaxHeight = _outputMax;
        double output = OutputPanel.Visibility == Visibility.Visible ? _outputMax + 50 : 0;
        double rows = Math.Clamp(App.Settings.MaxVisibleResults, 3, 15) * ItemHeight + 4;
        Results.MaxHeight = Math.Max(ItemHeight * 2 + 4, Math.Min(rows, _budget - Chrome - output));
    }

    public void ApplySettings()
    {
        var s = App.Settings;
        Stars.Visibility = s.ShowStarfield ? Visibility.Visible : Visibility.Collapsed;
        Stars.IsAnimated = s.ExtraAnimations;
        FitHeights();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if(App.Settings.HideOnFocusLoss) HideLauncher();
    }

    private void SetQuery(string text)
    {
        _suppressTextChanged = true;
        SearchBox.Text = text;
        SearchBox.CaretIndex = text.Length;
        _suppressTextChanged = false;
        UpdatePlaceholder();
    }

    private void UpdatePlaceholder() =>
        Placeholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdatePlaceholder();

        if(_suppressTextChanged) return;

        if(_mode == Mode.Search) HideOutput();

        RefreshResults();
    }

    private void RefreshResults(Feature? keep = null)
    {
        foreach(var item in _items) item.PendingDelete = false;

        _items.Clear();
        string query = SearchBox.Text.Trim();

        switch(_mode)
        {
            case Mode.Search:
                foreach(var f in _store.Search(query, App.Settings.FavoritesOnTop)) _items.Add(LauncherItem.ForFeature(f));

                if(_items.Count == 0) _items.Add(LauncherItem.ForCreate(query));

                break;

            case Mode.Choose:
                for(int i = 0; i < _options.Count; i++)
                {
                    if(query.Length == 0 || _options[i].Contains(query, StringComparison.OrdinalIgnoreCase))
                        _items.Add(LauncherItem.ForOption(_options[i], i));
                }

                break;
        }

        bool show = _items.Count > 0;
        Results.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Divider.Visibility = show || OutputPanel.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;

        if(show)
        {
            int index = keep is null ? 0 : Math.Max(0, IndexOfFeature(keep.Folder));
            Results.SelectedIndex = index;
            Results.ScrollIntoView(_items[index]);
        }

        UpdateHints();
    }

    private int IndexOfFeature(string folder)
    {
        for(int i = 0; i < _items.Count; i++)
            if(string.Equals(_items[i].Feature?.Folder, folder, StringComparison.OrdinalIgnoreCase)) return i;

        return -1;
    }

    private void UpdateHints()
    {
        HintText.Text = _mode switch
        {
            Mode.Ask => "Enter submit    Esc cancel",
            Mode.Choose => "Enter choose    Esc cancel",
            Mode.Running => "Esc cancel",
            _ => "Enter run    Ctrl+E edit    Ctrl+D star    Ctrl+N new",
        };
    }

    private void MoveSelection(int delta)
    {
        if(_items.Count == 0) return;

        int i = Math.Clamp(Results.SelectedIndex + delta, 0, _items.Count - 1);
        Results.SelectedIndex = i;
        Results.ScrollIntoView(_items[i]);
    }

    private LauncherItem? Selected => Results.SelectedItem as LauncherItem;

    private void Results_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach(var item in _items) item.PendingDelete = false;
    }

    private void Results_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if(ItemsControl.ContainerFromElement(Results, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: LauncherItem item })
        {
            Results.SelectedItem = item;
            ActivateItem(item);
        }
    }

    private void ActivateItem(LauncherItem? item)
    {
        switch(_mode)
        {
            case Mode.Ask:
                CompletePrompt(SearchBox.Text);
                break;
            case Mode.Choose:
                if(item?.Option is not null) CompletePrompt(item.Option);

                break;
            case Mode.Search when item is not null:
                if(item.Kind == ItemKind.Create) OpenEditor(null, item.CreateName);
                else if(item.Feature is not null) _ = RunFeatureAsync(item.Feature);

                break;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);

        switch(key)
        {
            case Key.Escape:
                if(_mode is Mode.Ask or Mode.Choose) CompletePrompt(null);
                else if(_mode == Mode.Running) { _runCts?.Cancel(); SetStatus("Cancel requested…"); }
                else if(OutputPanel.Visibility == Visibility.Visible) HideOutput();
                else if(SearchBox.Text.Length > 0) SetQueryAndRefresh("");
                else HideLauncher();

                break;

            case Key.Down: MoveSelection(+1); break;
            case Key.Up: MoveSelection(-1); break;
            case Key.PageDown: MoveSelection(+5); break;
            case Key.PageUp: MoveSelection(-5); break;
            case Key.Enter: ActivateItem(Selected); break;

            case Key.N when ctrl && _mode == Mode.Search: OpenEditor(null, SearchBox.Text.Trim()); break;
            case Key.E when ctrl && _mode == Mode.Search: EditSelected(); break;
            case Key.D when ctrl && _mode == Mode.Search: ToggleFavorite(Selected); break;
            case Key.Delete when ctrl && _mode == Mode.Search: DeleteFeature(Selected); break;
            case Key.OemComma when ctrl: App.Instance.OpenSettings(); break;

            case >= Key.D1 and <= Key.D9 when mods == ModifierKeys.Alt && _mode == Mode.Choose:
                int index = key - Key.D1;

                if(index < _options.Count) CompletePrompt(_options[index]);

                break;

            default:
                return;
        }

        e.Handled = true;
    }

    private void SetQueryAndRefresh(string text)
    {
        SetQuery(text);
        RefreshResults();
    }

    private void New_Click(object sender, RoutedEventArgs e) => OpenEditor(null, SearchBox.Text.Trim());

    private void Settings_Click(object sender, RoutedEventArgs e) => App.Instance.OpenSettings();

    private void EditItem_Click(object sender, RoutedEventArgs e)
    {
        if(sender is FrameworkElement { DataContext: LauncherItem { Feature: { } f } }) OpenEditor(f, null);
    }

    private void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if(sender is FrameworkElement { DataContext: LauncherItem item })
        {
            Results.SelectedItem = item;
            DeleteFeature(item);
        }
    }

    private void FavoriteItem_Click(object sender, RoutedEventArgs e)
    {
        if(sender is FrameworkElement { DataContext: LauncherItem item }) ToggleFavorite(item);

        SearchBox.Focus();
    }

    private void ToggleFavorite(LauncherItem? item)
    {
        if(item?.Feature is not { } feature) return;

        bool favorite = !feature.Manifest.Favorite;

        try
        {
            _store.SetFavorite(feature, favorite);
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Set favourite");
            feature.Manifest.Favorite = !favorite;
            SetStatus($"Couldn't save the favourite: {ex.Message}", error: true);
            return;
        }

        SetStatus(favorite ? $"Starred “{feature.Name}”." : $"Removed “{feature.Name}” from favourites.");
        RefreshResults(keep: feature);
    }

    private void EditSelected()
    {
        if(Selected?.Feature is { } f) OpenEditor(f, null);
    }

    private void OpenEditor(Feature? feature, string? name)
    {
        HideLauncher();
        App.Instance.OpenEditor(feature, name);
    }

    private void DeleteFeature(LauncherItem? item)
    {
        if(item?.Feature is not { } feature) return;

        if(!item.PendingDelete)
        {
            item.PendingDelete = true;
            SetStatus($"Delete “{feature.Name}”? Press delete again to confirm (it goes to the Recycle Bin).", warn: true);
            return;
        }

        try
        {
            _store.Delete(feature);
            SetStatus($"Deleted “{feature.Name}”.");
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Delete feature");
            SetStatus($"Couldn't delete: {ex.Message}", error: true);
        }

        RefreshResults();
    }
}
