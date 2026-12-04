# Descending Folder Sizer

**Version:** 1.1.0  
**License:** Apache License 2.0

A fast, modern Windows 11 desktop utility that performs a top-down (descending) scan of all folders under a selected directory—without listing individual files—and displays each folder in real time along with its file counts, total space consumed, and share of the selected folder.

---

## Features

- **Folder-Only Descending Search**: Discovers folders top-down from any selected root directory without cluttering results with individual files.
- **Real-Time Aggregation**: Displays each folder as it is located and updates direct files, total files, direct size, and total folder-and-contents size live.
- **Visual Storage Breakdown**: Includes a per-row `SHARE` progress bar and percentage showing how much of the selected folder's space each folder consumes.
- **Prominent Progress Indicators**: Animated circular scan ring and full-width progress bar with live folder path and elapsed time.
- **Fast & Resilient**: Virtualized `DataGrid` for large directory trees, safe handling of access-denied folders, and reparse-point/junction skipping to prevent loops.
- **Quick Navigation**: Sort by any column (or auto-sort by size descending on completion), double-click any row to open it in File Explorer, or right-click to copy its full path.

---

## Downloading and Using the Standalone Executable

### Requirements
- **Windows 11** (x64)
- **.NET 8 Desktop Runtime (x64)** — if not already installed, download it from the official [.NET 8 download page](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) (*".NET Desktop Runtime 8.0.x"*).

### Download & Run
1. Go to the **Releases** page of this GitHub repository.
2. Download `DescendingFolderSizer.exe` from the latest release (`v1.1.0`).
3. Save `DescendingFolderSizer.exe` to any folder on your PC (no installer or companion `.dll` files required).
4. Double-click `DescendingFolderSizer.exe` to launch the application.

### How to Use
1. Click **Browse...** (or paste a path into **Root Folder**) to choose the directory you want to analyze.
2. Click **Scan** to begin the descending folder search.
3. Watch folders appear live with their **Share**, **Total Size**, **Total Files**, **Direct Files**, **Direct Size**, and **Subfolders**.
4. Click **Cancel** at any time to stop a long scan, or click **Sort by Size Now** / any column header to sort results.
5. Double-click a folder row to open it in **File Explorer**, or right-click to **Copy Full Path**.

---

## Building from Source Code

### Prerequisites
- **Windows 11** (or Windows 10)
- **.NET 8 SDK** (`8.0.x` or later) — verify with:
  ```powershell
  dotnet --version
  ```

### Clone and Build
```powershell
git clone <your-repository-url>
cd DescendingFolderSizer
dotnet build DescendingFolderSizer.csproj -c Release
```

### Run from Source
```powershell
dotnet run --project DescendingFolderSizer.csproj -c Release
```

### Publish a Standalone Single-File Executable
To produce a single `DescendingFolderSizer.exe` (matching the release binary):
```powershell
dotnet publish DescendingFolderSizer.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o publish
```
The single-file executable will be written to `publish\DescendingFolderSizer.exe`.

---

## License

Copyright 2026 John McKinnon

Licensed under the Apache License, Version 2.0 (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at:

http://www.apache.org/licenses/LICENSE-2.0

See [LICENSE](LICENSE) and [NOTICE](NOTICE) for full details.
