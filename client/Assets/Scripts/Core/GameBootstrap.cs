using System;
using System.Collections.Generic;
using System.Linq;
using FarmGame.Api;
using FarmGame.Farm;
using Newtonsoft.Json;
using UnityEngine;

namespace FarmGame.Core
{
    /// Точка входу: логін, конфіг, ферма. HUD ресурсів і лог — тимчасово на OnGUI.
    public class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        public FarmResponse Farm { get; private set; }

        private readonly List<string> _log = new();
        private FarmView _farmView;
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
                Log(login.is_new_player
                    ? "Створено нового гравця"
                    : "З поверненням" + (login.player.brand_name != null ? ", " + login.player.brand_name : "") + "!");

                await LoadConfig();

                _farmView = new GameObject("FarmView").AddComponent<FarmView>();
                await RefreshFarm();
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
                Log($"Конфіг з кешу (v{remote.version})");
                return;
            }

            var response = await Session.Api.GetConfig();
            Session.Config = response.config;
            Session.CacheConfig(response.version, JsonConvert.SerializeObject(response.config));
            Log($"Конфіг v{response.version}: {response.config.crops.crops.Count} культур, " +
                $"{response.config.products.products.Count} продуктів");
        }

        public async Awaitable RefreshFarm()
        {
            Farm = await Session.Api.GetFarm();
            Session.Player = Farm.player;
            _farmView?.Render(Farm);
        }

        public void Log(string message)
        {
            Debug.Log("[Farm] " + message);
            _log.Add(message);
            if (_log.Count > 8) _log.RemoveAt(0);
        }

        /// Виконує дію API, після успіху оновлює ферму; помилки — в лог.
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

        // ---------- HUD (тимчасовий, до справжнього UI) ----------

        private void OnGUI()
        {
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            GUILayout.BeginArea(new Rect(10, 10, 400, 700));

            var player = Session.Player;
            if (player != null)
            {
                GUILayout.Label($"🪙 {player.coins}   🍃 {player.leaves}   🔩 {player.parts}   " +
                                $"рівень {player.company_level}   пазл {player.puzzle_level}");
            }

            if (Farm != null && player != null)
            {
                // Продаж: сировина і продукція; насіння не продається — воно для посадки.
                var sellable = Farm.inventory?
                    .Where(kv => kv.Value > 0 && !kv.Key.StartsWith("seed_"))
                    .ToList();
                if (sellable is { Count: > 0 })
                {
                    foreach (var (itemId, amount) in sellable)
                    {
                        if (GUILayout.Button($"Продати {itemId} ×{amount}", GUILayout.Width(260)))
                            RunAction("продаж", () => Util.Discard(Session.Api.Sell(itemId, amount)));
                    }
                }

                var seeds = Farm.inventory?
                    .Where(kv => kv.Value > 0 && kv.Key.StartsWith("seed_"))
                    .Select(kv => $"{kv.Key.Substring(5)}×{kv.Value}")
                    .ToList();
                if (seeds is { Count: > 0 })
                    GUILayout.Label("Насіння (безкоштовна посадка): " + string.Join(", ", seeds));

                if (GUILayout.Button($"Головоломка {player.puzzle_level + 1} (3⭐)", GUILayout.Width(260)))
                    RunAction("головоломка",
                        () => Util.Discard(Session.Api.CompletePuzzle(player.puzzle_level + 1, 3)));

                var config = Session.Config;
                var nextPlot = config?.progression.plots.Find(p => p.index == player.plots_owned + 1);
                if (nextPlot != null &&
                    GUILayout.Button($"Купити ділянку №{nextPlot.index} ({nextPlot.cost_coins} 🪙)", GUILayout.Width(260)))
                    RunAction("купівля ділянки", () => Util.Discard(Session.Api.BuyPlot()));
            }

            GUILayout.Space(6);
            foreach (var line in _log) GUILayout.Label(line);

            GUILayout.EndArea();
        }
    }
}
