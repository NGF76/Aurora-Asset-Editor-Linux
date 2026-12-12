# Aurora Asset Editor for Linux

**Fork of Aurora Asset Editor by Swizzy** – Ported to Avalonia UI for cross-platform (Linux) support.

---

## Status

**Published and available — v1.4.0.**

**Published and available — v1.3.0.**

The project is released with native `.deb` and `.pacman` packages. Feedback and contributions are still welcome.

---

## Screenshots

### Boxart / Cover

Load, preview, crop and replace the boxart of a title.

![Boxart/Cover editor](Image.md/Screenshot_2026-12-01_21-01-59.png)

### Background

Preview and edit the background image.

![Background editor](Image.md/Screenshot_2026-12-01_21-02-23.png)

### Screenshots

Browse the screenshots of a title and replace them one by one.

![Screenshots editor](Image.md/Screenshot_2026-12-01_21-03-13.png)

### Online Assets

Search the Xbox Live catalog by Title ID and apply the icon, banner, background and screenshots in one click. Covers can also be pulled from XboxUnity or the Internet Archive.

![Online Assets tab](Image.md/Screenshot_2026-12-01_21-03-34.png)

### FTP Assets

Connect to your console, download `Content.db`, then get, save or remove assets per title — or bulk-download covers for the whole library.

![FTP Assets tab](Image.md/Screenshot_2026-12-01_21-04-07.png)

---

## Features

- View and edit the four Aurora asset types: **Boxart/Cover**, **Background**, **Icon/Banner** and **Screenshots**.
- Read and write Aurora `.asset` files (RXEA container, big-endian) and read FSD `.assets` files.
- **Online Assets** tab: search the Xbox Live catalog by Title ID for icons, banners, backgrounds and screenshots; fetch covers from XboxUnity or the Internet Archive.
- **FTP Assets** tab: test the console connection, download `Content.db`, filter titles, and get/save/remove assets per title with progress and status reporting.
- **File → Save All Assets** asks you to confirm (or correct) the Title ID and Database ID, then writes all four asset files using the confirmed Title ID in their names.
- **File → Save All Assets to FTP** uploads the currently selected game's four asset files in one step.
- Bulk cover download for a filtered set of titles, with locale selection and optional replacement of existing assets.
- **Interface languages**: English, العربية, Deutsch, Español, Français, 日本語, Português (Brasil), Русский and 简体中文. Pick a language from **Language** in the menu bar; the choice is applied immediately and saved to `~/.config/AuroraAssetEditor/language.txt`.
- Arabic enables right-to-left layout across the main window and dialogs.
- Cross-platform Avalonia UI with a light theme that works on X11 and Wayland.

---

## Languages

The UI ships with nine languages: English, Arabic, German, Spanish, French, Japanese, Brazilian Portuguese, Russian and Simplified Chinese. Use the **Language** menu to switch at runtime — no restart is required.

Translations live in `Localization/*.json` and are embedded into the executable. They are keyed by the original English text, so adding a string means adding the English key to `Localization/keys.txt` and a translation to each catalog. Missing entries fall back to English automatically.

---

## About This Project

This project is a Linux port of the original Aurora Asset Editor created by Swizzy.

The original tool was built using WPF (Windows Presentation Foundation) and was only available for Windows. This version replaces the UI framework with Avalonia UI, allowing the application to run natively on Linux (and other platforms like macOS and Windows) with the same core functionality.

---

## Credits & License

- **Original Author**: Swizzy  
  The original source code was released as open-source and freely available for the community.  
  Original repository: https://github.com/XboxUnity/AuroraAssetEditor

- **Linux Port Author**: NGF76  
  - Replaced WPF with Avalonia UI (12.1.1)  
  - Converted all .xaml files to .axaml  
  - Updated C# code-behind to use Avalonia namespaces and APIs  
  - Adapted file dialogs, drag-and-drop, and clipboard for cross-platform compatibility  
  - Implemented the native Linux texture codec path, the Online Assets catalog and the FTP Assets tab  
  - Tested and optimized for Linux (Ubuntu / Debian-based)

- **UI Framework**: Avalonia UI – MIT License

---

## Tech Stack

- .NET 10 / C# 12
- Avalonia UI 12.1.1 (with Avalonia.Controls.DataGrid 12.1.1)
- SixLabors.ImageSharp (replaced System.Drawing)
- FluentFTP
- System.Data.SQLite + SQLitePCLRaw (native `e_sqlite3`)
- MessageBox.Avalonia
- PupNet Deploy (AppImage) and make-deb (Debian package)

---

## Installation & Build

**Prerequisites**
- .NET 10 SDK
- Git

**Clone & Build**

```bash
git clone https://github.com/NGF76/Aurora-Asset-Editor-Linux.git
cd Aurora-Asset-Editor-Linux
dotnet restore
dotnet build
dotnet run
```

`dotnet run` needs an X11 or Wayland session.

### Prebuilt packages

- **AppImage**: `Deploy/OUT/AuroraAssetEditorLinux.x86_64.AppImage` (make it executable and run).
- **Debian package**: `aurora-asset-editor_<version>_amd64.deb`.
- **Arch Linux package**: `arch/aurora-asset-editor-<version>-1-x86_64.pkg.tar.zst` (install with `sudo pacman -U <file>`).

### Packaging

```bash
# Linux x64 self-contained publish
dotnet publish -c Release -r linux-x64 --self-contained true -o publish

# Debian package (after syncing publish/ into my-app-staging/usr/lib/aurora-asset-editor and
# refreshing my-app-staging/DEBIAN/md5sums; dpkg-deb ships with dpkg)
dpkg-deb --build --root-owner-group my-app-staging aurora-asset-editor_1.4.0_amd64.deb

# AppImage (requires PupNet Deploy)
pupnet AuroraAssetEditorLinux.pupnet.conf -k appimage -y

# Arch Linux package (requires base-devel and dotnet-sdk)
cd arch
makepkg -f
```

---

## Supported Platforms

- Linux (x64) – Primary platform; UI, asset editing, Online Assets and FTP are supported.
- Windows (x86) – Builds and is expected to work; not the primary target.
- macOS (x64) – Untested.

### Aurora asset conversion on Linux

The built-in C# codec handles uncompressed 32-bit ARGB and compressed DXT1/DXT3/DXT5 Xenos textures:

- Saving with **Settings → Use Compression** enabled encodes the image as DXT5 (BC3) using the same header fields, 8-in-16 endianness and 32-block row padding as the original `AuroraAsset.dll`.
- Compressed textures load directly; uncompressed textures remain byte-for-byte compatible with the native encoder.
- DDS entries in FSD `.assets` files are still not decoded.

**Use Compression** is optional: leave it off for lossless ARGB output, or enable it for smaller files.

---

## To-Do / Roadmap

- [Done] Complete conversion of all WPF controls to Avalonia
- [Done] Fix remaining build errors
- [Done] Improve performance for large asset files
- [Done] Package as .deb / .AppImage for easy Linux installation
- [Done] Write user documentation
- [Done] Online Assets: Xbox Live catalog, XboxUnity and Internet Archive covers
- [Done] FTP Assets: console `Content.db` browsing and per-title asset transfer
- [ ] Add more locale/language support
- [Done] Implement compressed Xenos texture encoding (DXT5)

---

## Disclaimer

This software is provided "AS IS", without warranty of any kind, express or implied, including but not limited to the warranties of merchantability, fitness for a particular purpose, and noninfringement.

In no event shall the developer be liable for any claim, damages, or other liability, whether in an action of contract, tort, or otherwise, arising from, out of, or in connection with the software or the use or other dealings in the software.

This project is a fork of the original work by Swizzy. All credits for the original logic, asset structure, and FTP handling belong to the original author. The UI and cross-platform compatibility changes are the work of this fork's maintainer (NGF76).

This project is not affiliated with the original author or XboxUnity. It is shared under the same open-source spirit of the original work.

---

## License

The original Aurora Asset Editor by Swizzy is released under 
**The Unlicense** (public domain).

This fork inherits the same license — you are free to copy, 
modify, distribute, and use it for any purpose.

See: https://unlicense.org 

---

## Contributing

Feel free to open issues or submit pull requests. Contributions are welcome.

---

## Final Thanks

- Swizzy – for creating the original tool and sharing it with the community.
- Avalonia Team – for making cross-platform .NET UI development possible.
