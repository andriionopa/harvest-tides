using System.Collections.Generic;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class FarmView : MonoBehaviour
    {
        [SerializeField] private string mapSceneName = "Map";
        [SerializeField] private string fieldSceneName = "Field";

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
        private TextMeshProUGUI _header;
        private TextMeshProUGUI _status;
        private TextMeshProUGUI _empty;
        private FarmResponse _lastFarm;
        private bool _busy;

        private void Start()
        {
            EnsureEventSystem();
            BuildUi();
            RefreshAsync();
        }

        private async void RefreshAsync()
        {
            if (GameBootstrap.Instance == null) return;
            try { await GameBootstrap.Instance.RefreshFarm(); }
            catch (System.Exception e) { Debug.LogWarning("[Farm] оновлення не вдалось: " + e.Message); }
            if (this != null) Populate();
        }

        private void Update()
        {
            var player = Session.Player;
            if (player != null && _header != null)
                _header.text = $"{player.coins} 🪙    {player.leaves} 🍃    рівень компанії {player.company_level}";

            var farm = GameBootstrap.Instance?.Farm;
            if (farm != null && !ReferenceEquals(farm, _lastFarm))
            {
                _lastFarm = farm;
                Populate();
            }
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("FarmCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)canvasGo.transform;

            var background = LoadSprite("Farm/farm_background") ?? White;
            AddImage(_root, "Background", background, background == White ? new Color(0.10f, 0.13f, 0.09f, 1f) : Color.white, false, Stretch);

            const float panelW = 1180f;
            const float panelH = 900f;
            Panel(_root, new Color(0.30f, 0.20f, 0.11f, 1f), panelW + 14f, panelH + 14f);
            var panel = Panel(_root, new Color(0.13f, 0.10f, 0.07f, 0.97f), panelW, panelH);

            var title = Label(panel, "Title", 48, new Color(1f, 0.93f, 0.78f), TextAlignmentOptions.Center);
            Place(title.rectTransform, 0f, 24f, 800f, 86f);
            title.text = "Ферма — поля";

            _header = Label(panel, "Header", 28, new Color(1f, 0.85f, 0.45f), TextAlignmentOptions.Center);
            Place(_header.rectTransform, 0f, 104f, panelW - 80f, 46f);
            _header.text = "";

            BuildScroll(panel, panelW);

            _empty = Label(panel, "Empty", 28, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.Center);
            Place(_empty.rectTransform, 0f, 460f, 700f, 80f);
            _empty.text = "Поля завантажуються…";

            _status = Label(panel, "Status", 26, new Color(0.6f, 0.95f, 0.55f), TextAlignmentOptions.Center);
            Place(_status.rectTransform, 0f, panelH - 64f, panelW - 80f, 52f);
            _status.text = "";

            BackButton();
        }

        private void BuildScroll(RectTransform panel, float panelW)
        {
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
            scrollGo.transform.SetParent(panel, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            Place(scrollRt, 0f, 168f, panelW - 70f, 656f);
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
            _content.sizeDelta = Vector2.zero;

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
            scroll.scrollSensitivity = 32f;
        }

        private void Populate()
        {
            if (_content == null) return;
            for (var i = _content.childCount - 1; i >= 0; i--)
                Destroy(_content.GetChild(i).gameObject);

            var fields = GameBootstrap.Instance?.Farm?.fields;
            _empty.gameObject.SetActive(fields == null || fields.Count == 0);
            if (fields == null) return;

            var index = 0;
            foreach (var field in fields)
                AddFieldRow(field, index++);
        }

        private void AddFieldRow(FieldState field, int index)
        {
            var rowGo = new GameObject("FieldRow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_content, false);
            rowGo.GetComponent<Image>().sprite = White;
            rowGo.GetComponent<Image>().color = index % 2 == 0
                ? new Color(1f, 1f, 1f, 0.05f)
                : new Color(1f, 1f, 1f, 0.10f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 120f;

            var icon = AddImage((RectTransform)rowGo.transform, "Icon", CropIcon(field.crop_id) ?? White,
                CropIcon(field.crop_id) != null ? Color.white : new Color(1f, 1f, 1f, 0.15f), false, null);
            icon.preserveAspect = true;
            var iconRt = icon.rectTransform;
            iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.sizeDelta = new Vector2(88f, 88f);
            iconRt.anchoredPosition = new Vector2(40f, 0f);

            var name = Label((RectTransform)rowGo.transform, "Name", 30, Color.white, TextAlignmentOptions.Left);
            var nameRt = name.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = new Vector2(150f, 0f);
            nameRt.offsetMax = new Vector2(-360f, 0f);
            var cropName = Session.Config?.FindCrop(field.crop_id)?.name_uk ?? field.crop_id;
            name.text = $"{field.name_uk}\n<size=22><color=#C9B89A>{cropName}</color></size>";

            ActionButton(rowGo, field);
        }

        private void ActionButton(GameObject rowGo, FieldState field)
        {
            var player = Session.Player;
            var go = new GameObject("Action", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(rowGo.transform, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(320f, 92f);
            rt.anchoredPosition = new Vector2(-24f, 0f);

            var label = Label(rt, "Text", 26, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            var button = go.GetComponent<Button>();

            if (field.owned)
            {
                image.color = new Color(0.20f, 0.45f, 0.60f, 1f);
                label.text = "Відкрити";
                var fieldId = field.field_id;
                button.onClick.AddListener(() =>
                {
                    FieldView.TargetFieldId = fieldId;
                    SceneManager.LoadScene(fieldSceneName);
                });
                return;
            }

            var levelOk = player != null && player.company_level >= field.unlock_company_level;
            if (!levelOk)
            {
                image.color = new Color(0.30f, 0.30f, 0.30f, 0.6f);
                label.text = $"Рівень {field.unlock_company_level}";
                button.interactable = false;
                return;
            }

            var affordable = player != null && player.coins >= field.unlock_cost_coins;
            image.color = affordable
                ? new Color(0.20f, 0.55f, 0.24f, 1f)
                : new Color(0.30f, 0.30f, 0.30f, 0.6f);
            label.text = $"Купити\n<size=20><color=#FFD96B>{field.unlock_cost_coins} 🪙</color></size>";
            button.interactable = affordable;
            var id = field.field_id;
            button.onClick.AddListener(() => BuyField(id));
        }

        private async void BuyField(string fieldId)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                var result = await Session.Api.BuyField(fieldId);
                Session.Player = result.player;
                await GameBootstrap.Instance.RefreshFarm();
                SetStatus($"Куплено поле за {result.cost_coins} 🪙", true);
            }
            catch (ApiException e) { SetStatus("✖ " + e.Message, false); }
            catch (System.Exception e) { SetStatus("✖ " + e.Message, false); }
            finally
            {
                _busy = false;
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
