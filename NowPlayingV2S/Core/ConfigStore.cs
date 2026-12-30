using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JsonNet.ContractResolvers;
using Newtonsoft.Json.Linq;

namespace NowPlayingV2.Core
{
    public class ConfigStore
    {
        public static Config StaticConfig { get; private set; } = new Config();

        public static string ConfigPath => AppDomain.CurrentDomain.BaseDirectory + "/config.json";

        public static bool ConfigExists()
        {
            return System.IO.File.Exists(ConfigPath);
        }

        public static Config LoadConfig()
        {
            var bary = System.IO.File.ReadAllBytes(ConfigPath);
            var rawjson = Encoding.UTF8.GetString(bary);
            rawjson = RemoveLegacyTwitterAccounts(rawjson);
            var deserializerSettings = new JsonSerializerSettings()
            {
                TypeNameHandling = TypeNameHandling.Auto,
                ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
                ContractResolver = new PrivateSetterContractResolver()
            };
            return JsonConvert.DeserializeObject<Config>(rawjson, deserializerSettings) ??
                   throw new Exception("null config is not allowed!!!!");
        }

        /// <summary>
        /// Removes Twitter account entries written by older versions.
        /// TwitterAccount no longer exists, so leaving them in would make
        /// deserialization of $type fail.
        /// </summary>
        private static string RemoveLegacyTwitterAccounts(string rawjson)
        {
            var json = JObject.Parse(rawjson);
            if (json["accountList"] is not JArray accounts) return rawjson;
            for (var i = accounts.Count - 1; i >= 0; i--)
            {
                if (accounts[i]?["$type"]?.ToString().Contains("TwitterAccount") == true)
                {
                    accounts.RemoveAt(i);
                }
            }
            return json.ToString();
        }

        public static void SaveConfig(Config cfg)
        {
            var rawjson = JsonConvert.SerializeObject(cfg, Formatting.Indented,
                new JsonSerializerSettings
                {
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
                    TypeNameHandling = TypeNameHandling.Auto
                });
            var bary = Encoding.UTF8.GetBytes(rawjson);
            System.IO.File.WriteAllBytes(ConfigPath, bary);
        }

        public static void LoadStaticConfig() => StaticConfig = LoadConfig();
    }
}