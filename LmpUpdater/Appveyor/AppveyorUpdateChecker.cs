using LmpGlobal;
using LmpUpdater.Appveyor.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Net.Http;

namespace LmpUpdater.Appveyor
{
    public class AppveyorUpdateChecker
    {
        private static readonly HttpClient Client = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.Add("User-Agent", "LunaMultiplayer-Updater");
            return client;
        }

        public static RootObject LatestBuild
        {
            get
            {
                try
                {
                    var json = Client.GetStringAsync(RepoConstants.AppveyorUrl).GetAwaiter().GetResult();
                    return JsonConvert.DeserializeObject<RootObject>(JObject.Parse(json).ToString());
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
            var versionComponents = LatestBuild?.build.version.Split('.');

            return versionComponents != null && versionComponents.Length >= 3 ?
                new Version(int.Parse(versionComponents[0]), int.Parse(versionComponents[1]), int.Parse(versionComponents[2])) :
                new Version("0.0.0");
        }
    }
}
