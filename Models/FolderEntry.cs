// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DescendingFolderSizer.Models;

public sealed class FolderEntry : INotifyPropertyChanged
{
    private long _totalFileCount;
    private long _totalSizeBytes;
    private long _directFileCount;
    private long _directSizeBytes;
    private int _subfolderCount;
    private bool _accessDenied;
    private double _sizeRatio;

    public required string FullPath { get; init; }
    public required string RelativePath { get; init; }
    public required string Name { get; init; }
    public required int Depth { get; init; }
    public FolderEntry? Parent { get; init; }

    public long DirectFileCount
    {
        get => Interlocked.Read(ref _directFileCount);
        set => Interlocked.Exchange(ref _directFileCount, value);
    }

    public long DirectSizeBytes
    {
        get => Interlocked.Read(ref _directSizeBytes);
        set => Interlocked.Exchange(ref _directSizeBytes, value);
    }

    public long TotalFileCount => Interlocked.Read(ref _totalFileCount);

    public long TotalSizeBytes => Interlocked.Read(ref _totalSizeBytes);

    public int SubfolderCount
    {
        get => Volatile.Read(ref _subfolderCount);
        set => Volatile.Write(ref _subfolderCount, value);
    }

    public bool AccessDenied
    {
        get => _accessDenied;
        set => _accessDenied = value;
    }

    public string FormattedTotalSize => FormatBytes(TotalSizeBytes);
    public string FormattedDirectSize => FormatBytes(DirectSizeBytes);

    public double SizeRatio
    {
        get => _sizeRatio;
        private set
        {
            if (Math.Abs(_sizeRatio - value) > 0.0001)
            {
                _sizeRatio = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FormattedPercentage));
            }
        }
    }

    public string FormattedPercentage => $"{_sizeRatio * 100.0:F1}%";

    public void UpdateSizeRatio(long rootTotalBytes)
    {
        SizeRatio = rootTotalBytes > 0
            ? Math.Clamp((double)TotalSizeBytes / rootTotalBytes, 0.0, 1.0)
            : 0.0;
    }

    public void AddTotals(long fileCountDelta, long sizeBytesDelta)
    {
        if (fileCountDelta != 0)
        {
            Interlocked.Add(ref _totalFileCount, fileCountDelta);
        }

        if (sizeBytesDelta != 0)
        {
            Interlocked.Add(ref _totalSizeBytes, sizeBytesDelta);
        }
    }

    public void NotifyStatsChanged()
    {
        OnPropertyChanged(nameof(DirectFileCount));
        OnPropertyChanged(nameof(DirectSizeBytes));
        OnPropertyChanged(nameof(FormattedDirectSize));
        OnPropertyChanged(nameof(TotalFileCount));
        OnPropertyChanged(nameof(TotalSizeBytes));
        OnPropertyChanged(nameof(FormattedTotalSize));
        OnPropertyChanged(nameof(SubfolderCount));
        OnPropertyChanged(nameof(AccessDenied));
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "0 B";
        string[] suffixes = ["B", "KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        int suffixIndex = 0;

        while (value >= 1024.0 && suffixIndex < suffixes.Length - 1)
        {
            value /= 1024.0;
            suffixIndex++;
        }

        return suffixIndex == 0
            ? $"{bytes:N0} B"
            : $"{value:N2} {suffixes[suffixIndex]}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
