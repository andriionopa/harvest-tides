using System;
using System.Collections.Generic;
using System.Linq;
using FarmGame.Api;
using Newtonsoft.Json;
using UnityEngine;

namespace FarmGame.Core
{
    /// Тимчасовий bootstrap + дебаг-панель (OnGUI) для перевірки зв'язки з сервером.
    /// Створюється автоматично в будь-якій сцені — нічого налаштовувати не треба.
    /// Коли з'явиться справжній UI, панель приберемо.
    public class GameBootstrap : MonoBehaviour
    {
        private readonly List<string> _log = new();
        private FarmResponse _farm;
        private bool _busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            var go = new GameObject("GameBootstrap");
            go.AddComponent<GameBootstrap>();
            DontDestroyOnLoad(go);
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
            Log($"Конфіг завантажено з сервера (v{response.version}): " +
                $"{response.config.crops.crops.Count} культур, {response.config.products.products.Count} продуктів");
        }

        private async Awaitable RefreshFarm()
        {
            _farm = await Session.Api.GetFarm();
            Session.Player = _farm.player;
        }

        private void Log(string message)
        {
            Debug.Log("[Farm] " + message);
            _log.Add(message);
            if (_log.Count > 12) _log.RemoveAt(0);
        }

        private async void Do(string label, Func<Awaitable> action)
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

        // ---------- Дебаг-панель ----------

        private void OnGUI()
        {
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            GUILayout.BeginArea(new Rect(10, 10, 420, 700));

            var player = Session.Player;
            if (player != null)
            {
                GUILayout.Label($"🪙 {player.coins}   🍃 {player.leaves} (lifetime {player.lifetime_leaves})   " +
                                $"🔩 {player.parts}   рівень {player.company_level}   пазл {player.puzzle_level}");
            }

            if (_farm != null)
            {
                foreach (var plot in _farm.plots)
                {
                    var state = plot.crop_id == null
                        ? "порожньо"
                        : plot.is_ready ? $"{plot.crop_id} ✅ ГОТОВО" : $"{plot.crop_id} ⏳ {plot.seconds_remaining}с";
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"Ділянка {plot.plot_index}: {state}", GUILayout.Width(240));
                    if (plot.crop_id == null && GUILayout.Button("Томат", GUILayout.Width(80)))
                        Do("посадка", () => AsAwaitable(Session.Api.Plant(plot.plot_index, "tomato")));
                    if (plot.crop_id != null && plot.is_ready && GUILayout.Button("Зібрати", GUILayout.Width(80)))
                        Do("врожай", () => AsAwaitable(Session.Api.Harvest(plot.plot_index)));
                    GUILayout.EndHorizontal();
                }

                if (_farm.inventory is { Count: > 0 })
                {
                    GUILayout.Label("Склад: " + string.Join(", ",
                        _farm.inventory.Where(kv => kv.Value > 0).Select(kv => $"{kv.Key}×{kv.Value}")));
                    foreach (var (itemId, amount) in _farm.inventory.Where(kv => kv.Value > 0).ToList())
                    {
                        if (GUILayout.Button($"Продати {itemId} ×{amount}"))
                            Do("продаж", () => AsAwaitable(Session.Api.Sell(itemId, amount)));
                    }
                }

                if (player != null && GUILayout.Button($"Головоломка {player.puzzle_level + 1} (3⭐)"))
                    Do("головоломка", () => AsAwaitable(Session.Api.CompletePuzzle(player.puzzle_level + 1, 3)));
                if (GUILayout.Button("Оновити ферму"))
                    Do("оновлення", async () => { });
            }

            GUILayout.Space(8);
            foreach (var line in _log) GUILayout.Label(line);

            GUILayout.EndArea();
        }

        private static async Awaitable AsAwaitable<T>(Awaitable<T> call) => await call;
    }
}
