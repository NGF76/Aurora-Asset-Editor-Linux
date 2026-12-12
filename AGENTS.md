# AGENTS.md

## Project
- Single-project Avalonia desktop app on .NET 10 (C# 14) for viewing and editing Xbox 360 Aurora `.asset` and FSD `.assets` files. One csproj, no solution, no tests, no CI.
- UI is code-behind (no MVVM framework). Entry flow: `Program.cs` -> `App.axaml(.cs)` -> `MainWindow.axaml(.cs)`.
- `MainWindow.axaml` declares the shell and named menu/tab controls; tab contents and menu handlers are created in `MainWindow.axaml.cs` via `new XControl(this)`. The Boxart, Background, Icon/Banner, and Screenshots controls each own an `AuroraAsset.AssetFile`.
- Asset code: `Classes/AuroraAsset.cs` (RXEA `0x52584541` container read/write, big-endian), `Classes/FSDAsset.cs` (FSD `.assets` reader, read-only), `Classes/XenosTextureCodec.cs` (texture codec). `Classes/FTPOperations.cs` handles FTP and `Content.db`; online lookups are in `XboxUnity.cs`, `XboxAssetDownloader.cs`, and `InternetArchiveAssetDownloader.cs`.
- FTP UI is enabled: `Controls/FtpAssetsControl` (settings, `Content.db` download, per-title get/save/remove, bulk cover download) is hosted by `FtpAssetsTab`, and File > Save All Assets to FTP calls `FtpAssetsControl.UploadCurrentGameAsync`. `App.FtpOperations` is the shared backend.
- The window title is the format string in `MainWindow.axaml`, filled from the assembly version in `MainWindow.axaml.cs`; set the release number with `<Version>` in the csproj, not in XAML.

## Commands
- Build (the only automated check): `dotnet build` -> `bin/Debug/net10.0/linux-x64/`. There is no test project or sample asset fixture; `dotnet test` does nothing, so verify asset changes by building and manually loading/saving a real file.
- Run: `dotnet run` (needs X11/Wayland; not usable headless).
- Linux publish: `dotnet publish -c Release -r linux-x64 --self-contained true -o publish`. `app.debspec` packages `publish/**`, so refresh it before building the .deb.
- Windows/Wine publish: `dotnet publish -c Release -r win-x86 --self-contained true` -> `bin/Release/net10.0/win-x86/publish/`.
- Arch package: `cd arch && makepkg -f` -> `arch/aurora-asset-editor-<version>-1-x86_64.pkg.tar.zst`; the output plus `arch/src/` and `arch/pkg/` are gitignored.
- Packaging config: `AuroraAssetEditorLinux.pupnet.conf` (PupNet), `app.debspec`, and `arch/PKGBUILD`. Release version appears in the csproj `<Version>`, the pupnet conf, `app.debspec`, `my-app-staging/DEBIAN/control`, and the PKGBUILD `pkgver`; update all when bumping.
- Requires the .NET 10 SDK (`net10.0`, LangVersion 14.0).

## Asset conversion constraints
- `PhoenixTools.AuroraAssetDll` (`Classes/AuroraAssetDll.cs`) is a managed shim over `XenosTextureCodec`; it never loads `AuroraAsset.dll` or `msvcr100.dll`. Those DLLs are copied only for Windows RIDs and nothing P/Invokes them.
- The codec handles uncompressed 32-bit ARGB plus compressed DXT1/DXT3/DXT5 (decode) and DXT5/BC3 (encode). Compressed data uses `k_DXT4_5`, endian `8-in-16`, 16-byte blocks in linear 4x4 order, rows padded to a 32-block stride, and pairs of bytes swapped within each 16-bit word on disk.
- Compressed headers match the native DLL: `dw7 = 2 | (blockPitch/8 << 22)`, `dw8 = 0x54`, `dw10 = 0x0D10`; uncompressed uses `dw8 = 0x86`, `dw10 = 0x0C14`, with ARGB rows padded to a 64-pixel pitch. Both `dw7` values are dimension-dependent, not constants.
- **Settings > Use Compression is functional**: it selects DXT5 encoding for newly saved entries; leave it off for lossless ARGB.
- `AuroraAssetDll.ProcessDDSToImage` always returns `false`, so DDS entries in FSD `.assets` do not load.

## Localization
- `Classes/Localization.cs` is the single runtime localizer. Catalogs live in `Localization/<code>.json` (embedded resources), the English key list is `Localization/keys.txt`, and `Localization.Initialize()` runs in `Program.Main` before Avalonia starts.
- Keys are the original English UI strings. Use `Localization.T("...")` for labels/titles and `Localization.F("... {0}", args)` for formatted messages. XAML literals do not need markup extensions: `Localization.Apply(window)` walks controls, caches the English text and applies the active catalog; `ApplyAll()` re-applies it to every open window on language changes.
- Create code-generated menus with `Localization.CreateMenuItem("English key")` so their headers update at runtime. `Localization.Apply` also covers attached `ContextMenu`s, `ToolTip.Tip`, `TextBox.Watermark`/`PlaceholderText` and `DataGridColumn.Header`.
- Arabic (and other RTL codes) sets `FlowDirection.RightToLeft` on the window. Keep the light-theme `App.axaml` setting untouched.
- Adding a UI string: add the exact English literal to `Localization/keys.txt` and to every `Localization/*.json`. Missing translations fall back to English, so a partial catalog is safe but shows mixed-language UI.
- The selected language persists in `~/.config/AuroraAssetEditor/language.txt`. Supported codes: `en`, `ar`, `de`, `es`, `fr`, `ja`, `pt-BR`, `ru`, `zh-Hans`.

## Gotchas
- Two `GlobalState` classes exist. The live one is `AuroraAssetEditorLinux.GlobalState` in `MainWindow.axaml.cs` (`GameData`); `Helpers/GlobalState.cs` (`Game`) is dead code. Edit the live one.
- `App.axaml` pins `RequestedThemeVariant="Light"` as a fix for blank UI on Wayland. Do not switch it back to `Default` without testing Wayland.
- `publish/` and `my-app-staging/` are checked-in build/package snapshots (~110 MB each); `Deploy/OUT/` is checked in too. `dotnet build` does not update them. Do not hand-edit them or `git add` regenerated binaries; avoid recursive searches in those directories.
- Logs go to the current working directory (`error.log`, `app.log`); FTP settings are typically `~/.config/AuroraAssetEditor/ftp.json`.
- `Data/*.py` are unreferenced scratch scripts, not build inputs.
- Build noise is expected: many CS86xx nullable warnings, Avalonia `AVLN3001`/`AVLN5001` XAML warnings, and NU1902/NU1903 advisories for `SixLabors.ImageSharp` 3.1.12. The build succeeds; do not "fix" these casually.
- Default branch is `master`; there is no `.github/` CI. `origin/main` is an unrelated history (no merge base), so do not merge it blindly.
