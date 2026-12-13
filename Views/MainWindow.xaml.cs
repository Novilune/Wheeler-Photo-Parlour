using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;
using WheelerPhotoParlour.Models;
using WheelerPhotoParlour.Services;

namespace WheelerPhotoParlour.Views
{
    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<PhotoItem> _photos = new();
        private bool _isLoading = false;
        private bool _isFullScreen = false;
        private bool _isCheckMode = false;
        private WindowState _previousWindowState;
        private WindowStyle _previousWindowStyle;
        private ResizeMode _previousResizeMode;
        private double _previousLeft, _previousTop, _previousWidth, _previousHeight;

        // 快速切换选中项时先发起的加载可能后返回，用序号丢弃过期结果
        private int _previewToken = 0;

        public MainWindow()
        {
            InitializeComponent();
            PhotoList.ItemsSource = _photos;

            ConfigService.Load();
            LocalizationService.RestoreFromConfig();

            LocalizationService.LanguageChanged += ApplyLocalizedText;
            ApplyLocalizedText();
        }

        private static string T(string key) => LocalizationService.T(key);

        private void OnLangClick(object sender, RoutedEventArgs e)
        {
            LocalizationService.ToggleLanguage();
        }

        private void ApplyLocalizedText()
        {
            Title = LocalizationService.CurrentLanguage == AppLanguage.Chinese
                ? "惠勒照相馆 Wheeler Photo Parlour"
                : "Wheeler Photo Parlour 惠勒照相馆";

            AppTitleText.Text = T("AppTitle");
            AboutBtn.Content = T("AboutBtn");
            AboutBtn.ToolTip = T("AboutBtnTip");
            LangBtn.Content = T("LangBtn");

            PhotoListTitleText.Text = T("PhotoListTitle");
            SelectAllCheck.Content = T("SelectAllCheck");
            LoadingText.Text = T("StatusExporting");

            ExportAllBtn.Content = T("ExportBtn");
            ExportAllBtn.ToolTip = T("ExportBtnTip");
            ExportCheckedBtn.Content = _isCheckMode ? T("ExportCheckedBtnActive") : T("ExportCheckedBtn");
            ExportCheckedBtn.ToolTip = T("ExportCheckedBtnTip");
            ExportSelectedBtn.Content = T("ExportSelectedBtn");
            ExportSelectedBtn.ToolTip = T("ExportSelectedBtnTip");
            DeleteBtn.Content = T("DeleteBtn");
            DeleteBtn.ToolTip = T("DeleteBtnTip");
            RefreshBtn.Content = T("AutoScanBtn");
            RefreshBtn.ToolTip = T("AutoScanBtnTip");
            SelectSourceBtn.Content = T("ManualPathBtn");
            SelectSourceBtn.ToolTip = T("ManualPathBtnTip");

            RefreshPreviewTexts();
            StatusText.Text = _isCheckMode ? T("CheckModeHint") : T("StatusReady");
            PhotoCountText.Text = string.Format(T("PhotoCountText"), _photos.Count);
            UpdateCheckedCountText();
        }

        private void RefreshPreviewTexts()
        {
            if (PhotoList.SelectedItem is PhotoItem item)
            {
                PhotoInfoText.Text = BuildPhotoInfoText(item);
                ApplyMetaExtraText(item);
            }
            else
            {
                EmptyPreviewText.Text = T("EmptyPreviewTitle");
                PhotoInfoText.Text = T("NoPhotoSelected");
                PhotoMetaExtraText.Visibility = Visibility.Collapsed;
            }
        }

        private static string BuildPhotoInfoText(PhotoItem item)
        {
            return string.IsNullOrWhiteSpace(item.LocationTitle)
                ? item.FileName
                : $"{item.FileName}　📍{item.LocationTitle}";
        }

        private void ApplyMetaExtraText(PhotoItem item)
        {
            if (item.GameDateTime.HasValue)
            {
                PhotoMetaExtraText.Text = $"{T("GameDateTimeLabel")}：{item.GameDateTime.Value:yyyy-MM-dd HH:mm:ss}";
                PhotoMetaExtraText.Visibility = Visibility.Visible;
            }
            else
            {
                PhotoMetaExtraText.Text = "";
                PhotoMetaExtraText.Visibility = Visibility.Collapsed;
            }
        }

        private void OnWindowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.F11)
            {
                ToggleFullScreen();
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.Escape && _isFullScreen)
            {
                ToggleFullScreen();
                e.Handled = true;
            }
        }

        private void ToggleFullScreen()
        {
            if (!_isFullScreen)
            {
                _previousWindowState = WindowState;
                _previousWindowStyle = WindowStyle;
                _previousResizeMode = ResizeMode;

                // 最大化状态下 Width/Height 是最大化尺寸，先恢复 Normal 再记录，
                // 否则退出全屏点还原时窗口会撑得比屏幕还大
                if (_previousWindowState == WindowState.Maximized)
                {
                    WindowState = WindowState.Normal;
                }

                _previousLeft = Left;
                _previousTop = Top;
                _previousWidth = Width;
                _previousHeight = Height;

                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;

                // 用物理屏幕尺寸而非 Maximized，后者铺不满任务栏区域
                Left = 0;
                Top = 0;
                Width = SystemParameters.PrimaryScreenWidth;
                Height = SystemParameters.PrimaryScreenHeight;

                Topmost = true;

                _isFullScreen = true;
            }
            else
            {
                Topmost = false;

                WindowStyle = _previousWindowStyle;
                ResizeMode = _previousResizeMode;
                Left = _previousLeft;
                Top = _previousTop;
                Width = _previousWidth;
                Height = _previousHeight;
                WindowState = _previousWindowState;

                _isFullScreen = false;
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            StatusText.Text = T("StatusInitializing");
            LoadLogo();
            PhotoService.InitCache();
            PhotoService.PruneCache(TimeSpan.FromDays(7));

            if (ConfigService.Config.FirstRun)
            {
                TryAutoDetectPath();
                ConfigService.Config.FirstRun = false;
            }

            _ = LoadPhotosAsync();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            ConfigService.Save();
            PhotoService.ClearCache();
        }

        private void LoadLogo()
        {
            try
            {
                var exePath = AppDomain.CurrentDomain.BaseDirectory;
                var iconPath = Path.Combine(exePath, "app_icon.jpg");
                if (File.Exists(iconPath))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                    bitmap.UriSource = new Uri(iconPath);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    LogoImage.Source = bitmap;
                }
            }
            catch { }
        }

        private void TryAutoDetectPath()
        {
            try
            {
                var dirs = Directory.GetDirectories(ConfigService.Config.SourcePath);
                if (dirs.Length > 0)
                {
                    ConfigService.Config.SourcePath = dirs[0];
                }
            }
            catch { }
        }

        private async Task LoadPhotosAsync()
        {
            if (_isLoading) return;
            _isLoading = true;

            if (_isCheckMode) ExitCheckMode();

            var previousSelection = PhotoList.SelectedItem as PhotoItem;

            StatusText.Text = T("StatusScanning");
            PhotoList.SelectedItem = null;
            _photos.Clear();

            try
            {
                var sourcePath = ConfigService.Config.SourcePath;
                if (!Directory.Exists(sourcePath))
                {
                    StatusText.Text = T("StatusSourceMissing");
                    ShowNoPhotosFoundDialog();
                    return;
                }

                var files = await Task.Run(() =>
                {
                    return Directory.GetFiles(sourcePath)
                        .Where(f => Path.GetFileName(f).StartsWith("PRDR"))
                        .OrderByDescending(f => File.GetCreationTime(f))
                        .ToList();
                });

                var entries = await Task.Run(() => files.Select(PhotoService.LoadEntry).ToList());

                foreach (var entry in entries)
                {
                    var item = new PhotoItem
                    {
                        SourcePath = entry.SourcePath,
                        CachePath = entry.CachePath,
                        FileName = Path.GetFileName(entry.SourcePath),
                        FileSize = entry.FileSize,
                        LocationTitle = entry.Meta.Title,
                        GameDateTime = entry.Meta.GameDateTime,
                        RealWorldDateTime = entry.Meta.RealWorldDateTime,
                        CreatedTime = entry.CreatedTime
                    };

                    _photos.Add(item);
                    _ = item.LoadThumbnailAsync();
                }

                PhotoCountText.Text = string.Format(T("PhotoCountText"), _photos.Count);
                ExportAllBtn.IsEnabled = _photos.Count > 0;
                ExportCheckedBtn.IsEnabled = _photos.Count > 0;
                SelectAllCheck.IsChecked = false;
                UpdateCheckedCountText();
                StatusText.Text = T("StatusReady");

                if (_photos.Count > 0)
                {
                    RestoreSelection(previousSelection);
                    System.Windows.MessageBox.Show(
                        string.Format(T("ScanSuccessTitle"), _photos.Count) + "\n\n" + T("ScanSuccessSubtitle"),
                        T("InfoTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    ShowNoPhotosFoundDialog();
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = string.Format(T("StatusLoadFailedFormat"), ex.Message);
            }
            finally
            {
                _isLoading = false;
            }
        }

        private void RestoreSelection(PhotoItem? previous)
        {
            if (previous == null) return;

            var match = _photos.FirstOrDefault(p =>
                string.Equals(p.SourcePath, previous.SourcePath, StringComparison.OrdinalIgnoreCase));
            if (match != null) PhotoList.SelectedItem = match;
        }

        private void ShowNoPhotosFoundDialog()
        {
            System.Windows.MessageBox.Show(
                T("NoPhotosFoundTitle") + "\n\n" + T("NoPhotosFoundSubtitle"),
                T("WarningTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private async void OnPhotoSelected(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var token = ++_previewToken;
            var item = PhotoList.SelectedItem as PhotoItem;

            if (item == null)
            {
                EmptyPanel.Visibility = Visibility.Visible;
                PhotoPreview.Visibility = Visibility.Collapsed;
                LoadingPanel.Visibility = Visibility.Collapsed;
                PhotoPreview.Source = null;

                ExportSelectedBtn.IsEnabled = false;
                DeleteBtn.IsEnabled = false;
                PhotoInfoText.Text = T("NoPhotoSelected");
                PhotoSizeText.Text = "";
                PhotoMetaExtraText.Visibility = Visibility.Collapsed;
                return;
            }

            EmptyPanel.Visibility = Visibility.Collapsed;
            PhotoPreview.Visibility = Visibility.Visible;
            LoadingPanel.Visibility = Visibility.Visible;

            BitmapImage? bitmap = null;
            try
            {
                bitmap = await PhotoService.LoadFullImageAsync(item.CachePath);
            }
            catch { }

            if (token != _previewToken) return;

            LoadingPanel.Visibility = Visibility.Collapsed;

            if (bitmap == null)
            {
                PhotoPreview.Visibility = Visibility.Collapsed;
                EmptyPanel.Visibility = Visibility.Visible;
                System.Windows.MessageBox.Show(
                    T("FileCorruptedTitle"),
                    T("ErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            PhotoPreview.Source = bitmap;
            ExportSelectedBtn.IsEnabled = true;
            DeleteBtn.IsEnabled = true;
            PhotoInfoText.Text = BuildPhotoInfoText(item);
            PhotoSizeText.Text = item.FileSizeText;
            ApplyMetaExtraText(item);
        }

        private void OnSelectAllClick(object sender, RoutedEventArgs e)
        {
            bool selectAll = SelectAllCheck.IsChecked == true;
            foreach (var photo in _photos)
            {
                photo.IsSelected = selectAll;
            }
            UpdateCheckedCountText();
        }

        private void OnThumbClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!_isCheckMode) return;

            if (sender is FrameworkElement element && element.DataContext is PhotoItem item)
            {
                item.IsSelected = !item.IsSelected;
                UpdateCheckedCountText();

                if (_photos.Count > 0 && _photos.Any(p => !p.IsSelected))
                {
                    SelectAllCheck.IsChecked = false;
                }
            }

            e.Handled = true;
        }

        private void UpdateCheckedCountText()
        {
            var checkedCount = _photos.Count(p => p.IsSelected);
            SelectedCountText.Text = checkedCount > 0
                ? string.Format(T("SelectedCountText"), checkedCount)
                : "";
        }

        private void OnExportAllClick(object sender, RoutedEventArgs e)
        {
            if (_photos.Count == 0) return;

            var dialog = new ExportModeDialog { Owner = this };
            if (dialog.ShowDialog() != true) return;

            if (dialog.ExportAsZip)
                ExportAsZip(_photos.ToList(), dialog.GroupByLocation, dialog.TimestampMode);
            else
                ExportToFolder(_photos.ToList(), dialog.GroupByLocation, dialog.TimestampMode);
        }

        private void OnExportCheckedClick(object sender, RoutedEventArgs e)
        {
            if (!_isCheckMode)
            {
                EnterCheckMode();
                return;
            }

            var checkedPhotos = _photos.Where(p => p.IsSelected).ToList();
            ExitCheckMode();

            if (checkedPhotos.Count == 0) return;

            var dialog = new ExportModeDialog { Owner = this };
            if (dialog.ShowDialog() != true) return;

            if (dialog.ExportAsZip)
                ExportAsZip(checkedPhotos, dialog.GroupByLocation, dialog.TimestampMode);
            else
                ExportToFolder(checkedPhotos, dialog.GroupByLocation, dialog.TimestampMode);
        }

        private void EnterCheckMode()
        {
            _isCheckMode = true;
            ExportCheckedBtn.Content = T("ExportCheckedBtnActive");
            ExportCheckedBtn.Style = (Style)FindResource("PrimaryButton");
            SelectAllCheck.Visibility = Visibility.Visible;
            StatusText.Text = T("CheckModeHint");

            ExportAllBtn.IsEnabled = false;
            ExportSelectedBtn.IsEnabled = false;
            DeleteBtn.IsEnabled = false;
            RefreshBtn.IsEnabled = false;
            SelectSourceBtn.IsEnabled = false;
        }

        private void ExitCheckMode()
        {
            _isCheckMode = false;
            ExportCheckedBtn.Content = T("ExportCheckedBtn");
            ExportCheckedBtn.Style = (Style)FindResource("AppButton");
            SelectAllCheck.Visibility = Visibility.Collapsed;

            foreach (var photo in _photos)
            {
                photo.IsSelected = false;
            }
            SelectAllCheck.IsChecked = false;
            UpdateCheckedCountText();
            StatusText.Text = T("StatusReady");

            ExportAllBtn.IsEnabled = _photos.Count > 0;
            RefreshBtn.IsEnabled = true;
            SelectSourceBtn.IsEnabled = true;
            bool hasPreviewSelection = PhotoList.SelectedItem is PhotoItem;
            ExportSelectedBtn.IsEnabled = hasPreviewSelection;
            DeleteBtn.IsEnabled = hasPreviewSelection;
        }

        /// <summary>同批次内重名自动加 _2、_3 后缀，避免互相覆盖。</summary>
        private Dictionary<PhotoItem, string> BuildExportNames(List<PhotoItem> photos, bool groupByLocation, bool useZipSeparator, string timestampMode)
        {
            var unknownLabel = T("UnknownLocationFolder");
            var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new Dictionary<PhotoItem, string>();
            var separator = useZipSeparator ? "/" : Path.DirectorySeparatorChar.ToString();

            foreach (var item in photos)
            {
                var dir = groupByLocation ? item.GetLocationFolderName(unknownLabel) : "";
                var baseName = item.GetExportBaseName(unknownLabel, timestampMode);

                var finalName = baseName;
                var counter = 2;
                while (!usedKeys.Add($"{dir}{separator}{finalName}".ToLowerInvariant()))
                {
                    finalName = $"{baseName}_{counter}";
                    counter++;
                }

                var relativePath = string.IsNullOrEmpty(dir) ? $"{finalName}.jpg" : $"{dir}{separator}{finalName}.jpg";
                result[item] = relativePath;
            }

            return result;
        }

        private static void ApplyCaptureTimestamp(string filePath, PhotoItem item, string timestampMode)
        {
            if (timestampMode != "RealTime") return;

            if (item.RealWorldDateTime == null && item.CreatedTime == default) return;

            try { File.SetCreationTime(filePath, item.GetExportTimestamp(timestampMode)); } catch { }
        }

        private void ExportAsZip(List<PhotoItem> photos, bool groupByLocation, string timestampMode)
        {
            using var sfd = new SaveFileDialog
            {
                Title = T("SaveZipTitle"),
                FileName = string.Format(T("SaveZipDefaultName"), DateTime.Now.ToString("yyyyMMdd_HHmmss")),
                Filter = T("SaveZipFilter")
            };

            if (sfd.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

            if (!IsExportPathValid(sfd.FileName))
            {
                ShowInvalidExportPathDialog();
                return;
            }

            var entryNameByItem = BuildExportNames(photos, groupByLocation, useZipSeparator: true, timestampMode);

            var total = photos.Count;
            var success = 0;
            var fail = 0;

            try
            {
                using (var archive = ZipFile.Open(sfd.FileName, ZipArchiveMode.Create))
                {
                    for (int i = 0; i < photos.Count; i++)
                    {
                        var item = photos[i];
                        StatusText.Text = T("StatusExporting") + $" ({i + 1}/{total})";
                        System.Windows.Forms.Application.DoEvents();

                        try
                        {
                            var entry = archive.CreateEntryFromFile(item.CachePath, entryNameByItem[item]);

                            // ZIP 条目时间戳只接受 1980–2107，越界会抛异常把这条误记成失败
                            if (timestampMode == "RealTime" && (item.RealWorldDateTime != null || item.CreatedTime != default))
                            {
                                var stamp = item.GetExportTimestamp(timestampMode);
                                if (stamp.Year >= 1980 && stamp.Year <= 2107)
                                {
                                    entry.LastWriteTime = new DateTimeOffset(stamp);
                                }
                            }
                            success++;
                        }
                        catch { fail++; }
                    }
                }

                StatusText.Text = T("StatusReady");
                string zipSummary = LocalizationService.CurrentLanguage == AppLanguage.Chinese
                    ? $"成功：{success} 帧 / 失手：{fail} 帧\n安放之处：{sfd.FileName}"
                    : $"Succeeded: {success} / Failed: {fail}\nDelivered to: {sfd.FileName}";
                System.Windows.MessageBox.Show(
                    T("ExportSuccessTitle") + "\n\n" + T("ExportSuccessSubtitle") + "\n\n" + zipSummary,
                    T("ExportResultTitle"),
                    MessageBoxButton.OK,
                    fail > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

                if (success > 0)
                {
                    OpenExplorerAndSelectFile(sfd.FileName);
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = T("StatusReady");
                System.Windows.MessageBox.Show(
                    string.Format(T("ExportFailedMessage"), ex.Message),
                    T("ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportToFolder(List<PhotoItem> photos, bool groupByLocation, string timestampMode)
        {
            using var fbd = new FolderBrowserDialog { Description = T("SelectFolderTitle") };
            if (fbd.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

            if (!Directory.Exists(fbd.SelectedPath))
            {
                ShowInvalidExportPathDialog();
                return;
            }

            var relativePathByItem = BuildExportNames(photos, groupByLocation, useZipSeparator: false, timestampMode);

            var total = photos.Count;
            var success = 0;
            var fail = 0;
            var overwrite = false;

            var existing = photos
                .Select(p => Path.Combine(fbd.SelectedPath, relativePathByItem[p]))
                .Where(File.Exists)
                .ToList();

            if (existing.Count > 0)
            {
                var result = System.Windows.MessageBox.Show(
                    string.Format(T("OverwriteConfirmMessage"), existing.Count),
                    T("OverwriteConfirmTitle"),
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Cancel) return;
                overwrite = result == MessageBoxResult.Yes;
            }

            for (int i = 0; i < photos.Count; i++)
            {
                var item = photos[i];
                StatusText.Text = T("StatusExporting") + $" ({i + 1}/{total})";
                System.Windows.Forms.Application.DoEvents();

                try
                {
                    var target = Path.Combine(fbd.SelectedPath, relativePathByItem[item]);
                    var targetDir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(targetDir)) Directory.CreateDirectory(targetDir);

                    // 不覆盖时跳过已存在的帧；直接 File.Copy 会抛异常，被记成导出失败
                    if (!overwrite && File.Exists(target)) continue;

                    File.Copy(item.CachePath, target, overwrite);
                    ApplyCaptureTimestamp(target, item, timestampMode);
                    success++;
                }
                catch { fail++; }
            }

            StatusText.Text = T("StatusReady");
            string folderSummary = LocalizationService.CurrentLanguage == AppLanguage.Chinese
                ? $"成功：{success} 帧 / 失手：{fail} 帧\n安放之处：{fbd.SelectedPath}"
                : $"Succeeded: {success} / Failed: {fail}\nDelivered to: {fbd.SelectedPath}";
            System.Windows.MessageBox.Show(
                T("ExportSuccessTitle") + "\n\n" + T("ExportSuccessSubtitle") + "\n\n" + folderSummary,
                T("ExportResultTitle"),
                MessageBoxButton.OK,
                fail > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

            if (success > 0)
            {
                OpenExplorerFolder(fbd.SelectedPath);
            }
        }

        private void OnExportSelectedClick(object sender, RoutedEventArgs e)
        {
            if (PhotoList.SelectedItem is not PhotoItem item) return;

            var dialog = new ExportModeDialog { Owner = this, IsSingleMode = true };
            if (dialog.ShowDialog() != true) return;

            var defaultName = item.GetExportBaseName(T("UnknownLocationFolder"), dialog.TimestampMode) + ".jpg";

            using var sfd = new SaveFileDialog
            {
                Title = T("SaveSingleTitle"),
                FileName = defaultName,
                Filter = T("SaveSingleFilter")
            };

            if (sfd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                if (!IsExportPathValid(sfd.FileName))
                {
                    ShowInvalidExportPathDialog();
                    return;
                }

                try
                {
                    File.Copy(item.CachePath, sfd.FileName, true);
                    ApplyCaptureTimestamp(sfd.FileName, item, dialog.TimestampMode);

                    System.Windows.MessageBox.Show(
                        T("ExportSuccessTitle") + "\n\n" + T("ExportSuccessSubtitle"),
                        T("InfoTitle"), MessageBoxButton.OK, MessageBoxImage.Information);

                    OpenExplorerAndSelectFile(sfd.FileName);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(
                        string.Format(T("ExportSingleFailed"), ex.Message),
                        T("ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private static bool IsExportPathValid(string fullFilePath)
        {
            try
            {
                var dir = Path.GetDirectoryName(fullFilePath);
                return !string.IsNullOrEmpty(dir) && Directory.Exists(dir);
            }
            catch
            {
                return false;
            }
        }

        private void ShowInvalidExportPathDialog()
        {
            System.Windows.MessageBox.Show(
                T("InvalidExportPathTitle") + "\n\n" + T("InvalidExportPathSubtitle"),
                T("WarningTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private static void OpenExplorerAndSelectFile(string fullFilePath)
        {
            try
            {
                if (!File.Exists(fullFilePath)) return;
                Process.Start("explorer.exe", $"/select,\"{fullFilePath}\"");
            }
            catch
            {
            }
        }

        private static void OpenExplorerFolder(string folderPath)
        {
            try
            {
                if (!Directory.Exists(folderPath)) return;
                Process.Start("explorer.exe", $"\"{folderPath}\"");
            }
            catch
            {
            }
        }

        private void OnDeleteClick(object sender, RoutedEventArgs e)
        {
            if (PhotoList.SelectedItem is not PhotoItem item) return;

            var result = System.Windows.MessageBox.Show(
                string.Format(T("DeleteConfirmMessage"), item.FileName),
                T("DeleteConfirmTitle"),
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.OK) return;

            try
            {
                FileSystem.DeleteFile(item.SourcePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                if (File.Exists(item.CachePath)) File.Delete(item.CachePath);

                _photos.Remove(item);
                PhotoCountText.Text = string.Format(T("PhotoCountText"), _photos.Count);
                ExportAllBtn.IsEnabled = _photos.Count > 0;
                ExportCheckedBtn.IsEnabled = _photos.Count > 0;
                UpdateCheckedCountText();

                if (_photos.Count == 0 && _isCheckMode) ExitCheckMode();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    string.Format(T("DeleteFailedMessage"), ex.Message),
                    T("ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            await LoadPhotosAsync();
        }

        private async void OnSelectSourceClick(object sender, RoutedEventArgs e)
        {
            using var fbd = new FolderBrowserDialog
            {
                Description = T("SelectSourceFolderTitle"),
                InitialDirectory = ConfigService.Config.SourcePath
            };

            if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                ConfigService.Config.SourcePath = fbd.SelectedPath;
                await LoadPhotosAsync();
            }
        }

        private void OnAboutClick(object sender, RoutedEventArgs e)
        {
            new AboutWindow { Owner = this }.ShowDialog();
        }
    }
}
