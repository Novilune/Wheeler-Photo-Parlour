using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace WheelerPhotoParlour.Services
{
    public class PhotoMetaInfo
    {
        public string? Title { get; set; }
        public DateTime? GameDateTime { get; set; }
        public DateTime? RealWorldDateTime { get; set; }
    }

    public sealed class PhotoEntry
    {
        public string SourcePath { get; init; } = "";
        public string CachePath { get; init; } = "";
        public long FileSize { get; init; }
        public DateTime CreatedTime { get; init; }
        public PhotoMetaInfo Meta { get; init; } = new();
    }

    public static class PhotoService
    {
        private static readonly string CacheDir = Path.Combine(Path.GetTempPath(), "WheelerPhotoParlour", "Cache");
        private static readonly ConcurrentDictionary<string, BitmapImage> ThumbnailCache = new();

        // 大量照片同时起任务会打满线程池，限定并发
        private static readonly SemaphoreSlim ThumbGate = new(4);

        public static void InitCache()
        {
            Directory.CreateDirectory(CacheDir);
        }

        public static void PruneCache(TimeSpan maxAge)
        {
            try
            {
                var limit = DateTime.Now - maxAge;
                foreach (var file in Directory.EnumerateFiles(CacheDir, "*.jpg"))
                {
                    if (File.GetLastWriteTime(file) < limit) File.Delete(file);
                }
            }
            catch { }
        }

        public static void ClearCache() => ThumbnailCache.Clear();

        // 缓存名含源路径哈希与写入时间：同名不同目录的照片不会共用缓存，源文件被替换后旧缓存自动失效
        public static string GetCachePath(string sourcePath)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath)))[..8];

            long stamp = 0;
            try { stamp = File.GetLastWriteTimeUtc(sourcePath).Ticks; } catch { }

            return Path.Combine(CacheDir, $"{Path.GetFileNameWithoutExtension(sourcePath)}_{hash}_{stamp}.jpg");
        }

        public static PhotoEntry LoadEntry(string sourcePath)
        {
            var cachePath = GetCachePath(sourcePath);

            byte[] bytes;
            try { bytes = File.ReadAllBytes(sourcePath); }
            catch { bytes = Array.Empty<byte>(); }

            if (bytes.Length > 0 && !File.Exists(cachePath))
            {
                WriteJpegSlice(bytes, cachePath);
            }

            return new PhotoEntry
            {
                SourcePath = sourcePath,
                CachePath = cachePath,
                FileSize = bytes.Length,
                CreatedTime = GetTrustworthyRealTime(sourcePath),
                Meta = bytes.Length >= 16 ? ExtractMeta(bytes, Path.GetFileName(sourcePath)) : new PhotoMetaInfo()
            };
        }

        // PRDR 文件结构："JPEG" + 长度 + 图片数据，随后 "JSON" + 长度 + JSON，
        // 再 "TITL" + 长度 + UTF-8 地点名，以 "JEND" 结尾。

        // 声明长度上限，真实样本 TITL=256、JSON=3072；超出视为解析跑偏
        private const int MaxDeclaredBufferBytes = 8192;

        private static readonly byte[] TitleMarker = Encoding.ASCII.GetBytes("TITL");
        private static readonly byte[] JsonMarker = Encoding.ASCII.GetBytes("JSON");
        private static readonly byte[] JpegMarker = Encoding.ASCII.GetBytes("JPEG");
        private static readonly byte[] JpegSoi = { 0xFF, 0xD8, 0xFF };

        private static readonly Regex RealWorldDateTimeRegex = new(@"(\d{1,2})/(\d{1,2})/(\d{2,4})\s+(\d{1,2}):(\d{2}):(\d{2})", RegexOptions.Compiled);

        /// <summary>截掉私有文件头只留 JPEG 数据。按 SOI 定位，找不到才退回实测的 300 字节偏移。</summary>
        private static void WriteJpegSlice(byte[] bytes, string cachePath)
        {
            try
            {
                var start = FindMarker(bytes, JpegSoi, 0, Math.Min(bytes.Length, 4096));
                if (start < 0) start = 300;
                if (start >= bytes.Length) return;

                File.WriteAllBytes(cachePath, bytes[start..]);
            }
            catch { }
        }

        private static DateTime GetTrustworthyRealTime(string filePath)
        {
            try
            {
                var creationTime = File.GetCreationTime(filePath);
                if (creationTime != default && creationTime.Year >= 2010) return creationTime;

                var lastWriteTime = File.GetLastWriteTime(filePath);
                if (lastWriteTime != default && lastWriteTime.Year >= 2010) return lastWriteTime;
            }
            catch { }

            return default;
        }

        private static PhotoMetaInfo ExtractMeta(byte[] bytes, string fileName)
        {
            var result = new PhotoMetaInfo();

            try
            {
                result.Title = TryDecodeMarkerText(bytes, TitleMarker, fileName, "TITL(地点)");
                result.GameDateTime = TryParseGameDateTime(bytes, fileName);
                result.RealWorldDateTime = TryParseRealWorldDateTime(bytes, fileName);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: 解析异常 {ex.Message}");
            }

            return result;
        }

        /// <summary>真实世界时间以 UTF-16LE 存在文件头区，故只在 JPEG 标记之前搜索。</summary>
        private static DateTime? TryParseRealWorldDateTime(byte[] bytes, string fileName)
        {
            try
            {
                var jpegIndex = FindMarker(bytes, JpegMarker, 0, bytes.Length);
                if (jpegIndex < 0)
                {
                    Debug.WriteLine($"[PhotoMeta] {fileName}: 未找到 JPEG 标记，无法解析真实世界时间");
                    return null;
                }

                var searchEnd = Math.Min(jpegIndex, bytes.Length);
                var headerText = Encoding.Unicode.GetString(bytes, 0, searchEnd);

                var match = RealWorldDateTimeRegex.Match(headerText);
                if (!match.Success)
                {
                    Debug.WriteLine($"[PhotoMeta] {fileName}: 未在文件头中匹配到真实世界时间");
                    return null;
                }

                var month = int.Parse(match.Groups[1].Value);
                var day = int.Parse(match.Groups[2].Value);
                var year = int.Parse(match.Groups[3].Value);
                if (year < 100) year += 2000;
                var hour = int.Parse(match.Groups[4].Value);
                var minute = int.Parse(match.Groups[5].Value);
                var second = int.Parse(match.Groups[6].Value);

                var realTime = new DateTime(year, month, day, hour, minute, second);
                Debug.WriteLine($"[PhotoMeta] {fileName}: 解析出真实世界时间 {realTime:yyyy-MM-dd HH:mm:ss}");
                return realTime;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: 真实世界时间解析失败 {ex.Message}");
                return null;
            }
        }

        private static string? TryDecodeMarkerText(byte[] bytes, byte[] marker, string fileName, string label)
        {
            var markerIndex = FindMarker(bytes, marker, 0, bytes.Length);
            if (markerIndex < 0)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: 未找到 {label} 标记");
                return null;
            }

            var afterMarker = markerIndex + marker.Length;
            if (afterMarker + 4 > bytes.Length)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: {label} 标记后字节不足，无法读取长度字段");
                return null;
            }

            var declaredLen = BitConverter.ToUInt32(bytes, afterMarker);
            var textStart = afterMarker + 4;

            if (declaredLen == 0 || declaredLen > MaxDeclaredBufferBytes || textStart + declaredLen > bytes.Length)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: {label} 缓冲区容量异常（{declaredLen}），跳过");
                return null;
            }

            var candidate = DecodeAndSanitizeText(bytes, textStart, (int)declaredLen);
            if (candidate != null)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: {label} 命中，offset={markerIndex}，缓冲区容量={declaredLen}，结果=\"{candidate}\"");
            }
            else
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: {label} 缓冲区为空或不含有效文字");
            }
            return candidate;
        }

        private static DateTime? TryParseGameDateTime(byte[] bytes, string fileName)
        {
            var markerIndex = FindMarker(bytes, JsonMarker, 0, bytes.Length);
            if (markerIndex < 0)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: 未找到 JSON 标记，无法解析游戏内时间");
                return null;
            }

            var afterMarker = markerIndex + JsonMarker.Length;
            if (afterMarker + 4 > bytes.Length) return null;

            var declaredLen = BitConverter.ToUInt32(bytes, afterMarker);
            var textStart = afterMarker + 4;
            if (declaredLen == 0 || declaredLen > MaxDeclaredBufferBytes * 8 || textStart + declaredLen > bytes.Length)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: JSON 缓冲区容量异常（{declaredLen}），跳过");
                return null;
            }

            try
            {
                var nullIndex = Array.IndexOf<byte>(bytes, 0, textStart, (int)declaredLen);
                var actualLen = nullIndex >= 0 ? nullIndex - textStart : (int)declaredLen;
                if (actualLen <= 0) return null;

                using var doc = JsonDocument.Parse(bytes.AsMemory(textStart, actualLen));
                if (!doc.RootElement.TryGetProperty("time", out var timeElement))
                {
                    Debug.WriteLine($"[PhotoMeta] {fileName}: JSON 中没有 time 字段");
                    return null;
                }

                var year = timeElement.GetProperty("year").GetInt32();
                var month = timeElement.GetProperty("month").GetInt32();
                var day = timeElement.GetProperty("day").GetInt32();
                var hour = timeElement.GetProperty("hour").GetInt32();
                var minute = timeElement.GetProperty("minute").GetInt32();
                var second = timeElement.GetProperty("second").GetInt32();

                var gameTime = new DateTime(year, month, day, hour, minute, second);
                Debug.WriteLine($"[PhotoMeta] {fileName}: 解析出游戏内时间 {gameTime:yyyy-MM-dd HH:mm:ss}");
                return gameTime;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PhotoMeta] {fileName}: JSON/游戏内时间解析失败 {ex.Message}");
                return null;
            }
        }

        private static string? DecodeAndSanitizeText(byte[] bytes, int start, int length)
        {
            try
            {
                var nullIndex = Array.IndexOf<byte>(bytes, 0, start, length);
                var actualLen = nullIndex >= 0 ? nullIndex - start : length;
                if (actualLen <= 0) return null;

                var text = Encoding.UTF8.GetString(bytes, start, actualLen).Trim();
                if (string.IsNullOrWhiteSpace(text)) return null;

                // 无字母（覆盖中英文）或含控制字符，说明长度字段偏移算错，读到了填充或二进制噪音
                if (!text.Any(c => char.IsLetter(c))) return null;
                if (text.Any(c => char.IsControl(c))) return null;

                return text;
            }
            catch
            {
                return null;
            }
        }

        private static int FindMarker(byte[] haystack, byte[] marker, int start, int end)
        {
            var searchEnd = Math.Min(end, haystack.Length) - marker.Length;
            for (int i = Math.Max(0, start); i <= searchEnd; i++)
            {
                var matched = true;
                for (int j = 0; j < marker.Length; j++)
                {
                    if (haystack[i + j] != marker[j]) { matched = false; break; }
                }
                if (matched) return i;
            }
            return -1;
        }

        public static string SanitizeForFileSystem(string input, int maxLength = 40)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";

            var invalidChars = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(input.Length);
            foreach (var c in input)
            {
                sb.Append(invalidChars.Contains(c) ? '_' : c);
            }

            var cleaned = sb.ToString().Trim().TrimEnd('.', ' ');
            while (cleaned.Contains("  ")) cleaned = cleaned.Replace("  ", " ");

            if (cleaned.Length > maxLength) cleaned = cleaned.Substring(0, maxLength).TrimEnd();
            return cleaned;
        }

        public static async Task<BitmapImage?> LoadThumbnailAsync(string imagePath, int width, int height)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
                return null;

            var key = $"{imagePath}_{width}x{height}";
            if (ThumbnailCache.TryGetValue(key, out var cached))
                return cached;

            await ThumbGate.WaitAsync();
            try
            {
                var bitmap = await Task.Run(() =>
                {
                    var bmp = new BitmapImage();
                    using var stream = File.OpenRead(imagePath);
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = width;
                    bmp.DecodePixelHeight = height;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                });

                ThumbnailCache[key] = bitmap;
                return bitmap;
            }
            catch
            {
                return null;
            }
            finally
            {
                ThumbGate.Release();
            }
        }

        public static async Task<BitmapImage?> LoadFullImageAsync(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
                return null;

            try
            {
                return await Task.Run(() =>
                {
                    var bmp = new BitmapImage();
                    using var stream = File.OpenRead(imagePath);
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                });
            }
            catch
            {
                return null;
            }
        }
    }
}
