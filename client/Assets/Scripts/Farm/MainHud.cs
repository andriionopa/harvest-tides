using System;
using FarmGame.Api;
using FarmGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FarmGame.Farm
{
    public class MainHud : MonoBehaviour
    {
        private static TMP_FontAsset _tmpFont;
        private static TMP_FontAsset TmpFont => _tmpFont ??= TMP_FontAsset.CreateFontAsset(
            Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial", "Helvetica" }, 48));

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

        private static Sprite _rounded;
        private static Sprite Rounded
        {
            get
            {
                if (_rounded != null) return _rounded;
                const int size = 64;
                const float radius = 24f;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                };
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var cx = Mathf.Clamp(x, radius, size - 1 - radius);
                    var cy = Mathf.Clamp(y, radius, size - 1 - radius);
                    var dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    var alpha = Mathf.Clamp01(radius - dist + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                _rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
                return _rounded;
            }
        }

        private RectTransform _root;
        private TextMeshProUGUI _levelText;
        private TextMeshProUGUI _xpText;
        private TextMeshProUGUI _coinText;
        private TextMeshProUGUI _leafText;
        private TextMeshProUGUI _gemText;
        private RectTransform _xpFill;
        private float _xpFillMaxWidth;
        private GameObject _tasksScreen;
        private TextMeshProUGUI _brandText;
        private GameObject _brandPopup;
        private TMP_InputField _brandInput;
        private TextMeshProUGUI _brandStatus;
        private TextMeshProUGUI _brandTitle;
        private TextMeshProUGUI _brandNote;
        private TextMeshProUGUI _brandSaveLabel;

        private void Start()
        {
            EnsureEventSystem();
            BuildHud();
        }

        private void Update()
        {
            var player = Session.Player;
            if (player == null || _coinText == null) return;

            _coinText.text = Format(player.coins);
            _leafText.text = Format(player.leaves);
            _gemText.text = Format(player.parts);
            _levelText.text = player.company_level.ToString();

            if (_brandText != null)
                _brandText.text = string.IsNullOrEmpty(player.brand_name) ? "Назвати бренд" : player.brand_name;

            var (current, next, fraction) = XpProgress(player);
            _xpText.text = next > 0 ? $"{Format(current)} / {Format(next)}" : "MAX";
            var size = _xpFill.sizeDelta;
            size.x = _xpFillMaxWidth * fraction;
            _xpFill.sizeDelta = size;
        }

        private void BuildHud()
        {
            var canvasGo = new GameObject("MainHudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            _root = (RectTransform)canvasGo.transform;

            BuildPillRow(22f, 212f, 56f, 16f);

            TopRightButton("btn_menu", 16f, 16f, 56f, () => Debug.Log("[Farm] меню: скоро"));
            TopRightButton("btn_settings", 80f, 16f, 56f, () => Debug.Log("[Farm] налаштування: скоро"));

            BuildLeftButton("btn_tasks", "Завдання", 300f, OnTasks);
            BuildLeftButton("btn_mail", "Пошта", 470f, () => Debug.Log("[Farm] Пошта: скоро"));
            BuildLeftButton("btn_achievements", "Досягнення", 640f, () => Debug.Log("[Farm] Досягнення: скоро"));
            BuildLeftButton("btn_rating", "Рейтинг", 810f, () => Debug.Log("[Farm] Рейтинг: скоро (топ за листям — фіча на бекенді)"));

            AddImage("avatar", 20f, 16f, 88f);
            BuildBrandBadge();

            var levelBar = AddImage("levelbar", 20f, 112f, 0f, 64f);
            var lbW = levelBar.rectTransform.sizeDelta.x;
            var lbX = levelBar.rectTransform.anchoredPosition.x;
            var lbY = -levelBar.rectTransform.anchoredPosition.y;

            var trackX = lbX + lbW * 0.20f;
            var trackW = lbW * 0.76f;
            var trackY = lbY + 64f * 0.32f;
            var trackH = 64f * 0.36f;
            _xpFill = Solid("XpFill", new Color(0.98f, 0.66f, 0.16f), trackX, trackY, trackW, trackH);
            _xpFillMaxWidth = trackW;

            _levelText = Label("LevelNum", 30, new Color(0.30f, 0.15f, 0.02f), true);
            Place(_levelText.rectTransform, lbX - 1f, lbY + 10f, 56f, 48f);
            _xpText = Label("XpText", 18, Color.white, true);
            Place(_xpText.rectTransform, trackX, trackY - 4f, trackW, trackH + 8f);
        }

        private void OnTasks()
        {
            ShowTasksScreen();
        }

        private void BuildBrandBadge()
        {
            const float x = 122f, y = 34f, w = 300f, h = 50f;

            AddRounded("brand_frame", new Color(0.85f, 0.58f, 0.22f, 0.98f), x - 4f, y - 4f, w + 8f, h + 8f, false);

            var go = new GameObject("brand_badge", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            var image = go.GetComponent<Image>();
            image.sprite = Rounded;
            image.type = Image.Type.Sliced;
            image.color = new Color(0.15f, 0.10f, 0.06f, 0.97f);
            image.raycastTarget = true;
            Place(image.rectTransform, x, y, w, h);
            go.GetComponent<Button>().onClick.AddListener(ShowBrandPopup);

            _brandText = Label("brand_text", 25, new Color(1f, 0.91f, 0.66f), true);
            _brandText.transform.SetParent(go.transform, false);
            _brandText.alignment = TextAlignmentOptions.Center;
            _brandText.fontStyle = FontStyles.Bold;
            _brandText.enableAutoSizing = true;
            _brandText.fontSizeMin = 15f;
            _brandText.fontSizeMax = 27f;
            _brandText.overflowMode = TextOverflowModes.Ellipsis;
            StretchInset(_brandText.rectTransform, 24f, 6f, 24f, 4f);
            _brandText.text = "Назвати бренд";
        }

        private Image AddRounded(string name, Color color, float x, float y, float w, float h, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            var image = go.GetComponent<Image>();
            image.sprite = Rounded;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = raycast;
            Place(image.rectTransform, x, y, w, h);
            return image;
        }

        private void ShowBrandPopup()
        {
            if (_brandPopup != null)
            {
                _brandPopup.SetActive(true);
                _brandPopup.transform.SetAsLastSibling();
                _brandInput.text = Session.Player?.brand_name ?? "";
                _brandStatus.text = "";
                RefreshBrandPopupTexts();
                return;
            }

            _brandPopup = new GameObject("BrandPopup", typeof(RectTransform), typeof(Image));
            _brandPopup.transform.SetParent(_root, false);
            _brandPopup.transform.SetAsLastSibling();
            var dim = _brandPopup.GetComponent<Image>();
            dim.sprite = White;
            dim.color = new Color(0f, 0f, 0f, 0.6f);
            dim.raycastTarget = true;
            Stretch(_brandPopup.GetComponent<RectTransform>());

            CenteredBox(_brandPopup.transform, new Color(0.50f, 0.33f, 0.16f, 1f), 784f, 474f);
            var panel = CenteredBox(_brandPopup.transform, new Color(0.13f, 0.10f, 0.07f, 0.98f), 770f, 460f);

            _brandTitle = Label("BrandTitle", 38, new Color(1f, 0.93f, 0.78f), false);
            _brandTitle.transform.SetParent(panel, false);
            CenterPlace(_brandTitle.rectTransform, 0f, 162f, 720f, 70f);

            _brandNote = Label("BrandNote", 23, new Color(0.86f, 0.78f, 0.62f), false);
            _brandNote.transform.SetParent(panel, false);
            _brandNote.textWrappingMode = TextWrappingModes.Normal;
            CenterPlace(_brandNote.rectTransform, 0f, 104f, 690f, 56f);

            _brandInput = BuildBrandInput(panel);

            _brandStatus = Label("BrandStatus", 24, new Color(1f, 0.55f, 0.45f), false);
            _brandStatus.transform.SetParent(panel, false);
            CenterPlace(_brandStatus.rectTransform, 0f, -56f, 700f, 50f);
            _brandStatus.text = "";

            var saveGo = PopupButton(panel, "Зберегти", new Color(0.20f, 0.55f, 0.24f, 1f), -180f, -156f, SaveBrand);
            _brandSaveLabel = saveGo.GetComponentInChildren<TextMeshProUGUI>();
            PopupButton(panel, "Скасувати", new Color(0.40f, 0.28f, 0.18f, 1f), 180f, -156f,
                () => _brandPopup.SetActive(false));

            RefreshBrandPopupTexts();
        }

        private void RefreshBrandPopupTexts()
        {
            var hasBrand = !string.IsNullOrEmpty(Session.Player?.brand_name);
            var cost = Session.Config?.brand?.rename_cost_leaves ?? 0;
            var cooldownDays = Session.Config?.brand?.rename_cooldown_days ?? 14;
            var daysLeft = BrandRenameDaysLeft(cooldownDays);

            _brandTitle.text = hasBrand ? "Змінити бренд" : "Назви свій бренд";

            if (!hasBrand)
                _brandNote.text = "Назву бренду задають лише один раз — обери уважно.";
            else if (daysLeft > 0)
                _brandNote.text = $"Змінити можна через {daysLeft} дн. і коштує {cost} 🍃";
            else
                _brandNote.text = $"Зміна назви коштує {cost} 🍃 (раз на {cooldownDays} днів).";

            if (_brandSaveLabel != null)
                _brandSaveLabel.text = !hasBrand ? "Зберегти" : daysLeft > 0 ? "Заблоковано" : $"Змінити  {cost}🍃";
        }

        private static int BrandRenameDaysLeft(int cooldownDays)
        {
            var setAtRaw = Session.Player?.brand_set_at;
            if (string.IsNullOrEmpty(setAtRaw)) return 0;
            if (!DateTime.TryParse(setAtRaw, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
                    out var setAt))
                return 0;
            var remaining = setAt.AddDays(cooldownDays) - DateTime.UtcNow;
            return remaining.TotalSeconds > 0 ? (int)Math.Ceiling(remaining.TotalDays) : 0;
        }

        private TMP_InputField BuildBrandInput(Transform parent)
        {
            var go = new GameObject("BrandInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            image.color = new Color(1f, 1f, 1f, 0.10f);
            CenterPlace((RectTransform)go.transform, 0f, 36f, 620f, 88f);

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            var taRt = (RectTransform)textArea.transform;
            taRt.anchorMin = Vector2.zero;
            taRt.anchorMax = Vector2.one;
            taRt.offsetMin = new Vector2(22f, 8f);
            taRt.offsetMax = new Vector2(-22f, -8f);

            var placeholder = Label("Placeholder", 28, new Color(1f, 1f, 1f, 0.4f), false);
            placeholder.transform.SetParent(textArea.transform, false);
            placeholder.alignment = TextAlignmentOptions.Left;
            Stretch(placeholder.rectTransform);
            placeholder.text = "Назва (3–24 символи)";

            var text = Label("Text", 28, Color.white, false);
            text.transform.SetParent(textArea.transform, false);
            text.alignment = TextAlignmentOptions.Left;
            Stretch(text.rectTransform);

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = taRt;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.fontAsset = TmpFont;
            input.characterLimit = 24;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.text = Session.Player?.brand_name ?? "";
            return input;
        }

        private GameObject PopupButton(Transform parent, string caption, Color color, float x, float y, Action onClick)
        {
            var go = new GameObject("btn_" + caption, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            image.color = color;
            image.raycastTarget = true;
            CenterPlace((RectTransform)go.transform, x, y, 300f, 84f);
            go.GetComponent<Button>().onClick.AddListener(() => onClick());

            var label = Label(caption + "_l", 28, Color.white, false);
            label.transform.SetParent(go.transform, false);
            Stretch(label.rectTransform);
            label.text = caption;
            return go;
        }

        private async void SaveBrand()
        {
            if (_brandInput == null) return;
            var name = _brandInput.text.Trim();
            if (name.Length < 3 || name.Length > 24)
            {
                _brandStatus.text = "Назва має бути від 3 до 24 символів";
                return;
            }
            try
            {
                var player = await Session.Api.SetBrand(name);
                Session.Player = player;
                if (_brandPopup != null) _brandPopup.SetActive(false);
            }
            catch (ApiException e) { _brandStatus.text = e.Message; }
            catch (Exception e) { _brandStatus.text = e.Message; }
        }

        private RectTransform CenteredBox(Transform parent, Color color, float w, float h)
        {
            var go = new GameObject("Box", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            image.color = color;
            image.raycastTarget = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        private static void CenterPlace(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private void ShowTasksScreen()
        {
            if (_tasksScreen != null)
            {
                _tasksScreen.SetActive(true);
                _tasksScreen.transform.SetAsLastSibling();
                return;
            }

            _tasksScreen = new GameObject("TasksScreen", typeof(RectTransform), typeof(Image));
            _tasksScreen.transform.SetParent(_root, false);
            _tasksScreen.transform.SetAsLastSibling();

            var background = _tasksScreen.GetComponent<Image>();
            background.sprite = LoadSpriteFromResources("UI/Tasks/tasks_background");
            background.raycastTarget = true;
            background.preserveAspect = false;
            Stretch(background.rectTransform);

            var scrollRect = BuildTasksScroll(_tasksScreen.transform);
            var tasks = Resources.LoadAll<Texture2D>("UI/Tasks");
            Array.Sort(tasks, (a, b) => string.Compare(a.name, b.name, StringComparison.CurrentCulture));

            foreach (var task in tasks)
            {
                if (task.name == "tasks_background") continue;
                BuildTaskCard(scrollRect.content, task);
            }

            BuildTasksCloseButton(_tasksScreen.transform);
        }

        private ScrollRect BuildTasksScroll(Transform parent)
        {
            var scrollGo = new GameObject("TasksScroll", typeof(RectTransform), typeof(ScrollRect));
            scrollGo.transform.SetParent(parent, false);
            Stretch(scrollGo.GetComponent<RectTransform>());

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportImage = viewportGo.GetComponent<Image>();
            viewportImage.sprite = White;
            viewportImage.color = new Color(1f, 1f, 1f, 0f);
            viewportImage.raycastTarget = true;
            StretchInset(viewportGo.GetComponent<RectTransform>(), 190f, 160f, 190f, 180f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var content = contentGo.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 0.5f);
            content.anchorMax = new Vector2(0f, 0.5f);
            content.pivot = new Vector2(0f, 0.5f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 680f);

            var layout = contentGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 78f;
            layout.padding = new RectOffset(90, 90, 0, 0);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = viewportGo.GetComponent<RectTransform>();
            scroll.content = content;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.inertia = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 55f;
            return scroll;
        }

        private void BuildTaskCard(Transform parent, Texture2D texture)
        {
            var title = PrettyTaskTitle(texture.name);
            var cardWidth = 520f;
            var iconWidth = 500f;
            var iconHeight = 430f;
            var iconX = (cardWidth - iconWidth) * 0.5f;
            var cardGo = new GameObject(texture.name, typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(Button));
            cardGo.transform.SetParent(parent, false);
            var card = cardGo.GetComponent<RectTransform>();
            card.sizeDelta = new Vector2(cardWidth, 680f);

            var layout = cardGo.GetComponent<LayoutElement>();
            layout.preferredWidth = cardWidth;
            layout.preferredHeight = 680f;

            var image = cardGo.GetComponent<Image>();
            image.sprite = White;
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = true;

            var fileName = texture.name;
            cardGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (fileName == "3_match_game")
                    MiniGameLauncher.Open(MiniGameLauncher.Game.Match3);
                else if (fileName == "knife_fruite")
                    MiniGameLauncher.Open(MiniGameLauncher.Game.FruitNinja);
                else if (fileName == "склади_рецепт")
                    MiniGameLauncher.Open(MiniGameLauncher.Game.Recipe);
                else
                    Debug.Log("[Farm] Завдання: " + title);
            });

            var iconGo = new GameObject(texture.name + "_icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(cardGo.transform, false);
            var icon = iconGo.GetComponent<Image>();
            icon.sprite = SpriteFromTexture(texture);
            icon.preserveAspect = false;
            icon.raycastTarget = false;
            Place(icon.rectTransform, iconX, 0f, iconWidth, iconHeight);

            var frame = new GameObject(texture.name + "_title_frame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(cardGo.transform, false);
            var frameImage = frame.GetComponent<Image>();
            frameImage.sprite = White;
            frameImage.color = new Color(0.91f, 0.62f, 0.20f, 0.86f);
            frameImage.raycastTarget = false;
            Place(frame.GetComponent<RectTransform>(), 34f, 468f, cardWidth - 68f, 84f);

            var inner = new GameObject(texture.name + "_title_inner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(cardGo.transform, false);
            var innerImage = inner.GetComponent<Image>();
            innerImage.sprite = White;
            innerImage.color = new Color(1f, 0.90f, 0.58f, 0.92f);
            innerImage.raycastTarget = false;
            Place(inner.GetComponent<RectTransform>(), 42f, 476f, cardWidth - 84f, 68f);

            var label = Label(texture.name + "_title", 36, new Color(0.23f, 0.12f, 0.04f), false);
            label.transform.SetParent(cardGo.transform, false);
            label.text = title;
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = true;
            label.fontSizeMin = 28f;
            label.fontSizeMax = 36f;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            Place(label.rectTransform, 46f, 476f, cardWidth - 92f, 68f);
        }

        private void BuildTasksCloseButton(Transform parent)
        {
            var closeGo = new GameObject("TasksClose", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(parent, false);
            var image = closeGo.GetComponent<Image>();
            image.sprite = White;
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = true;
            var rt = closeGo.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-92f, -58f);
            rt.sizeDelta = new Vector2(64f, 64f);
            closeGo.GetComponent<Button>().onClick.AddListener(() => _tasksScreen.SetActive(false));

            var label = Label("TasksCloseLabel", 38, Color.white, true);
            label.transform.SetParent(closeGo.transform, false);
            label.text = "X";
            Stretch(label.rectTransform);
        }

        private void BuildPillRow(float y, float pillW, float pillH, float gap)
        {
            var step = pillW + gap;
            var gemCenter = 150f + pillW * 0.5f;
            _gemText = AddRightPill("gembar", gemCenter, y, pillW, pillH);
            _leafText = AddRightPill("leafbar", gemCenter + step, y, pillW, pillH);
            _coinText = AddRightPill("coinbar", gemCenter + 2f * step, y, pillW, pillH);
        }

        private TextMeshProUGUI AddRightPill(string sprite, float centerFromRight, float y, float w, float h)
        {
            var image = AddImage(sprite, 0f, 0f, w, h, false);
            PlaceTopRightCenter(image.rectTransform, centerFromRight, y, w, h);
            var text = Label(sprite + "_v", 28, Color.white, true);
            PlaceTopRightCenter(text.rectTransform, centerFromRight, y, w * 0.56f, h);
            return text;
        }

        private void BuildLeftButton(string sprite, string caption, float y, Action onClick)
        {
            const float w = 120f;
            const float h = 128f;
            var image = AddImage(sprite, 22f, y, w, h, false);
            image.raycastTarget = true;
            image.gameObject.AddComponent<Button>().onClick.AddListener(() => onClick());

            var label = Label(sprite + "_l", 18, Color.white, true);
            label.text = caption;
            Place(label.rectTransform, 18f, y + h * 0.70f, w + 8f, h * 0.26f);
        }

        private Image AddImage(string sprite, float x, float y, float w, float h = 0f, bool preserve = true)
        {
            var go = new GameObject(sprite, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            var image = go.GetComponent<Image>();
            image.sprite = LoadSprite(sprite);
            image.raycastTarget = false;
            image.preserveAspect = preserve;

            if (preserve)
            {
                var aspect = image.sprite != null ? image.sprite.rect.width / image.sprite.rect.height : 1f;
                if (w <= 0f) w = h * aspect;
                if (h <= 0f) h = w / aspect;
            }
            Place(image.rectTransform, x, y, w, h);
            return image;
        }

        private void TopRightButton(string sprite, float xFromRight, float y, float h, Action onClick)
        {
            var image = AddImage(sprite, 0f, y, 0f, h);
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-xFromRight, -y);
            image.raycastTarget = true;
            image.gameObject.AddComponent<Button>().onClick.AddListener(() => onClick());
        }

        private RectTransform Solid(string name, Color color, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            var image = go.GetComponent<Image>();
            image.sprite = White;
            image.color = color;
            image.raycastTarget = false;
            Place(image.rectTransform, x, y, w, h);
            return image.rectTransform;
        }

        private TextMeshProUGUI Label(string name, int size, Color color, bool outline)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = TmpFont;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            if (outline)
            {
                text.outlineColor = new Color32(0, 0, 0, 210);
                text.outlineWidth = 0.18f;
            }
            return text;
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void PlaceTopRightCenter(RectTransform rt, float cxFromRight, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(-cxFromRight, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
        }

        private static void StretchInset(RectTransform rt, float left, float top, float right, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static (long current, long next, float fraction) XpProgress(PlayerState player)
        {
            var levels = Session.Config?.progression?.company_levels;
            var nextCfg = levels?.Find(l => l.level == player.company_level + 1);
            if (nextCfg == null) return (player.lifetime_leaves, 0, 1f);

            var baseReq = levels.Find(l => l.level == player.company_level)?.lifetime_leaves_required ?? 0;
            var next = nextCfg.lifetime_leaves_required;
            var fraction = next > baseReq
                ? Mathf.Clamp01((float)(player.lifetime_leaves - baseReq) / (next - baseReq))
                : 1f;
            return (player.lifetime_leaves, next, fraction);
        }

        private static Sprite LoadSprite(string name)
        {
            return LoadSpriteFromResources("UI/HUD/" + name);
        }

        private static Sprite LoadSpriteFromResources(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null
                ? null
                : SpriteFromTexture(tex);
        }

        private static Sprite SpriteFromTexture(Texture2D tex)
        {
            return tex == null
                ? null
                : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static string PrettyTaskTitle(string name)
        {
            switch (name)
            {
                case "3_match_game":
                    return "Три в ряд";
                case "knife_fruite":
                    return "Fruit Ninja";
                case "склади_рецепт":
                    return "Склади рецепт";
                case "сортуй_фрукти":
                    return "Сортуй фрукти";
                default:
                    return name.Replace('_', ' ');
            }
        }

        private static string Format(long value) => value.ToString("#,##0").Replace(',', ' ');

        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }
    }
}
