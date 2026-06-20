using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FarmGame.Farm
{
    public class MapCrops : MonoBehaviour
    {
        [SerializeField] private float markerWorldSize = 0.08f;
        [SerializeField] private float matureIconScale = 0.62f;
        [SerializeField] private float labelCharacterSize = 0.0016f;
        [SerializeField] private float tapRadiusUv = 0.06f;
        [SerializeField] private string fieldSceneName = "Field";
        [SerializeField] private string farmSceneName = "Farm";

        private static readonly Dictionary<string, string> CropTexturePath = new()
        {
            { "tomato", "Farm/tomato" },
            { "apple", "Match3/apple" },
            { "strawberry", "Match3/strawberry" },
            { "orange", "Match3/orange" },
            { "grape", "Match3/vinograd" },
        };

        private static readonly HashSet<string> TreeCrops = new() { "apple", "orange" };

        private class Marker
        {
            public string FieldId;
            public Vector2 Uv;
            public Sprite GrowingIcon;
            public Sprite MatureIcon;
            public SpriteRenderer Icon;
            public TextMesh Label;
        }

        private readonly List<Marker> _markers = new();
        private readonly Dictionary<string, Sprite> _cropSprites = new();
        private readonly Dictionary<string, Sprite> _growingSprites = new();
        private float _mapWidth = 1f;
        private float _mapHeight = 1f;
        private FarmResponse _lastFarm;
        private float _fetchedAt;
        private bool _built;

        public void Configure(float mapWidth, float mapHeight)
        {
            _mapWidth = mapWidth;
            _mapHeight = mapHeight;
        }

        private void Update()
        {
            var farm = GameBootstrap.Instance?.Farm;
            if (farm?.fields == null) return;

            if (!ReferenceEquals(farm, _lastFarm))
            {
                _lastFarm = farm;
                _fetchedAt = Time.time;
            }

            if (!_built) BuildMarkers(farm);

            foreach (var marker in _markers)
                UpdateMarker(marker, farm);
        }

        private void BuildMarkers(FarmResponse farm)
        {
            foreach (var field in farm.fields)
            {
                if (field.map_uv == null || field.map_uv.Length < 2) continue;
                var uv = new Vector2(field.map_uv[0], field.map_uv[1]);
                _markers.Add(CreateMarker(field, uv));
            }
            _built = true;
        }

        private Marker CreateMarker(FieldState field, Vector2 uv)
        {
            var root = new GameObject($"MapField_{field.field_id}");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = UvToWorld(uv, -0.02f);

            var icon = new GameObject("Icon").AddComponent<SpriteRenderer>();
            icon.transform.SetParent(root.transform, false);
            icon.sortingOrder = 20;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, markerWorldSize * 0.7f, -0.01f);
            var label = labelGo.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                label.font = font;
                labelGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            labelGo.GetComponent<MeshRenderer>().sortingOrder = 21;
            label.anchor = TextAnchor.LowerCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 64;
            label.characterSize = labelCharacterSize;

            return new Marker
            {
                FieldId = field.field_id,
                Uv = uv,
                GrowingIcon = GrowingSprite(field.crop_id),
                MatureIcon = CropSprite(field.crop_id),
                Icon = icon,
                Label = label,
            };
        }

        private void UpdateMarker(Marker marker, FarmResponse farm)
        {
            var field = farm.fields.Find(f => f.field_id == marker.FieldId);
            var player = Session.Player;
            if (field == null || player == null) return;

            if (!field.owned)
            {
                marker.Icon.sprite = marker.MatureIcon;
                marker.Icon.color = new Color(1f, 1f, 1f, 0.35f);
                marker.Icon.transform.localScale = Vector3.one * markerWorldSize * matureIconScale;
                if (player.company_level < field.unlock_company_level)
                {
                    marker.Label.color = new Color(1f, 0.6f, 0.5f);
                    marker.Label.text = $"Рівень {field.unlock_company_level}";
                }
                else
                {
                    marker.Label.color = new Color(1f, 0.92f, 0.6f);
                    marker.Label.text = $"Купити\n{field.unlock_cost_coins} монет";
                }
                return;
            }

            var anyReady = false;
            var anyGrowing = false;
            var minRemaining = float.MaxValue;
            if (field.beds != null)
            {
                foreach (var bed in field.beds)
                {
                    if (bed.crop_id == null) continue;
                    var remaining = Mathf.Max(0f, bed.seconds_remaining - (Time.time - _fetchedAt));
                    if (bed.is_ready || remaining <= 0f) anyReady = true;
                    else { anyGrowing = true; minRemaining = Mathf.Min(minRemaining, remaining); }
                }
            }

            marker.Icon.color = Color.white;
            if (anyReady)
            {
                marker.Icon.sprite = marker.MatureIcon;
                var pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.08f;
                marker.Icon.transform.localScale = Vector3.one * markerWorldSize * matureIconScale * pulse;
                marker.Label.color = new Color(1f, 0.9f, 0.3f);
                marker.Label.text = "ГОТОВО!";
            }
            else if (anyGrowing)
            {
                marker.Icon.sprite = marker.GrowingIcon;
                marker.Icon.transform.localScale = Vector3.one * markerWorldSize * 0.82f;
                marker.Label.color = new Color(1f, 1f, 1f, 0.9f);
                marker.Label.text = FormatTime(minRemaining);
            }
            else
            {
                marker.Icon.sprite = marker.GrowingIcon;
                marker.Icon.transform.localScale = Vector3.one * markerWorldSize * 0.70f;
                marker.Label.color = new Color(0.7f, 1f, 0.6f);
                marker.Label.text = "Садити";
            }
        }

        public bool HandleTap(Vector2 uv)
        {
            Marker hit = null;
            var best = tapRadiusUv;
            foreach (var marker in _markers)
            {
                var d = Vector2.Distance(uv, marker.Uv);
                if (d < best)
                {
                    best = d;
                    hit = marker;
                }
            }
            if (hit == null) return false;

            var field = GameBootstrap.Instance?.Farm?.fields?.Find(f => f.field_id == hit.FieldId);
            if (field == null) return false;

            if (field.owned)
            {
                FieldView.TargetFieldId = field.field_id;
                SceneManager.LoadScene(fieldSceneName);
            }
            else
            {
                SceneManager.LoadScene(farmSceneName);
            }
            return true;
        }

        private Vector3 UvToWorld(Vector2 uv, float z) =>
            new((uv.x - 0.5f) * _mapWidth, (uv.y - 0.5f) * _mapHeight, z);

        private Sprite CropSprite(string cropId)
        {
            if (_cropSprites.TryGetValue(cropId, out var cached)) return cached;
            Sprite sprite = null;
            if (CropTexturePath.TryGetValue(cropId, out var path))
            {
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), tex.height);
            }
            _cropSprites[cropId] = sprite;
            return sprite;
        }

        private Sprite GrowingSprite(string cropId)
        {
            if (_growingSprites.TryGetValue(cropId, out var cached)) return cached;
            var sprite = SoilArt.CreateSeedlingSprite(TreeCrops.Contains(cropId));
            _growingSprites[cropId] = sprite;
            return sprite;
        }

        private static string FormatTime(float seconds)
        {
            var s = Mathf.CeilToInt(seconds);
            return s >= 60 ? $"{s / 60}хв {s % 60:00}с" : $"{s}с";
        }
    }
}
