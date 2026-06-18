using FarmGame.Api;
using FarmGame.Core;
using UnityEngine;

namespace FarmGame.Farm
{
    public class MapCrops : MonoBehaviour
    {
        private Rect _zone;
        private float _mapWidth = 1f;
        private float _mapHeight = 1f;
        private float _markerSize = 0.1f;

        private SpriteRenderer _plant;
        private Sprite _seedlingSprite;
        private Sprite _tomatoSprite;
        private FarmResponse _lastFarm;
        private float _fetchedAt;

        public void Configure(Rect fieldZone, float mapWidth, float mapHeight)
        {
            _zone = fieldZone;
            _mapWidth = mapWidth;
            _mapHeight = mapHeight;
        }

        private void Awake()
        {
            _seedlingSprite = SoilArt.CreateBushSprite();
            var tex = Resources.Load<Texture2D>("Farm/tomato");
            _tomatoSprite = tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.06f), tex.height)
                : _seedlingSprite;
        }

        private void Start()
        {
            _markerSize = Mathf.Min(_zone.width * _mapWidth, _zone.height * _mapHeight) * 0.2f;

            var u = _zone.x + _zone.width * 0.5f;
            var v = _zone.y + _zone.height * 0.8f;
            var pos = new Vector3((u - 0.5f) * _mapWidth, (v - 0.5f) * _mapHeight, -0.02f);

            var go = new GameObject("MapCrop");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            _plant = go.AddComponent<SpriteRenderer>();
            _plant.sortingOrder = 20;
            _plant.enabled = false;
        }

        private void Update()
        {
            if (_plant == null) return;

            var farm = GameBootstrap.Instance?.Farm;
            if (farm == null)
            {
                _plant.enabled = false;
                return;
            }

            if (!ReferenceEquals(farm, _lastFarm))
            {
                _lastFarm = farm;
                _fetchedAt = Time.time;
            }

            var config = Session.Config;
            var bestProgress = -1f;
            var anyReady = false;
            foreach (var plot in farm.plots)
            {
                if (plot.crop_id == null) continue;
                var crop = config?.FindCrop(plot.crop_id);
                var total = crop?.grow_time_sec ?? 1;
                var remaining = Mathf.Max(0f, plot.seconds_remaining - (Time.time - _fetchedAt));
                var ready = plot.is_ready || remaining <= 0f;
                var progress = total <= 0 ? 1f : Mathf.Clamp01(1f - remaining / (float)total);
                if (ready) anyReady = true;
                if (progress > bestProgress) bestProgress = progress;
            }

            if (bestProgress < 0f)
            {
                _plant.enabled = false;
                return;
            }

            _plant.enabled = true;
            if (anyReady)
            {
                _plant.sprite = _tomatoSprite;
                var pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.06f;
                _plant.transform.localScale = Vector3.one * _markerSize * pulse;
                _plant.color = Color.white;
            }
            else
            {
                _plant.sprite = _seedlingSprite;
                var scale = Mathf.Lerp(0.45f, 1f, Mathf.Sqrt(bestProgress)) * _markerSize * 2f;
                _plant.transform.localScale = Vector3.one * scale;
                _plant.color = Color.Lerp(new Color(0.6f, 0.8f, 0.5f), Color.white, bestProgress);
            }
        }
    }
}
