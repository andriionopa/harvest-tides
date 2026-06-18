using System.Collections;
using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class FruitNinjaGame : MonoBehaviour
    {
        private const float Gravity = 2600f;
        private const float FruitDisplay = 240f;
        private const float SliceRadius = 112f;
        private const int StartLives = 3;
        private const float BladeWidth = 18f;
        private const int TrailPoints = 14;
        private const float ComboWindow = 0.42f;
        private static readonly string[] Fruits = { "apple", "strawberry", "vinograd", "чорниця", "kavyn", "orange", "cherry" };
        private static readonly Color[] Juice =
        {
            new(0.56f, 0.78f, 0.26f),
            new(0.86f, 0.18f, 0.24f),
            new(0.55f, 0.24f, 0.66f),
            new(0.22f, 0.46f, 0.86f),
            new(0.94f, 0.22f, 0.32f),
            new(1f, 0.56f, 0.12f),
            new(0.72f, 0.07f, 0.14f),
        };

        private static TMP_FontAsset _font;
        private static TMP_FontAsset Font => _font ??= TMP_FontAsset.CreateFontAsset(
            UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial" }, 48));

        private static Sprite _white;
        private static Sprite White => _white ??= MakeSquare(Color.white);
        private static Sprite _circle;
        private static Sprite Circle => _circle ??= MakeCircle();
        private static Sprite _bomb;
        private static Sprite Bomb => _bomb ??= LoadSprite("FruitNinja/bomba");
        private static Sprite _heart;
        private static Sprite Heart => _heart ??= LoadSprite("FruitNinja/live_heart");

        private RectTransform _root;
        private RectTransform _splatLayer;
        private RectTransform _play;
        private readonly Sprite[] _fruitSprites = new Sprite[Fruits.Length];
        private readonly Sprite[] _leftHalves = new Sprite[Fruits.Length];
        private readonly Sprite[] _rightHalves = new Sprite[Fruits.Length];

        private readonly List<Flyer> _flyers = new();
        private readonly Image[] _bladeSegments = new Image[TrailPoints];
        private readonly List<Vector2> _trail = new();
        private readonly List<float> _recentSlices = new();
        private readonly List<Image> _lifeIcons = new();

        private TextMeshProUGUI _scoreLabel;
        private int _score;
        private int _lives;
        private float _elapsed;
        private float _spawnTimer;
        private bool _pressing;
        private bool _hadPointer;
        private Vector2 _prevPointer;
        private bool _over;

        private string _sessionId;
        private SpawnItem[] _sequence;
        private int _spawnCursor;
        private readonly List<int> _sliced = new();

        public static void Launch()
        {
            var go = new GameObject("FruitNinjaGame");
            go.AddComponent<FruitNinjaGame>().Begin();
        }

        private void Begin()
        {
            for (var i = 0; i < Fruits.Length; i++)
            {
                _fruitSprites[i] = LoadFruit(Fruits[i], out var left, out var right);
                _leftHalves[i] = left;
                _rightHalves[i] = right;
            }
            BuildUi();
            _over = true;
            StartNewRun();
        }

        private async void StartNewRun()
        {
            NinjaStartResponse start;
            try
            {
                start = await Session.Api.StartNinja();
            }
            catch (System.Exception e)
            {
                ShowMessage("Не вдалося почати:\n" + e.Message);
                return;
            }

            _sessionId = start.session_id;
            BuildSequence(start);
            ResetRound();
        }

        private void BuildSequence(NinjaStartResponse start)
        {
            var rng = new Xorshift((ulong)start.seed);
            _sequence = new SpawnItem[start.spawn_count];
            for (var i = 0; i < start.spawn_count; i++)
            {
                var isBomb = rng.Below(1000) < start.bomb_per_mille;
                var fruit = rng.Below(start.fruit_count);
                _sequence[i] = new SpawnItem(isBomb, fruit);
            }
        }

        private void ResetRound()
        {
            StopAllCoroutines();
            _flyers.Clear();
            ClearChildren(_play);
            ClearChildren(_splatLayer);
            _recentSlices.Clear();
            _sliced.Clear();
            _spawnCursor = 0;
            _score = 0;
            _lives = StartLives;
            _elapsed = 0f;
            _spawnTimer = 0.8f;
            _over = false;
            UpdateScore();
            RefreshLives();
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("FruitNinjaCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 110;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            _root = (RectTransform)canvasGo.transform;

            var bg = AddImage(_root, LoadSprite("FruitNinja/background"), false);
            Stretch(bg.rectTransform);

            _splatLayer = NewRect("Splat", _root);
            Stretch(_splatLayer);

            _play = NewRect("Play", _root);
            Stretch(_play);

            for (var i = 0; i < TrailPoints; i++)
            {
                var seg = AddImage(_root, White, false);
                seg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                seg.rectTransform.anchorMin = seg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                seg.enabled = false;
                _bladeSegments[i] = seg;
            }

            _scoreLabel = Label(_root, "0", 86, new Color(1f, 0.96f, 0.82f), FontStyles.Bold,
                new Vector2(0f, -36f), new Vector2(0.5f, 1f), 400f, TextAlignmentOptions.Top);

            BuildLives();
            BuildCloseButton();
        }

        private void BuildLives()
        {
            for (var i = 0; i < StartLives; i++)
            {
                var icon = AddImage(_root, Heart, false);
                icon.preserveAspect = true;
                var rt = icon.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(40f + i * 112f, -32f);
                rt.sizeDelta = new Vector2(100f, 100f);
                _lifeIcons.Add(icon);
            }
        }

        private void BuildCloseButton()
        {
            var btn = AddImage(_root, MakeCloseSprite(), true);
            var rt = btn.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-30f, -30f);
            rt.sizeDelta = new Vector2(92f, 92f);
            btn.gameObject.AddComponent<Button>().onClick.AddListener(Close);
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            ReadPointer();
            DrawTrail();
            if (!_over)
            {
                _elapsed += dt;
                StepSpawning(dt);
                StepFlyers(dt);
                StepSlicing();
            }
        }

        private void ReadPointer()
        {
            var pressing = false;
            Vector2 screenPos = default;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pressing = t.phase is not (TouchPhase.Ended or TouchPhase.Canceled);
                screenPos = t.position;
            }
            else if (Input.GetMouseButton(0))
            {
                pressing = true;
                screenPos = Input.mousePosition;
            }

            _pressing = pressing;
            if (!pressing)
            {
                _hadPointer = false;
                _trail.Clear();
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenPos, null, out var local);
            if (!_hadPointer)
            {
                _prevPointer = local;
                _hadPointer = true;
            }
            _trail.Add(local);
            while (_trail.Count > TrailPoints) _trail.RemoveAt(0);
        }

        private void DrawTrail()
        {
            for (var i = 0; i < _bladeSegments.Length; i++)
            {
                var seg = _bladeSegments[i];
                if (i >= _trail.Count - 1 || _trail.Count < 2)
                {
                    seg.enabled = false;
                    continue;
                }
                var a = _trail[i];
                var b = _trail[i + 1];
                var dir = b - a;
                var len = dir.magnitude;
                if (len < 0.01f)
                {
                    seg.enabled = false;
                    continue;
                }
                var progress = (i + 1) / (float)_trail.Count;
                seg.enabled = true;
                seg.rectTransform.anchoredPosition = (a + b) * 0.5f;
                seg.rectTransform.sizeDelta = new Vector2(len, BladeWidth * progress);
                seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                seg.color = new Color(1f, 1f, 1f, 0.25f + 0.6f * progress);
            }
        }

        private void StepSpawning(float dt)
        {
            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            SpawnWave();
            var pace = Mathf.Max(0.5f, 1.35f - _elapsed * 0.012f);
            _spawnTimer = Random.Range(0.55f, 1.0f) * pace;
        }

        private void SpawnWave()
        {
            var roll = Random.value;
            var count = roll < 0.55f ? 1 : roll < 0.85f ? 2 : 3;
            for (var i = 0; i < count; i++)
            {
                if (_spawnCursor >= _sequence.Length)
                {
                    EndRun();
                    return;
                }
                SpawnFlyer(_spawnCursor, _sequence[_spawnCursor]);
                _spawnCursor++;
            }
        }

        private void SpawnFlyer(int index, SpawnItem item)
        {
            var bomb = item.IsBomb;
            var halfW = _root.rect.width * 0.5f;
            var halfH = _root.rect.height * 0.5f;
            var startX = Random.Range(-halfW + 160f, halfW - 160f);
            var startY = -halfH - 140f;

            var img = AddImage(_play, bomb ? Bomb : _fruitSprites[item.Fruit], false);
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(startX, startY);
            var display = bomb ? FruitDisplay * 0.78f : FruitDisplay;
            rt.sizeDelta = new Vector2(display, display);

            var toCenter = Mathf.Sign(-startX) * Random.Range(40f, 260f);
            var flyer = new Flyer
            {
                Rt = rt,
                Img = img,
                Vel = new Vector2(toCenter, Random.Range(1750f, 2150f)),
                AngVel = Random.Range(-220f, 220f),
                Index = index,
                Type = bomb ? -1 : item.Fruit,
                IsBomb = bomb,
                Radius = SliceRadius,
            };
            _flyers.Add(flyer);
        }

        private void StepFlyers(float dt)
        {
            var halfH = _root.rect.height * 0.5f;
            for (var i = _flyers.Count - 1; i >= 0; i--)
            {
                var f = _flyers[i];
                f.Vel.y -= Gravity * dt;
                f.Rt.anchoredPosition += f.Vel * dt;
                f.Rt.localRotation *= Quaternion.Euler(0f, 0f, f.AngVel * dt);

                if (f.Rt.anchoredPosition.y < -halfH - 220f)
                {
                    if (!f.IsBomb) LoseLife();
                    Destroy(f.Rt.gameObject);
                    _flyers.RemoveAt(i);
                }
            }
        }

        private void StepSlicing()
        {
            if (!_pressing || _trail.Count < 2)
            {
                _prevPointer = _trail.Count > 0 ? _trail[^1] : _prevPointer;
                return;
            }
            var cur = _trail[^1];
            var prev = _prevPointer;
            _prevPointer = cur;
            if ((cur - prev).magnitude < 14f) return;

            for (var i = _flyers.Count - 1; i >= 0; i--)
            {
                var f = _flyers[i];
                if (DistanceToSegment(f.Rt.anchoredPosition, prev, cur) > f.Radius) continue;
                if (f.IsBomb)
                {
                    Explode(f.Rt.anchoredPosition);
                    Destroy(f.Rt.gameObject);
                    _flyers.RemoveAt(i);
                    EndRun();
                    return;
                }
                _sliced.Add(f.Index);
                SliceFruit(f, (cur - prev).normalized);
                _flyers.RemoveAt(i);
            }
        }

        private void SliceFruit(Flyer f, Vector2 dir)
        {
            var pos = f.Rt.anchoredPosition;
            var rot = f.Rt.localRotation;
            Destroy(f.Rt.gameObject);

            SpawnHalf(_leftHalves[f.Type], 1f, pos, rot, f.Vel + new Vector2(-Random.Range(260f, 420f), 120f), -1f);
            SpawnHalf(_rightHalves[f.Type], 0f, pos, rot, f.Vel + new Vector2(Random.Range(260f, 420f), 120f), 1f);
            SpawnJuice(pos, Juice[f.Type], dir);
            SpawnSlash(pos, dir, Juice[f.Type]);
            SpawnSplat(pos, Juice[f.Type], dir);

            _score++;
            UpdateScore();
            RegisterCombo(pos);
            SpawnPopup("+1", pos + new Vector2(0f, 70f), 48, new Color(1f, 0.95f, 0.7f));
        }

        private void RegisterCombo(Vector2 pos)
        {
            var now = Time.time;
            _recentSlices.Add(now);
            _recentSlices.RemoveAll(t => now - t > ComboWindow);
            if (_recentSlices.Count >= 3)
            {
                SpawnPopup($"Комбо x{_recentSlices.Count}!", pos, 64, new Color(1f, 0.78f, 0.2f));
                _recentSlices.Clear();
            }
        }

        private void SpawnHalf(Sprite sprite, float pivotX, Vector2 pos, Quaternion rot, Vector2 vel, float spinDir)
        {
            var img = AddImage(_play, sprite, false);
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(pivotX, 0.5f);
            rt.anchoredPosition = pos;
            rt.localRotation = rot;
            rt.sizeDelta = new Vector2(FruitDisplay * 0.5f, FruitDisplay);
            StartCoroutine(AnimateHalf(img, vel, spinDir * Random.Range(160f, 320f)));
        }

        private IEnumerator AnimateHalf(Image img, Vector2 vel, float angVel)
        {
            var rt = img.rectTransform;
            var halfH = _root.rect.height * 0.5f;
            var time = 0f;
            while (time < 2.2f)
            {
                var dt = Time.deltaTime;
                vel.y -= Gravity * dt;
                rt.anchoredPosition += vel * dt;
                rt.localRotation *= Quaternion.Euler(0f, 0f, angVel * dt);
                if (time > 1.2f) img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - (time - 1.2f)));
                if (rt.anchoredPosition.y < -halfH - 250f) break;
                time += dt;
                yield return null;
            }
            if (img != null) Destroy(img.gameObject);
        }

        private void SpawnJuice(Vector2 pos, Color color, Vector2 dir)
        {
            var count = Random.Range(14, 20);
            for (var i = 0; i < count; i++)
            {
                var drop = AddImage(_play, Circle, false);
                drop.color = color;
                var rt = drop.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                var size = Random.Range(14f, 52f);
                rt.sizeDelta = new Vector2(size, size);
                var along = dir * Random.Range(220f, 980f) * (Random.value < 0.5f ? 1f : -1f);
                var spread = new Vector2(-dir.y, dir.x) * Random.Range(-260f, 260f);
                var vel = along + spread + new Vector2(0f, 200f);
                StartCoroutine(AnimateJuice(drop, vel));
            }
        }

        private void SpawnSlash(Vector2 pos, Vector2 dir, Color color)
        {
            var slash = AddImage(_play, Circle, false);
            slash.color = new Color(color.r, color.g, color.b, 0.9f);
            var rt = slash.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(FruitDisplay * 1.4f, 26f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            StartCoroutine(AnimateSlash(slash));
        }

        private IEnumerator AnimateSlash(Image slash)
        {
            var rt = slash.rectTransform;
            var w = rt.sizeDelta.x;
            var time = 0f;
            while (time < 0.22f)
            {
                var t = time / 0.22f;
                rt.sizeDelta = new Vector2(Mathf.Lerp(w * 0.5f, w * 1.2f, t), Mathf.Lerp(26f, 4f, t));
                slash.color = new Color(slash.color.r, slash.color.g, slash.color.b, 0.9f * (1f - t));
                time += Time.deltaTime;
                yield return null;
            }
            if (slash != null) Destroy(slash.gameObject);
        }

        private void SpawnSplat(Vector2 pos, Color color, Vector2 dir)
        {
            var count = Random.Range(5, 8);
            for (var i = 0; i < count; i++)
            {
                var blob = AddImage(_splatLayer, Circle, false);
                blob.color = new Color(color.r * 0.85f, color.g * 0.85f, color.b * 0.85f, Random.Range(0.4f, 0.62f));
                var rt = blob.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                var spread = dir * Random.Range(-120f, 120f) + new Vector2(-dir.y, dir.x) * Random.Range(-90f, 90f);
                rt.anchoredPosition = pos + spread;
                var size = Random.Range(50f, 150f);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                rt.localScale = new Vector3(1f, Random.Range(0.55f, 1f), 1f);
                rt.sizeDelta = new Vector2(size, size);
                StartCoroutine(AnimateSplat(blob, size));
            }
        }

        private IEnumerator AnimateSplat(Image blob, float size)
        {
            var rt = blob.rectTransform;
            var baseColor = blob.color;
            var scaleY = rt.localScale.y;
            var pop = 0f;
            while (pop < 0.12f)
            {
                var t = pop / 0.12f;
                rt.localScale = new Vector3(Mathf.Lerp(0.2f, 1f, t), scaleY * Mathf.Lerp(0.2f, 1f, t), 1f);
                pop += Time.deltaTime;
                yield return null;
            }
            rt.localScale = new Vector3(1f, scaleY, 1f);
            yield return new WaitForSeconds(5f);
            var time = 0f;
            while (time < 0.9f)
            {
                blob.color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * (1f - time / 0.9f));
                time += Time.deltaTime;
                yield return null;
            }
            if (blob != null) Destroy(blob.gameObject);
        }

        private IEnumerator AnimateJuice(Image drop, Vector2 vel)
        {
            var rt = drop.rectTransform;
            var time = 0f;
            var startColor = drop.color;
            while (time < 0.6f)
            {
                var dt = Time.deltaTime;
                vel.y -= Gravity * 1.4f * dt;
                rt.anchoredPosition += vel * dt;
                var t = time / 0.6f;
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, t);
                drop.color = new Color(startColor.r, startColor.g, startColor.b, 1f - t);
                time += dt;
                yield return null;
            }
            if (drop != null) Destroy(drop.gameObject);
        }

        private void SpawnPopup(string text, Vector2 pos, int size, Color color)
        {
            var label = Label(_play, text, size, color, FontStyles.Bold, pos, new Vector2(0.5f, 0.5f), 420f, TextAlignmentOptions.Center);
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.raycastTarget = false;
            StartCoroutine(AnimatePopup(label));
        }

        private IEnumerator AnimatePopup(TextMeshProUGUI label)
        {
            var rt = label.rectTransform;
            var start = rt.anchoredPosition;
            var time = 0f;
            while (time < 0.7f)
            {
                var t = time / 0.7f;
                rt.anchoredPosition = start + new Vector2(0f, Mathf.Lerp(0f, 90f, t));
                rt.localScale = Vector3.one * Mathf.Lerp(0.7f, 1.1f, Mathf.Sin(t * Mathf.PI));
                label.alpha = 1f - Mathf.Clamp01((t - 0.4f) / 0.6f);
                time += Time.deltaTime;
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
        }

        private void Explode(Vector2 pos)
        {
            for (var i = 0; i < 18; i++)
            {
                var spark = AddImage(_play, Circle, false);
                spark.color = i % 2 == 0 ? new Color(1f, 0.7f, 0.1f) : new Color(0.5f, 0.5f, 0.5f);
                var rt = spark.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = Vector2.one * Random.Range(30f, 70f);
                var angle = Random.Range(0f, Mathf.PI * 2f);
                StartCoroutine(AnimateJuice(spark, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(500f, 1100f)));
            }
            var flash = AddImage(_root, White, false);
            Stretch(flash.rectTransform);
            flash.color = new Color(1f, 1f, 1f, 0.85f);
            StartCoroutine(FadeFlash(flash));
        }

        private IEnumerator FadeFlash(Image flash)
        {
            var time = 0f;
            while (time < 0.45f)
            {
                flash.color = new Color(1f, 0.95f, 0.85f, Mathf.Lerp(0.85f, 0f, time / 0.45f));
                time += Time.deltaTime;
                yield return null;
            }
            if (flash != null) Destroy(flash.gameObject);
        }

        private void LoseLife()
        {
            if (_over) return;
            _lives = Mathf.Max(0, _lives - 1);
            RefreshLives();
            if (_lives <= 0) EndRun();
        }

        private void RefreshLives()
        {
            for (var i = 0; i < _lifeIcons.Count; i++)
                _lifeIcons[i].color = i < _lives
                    ? Color.white
                    : new Color(0.28f, 0.28f, 0.28f, 0.55f);
        }

        private void UpdateScore() => _scoreLabel.text = _score.ToString();

        private void EndRun()
        {
            if (_over) return;
            _over = true;
            foreach (var f in _flyers)
                if (f.Rt != null) StartCoroutine(AnimateHalf(f.Img, f.Vel, f.AngVel));
            _flyers.Clear();
            SubmitRun();
        }

        private async void SubmitRun()
        {
            NinjaCompleteResponse result;
            try
            {
                result = await Session.Api.CompleteNinja(_sessionId, _sliced.ToArray());
            }
            catch (System.Exception e)
            {
                ShowMessage("Помилка нагороди:\n" + e.Message);
                return;
            }

            if (result.won && GameBootstrap.Instance != null)
                await GameBootstrap.Instance.RefreshFarm();

            var title = result.won ? "Перемога!" : "Гру закінчено";
            var detail = result.won
                ? $"+{result.coins_gained} монет"
                : $"Потрібно більше за {result.win_score}";
            ShowEndCard(title, $"Рахунок: {result.score}", detail);
        }

        private void ShowMessage(string text) => ShowEndCard("Fruit Ninja", text, "");

        private void ShowEndCard(string title, string line1, string line2)
        {
            var bg = AddImage(_root, White, true);
            bg.color = new Color(0f, 0f, 0f, 0.62f);
            Stretch(bg.rectTransform);

            var card = AddImage(bg.transform, White, true);
            card.color = new Color(0.20f, 0.12f, 0.05f, 0.96f);
            card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(620f, 460f);
            card.rectTransform.anchoredPosition = Vector2.zero;

            Label(card.rectTransform, title, 56, new Color(1f, 0.95f, 0.8f), FontStyles.Bold,
                new Vector2(0f, -48f), new Vector2(0.5f, 1f), 560f, TextAlignmentOptions.Top);
            Label(card.rectTransform, line1, 44, new Color(1f, 0.86f, 0.5f), FontStyles.Bold,
                new Vector2(0f, -140f), new Vector2(0.5f, 1f), 560f, TextAlignmentOptions.Top);
            Label(card.rectTransform, line2, 34, new Color(0.95f, 0.9f, 0.78f), FontStyles.Normal,
                new Vector2(0f, -212f), new Vector2(0.5f, 1f), 560f, TextAlignmentOptions.Top);

            BuildButton(card.rectTransform, "Ще раз", new Vector2(-150f, 70f), new Color(0.42f, 0.69f, 0.22f), () =>
            {
                Destroy(bg.gameObject);
                StartNewRun();
            });
            BuildButton(card.rectTransform, "Вийти", new Vector2(150f, 70f), new Color(0.74f, 0.28f, 0.20f), Close);
        }

        private void BuildButton(Transform parent, string text, Vector2 pos, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var btn = AddImage(parent, White, true);
            btn.color = color;
            btn.rectTransform.anchorMin = btn.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            btn.rectTransform.pivot = new Vector2(0.5f, 0f);
            btn.rectTransform.anchoredPosition = pos;
            btn.rectTransform.sizeDelta = new Vector2(260f, 96f);
            btn.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
            var label = Label(btn.rectTransform, text, 38, Color.white, FontStyles.Bold, Vector2.zero, new Vector2(0.5f, 0.5f), 260f, TextAlignmentOptions.Center);
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        }

        private void Close() => MiniGameLauncher.ReturnToMap();

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, Vector2.Dot(ab, ab)));
            return Vector2.Distance(p, a + ab * t);
        }

        private Sprite LoadFruit(string name, out Sprite left, out Sprite right)
        {
            var tex = Resources.Load<Texture2D>("Match3/" + name);
            if (tex == null)
            {
                left = null;
                right = null;
                return null;
            }
            var w = tex.width;
            var h = tex.height;
            left = Sprite.Create(tex, new Rect(0, 0, w * 0.5f, h), new Vector2(1f, 0.5f), 100f);
            right = Sprite.Create(tex, new Rect(w * 0.5f, 0, w * 0.5f, h), new Vector2(0f, 0.5f), 100f);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite LoadSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null ? null
                : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (var i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }

        private static Image AddImage(Transform parent, Sprite sprite, bool raycast)
        {
            var go = new GameObject("Img", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = raycast;
            return image;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI Label(Transform parent, string text, int size, Color color, FontStyles style,
            Vector2 anchoredPos, Vector2 anchor, float width, TextAlignmentOptions align)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, size + 24f);
            return t;
        }

        private static Sprite MakeSquare(Color color)
        {
            var tex = new Texture2D(4, 4) { hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[16];
            for (var i = 0; i < px.Length; i++) px[i] = color;
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeCircle()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            var c = (n - 1) * 0.5f;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) / 0.12f));
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeCloseSprite()
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            var c = (n - 1) * 0.5f;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var dx = x - c;
                var dy = y - c;
                var dist = Mathf.Sqrt(dx * dx + dy * dy) / c;
                if (dist > 0.96f)
                {
                    px[y * n + x] = Color.clear;
                    continue;
                }
                var col = Color.Lerp(new Color(0.86f, 0.26f, 0.22f), new Color(0.62f, 0.12f, 0.12f), dist);
                var arm = Mathf.Min(Mathf.Abs(dx - dy), Mathf.Abs(dx + dy));
                if (arm < 7f && Mathf.Abs(dx) < c * 0.5f && Mathf.Abs(dy) < c * 0.5f)
                    col = Color.white;
                px[y * n + x] = new Color(col.r, col.g, col.b, Mathf.Clamp01((0.96f - dist) / 0.06f));
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private class Flyer
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Vel;
            public float AngVel;
            public int Index;
            public int Type;
            public bool IsBomb;
            public float Radius;
        }

        private readonly struct SpawnItem
        {
            public readonly bool IsBomb;
            public readonly int Fruit;

            public SpawnItem(bool isBomb, int fruit)
            {
                IsBomb = isBomb;
                Fruit = fruit;
            }
        }

        private sealed class Xorshift
        {
            private ulong _state;

            public Xorshift(ulong seed) => _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

            public int Below(int bound)
            {
                var x = _state;
                x ^= x >> 12;
                x ^= x << 25;
                x ^= x >> 27;
                _state = x;
                return (int)(unchecked(x * 0x2545F4914F6CDD1DUL) % (ulong)bound);
            }
        }
    }
}
