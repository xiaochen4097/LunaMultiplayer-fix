using ByteSizeLib;
using LmpCommon.Message.Data.Screenshot;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using StbImageSharp;
using StbImageWriteSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Server.System
{
    public class ScreenshotSystem
    {
        private const string SmallFilePrefix = "small_";
        private const int MiniatureMaxSize = 120;
        public static readonly string ScreenshotPath = Path.Combine(ServerContext.UniverseDirectory, "Screenshots");

        private static readonly ConcurrentDictionary<string, DateTime> LastUploadRequest = new ConcurrentDictionary<string, DateTime>();

        #region Public Methods

        internal static bool IsSafeFolderName(string folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName)) return false;
            if (folderName == "." || folderName.Contains("..")) return false;
            if (folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            if (folderName.Contains("/") || folderName.Contains("\\")) return false;

            try
            {
                var basePath = Path.GetFullPath(ScreenshotPath);
                var combinedPath = Path.GetFullPath(Path.Combine(basePath, folderName));
                var baseWithSeparator = basePath.EndsWith(Path.DirectorySeparatorChar.ToString())
                    ? basePath
                    : basePath + Path.DirectorySeparatorChar;
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return combinedPath.StartsWith(baseWithSeparator, comparison) && combinedPath.Length > baseWithSeparator.Length;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Saves a received screenshot and creates the miniature
        /// </summary>
        public static void SaveScreenshot(ClientStructure client, ScreenshotDataMsgData data)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    if (!IsSafeFolderName(client.PlayerName))
                    {
                        LunaLog.Warning($"Rejecting screenshot from player with unsafe folder name '{client.PlayerName}'");
                        return;
                    }

                    var playerFolder = Path.Combine(ScreenshotPath, client.PlayerName);
                    if (!Directory.Exists(playerFolder))
                    {
                        Directory.CreateDirectory(playerFolder);
                    }

                    var lastTime = LastUploadRequest.GetOrAdd(client.PlayerName, DateTime.MinValue);
                    if (DateTime.Now - lastTime > TimeSpan.FromMilliseconds(ScreenshotSettings.SettingsStore.MinScreenshotIntervalMs))
                    {
                        LastUploadRequest.AddOrUpdate(client.PlayerName, DateTime.Now, (key, existingVal) => DateTime.Now);
                        if (data.Screenshot.DateTaken == 0) data.Screenshot.DateTaken = LunaNetworkTime.UtcNow.ToBinary();
                        var fileName = $"{data.Screenshot.DateTaken}.png";
                        var fullPath = Path.Combine(playerFolder, fileName);
                        if (!FileHandler.FileExists(fullPath))
                        {
                            byte[] scaledImageData;
                            try
                            {
                                scaledImageData = ScaleImage(data.Screenshot.Data, data.Screenshot.NumBytes,
                                    ScreenshotSettings.SettingsStore.MaxScreenshotWidth,
                                    ScreenshotSettings.SettingsStore.MaxScreenshotHeight);
                            }
                            catch (Exception e) when (e is InvalidDataException || e is ArgumentException)
                            {
                                LunaLog.Warning($"Rejecting invalid screenshot {fileName} from: {client.PlayerName}: {e.Message}");
                                return;
                            }

                            LunaLog.Normal($"Saving screenshot {fileName} ({ByteSize.FromBytes(data.Screenshot.NumBytes).KiloBytes}{ByteSize.KiloByteSymbol}) from: {client.PlayerName}.");
                            FileHandler.CreateFile(fullPath, scaledImageData, scaledImageData.Length);
                            CreateMiniature(fullPath);
                            SendNotification(client.PlayerName);
                        }
                        else
                        {
                            LunaLog.Warning($"{client.PlayerName} tried to overwrite a screenshot!");
                            return;
                        }
                    }
                    else
                    {
                        LunaLog.Warning($"{client.PlayerName} is sending screenshots too fast!");
                        return;
                    }

                    //Remove oldest screenshots if the player has too many
                    RemovePlayerOldestScreenshots(playerFolder);

                    //Checks if we are above the max folders limit
                    CheckMaxFolders();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error saving screenshot from {client?.PlayerName}: {e}");
                }
            });
        }

        /// <summary>
        /// Send the screenshot folders that exist on the server
        /// </summary>
        public static void SendScreenshotFolders(ClientStructure client)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<ScreenshotFoldersReplyMsgData>();
                    msgData.Folders = Directory.GetDirectories(ScreenshotPath).Select(d => new DirectoryInfo(d).Name).ToArray();
                    msgData.NumFolders = msgData.Folders.Length;

                    MessageQueuer.SendToClient<ScreenshotSrvMsg>(client, msgData);
                    if (msgData.NumFolders > 0)
                        LunaLog.Debug($"Sending {msgData.NumFolders} screenshot folders to: {client.PlayerName}");
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error sending screenshot folders to {client?.PlayerName}: {e}");
                }
            });
        }

        /// <summary>
        /// Sends the screenshots in a folder
        /// </summary>
        public static void SendScreenshotList(ClientStructure client, ScreenshotListRequestMsgData data)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    var screenshots = new List<ScreenshotInfo>();
                    var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<ScreenshotListReplyMsgData>();
                    msgData.FolderName = data.FolderName ?? string.Empty;
                    msgData.Screenshots = screenshots.ToArray();
                    msgData.NumScreenshots = 0;

                    if (!IsSafeFolderName(data.FolderName))
                    {
                        LunaLog.Warning($"Rejecting screenshot list request with unsafe folder name '{data.FolderName}' from: {client.PlayerName}");
                        MessageQueuer.SendToClient<ScreenshotSrvMsg>(client, msgData);
                        return;
                    }

                    var folder = Path.Combine(ScreenshotPath, data.FolderName);
                    if (!Directory.Exists(folder))
                    {
                        MessageQueuer.SendToClient<ScreenshotSrvMsg>(client, msgData);
                        return;
                    }

                    foreach (var file in Directory.GetFiles(folder).Where(f => Path.GetFileNameWithoutExtension(f).StartsWith(SmallFilePrefix)))
                    {
                        try
                        {
                            var datePart = Path.GetFileNameWithoutExtension(file).Substring(SmallFilePrefix.Length);
                            if (!long.TryParse(datePart, out var dateTaken))
                                continue;

                            if (data.AlreadyOwnedPhotoIds != null && data.AlreadyOwnedPhotoIds.Contains(dateTaken))
                                continue;

                            if (!TryReadImageDimensions(file, out var width, out var height))
                            {
                                LunaLog.Warning($"Skipping corrupted screenshot file '{file}' from folder '{data.FolderName}'");
                                continue;
                            }

                            var contents = File.ReadAllBytes(file);
                            screenshots.Add(new ScreenshotInfo
                            {
                                Data = contents,
                                DateTaken = dateTaken,
                                NumBytes = contents.Length,
                                Height = height,
                                Width = width,
                                FolderName = data.FolderName,
                            });
                        }
                        catch (Exception e)
                        {
                            LunaLog.Warning($"Skipping unreadable screenshot file '{file}' from folder '{data.FolderName}': {e.Message}");
                        }
                    }

                    msgData.FolderName = data.FolderName;
                    msgData.Screenshots = screenshots.ToArray();
                    msgData.NumScreenshots = screenshots.Count;

                    MessageQueuer.SendToClient<ScreenshotSrvMsg>(client, msgData);
                    if (msgData.NumScreenshots > 0)
                        LunaLog.Debug($"Sending {msgData.NumScreenshots} ({data.FolderName}) screenshots to: {client.PlayerName}");
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error sending screenshot list to {client?.PlayerName}: {e}");
                }
            });
        }

        /// <summary>
        /// Sends the requested screenshot
        /// </summary>
        public static void SendScreenshot(ClientStructure client, ScreenshotDownloadRequestMsgData data)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    if (!IsSafeFolderName(data.FolderName))
                    {
                        LunaLog.Warning($"Rejecting screenshot download request with unsafe folder name '{data.FolderName}' from: {client.PlayerName}");
                        return;
                    }

                    var file = Path.Combine(ScreenshotPath, data.FolderName, $"{data.DateTaken}.png");
                    if (File.Exists(file))
                    {
                        if (!TryReadImageDimensions(file, out var width, out var height))
                        {
                            LunaLog.Warning($"Screenshot file '{file}' is corrupted or unsupported, skipping download request");
                            return;
                        }

                        var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<ScreenshotDataMsgData>();
                        msgData.Screenshot.DateTaken = data.DateTaken;
                        msgData.Screenshot.Data = File.ReadAllBytes(file);
                        msgData.Screenshot.NumBytes = msgData.Screenshot.Data.Length;
                        msgData.Screenshot.Height = height;
                        msgData.Screenshot.Width = width;
                        msgData.Screenshot.FolderName = data.FolderName;

                        LunaLog.Debug($"Sending screenshot ({ByteSize.FromBytes(msgData.Screenshot.NumBytes).KiloBytes}{ByteSize.KiloByteSymbol}): {data.DateTaken} to: {client.PlayerName}.");
                        MessageQueuer.SendToClient<ScreenshotSrvMsg>(client, msgData);
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error sending screenshot to {client?.PlayerName}: {e}");
                }
            });
        }

        #endregion

        #region Private methods

        /// <summary>
        /// Sends a notification of new screenshot to all players
        /// </summary>
        private static void SendNotification(string folderName)
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<ScreenshotNotificationMsgData>();
            msgData.FolderName = folderName;

            MessageQueuer.SendToAllClients<ScreenshotSrvMsg>(msgData);
        }

        /// <summary>
        /// Checks if we have too many player folders and if so, it deletes the oldest one
        /// </summary>
        private static void CheckMaxFolders()
        {
            while (Directory.GetDirectories(ScreenshotPath).Length > ScreenshotSettings.SettingsStore.MaxScreenshotsFolders)
            {
                var oldestFolder = Directory.GetDirectories(ScreenshotPath).Select(d => new DirectoryInfo(d)).OrderBy(d => d.LastWriteTime).FirstOrDefault();
                if (oldestFolder != null)
                {
                    LunaLog.Debug($"Removing oldest screenshot folder {oldestFolder.Name}");
                    Directory.Delete(oldestFolder.FullName, true);
                }
            }
        }

        /// <summary>
        /// If the player has too many screenshots this method will remove the oldest ones
        /// </summary>
        private static void RemovePlayerOldestScreenshots(string playerFolder)
        {
            while (new DirectoryInfo(playerFolder).GetFiles().Where(f => !f.Name.StartsWith(SmallFilePrefix)).Count() > ScreenshotSettings.SettingsStore.MaxScreenshotsPerUser)
            {
                var oldestScreenshot = new DirectoryInfo(playerFolder).GetFiles().Where(f => !f.Name.StartsWith(SmallFilePrefix)).OrderBy(f => f.LastWriteTime).FirstOrDefault();
                if (oldestScreenshot != null)
                {
                    LunaLog.Debug($"Deleting old screenshot {oldestScreenshot.FullName}");
                    File.Delete(oldestScreenshot.FullName);
                    var smallPath = Path.Combine(playerFolder, SmallFilePrefix + oldestScreenshot.Name);
                    if (File.Exists(smallPath))
                        File.Delete(smallPath);
                }
            }
        }

        /// <summary>
        /// Reads only the image header to obtain the dimensions without decoding the whole image
        /// </summary>
        internal static bool TryReadImageDimensions(string filePath, out ushort width, out ushort height)
        {
            width = 0;
            height = 0;

            try
            {
                using (var stream = File.OpenRead(filePath))
                {
                    var info = ImageInfo.FromStream(stream);
                    if (!info.HasValue || info.Value.Width <= 0 || info.Value.Height <= 0 ||
                        info.Value.Width > ushort.MaxValue || info.Value.Height > ushort.MaxValue)
                        return false;

                    width = (ushort)info.Value.Width;
                    height = (ushort)info.Value.Height;
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Creates a miniature of 120x120 pixels of the given picture
        /// </summary>
        internal static void CreateMiniature(string path)
        {
            ImageResult image;
            using (var stream = new MemoryStream(File.ReadAllBytes(path), false))
            {
                image = ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            }

            if (image == null || image.Width <= 0 || image.Height <= 0 || image.Data == null)
                throw new InvalidDataException($"Could not decode screenshot image '{path}'.");

            var targetWidth = image.Width;
            var targetHeight = image.Height;
            if (targetWidth > MiniatureMaxSize || targetHeight > MiniatureMaxSize)
            {
                var ratio = Math.Min((double)MiniatureMaxSize / targetWidth, (double)MiniatureMaxSize / targetHeight);
                targetWidth = Math.Max(1, (int)(targetWidth * ratio));
                targetHeight = Math.Max(1, (int)(targetHeight * ratio));
            }

            var rgba = targetWidth == image.Width && targetHeight == image.Height
                ? image.Data
                : ResizeRgba(image.Data, image.Width, image.Height, targetWidth, targetHeight);

            byte[] pngBytes;
            using (var outputStream = new MemoryStream())
            {
                var writer = new ImageWriter();
                writer.WritePng(rgba, targetWidth, targetHeight, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, outputStream);
                pngBytes = outputStream.ToArray();
            }

            var fileName = Path.GetFileName(path);
            var smallFilePath = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, $"{SmallFilePrefix}{fileName}");
            FileHandler.WriteToFile(smallFilePath, pngBytes, pngBytes.Length);
        }

        /// <summary>
        /// Scales an image in byte array
        /// </summary>
        internal static byte[] ScaleImage(byte[] data, int numBytes, int maxWidth, int maxHeight)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (numBytes <= 0 || numBytes > data.Length)
                throw new ArgumentOutOfRangeException(nameof(numBytes), "Number of bytes must be greater than zero and not exceed the data length.");
            if (maxWidth <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxWidth), "Maximum width must be greater than zero.");
            if (maxHeight <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxHeight), "Maximum height must be greater than zero.");

            ImageInfo? info;
            try
            {
                using (var infoStream = new MemoryStream(data, 0, numBytes, false))
                {
                    info = ImageInfo.FromStream(infoStream);
                }
            }
            catch (Exception e)
            {
                throw new InvalidDataException("The image data is invalid or uses an unsupported format.", e);
            }

            if (!info.HasValue || info.Value.Width <= 0 || info.Value.Height <= 0)
                throw new InvalidDataException("The image data is invalid or uses an unsupported format.");

            if (info.Value.Width <= maxWidth && info.Value.Height <= maxHeight)
            {
                var copy = new byte[numBytes];
                Buffer.BlockCopy(data, 0, copy, 0, numBytes);
                return copy;
            }

            ImageResult image;
            try
            {
                using (var imageStream = new MemoryStream(data, 0, numBytes, false))
                {
                    image = ImageResult.FromStream(imageStream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
                }
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new InvalidDataException("The image data could not be decoded.", e);
            }

            if (image == null || image.Width <= 0 || image.Height <= 0 || image.Data == null)
                throw new InvalidDataException("The image data could not be decoded.");

            var ratioX = (double)maxWidth / image.Width;
            var ratioY = (double)maxHeight / image.Height;
            var ratio = Math.Min(ratioX, ratioY);

            var newWidth = Math.Max(1, (int)(image.Width * ratio));
            var newHeight = Math.Max(1, (int)(image.Height * ratio));
            var scaledData = ResizeRgba(image.Data, image.Width, image.Height, newWidth, newHeight);

            try
            {
                using (var outputStream = new MemoryStream())
                {
                    var writer = new ImageWriter();
                    writer.WritePng(scaledData, newWidth, newHeight, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, outputStream);
                    return outputStream.ToArray();
                }
            }
            catch (Exception e)
            {
                throw new InvalidDataException("The scaled image data could not be encoded.", e);
            }
        }

        /// <summary>
        /// Pure managed bilinear resize of an RGBA buffer
        /// </summary>
        private static byte[] ResizeRgba(byte[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
        {
            if (sourceWidth == targetWidth && sourceHeight == targetHeight)
            {
                var copy = new byte[targetWidth * targetHeight * 4];
                Buffer.BlockCopy(source, 0, copy, 0, Math.Min(source.Length, copy.Length));
                return copy;
            }

            var target = new byte[targetWidth * targetHeight * 4];
            var scaleX = (double)sourceWidth / targetWidth;
            var scaleY = (double)sourceHeight / targetHeight;

            for (var y = 0; y < targetHeight; y++)
            {
                var sourceY = (y + 0.5) * scaleY - 0.5;
                if (sourceY < 0) sourceY = 0;
                if (sourceY > sourceHeight - 1) sourceY = sourceHeight - 1;
                var y0 = (int)Math.Floor(sourceY);
                var y1 = Math.Min(y0 + 1, sourceHeight - 1);
                var fy = sourceY - y0;

                for (var x = 0; x < targetWidth; x++)
                {
                    var sourceX = (x + 0.5) * scaleX - 0.5;
                    if (sourceX < 0) sourceX = 0;
                    if (sourceX > sourceWidth - 1) sourceX = sourceWidth - 1;
                    var x0 = (int)Math.Floor(sourceX);
                    var x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    var fx = sourceX - x0;

                    var idx00 = (y0 * sourceWidth + x0) * 4;
                    var idx10 = (y0 * sourceWidth + x1) * 4;
                    var idx01 = (y1 * sourceWidth + x0) * 4;
                    var idx11 = (y1 * sourceWidth + x1) * 4;
                    var targetIdx = (y * targetWidth + x) * 4;

                    for (var c = 0; c < 4; c++)
                    {
                        var top = source[idx00 + c] * (1 - fx) + source[idx10 + c] * fx;
                        var bottom = source[idx01 + c] * (1 - fx) + source[idx11 + c] * fx;
                        var value = (int)Math.Round(top * (1 - fy) + bottom * fy);
                        if (value < 0) value = 0;
                        else if (value > 255) value = 255;
                        target[targetIdx + c] = (byte)value;
                    }
                }
            }

            return target;
        }

        #endregion
    }
}
