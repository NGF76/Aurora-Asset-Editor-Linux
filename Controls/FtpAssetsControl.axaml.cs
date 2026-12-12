using Avalonia.Controls;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using AuroraAssetEditorLinux.Classes;
using AuroraAssetEditorLinux.Dialogs;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AuroraAssetEditorLinux.Controls
{
    /// <summary>
    /// Browses the Aurora database that lives on the console, and moves the
    /// individual asset files between the console and the editor over FTP.
    /// </summary>
    public partial class FtpAssetsControl : UserControl
    {
        private enum AssetTask
        {
            GetBoxart,
            GetBackground,
            GetIconBanner,
            GetScreenshots,
            SetBoxart,
            SetBackground,
            SetIconBanner,
            SetScreenshots
        }

        private enum AssetKind
        {
            Boxart,
            Background,
            IconBanner,
            Screenshots
        }

        private readonly InternetArchiveDownloader _internetArchiveDownloader = new();
        private readonly List<AuroraDbManager.ContentItem> _allAssets = new();
        private readonly MainWindow _main;
        private readonly BoxartControl _boxart;
        private readonly BackgroundControl _background;
        private readonly IconBannerControl _iconBanner;
        private readonly ScreenshotsControl _screenshots;

        private bool _isBusy;

        public FtpAssetsControl(MainWindow main, BoxartControl boxart, BackgroundControl background,
                                IconBannerControl iconBanner, ScreenshotsControl screenshots)
        {
            InitializeComponent();

            _main = main;
            _boxart = boxart;
            _background = background;
            _iconBanner = iconBanner;
            _screenshots = screenshots;

            TestConnectionButton.Click += TestConnectionClick;
            SaveSettingsButton.Click += SaveSettingsClick;
            GetAssetsButton.Click += GetAssetsClick;
            BulkDownloadButton.Click += BulkDownloadClick;

            FtpAssetsBox.SelectionChanged += FtpAssetsBox_SelectionChanged;
            TitleFilterBox.TextChanged += (_, _) => ApplyFilter();
            TitleIdFilterBox.TextChanged += (_, _) => ApplyFilter();

            GetAllMenu.Click += async (_, _) => await GetAllAssetsAsync();
            GetBoxartMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.GetBoxart);
            GetBackgroundMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.GetBackground);
            GetIconBannerMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.GetIconBanner);
            GetScreenshotsMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.GetScreenshots);

            SaveAllMenu.Click += async (_, _) => await SaveAllAssetsAsync();
            SaveBoxartMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.SetBoxart);
            SaveBackgroundMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.SetBackground);
            SaveIconBannerMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.SetIconBanner);
            SaveScreenshotsMenu.Click += async (_, _) => await RunAssetTaskAsync(AssetTask.SetScreenshots);

            RemoveAllMenu.Click += async (_, _) =>
            {
                _boxart.Reset();
                _background.Reset();
                _iconBanner.Reset();
                _screenshots.Reset();
                await SaveAllAssetsAsync();
            };
            RemoveBoxartMenu.Click += async (_, _) =>
            {
                _boxart.Reset();
                await RunAssetTaskAsync(AssetTask.SetBoxart);
            };
            RemoveBackgroundMenu.Click += async (_, _) =>
            {
                _background.Reset();
                await RunAssetTaskAsync(AssetTask.SetBackground);
            };
            RemoveIconBannerMenu.Click += async (_, _) =>
            {
                _iconBanner.Reset();
                await RunAssetTaskAsync(AssetTask.SetIconBanner);
            };
            RemoveScreenshotsMenu.Click += async (_, _) =>
            {
                _screenshots.Reset();
                await RunAssetTaskAsync(AssetTask.SetScreenshots);
            };

            LoadSettingsIntoFields();
            SettingsExpander.IsExpanded = !App.FtpOperations.HaveSettings;
            Localization.Apply(this);
            Status.Text = App.FtpOperations.HaveSettings
                ? Localization.T("Press \"Get Available Assets\" to load the console database.")
                : Localization.T("Enter the console FTP settings, then press Test Connection.");
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            App.FtpOperations.StatusChanged += OnFtpStatusChanged;
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            App.FtpOperations.StatusChanged -= OnFtpStatusChanged;
            base.OnDetachedFromVisualTree(e);
        }

        private void OnFtpStatusChanged(object? sender, FtpStatusArgs e)
        {
            Dispatcher.UIThread.Post(() => Status.Text = e.Message);
        }

        private void LoadSettingsIntoFields()
        {
            if (App.FtpOperations.HaveSettings)
            {
                IpBox.Text = App.FtpOperations.IpAddress;
                UserBox.Text = App.FtpOperations.Username;
                PassBox.Text = App.FtpOperations.Password;
                PortBox.Text = App.FtpOperations.Port;
                return;
            }

            // The console usually sits on the same subnet: suggest the local one.
            var ip = GetActiveIp();
            var index = ip.LastIndexOf('.');
            if (ip.Length > 0 && index > 0)
                IpBox.Text = ip[..(index + 1)];
        }

        private static string GetActiveIp()
        {
            foreach (var unicastAddress in
                     NetworkInterface.GetAllNetworkInterfaces()
                         .Where(f => f.OperationalStatus == OperationalStatus.Up)
                         .Select(f => f.GetIPProperties())
                         .Where(ipInterface => ipInterface.GatewayAddresses.Count > 0)
                         .SelectMany(ipInterface =>
                             ipInterface.UnicastAddresses.Where(unicastAddress =>
                                 unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork &&
                                 unicastAddress.IPv4Mask.ToString() != "0.0.0.0")))
            {
                return unicastAddress.Address.ToString();
            }

            return string.Empty;
        }

        private async void TestConnectionClick(object? sender, EventArgs e)
        {
            if (_isBusy)
                return;

            _isBusy = true;
            _main.BusyIndicator.IsVisible = true;
            Status.Text = Localization.F("Running a connection test to {0}...", IpBox.Text);
            try
            {
                await App.FtpOperations.TestConnection(IpBox.Text ?? string.Empty, UserBox.Text ?? string.Empty,
                    PassBox.Text ?? string.Empty, PortBox.Text ?? "21");
            }
            finally
            {
                _isBusy = false;
                _main.BusyIndicator.IsVisible = false;
            }
        }

        private void SaveSettingsClick(object? sender, EventArgs e)
        {
            App.FtpOperations.SaveSettings(IpBox.Text ?? string.Empty, UserBox.Text ?? string.Empty,
                PassBox.Text ?? string.Empty, PortBox.Text ?? "21");
            Status.Text = Localization.T("FTP settings saved.");
        }

        private void FtpAssetsBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (FtpAssetsBox.SelectedItem is not AuroraDbManager.ContentItem selected)
                return;

            GlobalState.CurrentGame = new GameData
            {
                IsGameSelected = true,
                Title = selected.TitleName,
                TitleId = selected.TitleId,
                DbId = selected.DatabaseId
            };
            GlobalState.RaiseGameChanged();
        }

        // ============ تحميل قاعدة البيانات ============

        private async void GetAssetsClick(object? sender, EventArgs e)
        {
            if (_isBusy)
                return;

            if (!App.FtpOperations.HaveSettings)
            {
                Status.Text = Localization.T("Save your FTP settings before loading the console database.");
                return;
            }

            _isBusy = true;
            _main.BusyIndicator.IsVisible = true;
            Status.Text = Localization.T("Grabbing FTP asset information...");
            try
            {
                var path = Path.Combine(Path.GetTempPath(), "AuroraAssetEditor.db");
                if (!await App.FtpOperations.DownloadContentDb(path))
                {
                    Status.Text = Localization.T("Could not download Content.db from the console.");
                    return;
                }

                var titles = await Task.Run(() => AuroraDbManager.GetDbTitles(path).ToList());
                _allAssets.Clear();
                _allAssets.AddRange(titles);
                ApplyFilter();
                Status.Text = Localization.F("Loaded {0} title(s) from the console.", titles.Count);
            }
            catch (Exception ex)
            {
                MainWindow.SaveError(ex);
                Status.Text = Localization.T("Failed to read Content.db, check error.log for more information...");
            }
            finally
            {
                _isBusy = false;
                _main.BusyIndicator.IsVisible = false;
            }
        }

        private void ApplyFilter()
        {
            var titleFilter = TitleFilterBox.Text ?? string.Empty;
            var titleIdFilter = TitleIdFilterBox.Text ?? string.Empty;

            var filtered = _allAssets.Where(item =>
            {
                if (titleFilter.Length == 0 && titleIdFilter.Length == 0)
                    return true;

                var matchesTitle = item.TitleName.Contains(titleFilter, StringComparison.OrdinalIgnoreCase);
                var matchesTitleId = item.TitleId.Contains(titleIdFilter, StringComparison.OrdinalIgnoreCase);

                if (titleFilter.Length > 0 && titleIdFilter.Length > 0)
                    return matchesTitle && matchesTitleId;

                return titleFilter.Length > 0 ? matchesTitle : matchesTitleId;
            }).ToList();

            FtpAssetsBox.ItemsSource = filtered;
        }

        // ============ تحميل/حفظ أصل واحد ============

        private async Task RunAssetTaskAsync(AssetTask task)
        {
            if (FtpAssetsBox.SelectedItem is not AuroraDbManager.ContentItem item)
            {
                Status.Text = Localization.T("Select a title first.");
                return;
            }

            if (_isBusy)
            {
                Status.Text = Localization.T("Please wait for the current operation to finish.");
                return;
            }

            _isBusy = true;
            _main.BusyIndicator.IsVisible = true;
            try
            {
                switch (task)
                {
                    case AssetTask.GetBoxart:
                        LoadAsset(await item.GetBoxart(), "boxart", asset =>
                        {
                            _boxart.Load(asset);
                            _main.BoxartTab.IsSelected = true;
                        });
                        break;
                    case AssetTask.GetBackground:
                        LoadAsset(await item.GetBackground(), "background", asset =>
                        {
                            _background.Load(asset);
                            _main.BackgroundTab.IsSelected = true;
                        });
                        break;
                    case AssetTask.GetIconBanner:
                        LoadAsset(await item.GetIconBanner(), "icon/banner", asset =>
                        {
                            _iconBanner.Load(asset);
                            _main.IconBannerTab.IsSelected = true;
                        });
                        break;
                    case AssetTask.GetScreenshots:
                        LoadAsset(await item.GetScreenshots(), "screenshots", asset =>
                        {
                            _screenshots.Load(asset);
                            _main.ScreenshotsTab.IsSelected = true;
                        });
                        break;
                    case AssetTask.SetBoxart:
                        ReportUpload(await item.SaveAsBoxart(_boxart.GetData()), "boxart");
                        break;
                    case AssetTask.SetBackground:
                        ReportUpload(await item.SaveAsBackground(_background.GetData()), "background");
                        break;
                    case AssetTask.SetIconBanner:
                        ReportUpload(await item.SaveAsIconBanner(_iconBanner.GetData()), "icon/banner");
                        break;
                    case AssetTask.SetScreenshots:
                        ReportUpload(await item.SaveAsScreenshots(_screenshots.GetData()), "screenshots");
                        break;
                }
            }
            catch (Exception ex)
            {
                MainWindow.SaveError(ex);
                Status.Text = Localization.T("Failed to transfer the asset, check error.log for more information...");
            }
            finally
            {
                _isBusy = false;
                _main.BusyIndicator.IsVisible = false;
            }
        }

        private void LoadAsset(byte[]? data, string what, Action<AuroraAsset.AssetFile> apply)
        {
            if (data == null || data.Length == 0)
            {
                Status.Text = Localization.F("No {0} asset found on the console.", Localization.T(what));
                return;
            }

            var asset = new AuroraAsset.AssetFile(data);
            apply(asset);
            Status.Text = Localization.F("Loaded {0} from the console.", Localization.T(what));
        }

        private void ReportUpload(bool success, string what)
        {
            Status.Text = success
                ? Localization.F("Saved {0} to the console.", Localization.T(what))
                : Localization.F("Failed to save {0} to the console, check error.log for more information...", Localization.T(what));
        }

        // ============ تحميل/حفظ كل الأصول ============

        private async Task GetAllAssetsAsync()
        {
            if (FtpAssetsBox.SelectedItem is not AuroraDbManager.ContentItem item)
            {
                Status.Text = Localization.T("Select a title first.");
                return;
            }

            await RunAssetTaskAsync(AssetTask.GetBoxart);
            await RunAssetTaskAsync(AssetTask.GetBackground);
            await RunAssetTaskAsync(AssetTask.GetIconBanner);
            await RunAssetTaskAsync(AssetTask.GetScreenshots);
            Status.Text = Localization.F("Finished grabbing assets for {0}.", item.TitleName);
        }

        private async Task SaveAllAssetsAsync()
        {
            if (FtpAssetsBox.SelectedItem is not AuroraDbManager.ContentItem item)
            {
                Status.Text = Localization.T("Select a title first.");
                return;
            }

            await RunAssetTaskAsync(AssetTask.SetBoxart);
            await RunAssetTaskAsync(AssetTask.SetBackground);
            await RunAssetTaskAsync(AssetTask.SetIconBanner);
            await RunAssetTaskAsync(AssetTask.SetScreenshots);
            Status.Text = Localization.F("Finished saving assets for {0}.", item.TitleName);
        }

        /// <summary>
        /// Uploads the four asset files of the currently selected game
        /// (File &gt; Save All Assets to FTP).
        /// </summary>
        public async Task UploadCurrentGameAsync()
        {
            var game = GlobalState.CurrentGame;
            if (!game.IsGameSelected || !IsValidId(game.TitleId) || !IsValidId(game.DbId))
            {
                await CustomMessageBox.ShowAsync(_main,
                    Localization.T("Select a game first. Use Create New Asset, or pick a title in the FTP Assets tab."),
                    Localization.T("Save All Assets to FTP"), false);
                return;
            }

            if (_isBusy)
            {
                Status.Text = Localization.T("Please wait for the current operation to finish.");
                return;
            }

            var titleId = game.TitleId.ToUpperInvariant();
            var folder = $"{titleId}_{game.DbId.ToUpperInvariant()}";

            _isBusy = true;
            _main.BusyIndicator.IsVisible = true;
            try
            {
                var results = new[]
                {
                    await App.FtpOperations.SendAssetData($"GC{titleId}.asset", folder, _boxart.GetData()),
                    await App.FtpOperations.SendAssetData($"BK{titleId}.asset", folder, _background.GetData()),
                    await App.FtpOperations.SendAssetData($"GL{titleId}.asset", folder, _iconBanner.GetData()),
                    await App.FtpOperations.SendAssetData($"SS{titleId}.asset", folder, _screenshots.GetData())
                };

                Status.Text = results.All(r => r)
                    ? Localization.F("Finished saving all assets for {0} to the console.", game.Title)
                    : Localization.T("One or more assets failed to upload, check error.log for more information...");
            }
            catch (Exception ex)
            {
                MainWindow.SaveError(ex);
                Status.Text = Localization.T("Failed to upload the assets, check error.log for more information...");
            }
            finally
            {
                _isBusy = false;
                _main.BusyIndicator.IsVisible = false;
            }
        }

        private static bool IsValidId(string? id)
        {
            return !string.IsNullOrWhiteSpace(id) && id.Length == 8 &&
                   id.All(c => Uri.IsHexDigit(c));
        }

        // ============ التحميل المتعدد ============

        private async void BulkDownloadClick(object? sender, EventArgs e)
        {
            if (_allAssets.Count == 0)
            {
                Status.Text = Localization.T("Load the available assets first.");
                return;
            }

            if (_isBusy)
                return;

            var dialog = new BulkActionsDialog(_main);
            await dialog.ShowDialog(_main);
            if (dialog.DialogResult != true)
                return;

            var locale = dialog.Locale ?? XboxAssetDownloader.GetLocales()
                .First(l => l.Locale.Equals("en-US", StringComparison.OrdinalIgnoreCase));
            var replaceExisting = dialog.ReplaceExisting;
            var coverArtOnly = dialog.CoverArtOnly;
            var useUnity = dialog.UnitySource;

            _isBusy = true;
            _main.BusyIndicator.IsVisible = true;
            var titles = (FtpAssetsBox.ItemsSource as IEnumerable<AuroraDbManager.ContentItem>)?.ToList()
                         ?? _allAssets.ToList();
            var completed = 0;
            try
            {
                foreach (var title in titles)
                {
                    Status.Text = Localization.F("Updating assets for {0} ({1}/{2})...", title.TitleName, completed + 1, titles.Count);
                    try
                    {
                        await UpdateTitleAssetsAsync(title, locale, useUnity, replaceExisting, coverArtOnly);
                        completed++;
                    }
                    catch (Exception ex)
                    {
                        MainWindow.SaveError(ex);
                    }
                }

                Status.Text = Localization.F("Finished updating assets for {0} of {1} title(s).", completed, titles.Count);
            }
            finally
            {
                _isBusy = false;
                _main.BusyIndicator.IsVisible = false;
            }
        }

        private async Task UpdateTitleAssetsAsync(AuroraDbManager.ContentItem item, XboxLocale locale, bool useUnity,
                                                 bool replaceExisting, bool coverArtOnly)
        {
            if (!uint.TryParse(item.TitleId, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var titleId))
                return;

            var hasBoxart = !replaceExisting && await HasAssetAsync(item, AssetKind.Boxart);
            if (!hasBoxart)
            {
                var cover = await Task.Run(() => useUnity ? GetUnityCover(titleId) : GetArchiveCover(titleId));
                if (cover != null)
                {
                    var asset = new AuroraAsset.AssetFile();
                    if (asset.SetBoxart(cover, false) && asset.HasBoxArt)
                        await item.SaveAsBoxart(asset.FileData);
                }
            }

            if (coverArtOnly)
                return;

            var hasBackground = !replaceExisting && await HasAssetAsync(item, AssetKind.Background);
            var hasIconBanner = !replaceExisting && await HasAssetAsync(item, AssetKind.IconBanner);
            var hasScreenshots = !replaceExisting && await HasAssetAsync(item, AssetKind.Screenshots);
            if (hasBackground && hasIconBanner && hasScreenshots)
                return;

            var info = await Task.Run(() => XboxTitleInfo.FromTitleId(titleId, locale));
            if (info.AssetsInfo.Length == 0)
                return;

            if (!hasBackground)
            {
                var background = info.AssetsInfo.FirstOrDefault(a => a.AssetType == XboxTitleInfo.XboxAssetType.Background);
                if (background != null)
                {
                    var image = await Task.Run(() => background.GetAsset().Image);
                    var asset = new AuroraAsset.AssetFile();
                    if (asset.SetBackground(image, false) && asset.HasBackground)
                        await item.SaveAsBackground(asset.FileData);
                }
            }

            if (!hasIconBanner)
            {
                var icon = info.AssetsInfo.FirstOrDefault(a => a.AssetType == XboxTitleInfo.XboxAssetType.Icon);
                var banner = info.AssetsInfo.FirstOrDefault(a => a.AssetType == XboxTitleInfo.XboxAssetType.Banner);
                if (icon != null || banner != null)
                {
                    var iconImage = icon == null ? null : await Task.Run(() => icon.GetAsset().Image);
                    var bannerImage = banner == null ? null : await Task.Run(() => banner.GetAsset().Image);

                    var asset = new AuroraAsset.AssetFile();
                    if (iconImage != null)
                        asset.SetIcon(iconImage, false);
                    if (bannerImage != null)
                        asset.SetBanner(bannerImage, false);

                    if (asset.HasIconBanner)
                        await item.SaveAsIconBanner(asset.FileData);
                }
            }

            if (!hasScreenshots)
            {
                var screenshots = info.AssetsInfo
                    .Where(a => a.AssetType == XboxTitleInfo.XboxAssetType.Screenshot)
                    .Take(3)
                    .ToList();

                if (screenshots.Count > 0)
                {
                    var asset = new AuroraAsset.AssetFile();
                    var number = 0;
                    foreach (var screenshot in screenshots)
                    {
                        var image = await Task.Run(() => screenshot.GetAsset().Image);
                        asset.SetScreenshot(image, ++number, false);
                    }

                    if (asset.HasScreenshots)
                        await item.SaveAsScreenshots(asset.FileData);
                }
            }
        }

        private static async Task<bool> HasAssetAsync(AuroraDbManager.ContentItem item, AssetKind kind)
        {
            try
            {
                var data = kind switch
                {
                    AssetKind.Boxart => await item.GetBoxart(),
                    AssetKind.Background => await item.GetBackground(),
                    AssetKind.IconBanner => await item.GetIconBanner(),
                    _ => await item.GetScreenshots()
                };

                if (data == null || data.Length == 0)
                    return false;

                var asset = new AuroraAsset.AssetFile(data);
                return kind switch
                {
                    AssetKind.Boxart => asset.HasBoxArt,
                    AssetKind.Background => asset.HasBackground,
                    AssetKind.IconBanner => asset.HasIconBanner,
                    _ => asset.HasScreenshots
                };
            }
            catch
            {
                return false;
            }
        }

        private static Image<Rgba32>? GetUnityCover(uint titleId)
        {
            var results = XboxUnity.GetUnityCoverInfo(titleId.ToString("X08", CultureInfo.InvariantCulture));
            if (results.Length == 0)
                return null;

            return results[Random.Shared.Next(results.Length)].GetCover();
        }

        private Image<Rgba32>? GetArchiveCover(uint titleId)
        {
            var results = _internetArchiveDownloader.GetTitleInfo(titleId).GetAwaiter().GetResult();
            if (results.Length == 0)
                return null;

            return results[Random.Shared.Next(results.Length)].GetCover();
        }
    }
}
