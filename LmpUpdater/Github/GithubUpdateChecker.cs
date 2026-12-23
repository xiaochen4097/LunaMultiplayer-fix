using LmpGlobal;
using LmpUpdater.Github.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Net.Http;

namespace LmpUpdater.Github
{
    public class GithubUpdateChecker
    {
        private static readonly HttpClient Client = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.Add("User-Agent", "LunaMultiplayer-Updater");
            return client;
        }

        public static GitHubRelease LatestRelease
        {
            get
            {
                try
                {
                    var json = Client.GetStringAsync(RepoConstants.ApiLatestGithubReleaseUrl).GetAwaiter().GetResult();
                    return JsonConvert.DeserializeObject<GitHubRelease>(JObject.Parse(json).ToString());
                }
                catch (Exception)
                {
                    //Ignore as either we don't have internet connection or something like that...
                }

                return null;
            }
        }

        public static Version GetLatestVersion()
        {
            var jsonObj = LatestRelease;
            if (jsonObj == null) return new Version("0.0.0");

            var version = new string(jsonObj.TagName.Where(c => char.IsDigit(c) || char.IsPunctuation(c)).ToArray()).Split('.');

            return version.Length == 3 ?
                new Version(int.Parse(version[0]), int.Parse(version[1]), int.Parse(version[2])) :
                new Version("0.0.0");
        }
    }
}
