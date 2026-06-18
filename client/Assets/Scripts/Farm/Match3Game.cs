using System.Collections;
using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class Match3Game : MonoBehaviour
    {
        private const int Cols = 7;
        private const int Rows = 7;
        private const float Cell = 116f;
        private const float SwapDur = 0.18f;
        private const float PopDur = 0.22f;
        private const float FallDur = 0.32f;
        private const float SettleDur = 0.12f;
        private static readonly string[] Fruits = { "apple", "strawberry", "vinograd", "чорниця", "kavyn", "orange", "cherry" };

        private static TMP_FontAsset _font;
        private static TMP_FontAsset Font => _font ??= TMP_FontAsset.CreateFontAsset(
            UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial" }, 48));

        private static Sprite _cellSprite;
        private static Sprite Cell9 => _cellSprite ??= MakeRoundedSprite(96, 0.22f,
            new Color(0.27f, 0.31f, 0.42f, 0.97f), new Color(0.11f, 0.13f, 0.20f, 0.97f),
            new Color(0.05f, 0.06f, 0.10f, 0.97f), 0.13f);
        private static Sprite _boardBack;
        private static Sprite BoardBack => _boardBack ??= MakeRoundedSprite(128, 0.06f,
            new Color(0.10f, 0.12f, 0.18f, 0.98f), new Color(0.05f, 0.06f, 0.10f, 0.98f),
            new Color(0.03f, 0.04f, 0.07f, 0.98f), 0.05f);
        private static Sprite _white;
        private static Sprite White => _white ??= MakeSprite(Color.white);
        private static Sprite _woodFrame;
        private static Sprite WoodFrame => _woodFrame ??= MakeWoodFrameSprite();
        private static Sprite _closeBtn;
        private static Sprite CloseBtn => _closeBtn ??= MakeCloseButtonSprite();

        private const float BoardSize = Cols * Cell;
        private const float FrameSize = 956f;

        private RectTransform _root;
        private RectTransform _board;
        private readonly Sprite[] _fruitSprites = new Sprite[Fruits.Length];
        private readonly int[,] _grid = new int[Cols, Rows];
        private readonly Image[,] _tiles = new Image[Cols, Rows];

        private readonly List<int> _goalType = new();
        private readonly List<int> _goalLeft = new();
        private readonly List<TextMeshProUGUI> _goalLabels = new();
        private readonly List<Image> _goalIcons = new();
        private TextMeshProUGUI _movesLabel;

        private int _level;
        private int _moves;
        private string _sessionId;
        private Xorshift _rng;
        private readonly List<SwapLog> _log = new();
        private Vector2Int _selected = new(-1, -1);
        private bool _busy;
        private bool _ended;

        public static void Launch(int level)
        {
            var go = new GameObject("Match3Game");
            go.AddComponent<Match3Game>().BeginGame(level);
        }

        private async void BeginGame(int level)
        {
            _level = level;
            for (var i = 0; i < Fruits.Length; i++)
                _fruitSprites[i] = LoadSprite(Fruits[i]);

            PuzzleStartResponse start;
            try
            {
                start = await Session.Api.StartPuzzle(level);
            }
            catch (System.Exception e)
            {
                _ended = true;
                BuildUi();
                ShowResult("Не вдалося почати рівень:\n" + e.Message);
                return;
            }

            _sessionId = start.session_id;
            _moves = start.move_limit;
            _rng = new Xorshift((ulong)start.seed);
            foreach (var goal in start.goals)
            {
                _goalType.Add(goal.fruit);
                _goalLeft.Add(goal.amount);
            }

            BuildUi();
            FillBoard();
            RenderTiles();
            UpdateDashboard();
        }

        private void FillBoard()
        {
            for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Cols; c++)
            {
                while (true)
                {
                    var f = _rng.Below(Fruits.Length);
                    var badH = c >= 2 && _grid[c - 1, r] == f && _grid[c - 2, r] == f;
                    var badV = r >= 2 && _grid[c, r - 1] == f && _grid[c, r - 2] == f;
                    if (!badH && !badV)
                    {
                        _grid[c, r] = f;
                        break;
                    }
                }
            }
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("Match3Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            _root = (RectTransform)canvasGo.transform;

            var bg = AddImage(_root, LoadSprite("backgroug_for_my_match_game"), false);
            Stretch(bg.rectTransform);
            bg.color = new Color(0.7f, 0.7f, 0.7f, 1f);

            var frame = AddImage(_root, WoodFrame, false);
            frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            frame.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            frame.rectTransform.anchoredPosition = new Vector2(190f, 0f);
            frame.rectTransform.sizeDelta = new Vector2(FrameSize, FrameSize);

            _board = NewRect("Board", _root);
            _board.anchorMin = _board.anchorMax = new Vector2(0.5f, 0.5f);
            _board.pivot = new Vector2(0.5f, 0.5f);
            _board.anchoredPosition = new Vector2(190f, 0f);
            _board.sizeDelta = new Vector2(BoardSize, BoardSize);

            var backdrop = AddImage(_board, BoardBack, false);
            Place(backdrop.rectTransform, Vector2.zero, BoardSize + 22f, BoardSize + 22f);

            for (var c = 0; c < Cols; c++)
            for (var r = 0; r < Rows; r++)
            {
                var pos = CellPos(c, r);
                var cellBg = AddImage(_board, Cell9, false);
                Place(cellBg.rectTransform, pos, Cell - 8f, Cell - 8f);

                var tile = AddImage(_board, null, true);
                Place(tile.rectTransform, pos, Cell - 12f, Cell - 12f);
                tile.preserveAspect = true;
                var cc = c;
                var rr = r;
                tile.gameObject.AddComponent<Button>().onClick.AddListener(() => OnTileClick(cc, rr));
                _tiles[c, r] = tile;
            }

            BuildDashboard();
            BuildCloseButton();
        }

        private void BuildDashboard()
        {
            const float pw = 484f;
            const float ph = 726f;
            var panel = AddImage(_root, LoadSprite("frame_for_target"), false);
            var px = panel.rectTransform;
            px.anchorMin = px.anchorMax = new Vector2(0f, 0.5f);
            px.pivot = new Vector2(0f, 0.5f);
            px.anchoredPosition = new Vector2(40f, 0f);
            px.sizeDelta = new Vector2(pw, ph);

            var dark = new Color(0.32f, 0.18f, 0.05f);
            Label(px, $"Рівень {_level}", 34, dark, FontStyles.Bold, new Vector2(0f, -0.105f * ph), pw - 60f, TextAlignmentOptions.Top);
            Label(px, "Цілі:", 28, dark, FontStyles.Bold, new Vector2(0f, -0.185f * ph), pw - 60f, TextAlignmentOptions.Top);

            var goalTops = new[] { 0.265f, 0.41f, 0.555f };
            for (var i = 0; i < _goalType.Count; i++)
            {
                var y = -goalTops[i] * ph;
                var icon = AddImage(px, _fruitSprites[_goalType[i]], false);
                icon.preserveAspect = true;
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                icon.rectTransform.pivot = new Vector2(0.5f, 1f);
                icon.rectTransform.anchoredPosition = new Vector2(-0.16f * pw, y);
                icon.rectTransform.sizeDelta = new Vector2(96f, 96f);

                var label = Label(px, _goalLeft[i].ToString(), 46, dark, FontStyles.Bold,
                    new Vector2(0.16f * pw, y - 26f), 150f, TextAlignmentOptions.Left);
                _goalIcons.Add(icon);
                _goalLabels.Add(label);
            }

            Label(px, "Ходи", 28, dark, FontStyles.Bold, new Vector2(0f, -0.775f * ph), pw - 60f, TextAlignmentOptions.Top);
            _movesLabel = Label(px, _moves.ToString(), 60, dark, FontStyles.Bold, new Vector2(0f, -0.86f * ph), pw - 60f, TextAlignmentOptions.Top);
        }

        private void BuildCloseButton()
        {
            var btn = AddImage(_root, CloseBtn, true);
            btn.preserveAspect = true;
            var rt = btn.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(190f + FrameSize * 0.5f - 24f, FrameSize * 0.5f - 24f);
            rt.sizeDelta = new Vector2(104f, 104f);
            btn.gameObject.AddComponent<Button>().onClick.AddListener(Close);
        }

        private void OnTileClick(int c, int r)
        {
            if (_busy || _ended) return;
            if (_selected.x < 0)
            {
                Select(c, r);
                return;
            }
            if (_selected.x == c && _selected.y == r)
            {
                Deselect();
                return;
            }
            if (IsAdjacent(_selected, new Vector2Int(c, r)))
                TrySwap(_selected, new Vector2Int(c, r));
            else
                Select(c, r);
        }

        private void Select(int c, int r)
        {
            Deselect();
            _selected = new Vector2Int(c, r);
            _tiles[c, r].transform.localScale = Vector3.one * 1.18f;
        }

        private void Deselect()
        {
            if (_selected.x >= 0)
                _tiles[_selected.x, _selected.y].transform.localScale = Vector3.one;
            _selected = new Vector2Int(-1, -1);
        }

        private static bool IsAdjacent(Vector2Int a, Vector2Int b) =>
            Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 1;

        private void TrySwap(Vector2Int a, Vector2Int b)
        {
            StartCoroutine(SwapRoutine(a, b));
        }

        private IEnumerator SwapRoutine(Vector2Int a, Vector2Int b)
        {
            _busy = true;
            Deselect();
            (_grid[a.x, a.y], _grid[b.x, b.y]) = (_grid[b.x, b.y], _grid[a.x, a.y]);
            yield return AnimateSwap(a, b);

            if (FindMatches().Count == 0)
            {
                (_grid[a.x, a.y], _grid[b.x, b.y]) = (_grid[b.x, b.y], _grid[a.x, a.y]);
                yield return AnimateSwap(a, b);
                RenderTiles();
                _busy = false;
                yield break;
            }

            _moves--;
            _log.Add(new SwapLog(a.x, a.y, b.x, b.y));
            UpdateDashboard();
            yield return ResolveCascadesAnimated(true);
            RenderTiles();
            UpdateDashboard();
            _busy = false;
            CheckEnd();
        }

        private HashSet<Vector2Int> FindMatches()
        {
            var matched = new HashSet<Vector2Int>();
            for (var r = 0; r < Rows; r++)
            {
                var c = 0;
                while (c < Cols)
                {
                    var type = _grid[c, r];
                    var run = 1;
                    while (c + run < Cols && _grid[c + run, r] == type) run++;
                    if (run >= 3)
                        for (var k = 0; k < run; k++) matched.Add(new Vector2Int(c + k, r));
                    c += run;
                }
            }
            for (var c = 0; c < Cols; c++)
            {
                var r = 0;
                while (r < Rows)
                {
                    var type = _grid[c, r];
                    var run = 1;
                    while (r + run < Rows && _grid[c, r + run] == type) run++;
                    if (run >= 3)
                        for (var k = 0; k < run; k++) matched.Add(new Vector2Int(c, r + k));
                    r += run;
                }
            }
            return matched;
        }

        private IEnumerator ResolveCascadesAnimated(bool countGoals)
        {
            var cascade = 0;
            while (true)
            {
                var matches = FindMatches();
                if (matches.Count == 0) yield break;
                cascade++;
                yield return AnimatePop(matches, cascade);
                foreach (var cell in matches)
                {
                    if (countGoals) ScoreGoal(_grid[cell.x, cell.y]);
                    _grid[cell.x, cell.y] = -1;
                }
                if (cascade >= 3)
                    yield return AnimateCombo(cascade, matches);
                var falls = Collapse();
                UpdateDashboard();
                yield return AnimateFalls(falls);
            }
        }

        private List<FallMove> Collapse()
        {
            var falls = new List<FallMove>();
            for (var c = 0; c < Cols; c++)
            {
                var write = Rows - 1;
                for (var r = Rows - 1; r >= 0; r--)
                    if (_grid[c, r] >= 0)
                    {
                        var type = _grid[c, r];
                        _grid[c, write] = type;
                        if (write != r) falls.Add(new FallMove(c, r, write, type, false));
                        write--;
                    }
                var newIndex = 0;
                for (; write >= 0; write--)
                {
                    var type = _rng.Below(Fruits.Length);
                    _grid[c, write] = type;
                    falls.Add(new FallMove(c, -1 - newIndex, write, type, true));
                    newIndex++;
                }
            }
            return falls;
        }

        private void ScoreGoal(int type)
        {
            for (var i = 0; i < _goalType.Count; i++)
                if (_goalType[i] == type && _goalLeft[i] > 0)
                {
                    _goalLeft[i]--;
                    if (_goalIcons.Count > i)
                        StartCoroutine(PulseGoal(i));
                }
        }

        private void CheckEnd()
        {
            var won = true;
            foreach (var left in _goalLeft)
                if (left > 0) won = false;

            if (won) Finish(true);
            else if (_moves <= 0) Finish(false);
        }

        private async void Finish(bool won)
        {
            _busy = true;
            _ended = true;
            if (!won)
            {
                ShowResult("Ходи скінчились!\nСпробуй ще");
                return;
            }

            try
            {
                var moves = new object[_log.Count];
                for (var i = 0; i < _log.Count; i++)
                    moves[i] = new { ax = _log[i].Ax, ay = _log[i].Ay, bx = _log[i].Bx, by = _log[i].By };
                var result = await Session.Api.CompletePuzzle(_sessionId, moves);
                if (!result.won)
                {
                    ShowResult("Сервер не підтвердив\nперемогу. Спробуй ще");
                    return;
                }
                if (GameBootstrap.Instance != null) await GameBootstrap.Instance.RefreshFarm();
                ShowResult($"Перемога!\n{result.stars} з 3 зірок\n+{result.coins_gained} монет");
            }
            catch (System.Exception e)
            {
                ShowResult("Помилка нагороди:\n" + e.Message);
            }
        }

        private void RenderTiles()
        {
            for (var c = 0; c < Cols; c++)
            for (var r = 0; r < Rows; r++)
            {
                _tiles[c, r].sprite = _fruitSprites[_grid[c, r]];
                var rt = _tiles[c, r].rectTransform;
                rt.anchoredPosition = CellPos(c, r);
                rt.localScale = Vector3.one;
                _tiles[c, r].color = Color.white;
            }
        }

        private IEnumerator AnimateSwap(Vector2Int a, Vector2Int b)
        {
            var first = _tiles[a.x, a.y].rectTransform;
            var second = _tiles[b.x, b.y].rectTransform;
            var firstFrom = CellPos(a.x, a.y);
            var secondFrom = CellPos(b.x, b.y);
            var firstTo = CellPos(b.x, b.y);
            var secondTo = CellPos(a.x, a.y);
            var time = 0f;
            while (time < SwapDur)
            {
                var t = Mathf.SmoothStep(0f, 1f, time / SwapDur);
                first.anchoredPosition = Vector2.LerpUnclamped(firstFrom, firstTo, t);
                second.anchoredPosition = Vector2.LerpUnclamped(secondFrom, secondTo, t);
                time += Time.deltaTime;
                yield return null;
            }
            first.anchoredPosition = firstFrom;
            second.anchoredPosition = secondFrom;
            RenderTiles();
        }

        private IEnumerator AnimatePop(HashSet<Vector2Int> matches, int cascade)
        {
            var center = MatchCenter(matches);
            SpawnGoldText(cascade == 1 ? $"+{matches.Count}" : $"Комбо x{cascade}", center + new Vector2(0f, 42f), cascade >= 3 ? 44 : 34);
            SpawnBurst(matches, cascade);
            var time = 0f;
            while (time < PopDur)
            {
                var t = time / PopDur;
                var scale = t < 0.35f
                    ? Mathf.Lerp(1f, 1.28f, t / 0.35f)
                    : Mathf.Lerp(1.28f, 0.05f, (t - 0.35f) / 0.65f);
                var alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01((t - 0.25f) / 0.75f));
                foreach (var cell in matches)
                {
                    var tile = _tiles[cell.x, cell.y];
                    tile.rectTransform.localScale = Vector3.one * scale;
                    tile.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI) * 12f);
                    tile.color = new Color(1f, 1f, 1f, alpha);
                }
                time += Time.deltaTime;
                yield return null;
            }
            foreach (var cell in matches)
            {
                var tile = _tiles[cell.x, cell.y];
                tile.rectTransform.localScale = Vector3.zero;
                tile.rectTransform.localRotation = Quaternion.identity;
                tile.color = new Color(1f, 1f, 1f, 0f);
            }
        }

        private IEnumerator AnimateCombo(int cascade, HashSet<Vector2Int> matches)
        {
            var center = MatchCenter(matches);
            SpawnGoldText($"Супер x{cascade}", center, 56);
            var time = 0f;
            while (time < 0.18f)
            {
                var t = time / 0.18f;
                _board.localScale = Vector3.one * (1f + Mathf.Sin(t * Mathf.PI) * 0.04f);
                time += Time.deltaTime;
                yield return null;
            }
            _board.localScale = Vector3.one;
        }

        private IEnumerator AnimateFalls(List<FallMove> falls)
        {
            RenderTiles();
            foreach (var fall in falls)
            {
                var tile = _tiles[fall.Col, fall.ToRow];
                tile.sprite = _fruitSprites[fall.Type];
                tile.color = Color.white;
                tile.rectTransform.localScale = fall.IsNew ? Vector3.one * 0.8f : Vector3.one;
                tile.rectTransform.anchoredPosition = CellPos(fall.Col, fall.FromRow);
            }

            var time = 0f;
            while (time < FallDur)
            {
                var t = 1f - Mathf.Pow(1f - Mathf.Clamp01(time / FallDur), 3f);
                foreach (var fall in falls)
                {
                    var tile = _tiles[fall.Col, fall.ToRow].rectTransform;
                    tile.anchoredPosition = Vector2.LerpUnclamped(CellPos(fall.Col, fall.FromRow), CellPos(fall.Col, fall.ToRow), t);
                    tile.localScale = Vector3.one * Mathf.Lerp(fall.IsNew ? 0.8f : 1f, 1f, t);
                }
                time += Time.deltaTime;
                yield return null;
            }
            foreach (var fall in falls)
            {
                var tile = _tiles[fall.Col, fall.ToRow].rectTransform;
                tile.anchoredPosition = CellPos(fall.Col, fall.ToRow);
                tile.localScale = Vector3.one;
                tile.localRotation = Quaternion.identity;
            }
            if (falls.Count > 0) yield return SettleTiles(falls);
            RenderTiles();
        }

        private IEnumerator SettleTiles(List<FallMove> falls)
        {
            var time = 0f;
            while (time < SettleDur)
            {
                var t = time / SettleDur;
                var scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.08f;
                foreach (var fall in falls)
                    _tiles[fall.Col, fall.ToRow].rectTransform.localScale = Vector3.one * scale;
                time += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator PulseGoal(int index)
        {
            if (index < 0 || index >= _goalIcons.Count || index >= _goalLabels.Count) yield break;
            var icon = _goalIcons[index].rectTransform;
            var label = _goalLabels[index].rectTransform;
            var time = 0f;
            while (time < 0.16f)
            {
                var t = time / 0.16f;
                var scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.16f;
                icon.localScale = Vector3.one * scale;
                label.localScale = Vector3.one * scale;
                time += Time.deltaTime;
                yield return null;
            }
            icon.localScale = Vector3.one;
            label.localScale = Vector3.one;
        }

        private void SpawnGoldText(string text, Vector2 position, int size)
        {
            var shadow = Label(_board, text, size, new Color(0.38f, 0.17f, 0.02f), FontStyles.Bold, position + new Vector2(3f, -4f), 280f, TextAlignmentOptions.Center);
            var label = Label(_board, text, size, new Color(1f, 0.82f, 0.2f), FontStyles.Bold, position, 280f, TextAlignmentOptions.Center);
            CenterLabel(shadow.rectTransform, position + new Vector2(3f, -4f));
            CenterLabel(label.rectTransform, position);
            shadow.raycastTarget = false;
            label.raycastTarget = false;
            StartCoroutine(AnimateFloatingText(label, shadow));
        }

        private IEnumerator AnimateFloatingText(TextMeshProUGUI label, TextMeshProUGUI shadow)
        {
            var rt = label.rectTransform;
            var shadowRt = shadow.rectTransform;
            var start = rt.anchoredPosition;
            var shadowStart = shadowRt.anchoredPosition;
            var time = 0f;
            while (time < 0.7f)
            {
                var t = time / 0.7f;
                var offset = new Vector2(0f, Mathf.Lerp(0f, 72f, t));
                var scale = Mathf.Lerp(0.72f, 1.08f, Mathf.Sin(t * Mathf.PI));
                var alpha = 1f - Mathf.Clamp01((t - 0.45f) / 0.55f);
                rt.anchoredPosition = start + offset;
                shadowRt.anchoredPosition = shadowStart + offset;
                rt.localScale = Vector3.one * scale;
                shadowRt.localScale = Vector3.one * scale;
                label.alpha = alpha;
                shadow.alpha = alpha;
                time += Time.deltaTime;
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
            if (shadow != null) Destroy(shadow.gameObject);
        }

        private void SpawnBurst(HashSet<Vector2Int> matches, int cascade)
        {
            foreach (var cell in matches)
            {
                var count = cascade >= 3 ? 8 : 4;
                for (var i = 0; i < count; i++)
                {
                    var sparkle = AddImage(_board, White, false);
                    sparkle.color = i % 2 == 0 ? new Color(1f, 0.78f, 0.16f, 1f) : new Color(1f, 0.96f, 0.56f, 1f);
                    sparkle.rectTransform.sizeDelta = Vector2.one * (cascade >= 3 ? 18f : 12f);
                    sparkle.rectTransform.anchorMin = sparkle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    sparkle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    sparkle.rectTransform.anchoredPosition = CellPos(cell.x, cell.y);
                    sparkle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    var angle = i * Mathf.PI * 2f / count;
                    var distance = cascade >= 3 ? 62f : 42f;
                    StartCoroutine(AnimateSparkle(sparkle, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance));
                }
            }
        }

        private IEnumerator AnimateSparkle(Image sparkle, Vector2 offset)
        {
            var rt = sparkle.rectTransform;
            var start = rt.anchoredPosition;
            var time = 0f;
            while (time < 0.34f)
            {
                var t = time / 0.34f;
                rt.anchoredPosition = Vector2.LerpUnclamped(start, start + offset, t);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.1f, t);
                sparkle.color = new Color(sparkle.color.r, sparkle.color.g, sparkle.color.b, 1f - t);
                time += Time.deltaTime;
                yield return null;
            }
            if (sparkle != null) Destroy(sparkle.gameObject);
        }

        private Vector2 MatchCenter(HashSet<Vector2Int> matches)
        {
            var center = Vector2.zero;
            foreach (var cell in matches)
                center += CellPos(cell.x, cell.y);
            return matches.Count == 0 ? Vector2.zero : center / matches.Count;
        }

        private void UpdateDashboard()
        {
            for (var i = 0; i < _goalLabels.Count; i++)
                _goalLabels[i].text = _goalLeft[i].ToString();
            _movesLabel.text = Mathf.Max(0, _moves).ToString();
        }

        private void ShowResult(string text)
        {
            var bg = AddImage(_root, White, true);
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            Stretch(bg.rectTransform);

            var card = AddImage(bg.transform, White, true);
            card.color = new Color(0.96f, 0.91f, 0.78f, 1f);
            card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(520f, 320f);
            card.rectTransform.anchoredPosition = Vector2.zero;

            Label(card.rectTransform, text, 44, new Color(0.28f, 0.14f, 0.03f),
                FontStyles.Bold, new Vector2(0f, 60f), 480f, TextAlignmentOptions.Center);

            var ok = AddImage(card.rectTransform, White, true);
            ok.color = new Color(0.42f, 0.69f, 0.22f);
            ok.rectTransform.anchorMin = ok.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            ok.rectTransform.pivot = new Vector2(0.5f, 0f);
            ok.rectTransform.anchoredPosition = new Vector2(0f, 36f);
            ok.rectTransform.sizeDelta = new Vector2(260f, 76f);
            ok.gameObject.AddComponent<Button>().onClick.AddListener(Close);
            var okText = Label(ok.rectTransform, "OK", 38, Color.white, FontStyles.Bold, Vector2.zero, 260f, TextAlignmentOptions.Center);
            Stretch(okText.rectTransform);
        }

        private void Close() => MiniGameLauncher.ReturnToMap();

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
        }

        private Vector2 CellPos(int c, int r) => new(
            c * Cell - Cols * Cell * 0.5f + Cell * 0.5f,
            Rows * Cell * 0.5f - r * Cell - Cell * 0.5f);

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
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

        private static void Place(RectTransform rt, Vector2 center, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = center;
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI Label(Transform parent, string text, int size, Color color,
            FontStyles style, Vector2 anchoredPos, float width, TextAlignmentOptions align)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.enableAutoSizing = true;
            t.fontSizeMin = Mathf.Max(12, size - 8);
            t.fontSizeMax = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = anchoredPos;
            var lines = 1;
            for (var i = 0; i < text.Length; i++)
                if (text[i] == '\n') lines++;
            rt.sizeDelta = new Vector2(width, Mathf.Max(size + 14f, lines * (size + 12f)));
            return t;
        }

        private static void CenterLabel(RectTransform rt, Vector2 anchoredPos)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
        }

        private static Sprite LoadSprite(string name)
        {
            var tex = Resources.Load<Texture2D>("Match3/" + name);
            return tex == null ? null
                : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeWoodFrameSprite()
        {
            const int n = 512;
            const float bf = 0.072f;
            const float ro = 0.11f;
            const float ri = 0.05f;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[n * n];
            var darkWood = new Color(0.36f, 0.21f, 0.09f);
            var midWood = new Color(0.55f, 0.35f, 0.16f);
            var lightWood = new Color(0.72f, 0.49f, 0.25f);
            var aa = 1.6f / n;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var u = x / (float)(n - 1);
                var v = y / (float)(n - 1);
                var outer = RoundRectSdf(u, v, 0.5f, ro);
                var inner = RoundRectSdf(u, v, 0.5f - bf, ri);
                var alpha = Mathf.Clamp01(0.5f - outer / aa) * Mathf.Clamp01(0.5f + inner / aa);
                if (alpha <= 0f)
                {
                    pixels[y * n + x] = Color.clear;
                    continue;
                }

                var grain = Mathf.PerlinNoise(u * 7f, v * 26f) * 0.6f + Mathf.PerlinNoise(u * 34f, v * 34f) * 0.4f;
                var wood = Color.Lerp(darkWood, midWood, grain);
                wood = Color.Lerp(wood, lightWood, Mathf.Pow(grain, 3f) * 0.5f);

                var groove = Mathf.Min(Mathf.Clamp01(-outer / bf), Mathf.Clamp01(inner / bf));
                var shade = Mathf.Lerp(0.55f, 1f, Mathf.SmoothStep(0f, 1f, groove * 2f));
                var litDir = Mathf.Clamp01(((0.5f - u) + (0.5f - v)) * 0.9f + 0.5f);
                shade *= Mathf.Lerp(0.9f, 1.12f, litDir);
                var bevel = Mathf.Exp(-Mathf.Pow((groove - 0.12f) / 0.08f, 2f)) * 0.18f;

                var c = wood * shade;
                c.r = Mathf.Clamp01(c.r + bevel);
                c.g = Mathf.Clamp01(c.g + bevel);
                c.b = Mathf.Clamp01(c.b + bevel);
                c.a = alpha;
                pixels[y * n + x] = c;
            }
            tex.SetPixels(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeRoundedSprite(int n, float radius, Color top, Color bottom, Color edge, float edgeFrac)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[n * n];
            var aa = 1.5f / n;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var u = x / (float)(n - 1);
                var v = y / (float)(n - 1);
                var sdf = RoundRectSdf(u, v, 0.5f, radius);
                var alpha = Mathf.Clamp01(0.5f - sdf / aa);
                if (alpha <= 0f)
                {
                    pixels[y * n + x] = Color.clear;
                    continue;
                }

                var baseCol = Color.Lerp(bottom, top, v);
                var depth = Mathf.Clamp01(-sdf / edgeFrac);
                var col = Color.Lerp(edge, baseCol, Mathf.SmoothStep(0f, 1f, depth));
                col.a = alpha * baseCol.a;
                pixels[y * n + x] = col;
            }
            tex.SetPixels(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeCloseButtonSprite()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[n * n];
            var rim = new Color(0.50f, 0.09f, 0.09f);
            var faceTop = new Color(0.93f, 0.36f, 0.31f);
            var faceBottom = new Color(0.76f, 0.17f, 0.15f);
            var white = new Color(0.98f, 0.97f, 0.95f);
            var aa = 1.6f / n;
            var armA = 0.20f;
            var armT = 0.052f;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var u = x / (float)(n - 1);
                var v = y / (float)(n - 1);
                var p = new Vector2(u - 0.5f, v - 0.5f);
                var dist = p.magnitude;
                var outerA = Mathf.Clamp01((0.47f - dist) / aa);
                if (outerA <= 0f)
                {
                    pixels[y * n + x] = Color.clear;
                    continue;
                }

                var face = Color.Lerp(faceBottom, faceTop, v);
                var gloss = Mathf.Clamp01((v - 0.55f) / 0.4f) * (1f - Mathf.Clamp01(dist / 0.4f)) * 0.25f;
                face.r = Mathf.Clamp01(face.r + gloss);
                face.g = Mathf.Clamp01(face.g + gloss);
                face.b = Mathf.Clamp01(face.b + gloss);
                var col = Color.Lerp(rim, face, Mathf.Clamp01((0.42f - dist) / 0.06f));

                var d1 = SegDist(p, new Vector2(-armA, -armA), new Vector2(armA, armA));
                var d2 = SegDist(p, new Vector2(-armA, armA), new Vector2(armA, -armA));
                var cross = Mathf.Min(d1, d2);
                var crossA = Mathf.Clamp01((armT - cross) / aa);
                col = Color.Lerp(col, white, crossA);

                col.a = outerA;
                pixels[y * n + x] = col;
            }
            tex.SetPixels(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Vector2.Dot(ab, ab));
            return (p - (a + ab * t)).magnitude;
        }

        private static float RoundRectSdf(float u, float v, float half, float radius)
        {
            var qx = Mathf.Abs(u - 0.5f) - (half - radius);
            var qy = Mathf.Abs(v - 0.5f) - (half - radius);
            var outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static Sprite MakeSprite(Color color)
        {
            var tex = new Texture2D(4, 4) { hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[16];
            for (var i = 0; i < px.Length; i++) px[i] = color;
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        private readonly struct FallMove
        {
            public readonly int Col;
            public readonly int FromRow;
            public readonly int ToRow;
            public readonly int Type;
            public readonly bool IsNew;

            public FallMove(int col, int fromRow, int toRow, int type, bool isNew)
            {
                Col = col;
                FromRow = fromRow;
                ToRow = toRow;
                Type = type;
                IsNew = isNew;
            }
        }

        private readonly struct SwapLog
        {
            public readonly int Ax;
            public readonly int Ay;
            public readonly int Bx;
            public readonly int By;

            public SwapLog(int ax, int ay, int bx, int by)
            {
                Ax = ax;
                Ay = ay;
                Bx = bx;
                By = by;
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
