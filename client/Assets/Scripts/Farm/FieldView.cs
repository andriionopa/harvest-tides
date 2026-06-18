using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    public class FieldView : MonoBehaviour
    {
        [SerializeField] private string cropId = "tomato";
        [SerializeField] private string mapSceneName = "Map";
        [SerializeField] private int columns = 4;
        [SerializeField] private float cell = 1.7f;

        private class PlotVisual
        {
            public int Index;
            public Vector3 Position;
            public SpriteRenderer Bush;
            public SpriteRenderer[] Fruits;
            public TextMesh Label;
            public PlotView Data;
            public float PlantedLocalTime;
            public bool HadCrop;
        }

        private readonly Dictionary<int, PlotVisual> _plots = new();
        private Camera _camera;
        private Sprite _bushSprite;
        private Sprite _fruitSprite;
        private Sprite _bedSprite;
        private float _fetchedAt;
        private FarmResponse _lastFarm;
        private float _gridWidth;
        private float _gridHeight;
        private Vector3 _gridCenter;
        private bool _built;

        private void Awake()
        {
            _camera = Camera.main;
            ConfigureCamera();
            _bushSprite = SoilArt.CreateBushSprite();
            _bedSprite = SoilArt.CreateBedSprite();
            _fruitSprite = LoadFruitSprite();
            BuildGround();
        }

        private void ConfigureCamera()
        {
            if (_camera == null) return;
            _camera.orthographic = true;
            _camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.20f, 0.13f, 0.07f);
        }

        private Sprite LoadFruitSprite()
        {
            var tex = Resources.Load<Texture2D>("Farm/" + cropId);
            if (tex == null) tex = Resources.Load<Texture2D>("Farm/tomato");
            if (tex == null) return _bushSprite;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.height);
        }

        private void BuildGround()
        {
            var soil = SoilArt.CreateSoilTexture(1024, 768);
            var go = new GameObject("Ground");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 0f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Sprite.Create(soil, new Rect(0, 0, soil.width, soil.height), new Vector2(0.5f, 0.5f), 26f);
            sr.sortingOrder = -10;
        }

        private void Update()
        {
            if (!_built)
            {
                if (GameBootstrap.Instance != null && GameBootstrap.Instance.Ready &&
                    GameBootstrap.Instance.Farm != null)
                {
                    BuildField(GameBootstrap.Instance.Farm);
                }
                return;
            }

            SyncFarm();
            UpdateVisuals();
            HandleTap();
        }

        private void SyncFarm()
        {
            var farm = GameBootstrap.Instance?.Farm;
            if (farm == null || ReferenceEquals(farm, _lastFarm)) return;
            _lastFarm = farm;
            _fetchedAt = Time.time;
            foreach (var plot in farm.plots)
                if (_plots.TryGetValue(plot.plot_index, out var visual))
                    visual.Data = plot;
        }

        private void BuildField(FarmResponse farm)
        {
            var count = Mathf.Max(1, farm.plots.Count);
            var rows = Mathf.CeilToInt(count / (float)columns);
            _gridWidth = (columns - 1) * cell;
            _gridHeight = (rows - 1) * cell;
            _gridCenter = Vector3.zero;

            foreach (var plot in farm.plots)
                _plots[plot.plot_index] = CreatePlotVisual(plot, columns, rows);

            _lastFarm = farm;
            _fetchedAt = Time.time;
            _built = true;
            FitCamera();
        }

        private Vector3 PlotPosition(int index, int cols, int rows)
        {
            var i = index - 1;
            var col = i % cols;
            var row = i / cols;
            var x = (col - (cols - 1) * 0.5f) * cell;
            var y = ((rows - 1) * 0.5f - row) * cell;
            return new Vector3(x, y, 0f);
        }

        private PlotVisual CreatePlotVisual(PlotView plot, int cols, int rows)
        {
            var pos = PlotPosition(plot.plot_index, cols, rows);

            var root = new GameObject($"Plot_{plot.plot_index}");
            root.transform.SetParent(transform, false);
            root.transform.position = pos;

            var bed = new GameObject("Bed").AddComponent<SpriteRenderer>();
            bed.transform.SetParent(root.transform, false);
            bed.sprite = _bedSprite;
            bed.sortingOrder = 0;
            bed.transform.localScale = Vector3.one * (cell * 0.92f);

            var bush = new GameObject("Bush").AddComponent<SpriteRenderer>();
            bush.transform.SetParent(root.transform, false);
            bush.sprite = _bushSprite;
            bush.sortingOrder = 2;
            bush.transform.localPosition = new Vector3(0f, cell * 0.18f, 0f);
            bush.enabled = false;

            var fruits = new SpriteRenderer[3];
            var offsets = new[]
            {
                new Vector3(-cell * 0.26f, -cell * 0.05f, -0.5f),
                new Vector3(0f, -cell * 0.16f, -0.6f),
                new Vector3(cell * 0.26f, -cell * 0.04f, -0.5f),
            };
            for (var i = 0; i < fruits.Length; i++)
            {
                var f = new GameObject($"Fruit_{i}").AddComponent<SpriteRenderer>();
                f.transform.SetParent(root.transform, false);
                f.sprite = _fruitSprite;
                f.sortingOrder = 4;
                f.transform.localPosition = offsets[i];
                f.enabled = false;
                fruits[i] = f;
            }

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, cell * 0.62f, -1f);
            var label = labelGo.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                label.font = font;
                labelGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            labelGo.GetComponent<MeshRenderer>().sortingOrder = 5;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 64;
            label.characterSize = 0.025f;
            label.color = Color.white;

            return new PlotVisual
            {
                Index = plot.plot_index,
                Position = pos,
                Bush = bush,
                Fruits = fruits,
                Label = label,
                Data = plot,
                HadCrop = plot.crop_id != null,
            };
        }

        private void UpdateVisuals()
        {
            var config = Session.Config;
            foreach (var visual in _plots.Values)
            {
                var data = visual.Data;
                var hasCrop = data?.crop_id != null;

                if (hasCrop && !visual.HadCrop) visual.PlantedLocalTime = Time.time;
                visual.HadCrop = hasCrop;

                if (!hasCrop)
                {
                    visual.Bush.enabled = false;
                    foreach (var f in visual.Fruits) f.enabled = false;
                    visual.Label.text = "+";
                    visual.Label.color = new Color(1f, 1f, 1f, 0.7f);
                    continue;
                }

                var crop = config?.FindCrop(data.crop_id);
                var total = crop?.grow_time_sec ?? 1;
                var remaining = Mathf.Max(0f, data.seconds_remaining - (Time.time - _fetchedAt));
                var ready = data.is_ready || remaining <= 0f;
                var progress = total <= 0 ? 1f : Mathf.Clamp01(1f - remaining / (float)total);

                var pop = Mathf.Clamp01((Time.time - visual.PlantedLocalTime) / 0.45f);
                var popScale = pop < 1f ? 1f + Mathf.Sin(pop * Mathf.PI) * 0.25f : 1f;

                visual.Bush.enabled = true;
                var bushScale = Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(progress)) * popScale * cell * 0.85f;
                var sway = Mathf.Sin(Time.time * 1.6f + visual.Index) * 0.03f;
                visual.Bush.transform.localScale = new Vector3(bushScale * (1f + sway), bushScale * (1f - sway), 1f);
                visual.Bush.color = Color.Lerp(new Color(0.55f, 0.75f, 0.45f), Color.white, progress);

                var fruitVisible = Mathf.Clamp01((progress - 0.55f) / 0.45f);
                for (var i = 0; i < visual.Fruits.Length; i++)
                {
                    var f = visual.Fruits[i];
                    f.enabled = fruitVisible > 0.01f;
                    if (!f.enabled) continue;
                    var bob = ready ? Mathf.Sin(Time.time * 4f + i) * 0.04f : 0f;
                    f.transform.localScale = Vector3.one * Mathf.Lerp(0f, cell * 0.34f, fruitVisible) * (1f + bob);
                }

                if (ready)
                {
                    visual.Label.text = $"{crop?.name_uk ?? data.crop_id}\nГОТОВО!";
                    visual.Label.color = new Color(1f, 0.9f, 0.3f);
                }
                else
                {
                    visual.Label.text = FormatTime(remaining);
                    visual.Label.color = new Color(1f, 1f, 1f, 0.9f);
                }
            }
        }

        private static string FormatTime(float seconds)
        {
            var s = Mathf.CeilToInt(seconds);
            return s >= 60 ? $"{s / 60}хв {s % 60:00}с" : $"{s}с";
        }

        private void HandleTap()
        {
            if (!Input.GetMouseButtonDown(0) || _camera == null) return;
            if (IsOverBackButton(Input.mousePosition)) return;

            var world = _camera.ScreenToWorldPoint(Input.mousePosition);
            PlotVisual hit = null;
            var best = cell * 0.5f;
            foreach (var visual in _plots.Values)
            {
                var d = Vector2.Distance(world, visual.Position);
                if (d < best)
                {
                    best = d;
                    hit = visual;
                }
            }
            if (hit?.Data == null) return;

            var data = hit.Data;
            if (data.crop_id == null)
            {
                var index = hit.Index;
                GameBootstrap.Instance.RunAction("посадка",
                    () => Util.Discard(Session.Api.Plant(index, cropId)));
            }
            else
            {
                var remaining = data.seconds_remaining - (Time.time - _fetchedAt);
                if (data.is_ready || remaining <= 0f)
                {
                    var index = hit.Index;
                    GameBootstrap.Instance.RunAction("врожай",
                        () => Util.Discard(Session.Api.Harvest(index)));
                }
            }
        }

        private void LateUpdate()
        {
            if (_built) FitCamera();
        }

        private void FitCamera()
        {
            if (_camera == null) return;
            var halfH = _gridHeight * 0.5f + cell * 0.9f;
            var halfW = _gridWidth * 0.5f + cell * 0.7f;
            _camera.transform.position = new Vector3(_gridCenter.x, _gridCenter.y, -10f);
            _camera.orthographicSize = Mathf.Max(halfH, halfW / _camera.aspect);
        }

        private bool IsOverBackButton(Vector2 screenPos)
        {
            var scale = Screen.height / 720f;
            var rect = new Rect(14f * scale, (720f - 58f) * scale, 140f * scale, 44f * scale);
            return rect.Contains(screenPos);
        }

        private void OnGUI()
        {
            var scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (GUI.Button(new Rect(14f, 14f, 140f, 44f), "← Карта"))
                SceneManager.LoadScene(mapSceneName);
        }
    }
}
