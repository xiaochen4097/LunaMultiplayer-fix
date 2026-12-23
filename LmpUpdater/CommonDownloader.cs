using System;
using System.IO;
using System.Net.Http;

namespace LmpUpdater
{
    public class CommonDownloader
    {
        private static readonly HttpClient Client = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.Add("User-Agent", "LunaMultiplayer-Updater");
            return client;
        }

        public static bool DownloadZipFile(string url, string path)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(path) || !Directory.Exists(Path.GetDirectoryName(path)))
                return false;

            try
            {
                using (var response = Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    response.EnsureSuccessStatusCode();
                    using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (var fileStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.CopyTo(fileStream);
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }

            return true;
        }
    }
}
