using System;
using System.Linq;
using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;

namespace FarmGame.Farm
{
    public class MachinePanel : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        private string _machineId;
        private MachineView _machine;
        private CraftJobView _job;
        private float _fetchedAt;
        private bool _busy;
        private string _status;

        private bool _stylesReady;
        private GUIStyle _panel;
        private GUIStyle _cream;
        private GUIStyle _header;
        private GUIStyle _sub;
        private GUIStyle _label;
        private GUIStyle _labelDark;
        private GUIStyle _cardTitle;
        private GUIStyle _green;
        private GUIStyle _tab;
        private GUIStyle _tabActive;
        private GUIStyle _barLabel;
        private Texture2D _barBg;
        private Texture2D _barFill;

        public void Open(string machineId)
        {
            _machineId = machineId;
            IsOpen = true;
            _status = null;
            _machine = null;
            _job = null;
            Reload();
        }

        private async Awaitable LoadState()
        {
            var machines = await Session.Api.GetMachines();
            Session.Player = machines.player;
            _machine = machines.machines.Find(m => m.machine_id == _machineId);

            var jobs = await Session.Api.GetCraftJobs();
            _job = jobs.jobs.Find(j => j.machine_id == _machineId);
            _fetchedAt = Time.time;
        }

        private async void Reload()
        {
            try { await LoadState(); }
            catch (ApiException e) { _status = e.Message; }
            catch (Exception e) { _status = e.Message; }
        }

        private async void Run(Func<Awaitable> action)
        {
            if (_busy) return;
            _busy = true;
            _status = null;
            try
            {
                await action();
                await LoadState();
                if (GameBootstrap.Instance != null) await GameBootstrap.Instance.RefreshFarm();
            }
            catch (ApiException e) { _status = e.Message; }
            catch (Exception e) { _status = e.Message; }
            finally { _busy = false; }
        }

        private void SwitchMachine(string machineId)
        {
            if (machineId == _machineId) return;
            _machineId = machineId;
            _machine = null;
            _job = null;
            _status = null;
            Reload();
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            var config = Session.Config;
            if (config == null) return;
            EnsureStyles();

            var player = Session.Player;
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var vw = Screen.width / scale;
            const float vh = 720f;

            DrawMachineCard(config, player);
            DrawUpgradeCard(config, player, vw);
            DrawTabs(config, vw, vh);
        }

        private void DrawMachineCard(GameConfig config, PlayerState player)
        {
            GUILayout.BeginArea(new Rect(20f, 16f, 560f, 210f), _panel);

            var machineConfig = config.FindMachine(_machineId);
            GUILayout.Label(machineConfig?.name_uk ?? _machineId, _header);
            if (player != null)
                GUILayout.Label($"🪙 {player.coins}    🍃 {player.leaves}    🔩 {player.parts}", _label);

            GUILayout.Space(4);

            if (_machine == null)
                GUILayout.Label("Завантаження…", _label);
            else if (!_machine.owned)
                DrawBuild(player);
            else
            {
                var level = _machine.level ?? 1;
                GUILayout.Label($"Рівень {level}   {Stars(level, machineConfig)}", _sub);
                DrawCraft(config, machineConfig, player, level);
            }

            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status, _label);
            GUILayout.EndArea();
        }

        private void DrawBuild(PlayerState player)
        {
            GUILayout.Label($"Не збудовано: {_machine.build_cost_coins} 🪙 + {_machine.build_cost_parts} 🔩", _label);
            var can = player != null && player.coins >= _machine.build_cost_coins && player.parts >= _machine.build_cost_parts;
            GUI.enabled = can && !_busy;
            if (GUILayout.Button("Збудувати", _green, GUILayout.Height(40)))
                Run(() => Util.Discard(Session.Api.BuildMachine(_machineId)));
            GUI.enabled = true;
        }

        private void DrawCraft(GameConfig config, Machine machineConfig, PlayerState player, int level)
        {
            var multiplier = Multiplier(machineConfig, level);

            if (_job != null)
            {
                var product = config.FindProduct(_job.product_id);
                var total = (float)(product?.craft_time_sec * multiplier ?? 1.0);
                var remaining = _job.seconds_remaining - (Time.time - _fetchedAt);

                if (_job.is_ready || remaining <= 0f)
                {
                    DrawBar(1f, "ГОТОВО");
                    GUI.enabled = !_busy;
                    if (GUILayout.Button("Забрати", _green, GUILayout.Height(40)))
                        Run(() => Util.Discard(Session.Api.CollectCraft(_machineId)));
                    GUI.enabled = true;
                }
                else
                {
                    DrawBar(total > 0f ? Mathf.Clamp01(1f - remaining / total) : 0f, FormatTime(remaining));
                    GUILayout.Label($"Виробляє: {product?.name_uk ?? _job.product_id}", _label);
                }
                return;
            }

            GUILayout.Label("Вільна. Запустити крафт:", _label);
            foreach (var product in config.products.products)
            {
                if (product.machine_id != _machineId) continue;
                if (player != null && product.unlock_company_level > player.company_level)
                {
                    GUILayout.Label($"🔒 {product.name_uk} — рівень {product.unlock_company_level}", _label);
                    continue;
                }

                var seconds = (float)(product.craft_time_sec * multiplier);
                GUI.enabled = !_busy;
                if (GUILayout.Button($"{product.name_uk}  ({InputsText(config, product)}, {FormatTime(seconds)})", _green, GUILayout.Height(40)))
                {
                    var id = product.id;
                    Run(() => Util.Discard(Session.Api.StartCraft(id)));
                }
                GUI.enabled = true;
            }
        }

        private void DrawUpgradeCard(GameConfig config, PlayerState player, float vw)
        {
            GUILayout.BeginArea(new Rect(vw - 360f, 16f, 340f, 360f), _cream);
            GUILayout.Label("Покращення", _cardTitle);
            GUILayout.Space(6);

            var machineConfig = config.FindMachine(_machineId);
            var level = _machine?.level ?? 0;
            var next = _machine is { owned: true } && machineConfig != null
                ? machineConfig.levels.Find(l => l.level == level + 1)
                : null;

            if (_machine is not { owned: true })
                GUILayout.Label("Спершу збудуйте машину.", _labelDark);
            else if (next == null)
                GUILayout.Label("Максимальний рівень.", _labelDark);
            else
            {
                var current = machineConfig.levels.Find(l => l.level == level);
                StatRow("Швидкість крафту", $"×{next.craft_time_multiplier:0.##}");
                StatRow("Преміум-якість", $"{next.premium_chance * 100:0}%");
                if (current != null)
                    StatRow("Зараз", $"×{current.craft_time_multiplier:0.##}, {current.premium_chance * 100:0}%");

                GUILayout.FlexibleSpace();
                var affordable = player != null && player.leaves >= next.upgrade_cost_leaves;
                GUI.enabled = affordable && !_busy;
                if (GUILayout.Button($"Покращити  🍃 {next.upgrade_cost_leaves}", _green, GUILayout.Height(52)))
                    Run(() => Util.Discard(Session.Api.UpgradeMachine(_machineId)));
                GUI.enabled = true;
            }

            GUILayout.EndArea();
        }

        private void DrawTabs(GameConfig config, float vw, float vh)
        {
            GUILayout.BeginArea(new Rect(20f, vh - 116f, vw - 40f, 100f), _panel);
            GUILayout.BeginHorizontal();
            foreach (var machine in config.machines.machines)
            {
                var style = machine.id == _machineId ? _tabActive : _tab;
                if (GUILayout.Button(machine.name_uk, style, GUILayout.Height(76)))
                    SwitchMachine(machine.id);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void StatRow(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _labelDark);
            GUILayout.FlexibleSpace();
            GUILayout.Label(value, _labelDark);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }

        private void DrawBar(float progress, string text)
        {
            var rect = GUILayoutUtility.GetRect(200f, 30f);
            GUI.DrawTexture(rect, _barBg);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(progress), rect.height), _barFill);
            GUI.Label(rect, text, _barLabel);
        }

        private static double Multiplier(Machine machineConfig, int level) =>
            machineConfig?.levels.Find(l => l.level == level)?.craft_time_multiplier ?? 1.0;

        private static string Stars(int level, Machine machineConfig)
        {
            var max = machineConfig?.levels.Count ?? 4;
            return new string('★', Mathf.Clamp(level, 0, max)) + new string('☆', Mathf.Max(0, max - level));
        }

        private static string InputsText(GameConfig config, Product product)
        {
            if (product.inputs == null || product.inputs.Count == 0) return "без інгредієнтів";
            return string.Join(", ", product.inputs.Select(kv =>
                $"{config.FindCrop(kv.Key)?.name_uk ?? kv.Key}×{kv.Value}"));
        }

        private static string FormatTime(float seconds)
        {
            var s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return s >= 60 ? $"{s / 60}хв {s % 60:00}с" : $"{s}с";
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            var panelTex = SolidTexture(new Color(0.10f, 0.10f, 0.12f, 0.94f));
            var creamTex = SolidTexture(new Color(0.95f, 0.91f, 0.80f, 0.98f));
            var greenTex = SolidTexture(new Color(0.42f, 0.69f, 0.22f));
            var greenHoverTex = SolidTexture(new Color(0.50f, 0.79f, 0.28f));
            var tabTex = SolidTexture(new Color(0.18f, 0.16f, 0.14f, 0.96f));
            var tabActiveTex = SolidTexture(new Color(0.55f, 0.43f, 0.16f, 0.98f));
            _barBg = SolidTexture(new Color(0f, 0f, 0f, 0.55f));
            _barFill = SolidTexture(new Color(0.42f, 0.69f, 0.22f));

            _panel = new GUIStyle { normal = { background = panelTex }, padding = new RectOffset(16, 16, 12, 12) };
            _cream = new GUIStyle { normal = { background = creamTex }, padding = new RectOffset(16, 16, 14, 14) };

            _header = new GUIStyle { fontSize = 26, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _sub = new GUIStyle { fontSize = 17, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.86f, 0.4f) } };
            _label = new GUIStyle { fontSize = 14, wordWrap = true, normal = { textColor = new Color(0.9f, 0.9f, 0.9f) } };
            _labelDark = new GUIStyle { fontSize = 16, normal = { textColor = new Color(0.16f, 0.12f, 0.08f) } };
            _cardTitle = new GUIStyle { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.16f, 0.12f, 0.08f) } };

            _green = new GUIStyle(GUI.skin.button)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { background = greenTex, textColor = Color.white },
                hover = { background = greenHoverTex, textColor = Color.white },
                active = { background = greenHoverTex, textColor = Color.white },
            };
            _tab = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { background = tabTex, textColor = new Color(0.85f, 0.85f, 0.85f) },
                hover = { background = tabActiveTex, textColor = Color.white },
            };
            _tabActive = new GUIStyle(_tab) { normal = { background = tabActiveTex, textColor = Color.white } };
            _barLabel = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        }

        private static Texture2D SolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }
    }
}
