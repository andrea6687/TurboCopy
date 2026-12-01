using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace TurboCopy.App;

public partial class MainWindow : Window
{
    private static readonly Brush Highlight = Freeze(0x0A, 0x64, 0xC8);
    private static readonly Brush Quiet = Brushes.Transparent;
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        _vm.PropertyChanged += OnViewModelChanged;
        DataContext = _vm;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _vm.Stop();
        base.OnClosing(e);
    }

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.AlertMessage))
            return;
        var message = _vm.AlertMessage;
        if (string.IsNullOrEmpty(message))
            return;
        _vm.AlertMessage = null;
        MessageBox.Show(this, message, Strings.WarningTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void Guide_Click(object sender, RoutedEventArgs e)
    {
        var guide = new GuideWindow { Owner = this };
        guide.ShowDialog();
    }

    private void BrowseSource_Click(object sender, RoutedEventArgs e) => PickFolder(source: true);

    private void BrowseDest_Click(object sender, RoutedEventArgs e) => PickFolder(source: false);

    private void PickFolder(bool source)
    {
        if (_vm.IsRunning)
            return;
        var dialog = new OpenFolderDialog
        {
            Title = source ? Strings.SelectSource : Strings.SelectDestination,
            Multiselect = false
        };
        var current = source ? _vm.SourcePath : _vm.DestinationPath;
        if (Directory.Exists(current))
            dialog.InitialDirectory = current;
        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            if (source)
                _vm.SourcePath = dialog.FolderName;
            else
                _vm.DestinationPath = dialog.FolderName;
        }
    }

    private void Source_DragOver(object sender, DragEventArgs e) => DragOverCard(SourceBorder, e);

    private void Dest_DragOver(object sender, DragEventArgs e) => DragOverCard(DestBorder, e);

    private void Source_DragLeave(object sender, DragEventArgs e) => DragLeaveCard(SourceBorder, e);

    private void Dest_DragLeave(object sender, DragEventArgs e) => DragLeaveCard(DestBorder, e);

    private void Source_Drop(object sender, DragEventArgs e) => DropFolder(SourceBorder, e, source: true);

    private void Dest_Drop(object sender, DragEventArgs e) => DropFolder(DestBorder, e, source: false);

    private void DragOverCard(System.Windows.Controls.Border border, DragEventArgs e)
    {
        var ok = !_vm.IsRunning && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        border.BorderBrush = ok ? Highlight : Quiet;
    }

    private void DragLeaveCard(System.Windows.Controls.Border border, DragEventArgs e)
    {
        var pos = e.GetPosition(border);
        if (pos.X < 0 || pos.Y < 0 || pos.X > border.ActualWidth || pos.Y > border.ActualHeight)
            border.BorderBrush = Quiet;
    }

    private void DropFolder(System.Windows.Controls.Border border, DragEventArgs e, bool source)
    {
        border.BorderBrush = Quiet;
        e.Handled = true;
        if (_vm.IsRunning || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;
        var folder = paths.FirstOrDefault(Directory.Exists);
        if (folder == null)
            return;
        if (source)
            _vm.SourcePath = folder;
        else
            _vm.DestinationPath = folder;
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var text = _vm.ErrorLogText();
        if (string.IsNullOrEmpty(text))
            return;
        var dialog = new SaveFileDialog
        {
            FileName = "turbocopy_errors.log",
            Filter = Strings.LogFilter,
            DefaultExt = ".log",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            File.WriteAllText(dialog.FileName, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Strings.WarningTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static SolidColorBrush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
