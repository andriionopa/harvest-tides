using System;
using FarmGame.Api;
using UnityEngine;

namespace FarmGame.Core
{
    /// Стан сесії: токен, device_id, кеш конфігу. Зберігається в PlayerPrefs.
    public static class Session
    {
        private const string TokenKey = "farm.session_token";
        private const string DeviceIdKey = "farm.device_id";
        private const string ConfigVersionKey = "farm.config_version";
        private const string ConfigJsonKey = "farm.config_json";

        public static ApiClient Api { get; private set; }
        public static GameConfig Config { get; set; }
        public static PlayerState Player { get; set; }

        public static string ServerUrl =>
            Application.isEditor ? "http://localhost:3000" : "http://localhost:3000"; // TODO: прод-URL

        public static void Init()
        {
            Api ??= new ApiClient(ServerUrl) { Token = PlayerPrefs.GetString(TokenKey, null) };
        }

        public static string DeviceId
        {
            get
            {
                var id = PlayerPrefs.GetString(DeviceIdKey, null);
                if (string.IsNullOrEmpty(id))
                {
                    id = SystemInfo.deviceUniqueIdentifier;
                    if (string.IsNullOrEmpty(id) || id == SystemInfo.unsupportedIdentifier)
                    {
                        id = Guid.NewGuid().ToString();
                    }
                    PlayerPrefs.SetString(DeviceIdKey, id);
                    PlayerPrefs.Save();
                }
                return id;
            }
        }

        public static void SaveToken(string token)
        {
            Api.Token = token;
            PlayerPrefs.SetString(TokenKey, token);
            PlayerPrefs.Save();
        }

        public static string CachedConfigVersion => PlayerPrefs.GetString(ConfigVersionKey, "");

        public static string CachedConfigJson => PlayerPrefs.GetString(ConfigJsonKey, null);

        public static void CacheConfig(string version, string configJson)
        {
            PlayerPrefs.SetString(ConfigVersionKey, version);
            PlayerPrefs.SetString(ConfigJsonKey, configJson);
            PlayerPrefs.Save();
        }
    }
}
