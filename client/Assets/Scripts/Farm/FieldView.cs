using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    public class FieldView : MonoBehaviour
    {
        public static string TargetFieldId;

        [SerializeField] private string mapSceneName = "Map";
        [SerializeField] private int columns = 4;
        [SerializeField] private float cell = 1.7f;
        [SerializeField] private float bedTapRadiusMultiplier = 0.68f;

        private static readonly HashSet<string> TreeCrops = new() { "apple", "orange" };

        private static readonly Dictionary<string, string> CropTexturePath = new()
        {
            { "tomato", "Farm/tomato" },
            { "apple", "Match3/apple" },
            { "strawberry", "Match3/strawberry" },
            { "orange", "Match3/orange" },
            { "grape", "Match3/vinograd" },
        };

        private class BedVisual
        {
            public int BedIndex;
            public Vector3 Position;
            public SpriteRenderer Plant;
            public SpriteRenderer[] Fruits;
            public TextMesh Label;
            public BedView Data;
            public float PlantedLocalTime;
            public bool HadCrop;
        }

        private readonly Dictionary<int, BedVisual> _beds = new();
        private Camera _camera;
        private Sprite _growingSprite;
        private Sprite _plantSprite;
        private Sprite _fruitSprite;
        private Sprite _bedSprite;
        private bool _isTomato;
        private bool _maturePlantHasFruit;
        private string _fieldId;
        private string _cropId;
        private bool _isTree;
        private float _fetchedAt;
        private FarmResponse _lastFarm;
        private float _gridWidth;
        private float _gridHeight;
        private bool _built;

        private void Awake()
        {
            _camera = Camera.main;
            ConfigureCamera();
            _bedSprite = SoilArt.CreateBedSprite();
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
                var farm = GameBootstrap.Instance != null && GameBootstrap.Instance.Ready
                    ? GameBootstrap.Instance.Farm
                    : null;
                if (farm != null) BuildField(farm);
                return;
            }

            SyncFarm();
            UpdateVisuals();
            HandleTap();
        }

        private FieldState ResolveField(FarmResponse farm)
        {
            if (farm.fields == null || farm.fields.Count == 0) return null;
            if (!string.IsNullOrEmpty(TargetFieldId))
            {
                var target = farm.fields.Find(f => f.field_id == TargetFieldId);
                if (target != null) return target;
            }
            return farm.fields.Find(f => f.owned) ?? farm.fields[0];
        }

        private void BuildField(FarmResponse farm)
        {
            var field = ResolveField(farm);
            if (field == null) return;

            _fieldId = field.field_id;
            _cropId = field.crop_id;
            _isTree = TreeCrops.Contains(_cropId);
            _isTomato = _cropId == "tomato";
            _fruitSprite = LoadSprite(CropTexturePath.GetValueOrDefault(_cropId, "Farm/tomato"));
            _growingSprite = SoilArt.CreateSeedlingSprite(_isTree);
            var maturePlant = _cropId == "apple"
                ? LoadSpriteOrNull("Farm/apple_tree", new Vector2(0.5f, 0.06f))
                : (_isTomato ? LoadSpriteOrNull("Farm/tomato_plant", new Vector2(0.5f, 0.06f)) : null);
            _maturePlantHasFruit = maturePlant != null;
            _plantSprite = _maturePlantHasFruit
                ? maturePlant
                : (_isTree ? SoilArt.CreateTreeSprite() : SoilArt.CreateBushSprite());
            if (_isTomato)
            {
                var tomatoBed = LoadSpriteOrNull("Farm/tomato_bed", new Vector2(0.5f, 0.5f));
                if (tomatoBed != null) _bedSprite = tomatoBed;
            }

            var count = Mathf.Max(1, field.beds_total);
            var rows = Mathf.CeilToInt(count / (float)columns);
            _gridWidth = (columns - 1) * cell;
            _gridHeight = (rows - 1) * cell;

            for (var i = 0; i < count; i++)
                _beds[i] = CreateBedVisual(i, columns, rows);

            _lastFarm = farm;
            _fetchedAt = Time.time;
            ApplyBedData(field);
            _built = true;
            FitCamera();
        }

        private void SyncFarm()
        {
            var farm = GameBootstrap.Instance?.Farm;
            if (farm == null || ReferenceEquals(farm, _lastFarm)) return;
            _lastFarm = farm;
            _fetchedAt = Time.time;
            var field = farm.fields?.Find(f => f.field_id == _fieldId);
            if (field != null) ApplyBedData(field);
        }

        private void ApplyBedData(FieldState field)
        {
            foreach (var visual in _beds.Values) visual.Data = null;
            if (field.beds == null) return;
            foreach (var bed in field.beds)
                if (_beds.TryGetValue(bed.bed_index, out var visual))
                    visual.Data = bed;
        }

        private Vector3 BedPosition(int bedIndex, int cols, int rows)
        {
            var col = bedIndex % cols;
            var row = bedIndex / cols;
            var x = (col - (cols - 1) * 0.5f) * cell;
            var y = ((rows - 1) * 0.5f - row) * cell;
            return new Vector3(x, y, 0f);
        }

        private BedVisual CreateBedVisual(int bedIndex, int cols, int rows)
        {
            var pos = BedPosition(bedIndex, cols, rows);

            var root = new GameObject($"Bed_{bedIndex}");
            root.transform.SetParent(transform, false);
            root.transform.position = pos;

            var bed = new GameObject("Soil").AddComponent<SpriteRenderer>();
            bed.transform.SetParent(root.transform, false);
            bed.sprite = _bedSprite;
            bed.sortingOrder = 0;
            bed.transform.localScale = _isTomato
                ? new Vector3(cell * 0.65f, cell * 0.50f, 1f)
                : Vector3.one * (cell * 0.92f);

            var plant = new GameObject("Plant").AddComponent<SpriteRenderer>();
            plant.transform.SetParent(root.transform, false);
            plant.sprite = _growingSprite;
            plant.sortingOrder = 2;
            plant.transform.localPosition = new Vector3(0f, cell * 0.18f, 0f);
            plant.enabled = false;

            var fruits = new SpriteRenderer[3];
            var fruitY = _isTree ? cell * 0.62f : -cell * 0.05f;
            var offsets = new[]
            {
                new Vector3(-cell * 0.26f, fruitY, -0.5f),
                new Vector3(0f, fruitY - cell * 0.11f, -0.6f),
                new Vector3(cell * 0.26f, fruitY + cell * 0.01f, -0.5f),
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
            labelGo.transform.localPosition = new Vector3(0f, _isTomato ? cell * 1.05f : cell * 0.62f, -1f);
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

            return new BedVisual
            {
                BedIndex = bedIndex,
                Position = pos,
                Plant = plant,
                Fruits = fruits,
                Label = label,
            };
        }

        private void UpdateVisuals()
        {
            var config = Session.Config;
            foreach (var visual in _beds.Values)
            {
                var data = visual.Data;
                var hasCrop = data?.crop_id != null;

                if (hasCrop && !visual.HadCrop) visual.PlantedLocalTime = Time.time;
                visual.HadCrop = hasCrop;

                if (!hasCrop)
                {
                    visual.Plant.enabled = false;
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

                visual.Plant.enabled = true;
                visual.Plant.sprite = ready ? _plantSprite : _growingSprite;
                var baseScale = ready
                    ? (_isTree ? cell * 1.15f : cell * 0.85f)
                    : (_isTree ? cell * 0.76f : cell * 0.62f);
                var growthScale = ready ? 1f : Mathf.Lerp(0.72f, 1f, Mathf.Sqrt(progress));
                var plantScale = growthScale * popScale * baseScale;
                var sway = Mathf.Sin(Time.time * 1.6f + visual.BedIndex) * 0.03f;
                visual.Plant.transform.localScale = new Vector3(plantScale * (1f + sway), plantScale * (1f - sway), 1f);
                visual.Plant.color = ready ? Color.white : Color.Lerp(new Color(0.72f, 0.92f, 0.58f), Color.white, progress);

                var fruitVisible = ready && !_maturePlantHasFruit ? 1f : 0f;
                for (var i = 0; i < visual.Fruits.Length; i++)
                {
                    var f = visual.Fruits[i];
                    f.enabled = fruitVisible > 0.01f;
                    if (!f.enabled) continue;
                    var bob = ready ? Mathf.Sin(Time.time * 4f + i) * 0.04f : 0f;
                    var fruitScale = _isTree ? cell * 0.24f : cell * 0.20f;
                    f.transform.localScale = Vector3.one * fruitScale * (1f + bob);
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
            if (_camera == null || !TryGetTapPosition(out var screenPosition)) return;
            if (IsOverBackButton(screenPosition)) return;

            var world = _camera.ScreenToWorldPoint(screenPosition);
            BedVisual hit = null;
            var best = cell * bedTapRadiusMultiplier;
            foreach (var visual in _beds.Values)
            {
                var d = Vector2.Distance(world, visual.Position);
                if (d < best)
                {
                    best = d;
                    hit = visual;
                }
            }
            if (hit == null) return;

            var data = hit.Data;
            if (data == null || data.crop_id == null)
            {
                var bedIndex = hit.BedIndex;
                GameBootstrap.Instance.RunAction("посадка",
                    () => Util.Discard(Session.Api.Plant(_fieldId, bedIndex)));
            }
            else
            {
                var remaining = data.seconds_remaining - (Time.time - _fetchedAt);
                if (data.is_ready || remaining <= 0f)
                {
                    var bedIndex = hit.BedIndex;
                    GameBootstrap.Instance.RunAction("врожай",
                        () => Util.Discard(Session.Api.Harvest(_fieldId, bedIndex)));
                }
            }
        }

        private static bool TryGetTapPosition(out Vector2 screenPosition)
        {
            if (Input.touchCount == 1)
            {
                var touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Ended)
                {
                    screenPosition = touch.position;
                    return true;
                }

                screenPosition = default;
                return false;
            }

            if (Input.GetMouseButtonDown(0))
            {
                screenPosition = Input.mousePosition;
                return true;
            }

            screenPosition = default;
            return false;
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
            _camera.transform.position = new Vector3(0f, 0f, -10f);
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

        private Sprite LoadSprite(string path)
        {
            var sprite = LoadSpriteOrNull(path, new Vector2(0.5f, 0.5f));
            return sprite != null ? sprite : _bedSprite;
        }

        private static Sprite LoadSpriteOrNull(string path, Vector2 pivot)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, tex.height)
                : null;
        }
    }
}
