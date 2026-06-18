using System;
using FarmGame.Api;
using Newtonsoft.Json;
using UnityEngine;

namespace FarmGame.Core
{
    public class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        public FarmResponse Farm { get; private set; }
        public bool Ready { get; private set; }

        private bool _busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            var go = new GameObject("GameBootstrap");
            go.AddComponent<GameBootstrap>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            Instance = this;
        }

        private async void Start()
        {
            try
            {
                Session.Init();
                Log("Підключення до " + Session.ServerUrl + " ...");

                var login = await Session.Api.GuestLogin(Session.DeviceId);
                Session.SaveToken(login.token);
                Session.Player = login.player;

                await LoadConfig();
                await RefreshFarm();
                Ready = true;
            }
            catch (ApiException e)
            {
                Log($"ПОМИЛКА API ({e.StatusCode}): {e.Message}");
            }
            catch (Exception e)
            {
                Log("ПОМИЛКА: " + e.Message + " (сервер запущено? docker compose up -d && cargo run)");
            }
        }

        private async Awaitable LoadConfig()
        {
            var remote = await Session.Api.GetConfigVersion();
            if (remote.version == Session.CachedConfigVersion && Session.CachedConfigJson != null)
            {
                Session.Config = JsonConvert.DeserializeObject<GameConfig>(Session.CachedConfigJson);
                return;
            }

            var response = await Session.Api.GetConfig();
            Session.Config = response.config;
            Session.CacheConfig(response.version, JsonConvert.SerializeObject(response.config));
        }

        public async Awaitable RefreshFarm()
        {
            Farm = await Session.Api.GetFarm();
            Session.Player = Farm.player;
        }

        public void Log(string message) => Debug.Log("[Farm] " + message);

        public async void RunAction(string label, Func<Awaitable> action)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                await action();
                await RefreshFarm();
            }
            catch (ApiException e)
            {
                Log($"✖ {label}: {e.Message}");
            }
            catch (Exception e)
            {
                Log($"✖ {label}: {e.Message}");
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
