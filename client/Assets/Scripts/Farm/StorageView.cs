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

        private RectTransform _root;
        private RectTransform _content;
        private TextMeshProUGUI _emptyLabel;
        private Image _suppliesTab;
        private Image _productsTab;
        private Tab _tab = Tab.Supplies;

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

            var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(_root, false);
            var bgImage = bg.GetComponent<Image>();
            bgImage.sprite = LoadBackground();
            bgImage.color = bgImage.sprite != null ? Color.white : new Color(0.12f, 0.10f, 0.08f);
            bgImage.preserveAspect = false;
            Stretch(bg.GetComponent<RectTransform>());

            var panel = Solid("Panel", new Color(0.06f, 0.05f, 0.04f, 0.78f));
            CenterPanel(panel, 920f, 900f);

            var title = Label("Title", 64, Color.white, true);
            PlaceTop(title.rectTransform, panel, 28f, 80f);
            title.text = "Склад";

            _suppliesTab = TabButton("Сировина", -180f, panel, () => SetTab(Tab.Supplies));
            _productsTab = TabButton("Готові продукти", 180f, panel, () => SetTab(Tab.Products));

            BuildScroll(panel);

            _emptyLabel = Label("Empty", 34, new Color(1f, 1f, 1f, 0.7f), true);
            CenterIn(_emptyLabel.rectTransform, panel, 0f, -40f, 600f, 80f);
            _emptyLabel.text = "Порожньо";

            BackButton();
            HighlightTabs();
        }

        private void BuildScroll(RectTransform panel)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
            scrollGo.transform.SetParent(panel, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.5f, 0.5f);
            scrollRt.anchorMax = new Vector2(0.5f, 0.5f);
            scrollRt.pivot = new Vector2(0.5f, 1f);
            scrollRt.sizeDelta = new Vector2(840f, 600f);
            scrollRt.anchoredPosition = new Vector2(0f, 300f);
            var viewportImage = scrollGo.GetComponent<Image>();
            viewportImage.sprite = White;
            viewportImage.color = new Color(1f, 1f, 1f, 0f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _content = contentGo.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;

            var layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.padding = new RectOffset(10, 10, 6, 6);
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
            scroll.scrollSensitivity = 30f;
        }

        private void SetTab(Tab tab)
        {
            _tab = tab;
            HighlightTabs();
            Populate();
        }

        private void HighlightTabs()
        {
            var on = new Color(0.96f, 0.66f, 0.16f, 1f);
            var off = new Color(0.25f, 0.22f, 0.18f, 1f);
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
            {
                if (inventory.TryGetValue(crop.id, out var raw) && raw > 0)
                {
                    AddRow(crop.name_uk, raw, Util.CropColor(crop.id));
                    rows++;
                }
            }
            foreach (var crop in config.crops.crops)
            {
                if (inventory.TryGetValue("seed_" + crop.id, out var seeds) && seeds > 0)
                {
                    AddRow($"{crop.name_uk} — насіння", seeds, new Color(0.55f, 0.42f, 0.24f));
                    rows++;
                }
            }
            return rows;
        }

        private int PopulateProducts(Dictionary<string, long> inventory, GameConfig config)
        {
            var rows = 0;
            foreach (var product in config.products.products)
            {
                if (inventory.TryGetValue(product.id, out var amount) && amount > 0)
                {
                    AddRow(product.name_uk, amount, new Color(0.45f, 0.70f, 0.95f));
                    rows++;
                }
                if (inventory.TryGetValue("premium:" + product.id, out var premium) && premium > 0)
                {
                    AddRow($"{product.name_uk} ✦ преміум", premium, new Color(0.96f, 0.80f, 0.30f));
                    rows++;
                }
            }
            return rows;
        }

        private void AddRow(string name, long amount, Color accent)
        {
            var rowGo = new GameObject("Row", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_content, false);
            rowGo.GetComponent<Image>().sprite = White;
            rowGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.07f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 84f;

            var dot = new GameObject("Dot", typeof(RectTransform), typeof(Image));
            dot.transform.SetParent(rowGo.transform, false);
            dot.GetComponent<Image>().sprite = White;
            dot.GetComponent<Image>().color = accent;
            var dotRt = dot.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0f, 0.5f);
            dotRt.anchorMax = new Vector2(0f, 0.5f);
            dotRt.pivot = new Vector2(0f, 0.5f);
            dotRt.sizeDelta = new Vector2(18f, 52f);
            dotRt.anchoredPosition = new Vector2(20f, 0f);

            var nameText = Label("Name", 34, Color.white, false);
            nameText.transform.SetParent(rowGo.transform, false);
            var nameRt = nameText.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = new Vector2(58f, 0f);
            nameRt.offsetMax = new Vector2(-170f, 0f);
            nameText.alignment = TextAlignmentOptions.Left;
            nameText.text = name;

            var amountText = Label("Amount", 38, accent, true);
            amountText.transform.SetParent(rowGo.transform, false);
            var amtRt = amountText.rectTransform;
            amtRt.anchorMin = new Vector2(1f, 0f);
            amtRt.anchorMax = new Vector2(1f, 1f);
            amtRt.pivot = new Vector2(1f, 0.5f);
            amtRt.sizeDelta = new Vector2(160f, 0f);
            amtRt.anchoredPosition = new Vector2(-20f, 0f);
            amountText.alignment = TextAlignmentOptions.Right;
            amountText.text = amount.ToString();
        }

        private Sprite LoadBackground()
        {
            var tex = Resources.Load<Texture2D>(textureResourcePath);
            return tex != null
                ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f)
                : null;
        }

        private Image TabButton(string text, float x, RectTransform panel, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Tab", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(340f, 72f);
            rt.anchoredPosition = new Vector2(x, -130f);
            go.GetComponent<Button>().onClick.AddListener(onClick);

            var label = Label("Text", 32, Color.white, true);
            label.transform.SetParent(go.transform, false);
            Stretch(label.rectTransform);
            label.text = text;
            return image;
        }

        private void BackButton()
        {
            var go = new GameObject("BackButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            go.GetComponent<Image>().sprite = White;
            go.GetComponent<Image>().color = new Color(0.20f, 0.16f, 0.12f, 0.92f);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(200f, 72f);
            rt.anchoredPosition = new Vector2(28f, -28f);
            go.GetComponent<Button>().onClick.AddListener(() => SceneManager.LoadScene(mapSceneName));

            var label = Label("Text", 32, Color.white, true);
            label.transform.SetParent(go.transform, false);
            Stretch(label.rectTransform);
            label.text = "← Карта";
        }

        private TextMeshProUGUI Label(string name, float size, Color color, bool center)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = Font;
            text.fontSize = size;
            text.color = color;
            text.alignment = center ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        private RectTransform Solid(string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            go.GetComponent<Image>().sprite = White;
            go.GetComponent<Image>().color = color;
            return go.GetComponent<RectTransform>();
        }

        private static void CenterPanel(RectTransform rt, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = Vector2.zero;
        }

        private static void PlaceTop(RectTransform rt, RectTransform parent, float topOffset, float h)
        {
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(800f, h);
            rt.anchoredPosition = new Vector2(0f, -topOffset);
        }

        private static void CenterIn(RectTransform rt, RectTransform parent, float x, float y, float w, float h)
        {
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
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
            if (FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() != null) return;
            new GameObject("EventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }
    }
}
