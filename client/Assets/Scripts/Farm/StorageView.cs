using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class StorageView : MonoBehaviour
    {
        [SerializeField] private string textureResourcePath = "Storage/storage";
        [SerializeField] private string mapSceneName = "Map";

        private enum Tab { Supplies, Products }

        private static readonly Dictionary<string, string> CropIconPath = new()
        {
            { "tomato", "Farm/tomato" },
            { "apple", "Match3/apple" },
            { "strawberry", "Match3/strawberry" },
            { "orange", "Match3/orange" },
            { "grape", "Match3/vinograd" },
        };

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

        private readonly Dictionary<string, Sprite> _iconCache = new();
        private RectTransform _root;
        private RectTransform _content;
        private TextMeshProUGUI _emptyLabel;
        private TextMeshProUGUI _status;
        private Image _suppliesTab;
        private Image _productsTab;
        private Tab _tab = Tab.Supplies;
        private bool _selling;

        private void Start()
        {
            EnsureEventSystem();
            BuildUi();
            Populate();
            RefreshAsync();
        }

        private async void RefreshAsync()
        {
            if (GameBootstrap.Instance == null) return;
            try { await GameBootstrap.Instance.RefreshFarm(); }
            catch (System.Exception e) { Debug.LogWarning("[Storage] оновлення не вдалось: " + e.Message); }
            if (this != null) Populate();
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("StorageCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            AddImage(_root, "Background", LoadSprite(textureResourcePath), Color.white, false, Stretch);
            AddImage(_root, "Dim", White, new Color(0f, 0f, 0f, 0.45f), false, Stretch);

            const float panelW = 1180f;
            const float panelH = 900f;
            var frame = Panel(_root, new Color(0.30f, 0.20f, 0.11f, 1f), panelW + 14f, panelH + 14f);
            var panel = Panel(_root, new Color(0.13f, 0.10f, 0.07f, 0.97f), panelW, panelH);

            var title = Label(panel, "Title", 48, new Color(1f, 0.93f, 0.78f), TextAlignmentOptions.Center);
            Place(title.rectTransform, 0f, 26f, 800f, 92f);
            title.text = "Склад";

            _suppliesTab = TabButton(panel, "Сировина", -300f, () => SetTab(Tab.Supplies));
            _productsTab = TabButton(panel, "Готові продукти", 300f, () => SetTab(Tab.Products));

            var divider = AddImage(panel, "Divider", White, new Color(1f, 1f, 1f, 0.12f), false, null);
            Place(divider.rectTransform, 0f, 256f, panelW - 80f, 3f);

            BuildScroll(panel, panelW);

            _emptyLabel = Label(panel, "Empty", 28, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.Center);
            Place(_emptyLabel.rectTransform, 0f, 470f, 700f, 80f);
            _emptyLabel.text = "Порожньо";

            _status = Label(panel, "Status", 26, new Color(0.6f, 0.95f, 0.55f), TextAlignmentOptions.Center);
            Place(_status.rectTransform, 0f, panelH - 66f, panelW - 80f, 56f);
            _status.text = "";

            BackButton();
            HighlightTabs();
        }

        private void BuildScroll(RectTransform panel, float panelW)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
            scrollGo.transform.SetParent(panel, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            Place(scrollRt, 0f, 286f, panelW - 70f, 576f);
            var viewportImage = scrollGo.GetComponent<Image>();
            viewportImage.sprite = White;
            viewportImage.color = new Color(1f, 1f, 1f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _content = (RectTransform)contentGo.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;

            var layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.padding = new RectOffset(8, 8, 4, 4);
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = scrollRt;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;
        }

        private void SetTab(Tab tab)
        {
            _tab = tab;
            HighlightTabs();
            Populate();
        }

        private void HighlightTabs()
        {
            var on = new Color(0.94f, 0.62f, 0.16f, 1f);
            var off = new Color(0.22f, 0.18f, 0.13f, 0.95f);
            _suppliesTab.color = _tab == Tab.Supplies ? on : off;
            _productsTab.color = _tab == Tab.Products ? on : off;
        }

        private void Populate()
        {
            if (_content == null) return;
            for (var i = _content.childCount - 1; i >= 0; i--)
                Destroy(_content.GetChild(i).gameObject);

            var inventory = GameBootstrap.Instance?.Farm?.inventory;
            var config = Session.Config;
            var rows = 0;

            if (inventory != null && config != null)
                rows = _tab == Tab.Supplies
                    ? PopulateSupplies(inventory, config)
                    : PopulateProducts(inventory, config);

            _emptyLabel.gameObject.SetActive(rows == 0);
        }

        private int PopulateSupplies(Dictionary<string, long> inventory, GameConfig config)
        {
            var rows = 0;
            foreach (var crop in config.crops.crops)
                if (inventory.TryGetValue(crop.id, out var raw) && raw > 0)
                    AddRow(CropIcon(crop.id), crop.name_uk, raw, rows++, crop.id);

            foreach (var crop in config.crops.crops)
                if (inventory.TryGetValue("seed_" + crop.id, out var seeds) && seeds > 0)
                    AddRow(CropIcon(crop.id), $"{crop.name_uk} — насіння", seeds, rows++, null);

            return rows;
        }

        private int PopulateProducts(Dictionary<string, long> inventory, GameConfig config)
        {
            var rows = 0;
            foreach (var product in config.products.products)
            {
                if (inventory.TryGetValue(product.id, out var amount) && amount > 0)
                    AddRow(ProductIcon(product.id, config), product.name_uk, amount, rows++, product.id);
                if (inventory.TryGetValue("premium:" + product.id, out var premium) && premium > 0)
                    AddRow(ProductIcon(product.id, config), $"{product.name_uk} ✦", premium, rows++, "premium:" + product.id);
            }
            return rows;
        }

        private void AddRow(Sprite icon, string name, long amount, int index, string sellItemId)
        {
            var hasButton = sellItemId != null;
            var rowGo = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_content, false);
            rowGo.GetComponent<Image>().sprite = White;
            rowGo.GetComponent<Image>().color = index % 2 == 0
                ? new Color(1f, 1f, 1f, 0.05f)
                : new Color(1f, 1f, 1f, 0.10f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 104f;

            var iconImage = AddImage((RectTransform)rowGo.transform, "Icon", icon ?? White,
                icon != null ? Color.white : new Color(1f, 1f, 1f, 0.15f), false, null);
            iconImage.preserveAspect = true;
            var iconRt = iconImage.rectTransform;
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.sizeDelta = new Vector2(80f, 80f);
            iconRt.anchoredPosition = new Vector2(48f, 0f);

            var nameText = Label((RectTransform)rowGo.transform, "Name", 28, Color.white, TextAlignmentOptions.Left);
            var nameRt = nameText.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = new Vector2(154f, 0f);
            nameRt.offsetMax = new Vector2(hasButton ? -380f : -250f, 0f);
            nameText.text = name;

            var amountText = Label((RectTransform)rowGo.transform, "Amount", 30, new Color(1f, 0.85f, 0.4f), TextAlignmentOptions.Right);
            var amtRt = amountText.rectTransform;
            amtRt.anchorMin = new Vector2(1f, 0f);
            amtRt.anchorMax = new Vector2(1f, 1f);
            amtRt.pivot = new Vector2(1f, 0.5f);
            amtRt.sizeDelta = new Vector2(hasButton ? 150f : 230f, 0f);
            amtRt.anchoredPosition = new Vector2(hasButton ? -216f : -44f, 0f);
            amountText.text = amount.ToString();

            if (hasButton)
                SellButton((RectTransform)rowGo.transform, sellItemId, amount);
        }

        private void SellButton(RectTransform row, string itemId, long amount)
        {
            var go = new GameObject("Sell", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(row, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            image.color = new Color(0.20f, 0.55f, 0.24f, 1f);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(176f, 86f);
            rt.anchoredPosition = new Vector2(-24f, 0f);
            go.GetComponent<Button>().onClick.AddListener(() => Sell(itemId, amount));

            var label = Label(rt, "Text", 25, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            var (coins, leaves) = SellReward(itemId, amount);
            label.text = leaves > 0
                ? $"Продати\n<size=18><color=#FFD96B>{coins}</color> <color=#B6EE9A>+{leaves}🍃</color></size>"
                : $"Продати\n<size=18><color=#FFD96B>{coins}</color></size>";
        }

        private static (long coins, long leaves) SellReward(string itemId, long amount)
        {
            var config = Session.Config;
            if (config == null) return (0, 0);

            var crop = config.FindCrop(itemId);
            if (crop != null) return (crop.raw_sell_price_coins * amount, 0);

            var premium = itemId.StartsWith("premium:");
            var productId = premium ? itemId.Substring("premium:".Length) : itemId;
            var product = config.FindProduct(productId);
            if (product == null) return (0, 0);

            var unit = premium
                ? (long)System.Math.Floor(product.sell_price_coins * config.products.premium_price_multiplier)
                : product.sell_price_coins;
            return (unit * amount, product.reputation_leaves * amount);
        }

        private async void Sell(string itemId, long amount)
        {
            if (_selling || amount <= 0) return;
            _selling = true;
            try
            {
                var result = await Session.Api.Sell(itemId, amount);
                if (GameBootstrap.Instance != null) await GameBootstrap.Instance.RefreshFarm();
                var msg = $"+{result.coins_gained} монет";
                if (result.leaves_gained > 0) msg += $"   +{result.leaves_gained} 🍃";
                SetStatus(msg, true);
            }
            catch (ApiException e) { SetStatus("✖ " + e.Message, false); }
            catch (System.Exception e) { SetStatus("✖ " + e.Message, false); }
            finally
            {
                _selling = false;
                if (this != null) Populate();
            }
        }

        private void SetStatus(string message, bool ok)
        {
            if (_status == null) return;
            _status.color = ok ? new Color(0.6f, 0.95f, 0.55f) : new Color(1f, 0.55f, 0.45f);
            _status.text = message;
        }

        private Sprite CropIcon(string cropId) =>
            CropIconPath.TryGetValue(cropId, out var path) ? LoadSprite(path) : null;

        private Sprite ProductIcon(string productId, GameConfig config)
        {
            foreach (var crop in config.crops.crops)
                if (productId.StartsWith(crop.id))
                    return CropIcon(crop.id);
            return null;
        }

        private Sprite LoadSprite(string path)
        {
            if (_iconCache.TryGetValue(path, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(path);
            var sprite = tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f)
                : null;
            _iconCache[path] = sprite;
            return sprite;
        }

        private Image TabButton(RectTransform panel, string text, float x, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Tab", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            Place((RectTransform)go.transform, x, 138f, 540f, 86f);
            go.GetComponent<Button>().onClick.AddListener(onClick);

            var label = Label((RectTransform)go.transform, "Text", 27, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.text = text;
            return image;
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
