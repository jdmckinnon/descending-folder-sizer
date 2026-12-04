// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.IO;
using DescendingFolderSizer.Models;

namespace DescendingFolderSizer.Services;

public sealed class FolderScanProgress
{
    public ConcurrentQueue<FolderEntry> DiscoveredFolders { get; } = new();
    public ConcurrentQueue<FolderEntry> DirtyFolders { get; } = new();
    public string CurrentFolder { get; set; } = string.Empty;
    public long TotalFoldersDiscovered => Interlocked.Read(ref _totalFolders);
    public long TotalFilesCounted => Interlocked.Read(ref _totalFiles);
    public long TotalSizeBytes => Interlocked.Read(ref _totalBytes);
    public long AccessDeniedCount => Interlocked.Read(ref _accessDenied);

    private long _totalFolders;
    private long _totalFiles;
    private long _totalBytes;
    private long _accessDenied;

    public void IncrementFolders() => Interlocked.Increment(ref _totalFolders);
    public void AddFilesAndBytes(long files, long bytes)
    {
        if (files != 0) Interlocked.Add(ref _totalFiles, files);
        if (bytes != 0) Interlocked.Add(ref _totalBytes, bytes);
    }
    public void IncrementAccessDenied() => Interlocked.Increment(ref _accessDenied);
}

public sealed class FolderScanner
{
    private static readonly EnumerationOptions FileEnumOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    private static readonly EnumerationOptions DirEnumOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    /// <summary>
    /// Performs a descending (top-down) traversal of folders starting at <paramref name="rootPath"/>.
    /// Does not emit individual files; instead, locates each folder, counts its files,
    /// calculates the drive space consumed by the folder and its contents, and streams
    /// updates via <paramref name="progress"/>.
    /// </summary>
    public Task ScanAsync(
        string rootPath,
        FolderScanProgress progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            var rootInfo = new DirectoryInfo(rootPath);
            if (!rootInfo.Exists)
            {
                throw new DirectoryNotFoundException($"Directory not found: {rootPath}");
            }

            string normalizedRoot = rootInfo.FullName.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalizedRoot.Length == 2 && normalizedRoot[1] == ':')
            {
                normalizedRoot += Path.DirectorySeparatorChar;
            }

            var rootEntry = new FolderEntry
            {
                FullPath = rootInfo.FullName,
                RelativePath = ".",
                Name = rootInfo.Name,
                Depth = 0,
                Parent = null
            };

            // Stack for top-down descending traversal (DFS pre-order)
            var stack = new Stack<(DirectoryInfo Dir, FolderEntry Entry)>();
            stack.Push((rootInfo, rootEntry));

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var (currentDir, entry) = stack.Pop();
                progress.CurrentFolder = currentDir.FullName;

                long directFiles = 0;
                long directBytes = 0;

                try
                {
                    foreach (FileInfo file in currentDir.EnumerateFiles("*", FileEnumOptions))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            directBytes += file.Length;
                            directFiles++;
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or FileNotFoundException or IOException)
                        {
                            // Skip inaccessible or transient files
                        }
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or IOException or System.Security.SecurityException)
                {
                    entry.AccessDenied = true;
                    progress.IncrementAccessDenied();
                }

                entry.DirectFileCount = directFiles;
                entry.DirectSizeBytes = directBytes;

                // Propagate direct files and size up to this folder and all its ancestors
                FolderEntry? ancestor = entry;
                while (ancestor is not null)
                {
                    ancestor.AddTotals(directFiles, directBytes);
                    if (!ReferenceEquals(ancestor, entry))
                    {
                        progress.DirtyFolders.Enqueue(ancestor);
                    }
                    ancestor = ancestor.Parent;
                }

                progress.AddFilesAndBytes(directFiles, directBytes);
                progress.IncrementFolders();
                progress.DiscoveredFolders.Enqueue(entry);

                // Discover subdirectories to descend into
                try
                {
                    var subDirs = new List<DirectoryInfo>();
                    foreach (DirectoryInfo subDir in currentDir.EnumerateDirectories("*", DirEnumOptions))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        subDirs.Add(subDir);
                    }

                    entry.SubfolderCount = subDirs.Count;

                    // Push in reverse order so DFS pops them in natural enumeration order
                    for (int i = subDirs.Count - 1; i >= 0; i--)
                    {
                        DirectoryInfo subDir = subDirs[i];
                        string relPath = Path.GetRelativePath(normalizedRoot, subDir.FullName);

                        var childEntry = new FolderEntry
                        {
                            FullPath = subDir.FullName,
                            RelativePath = relPath,
                            Name = subDir.Name,
                            Depth = entry.Depth + 1,
                            Parent = entry
                        };

                        stack.Push((subDir, childEntry));
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or IOException or System.Security.SecurityException)
                {
                    entry.AccessDenied = true;
                    progress.IncrementAccessDenied();
                }
            }
        }, cancellationToken);
    }
}
