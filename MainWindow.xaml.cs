// SPDX-License-Identifier: Apache-2.0

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DescendingFolderSizer.Models;
using DescendingFolderSizer.Services;
using Microsoft.Win32;

namespace DescendingFolderSizer;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<FolderEntry> _folders = [];
    private readonly FolderScanner _scanner = new();
    private readonly DispatcherTimer _uiRefreshTimer;
    private readonly Stopwatch _stopwatch = new();
    private readonly Storyboard _spinnerStoryboard;

    private FolderScanProgress? _currentProgress;
    private CancellationTokenSource? _cts;

    private enum ScanVisualState
    {
        Ready,
        Scanning,
        Completed,
        Cancelled,
        Error
    }

    public MainWindow()
    {
        InitializeComponent();

        FoldersDataGrid.ItemsSource = _folders;

        _uiRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _uiRefreshTimer.Tick += UiRefreshTimer_Tick;

        var spinAnimation = new DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = TimeSpan.FromSeconds(1),
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(spinAnimation, SpinnerRotate);
        Storyboard.SetTargetProperty(spinAnimation, new PropertyPath(RotateTransform.AngleProperty));

        var bannerSpinAnimation = new DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = TimeSpan.FromSeconds(0.95),
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(bannerSpinAnimation, BannerSpinnerRotate);
        Storyboard.SetTargetProperty(bannerSpinAnimation, new PropertyPath(RotateTransform.AngleProperty));

        _spinnerStoryboard = new Storyboard();
        _spinnerStoryboard.Children.Add(spinAnimation);
        _spinnerStoryboard.Children.Add(bannerSpinAnimation);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select a folder to scan",
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(FolderPathTextBox.Text) && Directory.Exists(FolderPathTextBox.Text))
        {
            dialog.InitialDirectory = FolderPathTextBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            FolderPathTextBox.Text = dialog.FolderName;
        }
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        string targetPath = FolderPathTextBox.Text.Trim();
        if (string.IsNullOrEmpty(targetPath))
        {
            MessageBox.Show(this, "Please select or enter a folder path first.", "No Folder Selected",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!Directory.Exists(targetPath))
        {
            MessageBox.Show(this, $"The folder does not exist:\n{targetPath}", "Folder Not Found",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        await StartScanAsync(targetPath);
    }

    private async Task StartScanAsync(string rootPath)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        _folders.Clear();
        ClearGridSort();

        var progress = new FolderScanProgress();
        _currentProgress = progress;

        SetVisualState(ScanVisualState.Scanning);
        _stopwatch.Restart();
        _uiRefreshTimer.Start();

        try
        {
            await _scanner.ScanAsync(rootPath, progress, _cts.Token);
            FlushProgress(progress, drainAll: true);
            RefreshAllSizeRatios(progress.TotalSizeBytes);

            if (AutoSortCheckBox.IsChecked == true)
            {
                SortBySizeDescending();
            }

            SetVisualState(ScanVisualState.Completed);
            StatusTextBlock.Text = $"Completed: {progress.TotalFoldersDiscovered:N0} folders scanned in {_stopwatch.Elapsed.TotalSeconds:F1}s.";
        }
        catch (OperationCanceledException)
        {
            FlushProgress(progress, drainAll: true);
            RefreshAllSizeRatios(progress.TotalSizeBytes);
            SetVisualState(ScanVisualState.Cancelled);
            StatusTextBlock.Text = $"Cancelled after scanning {progress.TotalFoldersDiscovered:N0} folders ({_stopwatch.Elapsed.TotalSeconds:F1}s).";
        }
        catch (Exception ex)
        {
            FlushProgress(progress, drainAll: true);
            RefreshAllSizeRatios(progress.TotalSizeBytes);
            SetVisualState(ScanVisualState.Error);
            MessageBox.Show(this, $"Error scanning folder:\n{ex.Message}", "Scan Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = "Scan failed.";
        }
        finally
        {
            _stopwatch.Stop();
            _uiRefreshTimer.Stop();
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        CancelButton.IsEnabled = false;
        StatusTextBlock.Text = "Cancelling scan...";
    }

    private void UiRefreshTimer_Tick(object? sender, EventArgs e)
    {
        if (_currentProgress is not null)
        {
            FlushProgress(_currentProgress);
        }
    }

    private void FlushProgress(FolderScanProgress progress, bool drainAll = false)
    {
        long rootTotalBytes = progress.TotalSizeBytes;

        int added = 0;
        while ((drainAll || added < 500) && progress.DiscoveredFolders.TryDequeue(out FolderEntry? entry))
        {
            entry.UpdateSizeRatio(rootTotalBytes);
            _folders.Add(entry);
            added++;
        }

        // Deduplicate dirty ancestor notifications per tick
        var dirtySet = new HashSet<FolderEntry>();
        while (progress.DirtyFolders.TryDequeue(out FolderEntry? dirty))
        {
            dirtySet.Add(dirty);
        }

        foreach (FolderEntry dirty in dirtySet)
        {
            dirty.NotifyStatsChanged();
            dirty.UpdateSizeRatio(rootTotalBytes);
        }

        FoldersCountText.Text = progress.TotalFoldersDiscovered.ToString("N0");
        FilesCountText.Text = progress.TotalFilesCounted.ToString("N0");
        TotalSizeText.Text = FolderEntry.FormatBytes(rootTotalBytes);
        ElapsedText.Text = $"{_stopwatch.Elapsed.TotalSeconds:F1}s ({progress.AccessDeniedCount:N0} skipped)";

        if (!string.IsNullOrEmpty(progress.CurrentFolder) && _cts is { IsCancellationRequested: false } && _stopwatch.IsRunning)
        {
            StatusTextBlock.Text = $"Scanning: {progress.CurrentFolder}";
        }
    }

    private void RefreshAllSizeRatios(long rootTotalBytes)
    {
        foreach (FolderEntry entry in _folders)
        {
            entry.UpdateSizeRatio(rootTotalBytes);
        }
    }

    private void SetVisualState(ScanVisualState state)
    {
        bool isScanning = state == ScanVisualState.Scanning;

        ScanButton.IsEnabled = !isScanning;
        BrowseButton.IsEnabled = !isScanning;
        FolderPathTextBox.IsReadOnly = isScanning;
        CancelButton.IsEnabled = isScanning;

        IdleDot.Visibility = state is ScanVisualState.Ready or ScanVisualState.Cancelled or ScanVisualState.Error
            ? Visibility.Visible
            : Visibility.Collapsed;
        SpinnerRing.Visibility = isScanning ? Visibility.Visible : Visibility.Collapsed;
        DoneBadge.Visibility = state == ScanVisualState.Completed ? Visibility.Visible : Visibility.Collapsed;

        BannerIdleRing.Visibility = IdleDot.Visibility;
        BannerIdleDot.Visibility = IdleDot.Visibility;
        BannerSpinnerRing.Visibility = SpinnerRing.Visibility;
        BannerDoneBadge.Visibility = DoneBadge.Visibility;

        if (isScanning)
        {
            _spinnerStoryboard.Begin(this, true);
            ScanProgressBar.IsIndeterminate = true;
            HeaderStateText.Text = "Scanning...";
            HeaderStateText.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
            ProgressTitleText.Text = "Scanning Folders...";
            ProgressTitleText.Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
            ProgressBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
        }
        else
        {
            _spinnerStoryboard.Stop(this);
            ScanProgressBar.IsIndeterminate = false;
            ScanProgressBar.Value = state == ScanVisualState.Completed ? 100 : 0;

            HeaderStateText.Text = state switch
            {
                ScanVisualState.Completed => "Completed",
                ScanVisualState.Cancelled => "Cancelled",
                ScanVisualState.Error => "Error",
                _ => "Ready"
            };

            ProgressTitleText.Text = state switch
            {
                ScanVisualState.Completed => "Scan Complete",
                ScanVisualState.Cancelled => "Scan Cancelled",
                ScanVisualState.Error => "Scan Error",
                _ => "Ready to scan"
            };

            var stateBrush = state switch
            {
                ScanVisualState.Completed => new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)),
                ScanVisualState.Error => new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)),
                _ => new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1))
            };

            HeaderStateText.Foreground = stateBrush;
            ProgressTitleText.Foreground = state == ScanVisualState.Ready
                ? new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC))
                : stateBrush;
            ProgressBanner.BorderBrush = state == ScanVisualState.Completed
                ? new SolidColorBrush(Color.FromRgb(0x10, 0xB9, 0x81))
                : new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
        }
    }

    private void SortNowButton_Click(object sender, RoutedEventArgs e)
    {
        SortBySizeDescending();
    }

    private void SortBySizeDescending()
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(FoldersDataGrid.ItemsSource);
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription(nameof(FolderEntry.TotalSizeBytes), ListSortDirection.Descending));

        foreach (var col in FoldersDataGrid.Columns)
        {
            col.SortDirection = col.SortMemberPath == nameof(FolderEntry.TotalSizeBytes)
                ? ListSortDirection.Descending
                : null;
        }
    }

    private void ClearGridSort()
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(FoldersDataGrid.ItemsSource);
        view.SortDescriptions.Clear();
        foreach (var col in FoldersDataGrid.Columns)
        {
            col.SortDirection = null;
        }
    }

    private void FoldersDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelectedFolderInExplorer();
    }

    private void OpenInExplorer_Click(object sender, RoutedEventArgs e)
    {
        OpenSelectedFolderInExplorer();
    }

    private void CopyFullPath_Click(object sender, RoutedEventArgs e)
    {
        if (FoldersDataGrid.SelectedItem is FolderEntry entry)
        {
            Clipboard.SetText(entry.FullPath);
        }
    }

    private void OpenSelectedFolderInExplorer()
    {
        if (FoldersDataGrid.SelectedItem is FolderEntry entry && Directory.Exists(entry.FullPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{entry.FullPath}\"",
                UseShellExecute = true
            });
        }
    }
}
