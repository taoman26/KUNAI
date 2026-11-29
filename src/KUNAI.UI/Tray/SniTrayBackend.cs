using System.ComponentModel;
using Avalonia.Threading;
using KUNAI.Core.Abstractions;
using KUNAI.Core.Domain;
using KUNAI.Platform.Linux.Tray;
using KUNAI.UI.ViewModels;

namespace KUNAI.UI.Tray;

/// <summary>
/// Linux の StatusNotifierItem 方式のトレイ(KDE、GNOME の AppIndicator 拡張、Enlightenment など)。
/// メニューは DBusMenu で公開し、トレイ側が表示する(Show KUNAI / Connect(Disconnect)/ Exit)。
/// </summary>
public sealed class SniTrayBackend : ITrayBackend
{
    private const int ShowId = 1;
    private const int ConnectId = 2;
    private const int SeparatorId = 3;
    private const int ExitId = 4;

    private readonly StatusNotifierTray _tray = new();
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<ConnectionState, BgraImage> _images = new();
    private readonly string? _themeDirectory;

    private SniTrayBackend(MainViewModel viewModel, string? themeDirectory)
    {
        _viewModel = viewModel;
        _themeDirectory = themeDirectory;
    }

    public string Name => "StatusNotifierItem";

    /// <summary>トレイへの登録に成功すれば作成して返す。セッションバスやトレイが無ければ null。</summary>
    public static SniTrayBackend? TryCreate(MainViewModel viewModel, ILogService log)
    {
        var backend = new SniTrayBackend(viewModel, TryCreateIconTheme(log));
        backend._tray.Diagnostic += (_, message) => log.Add(message);
        backend._tray.Activated += (_, _) =>
            Dispatcher.UIThread.Post(() => viewModel.ShowWindowCommand.Execute(null));
        backend._tray.MenuItemClicked += (_, id) => Dispatcher.UIThread.Post(() => backend.OnMenuItemClicked(id));

        // 起動処理(UI スレッド)から呼ばれる。登録処理は UI スレッドに戻らないため、ここで待ってもデッドロックしない。
        var start = backend._tray.StartAsync(
            backend.ImageFor(viewModel.State), backend.IconNameFor(viewModel.State), backend._themeDirectory ?? string.Empty, backend.BuildMenu());
        if (!start.Wait(TimeSpan.FromSeconds(3)) || !start.Result)
        {
            backend.Dispose();
            return null;
        }

        viewModel.PropertyChanged += backend.OnViewModelPropertyChanged;
        viewModel.ConnectCommand.CanExecuteChanged += backend.OnConnectCanExecuteChanged;
        return backend;
    }

    public void SetState(ConnectionState state) => _tray.SetIcon(ImageFor(state), IconNameFor(state));

    public void SetToolTip(string text) => _tray.SetToolTip(text);

    public void Dispose()
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.ConnectCommand.CanExecuteChanged -= OnConnectCanExecuteChanged;
        _tray.Dispose();
        if (_themeDirectory is not null)
        {
            try
            {
                Directory.Delete(_themeDirectory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 一時フォルダの後始末に失敗しても、動作には影響しない。
            }
        }
    }

    /// <summary>メニューの項目(Connect のラベルと有効/無効は ViewModel の状態に合わせる)。</summary>
    internal IReadOnlyList<TrayMenuEntry> BuildMenu() => BuildMenu(
        _viewModel.ConnectButtonText, _viewModel.ConnectCommand.CanExecute(null));

    public static IReadOnlyList<TrayMenuEntry> BuildMenu(string connectLabel, bool connectEnabled) => new[]
    {
        new TrayMenuEntry(ShowId, "Show KUNAI"),
        new TrayMenuEntry(ConnectId, connectLabel, connectEnabled),
        TrayMenuEntry.Separator(SeparatorId),
        new TrayMenuEntry(ExitId, "Exit"),
    };

    private void OnMenuItemClicked(int id)
    {
        var command = id switch
        {
            ShowId => _viewModel.ShowWindowCommand,
            ConnectId => _viewModel.ConnectCommand,
            ExitId => _viewModel.ExitCommand,
            _ => null,
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ConnectButtonText) or nameof(MainViewModel.State))
        {
            _tray.SetMenu(BuildMenu());
        }
    }

    private void OnConnectCanExecuteChanged(object? sender, EventArgs e) => _tray.SetMenu(BuildMenu());

    /// <summary>接続状態ごとのアイコン名(テーマのフォルダに置いた PNG のファイル名)。テーマを作れなかったときは空。</summary>
    internal string IconNameFor(ConnectionState state) =>
        _themeDirectory is null ? string.Empty : IconName(state);

    public static string IconName(ConnectionState state) => $"kunai-tray-{state.ToString().ToLowerInvariant()}";

    /// <summary>
    /// アイコン名で探すトレイ(Enlightenment など)のために、ユーザー専用の一時フォルダへアイコンのテーマを書き出す
    /// (<c>&lt;dir&gt;/hicolor/128x128/apps/kunai-tray-*.png</c>)。書き出せなければ null(画素データだけで渡す)。
    /// </summary>
    private static string? TryCreateIconTheme(ILogService log)
    {
        try
        {
            var root = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                root = Path.GetTempPath();
            }

            var directory = Path.Combine(root, $"kunai-tray-{Environment.ProcessId}");
            var apps = Path.Combine(directory, "hicolor", "128x128", "apps");
            Directory.CreateDirectory(apps);
            foreach (var state in Enum.GetValues<ConnectionState>())
            {
                using var source = Avalonia.Platform.AssetLoader.Open(TrayPolicy.IconFor(state));
                using var target = File.Create(Path.Combine(apps, IconName(state) + ".png"));
                source.CopyTo(target);
            }

            return directory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Add($"SNI: could not write tray icons ({ex.Message}); using pixel data only");
            return null;
        }
    }

    private BgraImage ImageFor(ConnectionState state)
    {
        if (!_images.TryGetValue(state, out var image))
        {
            image = X11TrayBackend.Load(TrayPolicy.IconFor(state));
            _images[state] = image;
        }

        return image;
    }
}
