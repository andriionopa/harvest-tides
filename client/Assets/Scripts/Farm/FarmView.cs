using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;

namespace FarmGame.Farm
{
    /// 3D-ферма на примітивах (greybox): сітка ділянок, клік — посадити/зібрати,
    /// таймери над грядками. Арт підмінимо префабами пізніше — логіка лишиться.
    public class FarmView : MonoBehaviour
    {
        private const int Columns = 4;
        private const float Spacing = 1.8f;

        private class PlotVisual
        {
            public GameObject Root;
            public Transform Crop;
            public Renderer CropRenderer;
            public TextMesh Label;
            public PlotView Data;
        }

        private readonly Dictionary<int, PlotVisual> _plots = new();
        private Camera _camera;
        private float _fetchedAt;
        private int _menuPlot = -1;

        private void Awake()
        {
            _camera = Camera.main;
            BuildStaticScene();
        }

        private void BuildStaticScene()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(2.7f, -0.06f, 2.0f);
            ground.transform.localScale = new Vector3(3f, 1f, 3f);
            ground.GetComponent<Renderer>().material.color = new Color(0.45f, 0.63f, 0.33f);

            if (_camera != null)
            {
                _camera.transform.position = new Vector3(2.7f, 8.5f, -4.5f);
                _camera.transform.LookAt(new Vector3(2.7f, 0f, 1.8f));
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color(0.55f, 0.78f, 0.95f);
            }
        }

        private static Vector3 PlotPosition(int index)
        {
            var i = index - 1;
            return new Vector3(i % Columns * Spacing, 0f, i / Columns * Spacing);
        }

        public void Render(FarmResponse farm)
        {
            _fetchedAt = Time.time;

            foreach (var plot in farm.plots)
            {
                if (!_plots.TryGetValue(plot.plot_index, out var visual))
                {
                    visual = CreatePlotVisual(plot.plot_index);
                    _plots[plot.plot_index] = visual;
                }
                visual.Data = plot;
            }
        }

        private PlotVisual CreatePlotVisual(int index)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = $"Plot_{index}";
            root.transform.position = PlotPosition(index);
            root.transform.localScale = new Vector3(1.5f, 0.12f, 1.5f);
            root.GetComponent<Renderer>().material.color = new Color(0.45f, 0.31f, 0.18f);
            var marker = root.AddComponent<PlotMarker>();
            marker.Index = index;

            var crop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(crop.GetComponent<Collider>());
            crop.name = "Crop";
            crop.transform.SetParent(root.transform, false);
            crop.transform.localPosition = new Vector3(0f, 2.5f, 0f);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 7f, 0f);
            var label = labelGo.AddComponent<TextMesh>();
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 64;
            label.characterSize = 0.035f;
            label.color = Color.white;

            return new PlotVisual
            {
                Root = root,
                Crop = crop.transform,
                CropRenderer = crop.GetComponent<Renderer>(),
                Label = label,
            };
        }

        private void Update()
        {
            UpdateVisuals();
            HandleClick();
        }

        private void LateUpdate()
        {
            if (_camera == null) return;
            foreach (var visual in _plots.Values)
                visual.Label.transform.rotation = _camera.transform.rotation;
        }

        private void UpdateVisuals()
        {
            var config = Session.Config;
            foreach (var visual in _plots.Values)
            {
                var data = visual.Data;
                if (data == null) continue;

                if (data.crop_id == null)
                {
                    visual.Crop.gameObject.SetActive(false);
                    visual.Label.text = "+";
                    continue;
                }

                var crop = config?.FindCrop(data.crop_id);
                var total = crop?.grow_time_sec ?? 1;
                var remaining = Mathf.Max(0f, data.seconds_remaining - (Time.time - _fetchedAt));
                var ready = data.is_ready || remaining <= 0f;
                var progress = total <= 0 ? 1f : Mathf.Clamp01(1f - remaining / total);

                visual.Crop.gameObject.SetActive(true);
                visual.CropRenderer.material.color = Util.CropColor(data.crop_id);

                if (ready)
                {
                    var pulse = 0.75f + Mathf.Sin(Time.time * 5f) * 0.06f;
                    visual.Crop.localScale = Vector3.one * pulse;
                    visual.Label.text = $"{crop?.name_uk ?? data.crop_id}\nГОТОВО!";
                    visual.Label.color = new Color(1f, 0.92f, 0.35f);
                }
                else
                {
                    visual.Crop.localScale = Vector3.one * Mathf.Lerp(0.2f, 0.65f, progress);
                    visual.Label.text = $"{crop?.name_uk ?? data.crop_id}\n{FormatTime(remaining)}";
                    visual.Label.color = Color.white;
                }
            }
        }

        private static string FormatTime(float seconds)
        {
            var s = Mathf.CeilToInt(seconds);
            return s >= 60 ? $"{s / 60}хв {s % 60:00}с" : $"{s}с";
        }

        private void HandleClick()
        {
            if (!Input.GetMouseButtonDown(0) || _camera == null) return;
            // Клік по відкритому меню обробляє OnGUI, не сцена.
            if (_menuPlot != -1) return;

            var ray = _camera.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out var hit, 100f)) return;
            var marker = hit.collider.GetComponentInParent<PlotMarker>();
            if (marker == null) return;

            var visual = _plots[marker.Index];
            var data = visual.Data;
            if (data == null) return;

            if (data.crop_id == null)
            {
                _menuPlot = marker.Index;
            }
            else
            {
                var remaining = data.seconds_remaining - (Time.time - _fetchedAt);
                if (data.is_ready || remaining <= 0f)
                {
                    GameBootstrap.Instance.RunAction("врожай",
                        () => Util.Discard(Session.Api.Harvest(marker.Index)));
                }
            }
        }

        // ---------- Меню вибору культури ----------

        private void OnGUI()
        {
            if (_menuPlot == -1) return;
            var config = Session.Config;
            var player = Session.Player;
            var farm = GameBootstrap.Instance.Farm;
            if (config == null || player == null) return;

            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            var width = 300f;
            var area = new Rect(Screen.width / scale - width - 14, 14, width, 600);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label($"Що посадити на ділянці №{_menuPlot}?");

            foreach (var crop in config.crops.crops)
            {
                if (crop.unlock_company_level > player.company_level)
                {
                    GUILayout.Label($"🔒 {crop.name_uk} — рівень {crop.unlock_company_level}");
                    continue;
                }

                long seeds = 0;
                farm?.inventory?.TryGetValue("seed_" + crop.id, out seeds);
                var cost = seeds > 0 ? "насіння ✔" : $"{crop.seed_cost_coins} 🪙";
                var affordable = seeds > 0 || player.coins >= crop.seed_cost_coins;

                GUI.enabled = affordable;
                if (GUILayout.Button($"{crop.name_uk} — {cost}, {FormatTime(crop.grow_time_sec)}"))
                {
                    var plotIndex = _menuPlot;
                    _menuPlot = -1;
                    GameBootstrap.Instance.RunAction("посадка",
                        () => Util.Discard(Session.Api.Plant(plotIndex, crop.id)));
                }
                GUI.enabled = true;
            }

            GUILayout.Space(8);
            if (GUILayout.Button("Скасувати")) _menuPlot = -1;
            GUILayout.EndArea();
        }
    }

    public class PlotMarker : MonoBehaviour
    {
        public int Index;
    }
}
