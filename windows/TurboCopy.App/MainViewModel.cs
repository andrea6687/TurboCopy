using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using TurboCopy.Core;

namespace TurboCopy.App;

public enum CopyPreset
{
    WifiMax,
    WifiBalanced,
    Gigabit,
    Custom
}

public sealed class PresetOption
{
    public PresetOption(CopyPreset value, string label)
    {
        Value = value;
        Label = label;
    }

    public CopyPreset Value { get; }
    public string Label { get; }
}

public sealed class MainViewModel : ObservableObject
{
    private static readonly SolidColorBrush Blue = Freeze(0x0A, 0x64, 0xC8);
    private static readonly SolidColorBrush BlueBg = Freeze(0xE5, 0xF0, 0xFB);
    private static readonly SolidColorBrush Gray = Freeze(0x66, 0x66, 0x66);
    private static readonly SolidColorBrush GrayBg = Freeze(0xE8, 0xE8, 0xEC);
    private static readonly SolidColorBrush Orange = Freeze(0xA1, 0x5C, 0x00);
    private static readonly SolidColorBrush OrangeBg = Freeze(0xFF, 0xF1, 0xDE);
    private static readonly SolidColorBrush Green = Freeze(0x1B, 0x7F, 0x3A);
    private static readonly SolidColorBrush GreenBg = Freeze(0xE5, 0xF6, 0xEA);
    private static readonly SolidColorBrush Muted = Freeze(0x88, 0x88, 0x88);
    private static readonly SolidColorBrush Ink = Freeze(0x1A, 0x1A, 0x1A);

    private readonly List<double> _speed = new();
    private CopyEngine _engine = new();
    private CopyErrorItem[] _errors = [];
    private bool _applyingPreset;
    private string _sourcePath = "";
    private string _destinationPath = "";
    private CopyPreset _preset = CopyPreset.WifiMax;
    private double _workers = 16;
    private double _bufferMb = 8;
    private bool _resume = true;
    private bool _includeJunk;
    private bool _excludeSparsebundle = true;
    private bool _dryRun;
    private bool _verify = true;
    private bool _isRunning;
    private string? _alert;
    private CopyProgressSnapshot? _snapshot;

    public MainViewModel()
    {
        PresetOptions =
        [
            new(CopyPreset.WifiMax, Strings.PresetWifiMax),
            new(CopyPreset.WifiBalanced, Strings.PresetWifiBalanced),
            new(CopyPreset.Gigabit, Strings.PresetGigabit),
            new(CopyPreset.Custom, Strings.PresetCustom)
        ];
        StartCommand = new RelayCommand(_ => Start(), _ => CanStart);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsRunning);
        RefreshCommand = new RelayCommand(_ => RefreshVolumes(), _ => IsIdle);
        PickSourceVolumeCommand = new RelayCommand(p => SetVolume(p, source: true), _ => IsIdle);
        PickDestinationVolumeCommand = new RelayCommand(p => SetVolume(p, source: false), _ => IsIdle);

        var last = SettingsStore.LoadLastSource();
        if (!string.IsNullOrWhiteSpace(last) && Directory.Exists(last))
            SourcePath = last;
        Apply(null);
        RefreshVolumes();
    }

    public IReadOnlyList<PresetOption> PresetOptions { get; }
    public RelayCommand StartCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand PickSourceVolumeCommand { get; }
    public RelayCommand PickDestinationVolumeCommand { get; }

    public string SourcePath
    {
        get => _sourcePath;
        set
        {
            if (_sourcePath == value)
                return;
            _sourcePath = value ?? "";
            Raise(nameof(SourcePath));
            Raise(nameof(SourceDisplay));
            Raise(nameof(SourceDisplayBrush));
            Raise(nameof(CanStart));
            StartCommand.RaiseCanExecuteChanged();
        }
    }

    public string DestinationPath
    {
        get => _destinationPath;
        set
        {
            if (_destinationPath == value)
                return;
            _destinationPath = value ?? "";
            Raise(nameof(DestinationPath));
            Raise(nameof(DestinationDisplay));
            Raise(nameof(DestinationDisplayBrush));
            Raise(nameof(CanStart));
            StartCommand.RaiseCanExecuteChanged();
        }
    }

    public string SourceDisplay => string.IsNullOrEmpty(_sourcePath) ? Strings.DropHint : _sourcePath;
    public string DestinationDisplay => string.IsNullOrEmpty(_destinationPath) ? Strings.DropHint : _destinationPath;
    public Brush SourceDisplayBrush => string.IsNullOrEmpty(_sourcePath) ? Muted : Ink;
    public Brush DestinationDisplayBrush => string.IsNullOrEmpty(_destinationPath) ? Muted : Ink;

    public PresetOption SelectedPreset
    {
        get => PresetOptions.First(p => p.Value == _preset);
        set
        {
            if (value == null || value.Value == _preset)
                return;
            Preset = value.Value;
        }
    }

    public CopyPreset Preset
    {
        get => _preset;
        private set
        {
            if (_preset == value)
                return;
            _preset = value;
            Raise(nameof(Preset));
            Raise(nameof(SelectedPreset));
            if (_applyingPreset)
                return;
            _applyingPreset = true;
            switch (value)
            {
                case CopyPreset.WifiMax:
                    Workers = 16;
                    BufferMB = 8;
                    break;
                case CopyPreset.WifiBalanced:
                    Workers = 12;
                    BufferMB = 8;
                    break;
                case CopyPreset.Gigabit:
                    Workers = 8;
                    BufferMB = 16;
                    break;
            }
            _applyingPreset = false;
        }
    }

    public double Workers
    {
        get => _workers;
        set
        {
            var v = Math.Clamp(value, 2, 32);
            if (Math.Abs(_workers - v) < 0.001)
                return;
            _workers = v;
            Raise(nameof(Workers));
            Raise(nameof(WorkersText));
            if (!_applyingPreset && _preset != CopyPreset.Custom)
            {
                _applyingPreset = true;
                Preset = CopyPreset.Custom;
                _applyingPreset = false;
            }
        }
    }

    public double BufferMB
    {
        get => _bufferMb;
        set
        {
            var v = Math.Clamp(value, 1, 32);
            if (Math.Abs(_bufferMb - v) < 0.001)
                return;
            _bufferMb = v;
            Raise(nameof(BufferMB));
            Raise(nameof(BufferText));
            if (!_applyingPreset && _preset != CopyPreset.Custom)
            {
                _applyingPreset = true;
                Preset = CopyPreset.Custom;
                _applyingPreset = false;
            }
        }
    }

    public string WorkersText => string.Format(CultureInfo.CurrentCulture, Strings.ParallelStreamsValue, (int)Math.Round(_workers));
    public string BufferText => string.Format(CultureInfo.CurrentCulture, Strings.BufferValue, (int)Math.Round(_bufferMb));

    public bool Resume { get => _resume; set => Set(ref _resume, value); }
    public bool IncludeJunk { get => _includeJunk; set => Set(ref _includeJunk, value); }
    public bool ExcludeSparsebundle { get => _excludeSparsebundle; set => Set(ref _excludeSparsebundle, value); }
    public bool DryRun { get => _dryRun; set => Set(ref _dryRun, value); }
    public bool Verify { get => _verify; set => Set(ref _verify, value); }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value))
                return;
            Raise(nameof(IsIdle));
            Raise(nameof(CanStart));
            UpdateStatus();
            StartCommand.RaiseCanExecuteChanged();
            StopCommand.RaiseCanExecuteChanged();
            RefreshCommand.RaiseCanExecuteChanged();
            PickSourceVolumeCommand.RaiseCanExecuteChanged();
            PickDestinationVolumeCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsIdle => !IsRunning;
    public bool CanStart => !IsRunning && _sourcePath.Length > 0 && _destinationPath.Length > 0;

    public string? AlertMessage
    {
        get => _alert;
        set => Set(ref _alert, value);
    }

    public IReadOnlyList<VolumeItem> Volumes { get; private set; } = [];
    public IReadOnlyList<double> SpeedHistory { get; private set; } = [];
    public IReadOnlyList<string> ActiveFiles { get; private set; } = [];

    public string CurrentSpeedText { get; private set; } = "";
    public string CurrentMbpsText { get; private set; } = "";
    public string AverageSpeedText { get; private set; } = "";
    public string ElapsedText { get; private set; } = "";
    public string CopiedText { get; private set; } = "";
    public string SkippedText { get; private set; } = "";
    public string FilesText { get; private set; } = "";
    public string FilesDetailText { get; private set; } = "";
    public string ExportText { get; private set; } = "";
    public string StatusText { get; private set; } = "";
    public bool HasErrors { get; private set; }
    public bool HasActiveFiles { get; private set; }
    public Brush StatusForeground { get; private set; } = Gray;
    public Brush StatusBackground { get; private set; } = GrayBg;
    public Brush FilesBrush { get; private set; } = Green;

    public void RefreshVolumes()
    {
        Volumes = VolumeQuery.List();
        Raise(nameof(Volumes));
    }

    public void Start()
    {
        if (IsRunning)
            return;
        if (string.IsNullOrWhiteSpace(_sourcePath) || string.IsNullOrWhiteSpace(_destinationPath))
        {
            AlertMessage = Strings.NeedFolders;
            return;
        }

        try
        {
            SettingsStore.SaveLastSource(_sourcePath);
        }
        catch (Exception ex)
        {
            AlertMessage = ex.Message;
            return;
        }

        var config = new CopyConfiguration(
            _sourcePath,
            _destinationPath,
            workers: (int)Math.Round(_workers),
            bufferMB: (int)Math.Round(_bufferMb),
            retries: 3,
            resume: _resume,
            includeJunk: _includeJunk,
            excludeSparsebundle: _excludeSparsebundle,
            dryRun: _dryRun,
            verify: _verify);

        _speed.Clear();
        SpeedHistory = [];
        Raise(nameof(SpeedHistory));
        Apply(null);
        IsRunning = true;

        var engine = new CopyEngine();
        _engine = engine;
        Task.Run(() =>
        {
            try
            {
                engine.Run(config, snap => Ui(() => OnProgress(snap)));
                Ui(() => IsRunning = false);
            }
            catch (Exception ex)
            {
                Ui(() =>
                {
                    IsRunning = false;
                    AlertMessage = ex.Message;
                });
            }
        });
    }

    public void Stop() => _engine.Cancel();

    public string? ErrorLogText()
    {
        if (_errors.Length == 0)
            return null;
        return string.Join('\n', _errors.Select(e =>
            e.Path + "\t" + e.Message.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')));
    }

    private void SetVolume(object? parameter, bool source)
    {
        if (IsRunning || parameter is not string path || !Directory.Exists(path))
            return;
        if (source)
            SourcePath = path;
        else
            DestinationPath = path;
    }

    private void OnProgress(CopyProgressSnapshot snap)
    {
        if (!snap.IsFinished)
        {
            _speed.Add(snap.CurrentBytesPerSecond / 1048576.0);
            if (_speed.Count > 60)
                _speed.RemoveAt(0);
            SpeedHistory = _speed.ToArray();
            Raise(nameof(SpeedHistory));
        }
        Apply(snap);
    }

    private void Apply(CopyProgressSnapshot? snap)
    {
        _snapshot = snap;
        var culture = CultureInfo.CurrentCulture;
        var bps = snap?.CurrentBytesPerSecond ?? 0;
        var avg = snap?.AverageBytesPerSecond ?? 0;
        CurrentSpeedText = string.Format(culture, "{0:0.0} MB/s", bps / 1048576.0);
        CurrentMbpsText = string.Format(culture, "{0:0} Mbps", bps * 8 / 1_000_000.0);
        AverageSpeedText = string.Format(culture, "{0:0.0} MB/s", avg / 1048576.0);
        ElapsedText = FormatDuration(snap?.ElapsedSeconds ?? 0);
        CopiedText = FormatBytes(snap?.BytesCopied ?? 0);
        SkippedText = string.Format(culture, Strings.SkippedValue, FormatBytes(snap?.BytesSkipped ?? 0));
        FilesText = string.Format(culture, Strings.FilesValue, snap?.FilesCopied ?? 0);
        FilesDetailText = string.Format(culture, Strings.FilesDetail, snap?.FilesSkipped ?? 0, snap?.FilesFailed ?? 0);
        FilesBrush = (snap?.FilesFailed ?? 0) > 0 ? Orange : Green;
        _errors = snap?.RecentErrors.ToArray() ?? [];
        HasErrors = _errors.Length > 0;
        ExportText = string.Format(culture, Strings.ExportErrors, _errors.Length);
        ActiveFiles = (snap?.ActiveFiles ?? []).Take(4).Select(f => "• " + f).ToArray();
        HasActiveFiles = ActiveFiles.Count > 0;
        UpdateStatus();
        Raise(nameof(CurrentSpeedText));
        Raise(nameof(CurrentMbpsText));
        Raise(nameof(AverageSpeedText));
        Raise(nameof(ElapsedText));
        Raise(nameof(CopiedText));
        Raise(nameof(SkippedText));
        Raise(nameof(FilesText));
        Raise(nameof(FilesDetailText));
        Raise(nameof(FilesBrush));
        Raise(nameof(HasErrors));
        Raise(nameof(ExportText));
        Raise(nameof(ActiveFiles));
        Raise(nameof(HasActiveFiles));
    }

    private void UpdateStatus()
    {
        if (IsRunning)
            SetStatus(Strings.StatusCopying, Blue, BlueBg);
        else if (_snapshot == null)
            SetStatus(Strings.StatusReady, Gray, GrayBg);
        else if (_snapshot.WasCancelled)
            SetStatus(Strings.StatusStopped, Orange, OrangeBg);
        else if (_snapshot.FilesFailed > 0)
            SetStatus(Strings.StatusErrors, Orange, OrangeBg);
        else
            SetStatus(Strings.StatusDone, Green, GreenBg);
    }

    private void SetStatus(string text, Brush foreground, Brush background)
    {
        StatusText = text;
        StatusForeground = foreground;
        StatusBackground = background;
        Raise(nameof(StatusText));
        Raise(nameof(StatusForeground));
        Raise(nameof(StatusBackground));
    }

    private static void Ui(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
            action();
        else
            dispatcher.InvokeAsync(action);
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1)
        {
            value /= 1024;
            index++;
        }
        var format = index == 0 ? "{0:0} {1}" : "{0:0.#} {1}";
        return string.Format(CultureInfo.CurrentCulture, format, value, units[index]);
    }

    private static string FormatDuration(double seconds)
    {
        var s = Math.Max(0, (int)seconds);
        var h = s / 3600;
        var m = (s % 3600) / 60;
        var r = s % 60;
        return h > 0
            ? string.Format(CultureInfo.CurrentCulture, "{0}h {1:00}m {2:00}s", h, m, r)
            : string.Format(CultureInfo.CurrentCulture, "{0}m {1:00}s", m, r);
    }

    private static SolidColorBrush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public abstract class ObservableObject : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
}
