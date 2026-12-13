<div align="center">

<img src="https://github.com/user-attachments/assets/2d2c990a-ab4a-4e2d-81b5-f90451a507a6" width="96" />

# Wheeler Photo Parlour

A vintage-styled photo browser and exporter for Red Dead Redemption 2 players

[![License](https://img.shields.io/badge/License-GPL%20v3.0-blue.svg)](https://www.gnu.org/licenses/gpl-3.0.html)
[![.NET](https://img.shields.io/badge/.NET-8.0-blue.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Platform](https://img.shields.io/badge/Platform-Windows-lightgrey.svg)](https://www.microsoft.com/windows)

[中文文档](README.md) · [Download](https://github.com/Novilune/Wheeler-Photo-Parlour/releases) · [Report Issue](https://github.com/Novilune/Wheeler-Photo-Parlour/issues)

</div>

---

<div align="center">

<img src="https://github.com/user-attachments/assets/0d16315b-086c-4805-9a97-ccbfcac16740" width="600" />

Main Window Preview

</div>

---

## Features

- **Auto Scan** — Automatically locate RDR2 photo save directory
- **Thumbnail Preview** — Smooth browsing with async loading
- **High-Resolution Preview** — Click thumbnail to view full photo, F11 for fullscreen
- **Location Parsing** — Automatically identify filming location
- **Batch Export** — Pack into ZIP album or export to folder, with optional grouping by location
- **Smart Naming** — Exported files named "Location_Timestamp.jpg"
- **Timestamp Source** — Choose between real-world time or in-game time for file naming
- **Selective Printing** — Check negatives you want, export only picks
- **Single Frame Export** — Export the currently selected photo
- **Safe Delete** — Move to Recycle Bin, not permanent erase
- **Bilingual UI** — Toggle Chinese/English
- **Vintage Theme** — Deep red and gold western UI

---

## Requirements

- **OS**: Windows 10 / 11 (64-bit)
- **Runtime**: [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

> The .NET 8.0 Desktop Runtime is required before running. If it is missing, Windows reports the missing runtime when you launch the app.

---

## Installation

### Download Release (Recommended)

1. Download from [Releases](https://github.com/Novilune/Wheeler-Photo-Parlour/releases)
2. Install [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
3. Double-click to run

### Build from Source

```bash
git clone https://github.com/Novilune/Wheeler-Photo-Parlour.git
cd Wheeler-Photo-Parlour
dotnet build
```

Output will be in `bin/Release/net8.0-windows/win-x64/`.

---

## Quick Guide

1. **Launch** — Double-click `WheelerPhotoParlour.exe`
2. **Scan Photos** — Click "Inspect Bag" to auto-locate RDR2 save directory
3. **Browse** — Left panel shows all photo thumbnails, click to preview
4. **Export** — Choose your export method:
   - "Bulk Print" — Export all photos, choose ZIP or folder, group by location, timestamp source
   - "Print Checked" — Enter check mode, pick desired negatives then export
   - "Print This" — Export the currently selected single photo
5. **Delete** — Click "Burn This One" to send unwanted negatives to Recycle Bin

> If auto-scan fails, click "Alt. Ledger" to manually select the save path.

---

## Technical Notes

- **Framework**: WPF (.NET 8.0 Windows)
- **Photo Format**: RDR2's `.PRDR` files are a custom format (private header + standard JPEG data)
- **Conversion**: Locate the JPEG start marker and slice out the image data — no third-party image libraries needed
- **Metadata Parsing**: Extracts location (TITL), in-game time (JSON) and real-world capture time from PRDR files
- **Caching**: Thumbnails use memory + file cache, no re-conversion on second launch; cache entries are keyed by source path and pruned after 7 days
- **Async Loading**: All image operations run on background threads, UI stays responsive

---

## Changelog

### v1.2.0

- Each photo is read from disk only once, reducing I/O
- Thumbnail decoding is rate-limited, staying smooth with large collections
- Temporary cache entries older than 7 days are pruned automatically
- The previously selected photo is restored after rescanning
- Same-named photos no longer share thumbnails
- Preview no longer shows the wrong photo when switching quickly
- Repository and copyright info in the About window updated to Novilune
- Version number is read from the assembly

### v1.1.0

- Added location parsing
- Added export timestamp source (real-world / in-game time)
- Added grouping by filming location when exporting
- Export file naming changed to "Location_Timestamp.jpg"
- Fixed window restore size issue after fullscreen toggle when maximized

### v1.0.0

- Initial release

---

## License

Released under **GNU General Public License v3.0 (GPLv3)**.

- ✅ Free to copy, modify, distribute, **including for commercial use**
- ✅ Derivative works must also be released under GPLv3, with corresponding source code made available
- 📝 Original copyright and license notices must be retained when redistributing

See [LICENSE](LICENSE) or the [official GNU GPLv3 text](https://www.gnu.org/licenses/gpl-3.0.html).

---

## Disclaimer

1. This software is a fan-made tool based on Red Dead Redemption 2. Source code and compiled builds are entirely free and public.
2. This software is provided "as is", without warranty of any kind. The author is not liable for any direct or indirect loss from using this tool.
3. Use at your own risk.

---

## Credits

- **Concept & Design**: [Novilune](https://github.com/Novilune)
- **Game**: Red Dead Redemption 2 by Rockstar Games
- **Inspiration**: Wheeler, Rawson and Co.

---

## Feedback & Support

For questions or suggestions, please [open an Issue](https://github.com/Novilune/Wheeler-Photo-Parlour/issues).

---

<div align="center">

May your cowboy dream never fade

</div>
