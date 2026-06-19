using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class FairView : MonoBehaviour
    {
        [SerializeField] private string textureResourcePath = "Fair/backround_pirs";
        [SerializeField] private string mapSceneName = "Map";

        private static TMP_FontAsset _font;
        private static TMP_FontAsset Font => _font ??= TMP_FontAsset.CreateFontAsset(
            UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial", "Helvetica" }, 48));

        private static Sprite _white;
        private static Sprite White
        {
            get
            {
                if (_white != null) return _white;
                var tex = new Texture2D(4, 4) { hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[16];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
                tex.SetPixels(pixels);
                tex.Apply();
                _white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
                return _white;
            }
        }

        private readonly Dictionary<string, Sprite> _spriteCache = new();
        private RectTransform _root;
        private RectTransform _leaderboard;
        private RectTransform _produce;
        private TextMeshProUGUI _timer;
        private TextMeshProUGUI _points;
        private TextMeshProUGUI _emptyProduce;
        private TextMeshProUGUI _status;
        private Image _claimButton;
        private TextMeshProUGUI _claimLabel;

        private FairResponse _fair;
        private float _secondsRemaining;
        private float _fetchedAt;
        private bool _busy;
        private bool _refetching;

        private void Start()
        {
            EnsureEventSystem();
            BuildUi();
            RefreshAll();
        }

        private void Update()
        {
            if (_timer == null || _fair == null) return;
            var remaining = Mathf.Max(0f, _secondsRemaining - (Time.time - _fetchedAt));
            _timer.text = $"Ярмарок #{_fair.period}   ·   до кінця {FormatTime((long)remaining)}";
            if (remaining <= 0f && !_refetching)
            {
                _refetching = true;
                RefreshAll();
            }
        }

        private async void RefreshAll()
        {
            try
            {
                if (GameBootstrap.Instance != null) await GameBootstrap.Instance.RefreshFarm();
                _fair = await Session.Api.GetFair();
                _secondsRemaining = _fair.seconds_remaining;
                _fetchedAt = Time.time;
                _refetching = false;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Fair] оновлення не вдалось: " + e.Message);
            }
            if (this == null) return;
            PopulateLeaderboard();
            PopulateProduce();
            PopulatePoints();
            PopulateClaim();
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("FairCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            AddImage(_root, "Background", LoadSprite(textureResourcePath), Color.white, false, Stretch);
            AddImage(_root, "Dim", White, new Color(0f, 0f, 0f, 0.5f), false, Stretch);

            const float panelW = 1240f;
            const float panelH = 900f;
            const float colW = 588f;
            const float colX = 306f;
            Panel(_root, new Color(0.30f, 0.20f, 0.11f, 1f), panelW + 14f, panelH + 14f);
            var panel = Panel(_root, new Color(0.13f, 0.10f, 0.07f, 0.97f), panelW, panelH);

            var title = Label(panel, "Title", 48, new Color(1f, 0.93f, 0.78f), TextAlignmentOptions.Center);
            Place(title.rectTransform, 0f, 20f, 900f, 78f);
            title.text = "Ярмарок";

            _timer = Label(panel, "Timer", 28, new Color(1f, 0.82f, 0.45f), TextAlignmentOptions.Center);
            Place(_timer.rectTransform, 0f, 90f, panelW - 120f, 48f);
            _timer.text = "";

            _points = Label(panel, "Points", 27, new Color(0.7f, 0.95f, 0.6f), TextAlignmentOptions.Center);
            Place(_points.rectTransform, 0f, 138f, panelW - 120f, 48f);
            _points.text = "";

            var leftHeader = Label(panel, "LbHeader", 28, Color.white, TextAlignmentOptions.Center);
            Place(leftHeader.rectTransform, -colX, 192f, colW, 54f);
            leftHeader.text = "Топ-10 брендів";

            var rightHeader = Label(panel, "PrHeader", 28, Color.white, TextAlignmentOptions.Center);
            Place(rightHeader.rectTransform, colX, 192f, colW, 54f);
            rightHeader.text = "Здати продукцію";

            _leaderboard = BuildScroll(panel, -colX, 254f, colW, 524f);
            _produce = BuildScroll(panel, colX, 254f, colW, 430f);

            _emptyProduce = Label(panel, "EmptyProduce", 26, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.Center);
            Place(_emptyProduce.rectTransform, colX, 450f, colW - 40f, 80f);
            _emptyProduce.text = "Немає готової продукції";

            BuildClaimButton(panel, colX, 700f, colW, 74f);

            _status = Label(panel, "Status", 25, new Color(0.6f, 0.95f, 0.55f), TextAlignmentOptions.Center);
            Place(_status.rectTransform, 0f, panelH - 54f, panelW - 120f, 46f);
            _status.text = "";

            BackButton();
        }

        private RectTransform BuildScroll(RectTransform panel, float x, float yFromTop, float w, float h)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
            scrollGo.transform.SetParent(panel, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            Place(scrollRt, x, yFromTop, w, h);
            var viewportImage = scrollGo.GetComponent<Image>();
            viewportImage.sprite = White;
            viewportImage.color = new Color(1f, 1f, 1f, 0.04f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var content = (RectTransform)contentGo.transform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.padding = new RectOffset(8, 8, 6, 6);
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = scrollRt;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;
            return content;
        }

        private void PopulateLeaderboard()
        {
            ClearChildren(_leaderboard);
            var entries = _fair?.leaderboard;
            if (entries == null) return;

            var myBrand = Session.Player?.brand_name;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var mine = !string.IsNullOrEmpty(myBrand) && entry.brand_name == myBrand;
                var rowGo = new GameObject("LbRow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                rowGo.transform.SetParent(_leaderboard, false);
                rowGo.GetComponent<Image>().sprite = White;
                rowGo.GetComponent<Image>().color = mine
                    ? new Color(0.94f, 0.62f, 0.16f, 0.30f)
                    : (i % 2 == 0 ? new Color(1f, 1f, 1f, 0.05f) : new Color(1f, 1f, 1f, 0.10f));
                rowGo.GetComponent<LayoutElement>().preferredHeight = 64f;

                var rank = Label((RectTransform)rowGo.transform, "Rank", 28, new Color(1f, 0.85f, 0.4f), TextAlignmentOptions.Center);
                var rankRt = rank.rectTransform;
                rankRt.anchorMin = new Vector2(0f, 0f);
                rankRt.anchorMax = new Vector2(0f, 1f);
                rankRt.pivot = new Vector2(0f, 0.5f);
                rankRt.sizeDelta = new Vector2(80f, 0f);
                rankRt.anchoredPosition = new Vector2(10f, 0f);
                rank.text = (i + 1).ToString();

                var brand = Label((RectTransform)rowGo.transform, "Brand", 26, Color.white, TextAlignmentOptions.Left);
                brand.overflowMode = TextOverflowModes.Ellipsis;
                var brandRt = brand.rectTransform;
                brandRt.anchorMin = new Vector2(0f, 0f);
                brandRt.anchorMax = new Vector2(1f, 1f);
                brandRt.offsetMin = new Vector2(84f, 0f);
                brandRt.offsetMax = new Vector2(-148f, 0f);
                brand.text = entry.brand_name;

                var pts = Label((RectTransform)rowGo.transform, "Pts", 27, new Color(0.75f, 0.95f, 0.65f), TextAlignmentOptions.Right);
                var ptsRt = pts.rectTransform;
                ptsRt.anchorMin = new Vector2(1f, 0f);
                ptsRt.anchorMax = new Vector2(1f, 1f);
                ptsRt.pivot = new Vector2(1f, 0.5f);
                ptsRt.sizeDelta = new Vector2(126f, 0f);
                ptsRt.anchoredPosition = new Vector2(-14f, 0f);
                pts.text = entry.points.ToString();
            }
        }

        private void PopulateProduce()
        {
            ClearChildren(_produce);
            var inventory = GameBootstrap.Instance?.Farm?.inventory;
            var config = Session.Config;
            var rows = 0;

            if (inventory != null && config != null)
            {
                foreach (var product in config.products.products)
                {
                    if (inventory.TryGetValue(product.id, out var amount) && amount > 0)
                        AddProduceRow(product.name_uk, product.id, amount, product.sell_price_coins, rows++);
                    if (inventory.TryGetValue("premium:" + product.id, out var premium) && premium > 0)
                    {
                        var unit = (long)System.Math.Floor(product.sell_price_coins * config.products.premium_price_multiplier);
                        AddProduceRow(product.name_uk + " ✦", "premium:" + product.id, premium, unit, rows++);
                    }
                }
            }

            _emptyProduce.gameObject.SetActive(rows == 0);
        }

        private void AddProduceRow(string name, string itemId, long amount, long unitPoints, int index)
        {
            var rowGo = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_produce, false);
            rowGo.GetComponent<Image>().sprite = White;
            rowGo.GetComponent<Image>().color = index % 2 == 0
                ? new Color(1f, 1f, 1f, 0.05f)
                : new Color(1f, 1f, 1f, 0.10f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 96f;

            var nameText = Label((RectTransform)rowGo.transform, "Name", 27, Color.white, TextAlignmentOptions.Left);
            nameText.overflowMode = TextOverflowModes.Ellipsis;
            var nameRt = nameText.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = new Vector2(20f, 0f);
            nameRt.offsetMax = new Vector2(-300f, 0f);
            nameText.text = name;

            var amountText = Label((RectTransform)rowGo.transform, "Amount", 27, new Color(1f, 0.85f, 0.4f), TextAlignmentOptions.Right);
            var amtRt = amountText.rectTransform;
            amtRt.anchorMin = new Vector2(1f, 0f);
            amtRt.anchorMax = new Vector2(1f, 1f);
            amtRt.pivot = new Vector2(1f, 0.5f);
            amtRt.sizeDelta = new Vector2(110f, 0f);
            amtRt.anchoredPosition = new Vector2(-176f, 0f);
            amountText.text = "×" + amount;

            var go = new GameObject("Submit", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent((RectTransform)rowGo.transform, false);
            go.GetComponent<Image>().sprite = White;
            go.GetComponent<Image>().color = new Color(0.86f, 0.52f, 0.14f, 1f);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(150f, 74f);
            rt.anchoredPosition = new Vector2(-14f, 0f);
            go.GetComponent<Button>().onClick.AddListener(() => Contribute(itemId, amount));

            var label = Label(rt, "Text", 25, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.text = $"Здати\n<size=18><color=#CFEFA8>+{unitPoints * amount} очк</color></size>";
        }

        private void PopulatePoints()
        {
            if (_points == null) return;
            var my = _fair?.my_points ?? 0;
            var text = $"Твої очки: <b>{my}</b>";
            var tier = CurrentTier(my);
            if (tier != null)
                text += $"   ·   нагорода: {tier.coins} монет + {tier.leaves} 🍃";
            _points.text = text;
        }

        private RewardTier CurrentTier(long points)
        {
            RewardTier best = null;
            var tiers = _fair?.reward_tiers;
            if (tiers == null) return null;
            foreach (var tier in tiers)
                if (tier.min_points <= points && (best == null || tier.min_points > best.min_points))
                    best = tier;
            return best;
        }

        private void BuildClaimButton(RectTransform panel, float x, float yFromTop, float w, float h)
        {
            var go = new GameObject("Claim", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel, false);
            _claimButton = go.GetComponent<Image>();
            _claimButton.sprite = White;
            _claimButton.color = new Color(0.20f, 0.55f, 0.24f, 1f);
            Place((RectTransform)go.transform, x, yFromTop, w, h);
            go.GetComponent<Button>().onClick.AddListener(Claim);

            _claimLabel = Label((RectTransform)go.transform, "Text", 30, Color.white, TextAlignmentOptions.Center);
            Stretch(_claimLabel.rectTransform);
            _claimLabel.text = "Забрати нагороду";
            go.SetActive(false);
        }

        private void PopulateClaim()
        {
            if (_claimButton == null) return;
            var unclaimed = _fair?.unclaimed_periods;
            var has = unclaimed != null && unclaimed.Count > 0;
            _claimButton.gameObject.SetActive(has);
            if (has)
                _claimLabel.text = unclaimed.Count > 1
                    ? $"Забрати нагороду ({unclaimed.Count})"
                    : "Забрати нагороду";
        }

        private async void Contribute(string itemId, long amount)
        {
            if (_busy || amount <= 0) return;
            _busy = true;
            try
            {
                var result = await Session.Api.FairContribute(itemId, amount);
                SetStatus($"+{result.points_gained} очок · всього {result.total_points}", true);
                RefreshAll();
            }
            catch (ApiException e) { SetStatus("✖ " + e.Message, false); }
            catch (System.Exception e) { SetStatus("✖ " + e.Message, false); }
            finally { _busy = false; }
        }

        private async void Claim()
        {
            if (_busy) return;
            var unclaimed = _fair?.unclaimed_periods;
            if (unclaimed == null || unclaimed.Count == 0) return;
            _busy = true;
            try
            {
                var result = await Session.Api.FairClaim(unclaimed[0].period);
                var msg = $"+{result.reward_coins} монет   +{result.reward_leaves} 🍃";
                if (result.level_up) msg += "   ↑ рівень!";
                SetStatus(msg, true);
                RefreshAll();
            }
            catch (ApiException e) { SetStatus("✖ " + e.Message, false); }
            catch (System.Exception e) { SetStatus("✖ " + e.Message, false); }
            finally { _busy = false; }
        }

        private void SetStatus(string message, bool ok)
        {
            if (_status == null) return;
            _status.color = ok ? new Color(0.6f, 0.95f, 0.55f) : new Color(1f, 0.55f, 0.45f);
            _status.text = message;
        }

        private static string FormatTime(long seconds)
        {
            if (seconds < 0) seconds = 0;
            var days = seconds / 86400;
            var hours = seconds % 86400 / 3600;
            var minutes = seconds % 3600 / 60;
            var secs = seconds % 60;
            return days > 0
                ? $"{days}д {hours:00}:{minutes:00}:{secs:00}"
                : $"{hours:00}:{minutes:00}:{secs:00}";
        }

        private static void ClearChildren(RectTransform parent)
        {
            if (parent == null) return;
            for (var i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }

        private Sprite LoadSprite(string path)
        {
            if (_spriteCache.TryGetValue(path, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(path);
            var sprite = tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f)
                : null;
            _spriteCache[path] = sprite;
            return sprite;
        }

        private void BackButton()
        {
            var go = new GameObject("BackButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            go.GetComponent<Image>().sprite = White;
            go.GetComponent<Image>().color = new Color(0.30f, 0.20f, 0.11f, 0.95f);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(210f, 76f);
            rt.anchoredPosition = new Vector2(30f, -30f);
            go.GetComponent<Button>().onClick.AddListener(() => SceneManager.LoadScene(mapSceneName));

            var label = Label(rt, "Text", 32, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.text = "← Карта";
        }

        private TextMeshProUGUI Label(RectTransform parent, string name, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = Font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        private Image AddImage(RectTransform parent, string name, Sprite sprite, Color color, bool raycast, System.Action<RectTransform> layout)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            layout?.Invoke((RectTransform)go.transform);
            return image;
        }

        private RectTransform Panel(RectTransform parent, Color color, float w, float h)
        {
            var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().sprite = White;
            go.GetComponent<Image>().color = color;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        private static void Place(RectTransform rt, float x, float yFromTop, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() != null) return;
            new GameObject("EventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }
    }
}
