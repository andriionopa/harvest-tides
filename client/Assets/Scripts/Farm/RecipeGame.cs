using System.Collections;
using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class RecipeGame : MonoBehaviour
    {
        private const float Gravity = 2600f;
        private const float FruitDisplay = 200f;
        private const float TapRadius = 132f;
        private static readonly string[] Fruits = { "apple", "strawberry", "vinograd", "чорниця", "kavyn", "orange", "cherry" };

        private static TMP_FontAsset _font;
        private static TMP_FontAsset Font => _font ??= TMP_FontAsset.CreateFontAsset(
            UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial" }, 48));

        private static Sprite _white;
        private static Sprite White => _white ??= MakeSquare(Color.white);
        private static Sprite _close;
        private static Sprite Close9 => _close ??= MakeCloseSprite();

        private RectTransform _root;
        private RectTransform _play;
        private RectTransform _goalPanel;
        private readonly Sprite[] _fruitSprites = new Sprite[Fruits.Length];

        private readonly List<Flyer> _flyers = new();
        private readonly List<int> _goalFruit = new();
        private readonly List<int> _goalNeed = new();
        private readonly List<int> _goalHave = new();
        private readonly List<TextMeshProUGUI> _goalLabels = new();
        private readonly List<RectTransform> _goalIcons = new();

        private string _sessionId;
        private int[] _bag;
        private int _spawnCursor;
        private readonly List<int> _collected = new();

        private float _spawnTimer;
        private bool _over;

        public static void Launch()
        {
            var go = new GameObject("RecipeGame");
            go.AddComponent<RecipeGame>().Begin();
        }

        private void Begin()
        {
            for (var i = 0; i < Fruits.Length; i++)
                _fruitSprites[i] = LoadSprite("Match3/" + Fruits[i]);
            BuildUi();
            _over = true;
            StartNewRun();
        }

        private async void StartNewRun()
        {
            RecipeStartResponse start;
            try
            {
                start = await Session.Api.StartRecipe();
            }
            catch (System.Exception e)
            {
                ShowEndCard("Склади рецепт", "Не вдалося почати:\n" + e.Message);
                return;
            }

            _sessionId = start.session_id;
            _bag = start.bag.ToArray();
            BuildGoals(start.goals);
            ResetRound();
        }

        private void ResetRound()
        {
            StopAllCoroutines();
            _flyers.Clear();
            ClearChildren(_play);
            _collected.Clear();
            _spawnCursor = 0;
            for (var i = 0; i < _goalHave.Count; i++)
            {
                _goalHave[i] = 0;
                UpdateGoalRow(i);
            }
            _spawnTimer = 0.6f;
            _over = false;
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("RecipeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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

            _play = NewRect("Play", _root);
            Stretch(_play);

            var title = Label(_root, "Склади рецепт", 64, new Color(1f, 0.96f, 0.82f), FontStyles.Bold,
                new Vector2(0f, -34f), new Vector2(0.5f, 1f), 700f, TextAlignmentOptions.Top);
            title.raycastTarget = false;

            _goalPanel = NewRect("Goals", _root);
            _goalPanel.anchorMin = _goalPanel.anchorMax = new Vector2(0f, 1f);
            _goalPanel.pivot = new Vector2(0f, 1f);
            _goalPanel.anchoredPosition = new Vector2(40f, -150f);

            BuildCloseButton();
        }

        private void BuildGoals(List<PuzzleGoal> goals)
        {
            ClearChildren(_goalPanel);
            _goalFruit.Clear();
            _goalNeed.Clear();
            _goalHave.Clear();
            _goalLabels.Clear();
            _goalIcons.Clear();

            const float rowH = 132f;
            const float pad = 24f;
            var width = 360f;
            var height = pad * 2f + goals.Count * rowH;

            var card = AddImage(_goalPanel, White, false);
            card.color = new Color(0.16f, 0.10f, 0.05f, 0.82f);
            card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(0f, 1f);
            card.rectTransform.pivot = new Vector2(0f, 1f);
            card.rectTransform.anchoredPosition = Vector2.zero;
            card.rectTransform.sizeDelta = new Vector2(width, height);

            for (var i = 0; i < goals.Count; i++)
            {
                var goal = goals[i];
                _goalFruit.Add(goal.fruit);
                _goalNeed.Add(goal.amount);
                _goalHave.Add(0);

                var y = pad + i * rowH;
                var icon = AddImage(_goalPanel, _fruitSprites[goal.fruit], false);
                icon.preserveAspect = true;
                Place(icon.rectTransform, 22f, y, 96f, 96f);
                _goalIcons.Add(icon.rectTransform);

                var label = Label(_goalPanel, $"0/{goal.amount}", 48, Color.white, FontStyles.Bold,
                    new Vector2(150f, -y - 12f), new Vector2(0f, 1f), 200f, TextAlignmentOptions.Left);
                label.raycastTarget = false;
                _goalLabels.Add(label);
            }
        }

        private void BuildCloseButton()
        {
            var btn = AddImage(_root, Close9, true);
            var rt = btn.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-30f, -30f);
            rt.sizeDelta = new Vector2(92f, 92f);
            btn.gameObject.AddComponent<Button>().onClick.AddListener(CloseGame);
        }

        private void Update()
        {
            if (_over) return;
            var dt = Time.deltaTime;
            StepSpawning(dt);
            StepFlyers(dt);
            ReadTap();
        }

        private void StepSpawning(float dt)
        {
            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            SpawnWave();
            _spawnTimer = Random.Range(0.55f, 0.95f);
        }

        private void SpawnWave()
        {
            var count = Random.value < 0.6f ? 1 : 2;
            for (var i = 0; i < count; i++)
            {
                if (_spawnCursor >= _bag.Length) return;
                SpawnFlyer(_spawnCursor, _bag[_spawnCursor]);
                _spawnCursor++;
            }
        }

        private void SpawnFlyer(int index, int fruit)
        {
            var halfW = _root.rect.width * 0.5f;
            var halfH = _root.rect.height * 0.5f;
            var startX = Random.Range(-halfW + 200f, halfW - 160f);
            var startY = -halfH - 140f;

            var img = AddImage(_play, _fruitSprites[fruit], false);
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(startX, startY);
            rt.sizeDelta = new Vector2(FruitDisplay, FruitDisplay);

            var toCenter = Mathf.Sign(-startX) * Random.Range(40f, 220f);
            _flyers.Add(new Flyer
            {
                Rt = rt,
                Img = img,
                Vel = new Vector2(toCenter, Random.Range(1650f, 2050f)),
                AngVel = Random.Range(-160f, 160f),
                Index = index,
                Type = fruit,
            });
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
                    Destroy(f.Rt.gameObject);
                    _flyers.RemoveAt(i);
                }
            }

            if (_spawnCursor >= _bag.Length && _flyers.Count == 0 && !AllFilled())
                EndRun();
        }

        private void ReadTap()
        {
            Vector2 screen;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                if (t.phase != TouchPhase.Began) return;
                screen = t.position;
            }
            else if (Input.GetMouseButtonDown(0))
            {
                screen = Input.mousePosition;
            }
            else
            {
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screen, null, out var local);
            TryCollect(local);
        }

        private void TryCollect(Vector2 point)
        {
            for (var i = _flyers.Count - 1; i >= 0; i--)
            {
                var f = _flyers[i];
                if (Vector2.Distance(f.Rt.anchoredPosition, point) > TapRadius) continue;
                var gi = FindUnfilledGoal(f.Type);
                if (gi < 0) continue;
                CollectFlyer(i, gi);
                return;
            }
        }

        private void CollectFlyer(int flyerIndex, int goalIndex)
        {
            var f = _flyers[flyerIndex];
            _flyers.RemoveAt(flyerIndex);
            _collected.Add(f.Index);
            _goalHave[goalIndex]++;
            UpdateGoalRow(goalIndex);

            var target = (Vector2)_play.InverseTransformPoint(_goalIcons[goalIndex].position);
            StartCoroutine(AnimateCollect(f.Img, f.Rt.anchoredPosition, target));
            SpawnPopup("+1", f.Rt.anchoredPosition + new Vector2(0f, 60f), new Color(0.6f, 1f, 0.55f));

            if (AllFilled()) EndRun();
        }

        private int FindUnfilledGoal(int fruit)
        {
            for (var i = 0; i < _goalFruit.Count; i++)
                if (_goalFruit[i] == fruit && _goalHave[i] < _goalNeed[i])
                    return i;
            return -1;
        }

        private bool AllFilled()
        {
            for (var i = 0; i < _goalHave.Count; i++)
                if (_goalHave[i] < _goalNeed[i])
                    return false;
            return _goalHave.Count > 0;
        }

        private void UpdateGoalRow(int i)
        {
            var done = _goalHave[i] >= _goalNeed[i];
            _goalLabels[i].text = done ? $"{_goalNeed[i]}/{_goalNeed[i]} ✓" : $"{_goalHave[i]}/{_goalNeed[i]}";
            _goalLabels[i].color = done ? new Color(0.5f, 0.92f, 0.4f) : Color.white;
        }

        private IEnumerator AnimateCollect(Image img, Vector2 from, Vector2 to)
        {
            var rt = img.rectTransform;
            var time = 0f;
            const float dur = 0.4f;
            while (time < dur)
            {
                var k = time / dur;
                rt.anchoredPosition = Vector2.Lerp(from, to, k * k);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, k);
                img.color = new Color(1f, 1f, 1f, 1f - 0.6f * k);
                time += Time.deltaTime;
                yield return null;
            }
            if (img != null) Destroy(img.gameObject);
        }

        private void SpawnPopup(string text, Vector2 pos, Color color)
        {
            var label = Label(_play, text, 52, color, FontStyles.Bold, pos, new Vector2(0.5f, 0.5f), 220f, TextAlignmentOptions.Center);
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.raycastTarget = false;
            StartCoroutine(AnimatePopup(label));
        }

        private IEnumerator AnimatePopup(TextMeshProUGUI label)
        {
            var rt = label.rectTransform;
            var start = rt.anchoredPosition;
            var time = 0f;
            while (time < 0.6f)
            {
                var t = time / 0.6f;
                rt.anchoredPosition = start + new Vector2(0f, Mathf.Lerp(0f, 80f, t));
                label.alpha = 1f - Mathf.Clamp01((t - 0.4f) / 0.6f);
                time += Time.deltaTime;
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
        }

        private void EndRun()
        {
            if (_over) return;
            _over = true;
            SubmitRun();
        }

        private async void SubmitRun()
        {
            RecipeCompleteResponse result;
            try
            {
                result = await Session.Api.CompleteRecipe(_sessionId, _collected.ToArray());
            }
            catch (System.Exception e)
            {
                ShowEndCard("Склади рецепт", "Помилка нагороди:\n" + e.Message);
                return;
            }

            if (result.won && GameBootstrap.Instance != null)
                await GameBootstrap.Instance.RefreshFarm();

            var title = result.won ? "Рецепт зібрано!" : "Не встиг зібрати";
            var detail = result.won ? $"+{result.coins_gained} монет" : "Спробуй ще раз";
            ShowEndCard(title, detail);
        }

        private void ShowEndCard(string title, string detail)
        {
            var bg = AddImage(_root, White, true);
            bg.color = new Color(0f, 0f, 0f, 0.62f);
            Stretch(bg.rectTransform);

            var card = AddImage(bg.transform, White, true);
            card.color = new Color(0.20f, 0.12f, 0.05f, 0.96f);
            card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(620f, 400f);
            card.rectTransform.anchoredPosition = Vector2.zero;

            Label(card.rectTransform, title, 54, new Color(1f, 0.95f, 0.8f), FontStyles.Bold,
                new Vector2(0f, -56f), new Vector2(0.5f, 1f), 560f, TextAlignmentOptions.Top);
            Label(card.rectTransform, detail, 38, new Color(1f, 0.86f, 0.5f), FontStyles.Bold,
                new Vector2(0f, -150f), new Vector2(0.5f, 1f), 560f, TextAlignmentOptions.Top);

            BuildButton(card.rectTransform, "Ще раз", new Vector2(-150f, 60f), new Color(0.42f, 0.69f, 0.22f), () =>
            {
                Destroy(bg.gameObject);
                StartNewRun();
            });
            BuildButton(card.rectTransform, "Вийти", new Vector2(150f, 60f), new Color(0.74f, 0.28f, 0.20f), CloseGame);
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

        private void CloseGame() => MiniGameLauncher.ReturnToMap();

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

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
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
        }
    }
}
