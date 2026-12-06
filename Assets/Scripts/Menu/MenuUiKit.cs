using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using FactionCommand.Core;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Reusable uGUI + TextMeshPro UI factory styled with Halo / Universe at War clean sci-fi typography
    /// and FactionCommandPalette colors, including animated central menu words and slide/fade page transitions.
    /// </summary>
    public static class MenuUiKit
    {
        public static MenuAudioSynth Audio { get; set; }

        public static UnityEngine.Canvas CreateRootCanvas(string name)
        {
            EnsureEventSystem();

            var go = new GameObject(name);
            UnityEngine.Canvas canvas = go.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            UnityEngine.UI.CanvasScaler scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            // Expand keeps at least 1920x1080 reference units on every aspect ratio, so ultrawide (21:9 / 32:9)
            // screens get extra room at the sides instead of losing height and clipping panels top and bottom.
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;

            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static RectTransform StretchFill(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static UnityEngine.UI.Image CreatePanel(string name, Transform parent, Color fill, Color? border = null, float borderPx = 1.5f)
        {
            RectTransform rt = CreateRect(name, parent);
            UnityEngine.UI.Image img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.color = fill;
            img.raycastTarget = false;

            if (border.HasValue)
            {
                UnityEngine.UI.Outline outline = rt.gameObject.AddComponent<UnityEngine.UI.Outline>();
                outline.effectColor = border.Value;
                outline.effectDistance = new Vector2(borderPx, -borderPx);
            }
            return img;
        }

        public static TextMeshProUGUI CreateText(string name, Transform parent, string content, float fontSize, Color color,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            RectTransform rt = CreateRect(name, parent);
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        /// <summary>
        /// Halo: Reach inspired left-rail menu item:
        /// Left-aligned crisp uppercase label, glowing vertical selection bar on left, subtle glass highlight band,
        /// smooth horizontal slide on hover, and live hover callback for the Reach tooltip box.
        /// </summary>
        public static UnityEngine.UI.Button CreateReachMenuItem(string name, Transform parent, string label,
            Action onClick, Action onHover = null, float height = 56f, float fontSize = 27f, bool muted = false)
        {
            RectTransform rt = CreateRect(name, parent);
            UnityEngine.UI.LayoutElement le = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            // Hit area + Reach luminous highlight band
            UnityEngine.UI.Image band = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            band.color = FactionCommandPalette.UiTransparent;
            band.raycastTarget = true;

            // Crisp top & bottom hairline accents on hover
            UnityEngine.UI.Image topHair = CreatePanel("TopHair", rt, FactionCommandPalette.UiTransparent);
            topHair.rectTransform.anchorMin = new Vector2(0f, 1f);
            topHair.rectTransform.anchorMax = new Vector2(1f, 1f);
            topHair.rectTransform.pivot = new Vector2(0.5f, 1f);
            topHair.rectTransform.sizeDelta = new Vector2(0f, 1.5f);

            UnityEngine.UI.Image botHair = CreatePanel("BotHair", rt, FactionCommandPalette.UiTransparent);
            botHair.rectTransform.anchorMin = new Vector2(0f, 0f);
            botHair.rectTransform.anchorMax = new Vector2(1f, 0f);
            botHair.rectTransform.pivot = new Vector2(0.5f, 0f);
            botHair.rectTransform.sizeDelta = new Vector2(0f, 1.5f);

            // Signature Halo: Reach vertical glowing indicator bar on the left edge
            UnityEngine.UI.Image leftBar = CreatePanel("LeftBar", rt, FactionCommandPalette.UiTransparent);
            leftBar.rectTransform.anchorMin = new Vector2(0f, 0.1f);
            leftBar.rectTransform.anchorMax = new Vector2(0f, 0.9f);
            leftBar.rectTransform.pivot = new Vector2(0f, 0.5f);
            leftBar.rectTransform.sizeDelta = new Vector2(5f, 0f);

            // Left-aligned uppercase text
            Color restColor = muted ? FactionCommandPalette.MutedAsh : FactionCommandPalette.IvoryLight;
            TextMeshProUGUI txt = CreateText("Label", rt, label, fontSize, restColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            txt.characterSpacing = 5.5f;
            StretchFill(txt.rectTransform, 26f, 2f, 16f, 2f);

            UnityEngine.UI.Button btn = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = band;
            btn.transition = UnityEngine.UI.Selectable.Transition.None;

            ReachItemAnimator anim = rt.gameObject.AddComponent<ReachItemAnimator>();
            anim.Init(band, leftBar, topHair, botHair, txt, restColor, onHover);

            if (onClick != null)
            {
                btn.onClick.AddListener(() =>
                {
                    anim.TriggerFlash();
                    Audio?.PlayConfirm();
                    onClick();
                });
            }
            return btn;
        }

        private sealed class ReachItemAnimator : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            private UnityEngine.UI.Image _band, _leftBar, _topHair, _botHair;
            private TextMeshProUGUI _txt;
            private Color _restColor;
            private Action _onHover;
            private float _blend;
            private float _flash;
            private bool _hovered;
            private bool _pressed;

            public void Init(UnityEngine.UI.Image band, UnityEngine.UI.Image leftBar, UnityEngine.UI.Image topHair,
                UnityEngine.UI.Image botHair, TextMeshProUGUI txt, Color restColor, Action onHover)
            {
                _band = band;
                _leftBar = leftBar;
                _topHair = topHair;
                _botHair = botHair;
                _txt = txt;
                _restColor = restColor;
                _onHover = onHover;
            }

            public void TriggerFlash() => _flash = 1f;

            public void OnPointerEnter(PointerEventData eventData)
            {
                _hovered = true;
                Audio?.PlayHover();
                _onHover?.Invoke();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _hovered = false;
                _pressed = false;
            }

            public void OnPointerDown(PointerEventData eventData) => _pressed = true;
            public void OnPointerUp(PointerEventData eventData) => _pressed = false;

            private void Update()
            {
                float dt = Time.unscaledDeltaTime;
                _blend = Mathf.MoveTowards(_blend, _hovered ? 1f : 0f, dt * 10f);
                if (_flash > 0f) _flash = Mathf.Max(0f, _flash - dt * 4.5f);

                float glow = Mathf.Clamp01(_blend + _flash * 0.8f);

                if (_band != null)
                {
                    Color fill = Color.Lerp(FactionCommandPalette.HaloBlue, FactionCommandPalette.BrassBright, _flash);
                    _band.color = FactionCommandPalette.WithAlpha(fill, glow * (_pressed ? 0.30f : 0.20f));
                }
                if (_leftBar != null)
                {
                    Color barCol = Color.Lerp(FactionCommandPalette.HaloIce, FactionCommandPalette.BrassBright, _flash);
                    _leftBar.color = FactionCommandPalette.WithAlpha(barCol, glow);
                }
                if (_topHair != null) _topHair.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, glow * 0.55f);
                if (_botHair != null) _botHair.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, glow * 0.35f);

                if (_txt != null)
                {
                    Color c = Color.Lerp(_restColor, FactionCommandPalette.HaloIce, _blend);
                    if (_flash > 0.01f) c = Color.Lerp(c, FactionCommandPalette.BrassBright, _flash);
                    _txt.color = c;
                    float leftPad = Mathf.Lerp(26f, 40f, _blend);
                    _txt.rectTransform.offsetMin = new Vector2(leftPad, 2f);
                }
            }
        }

        /// <summary>
        /// Halo / Universe at War style central typographic menu word:
        /// Clean glowing hover sweep, animated flanking chevrons, subtle scale lift, and click pulse.
        /// </summary>
        public static UnityEngine.UI.Button CreateHaloMenuWord(string name, Transform parent, string label, string subtag, Action onClick, float height = 74f)
        {
            RectTransform rt = CreateRect(name, parent);
            UnityEngine.UI.LayoutElement le = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            // Invisible hit target + luminous hover highlight wash
            UnityEngine.UI.Image wash = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            wash.color = FactionCommandPalette.UiTransparent;
            wash.raycastTarget = true;

            // Top & bottom thin glowing scanlines (visible on hover)
            UnityEngine.UI.Image topBar = CreatePanel("TopGlow", rt, FactionCommandPalette.UiTransparent);
            topBar.rectTransform.anchorMin = new Vector2(0.08f, 1f);
            topBar.rectTransform.anchorMax = new Vector2(0.92f, 1f);
            topBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            topBar.rectTransform.sizeDelta = new Vector2(0f, 2f);

            UnityEngine.UI.Image botBar = CreatePanel("BotGlow", rt, FactionCommandPalette.UiTransparent);
            botBar.rectTransform.anchorMin = new Vector2(0.08f, 0f);
            botBar.rectTransform.anchorMax = new Vector2(0.92f, 0f);
            botBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            botBar.rectTransform.sizeDelta = new Vector2(0f, 2f);

            // Flanking Halo/UaW brackets
            TextMeshProUGUI leftChev = CreateText("LeftChevron", rt, "›", 34f, FactionCommandPalette.UiTransparent, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            leftChev.rectTransform.anchorMin = new Vector2(0f, 0f);
            leftChev.rectTransform.anchorMax = new Vector2(0.18f, 1f);
            leftChev.rectTransform.offsetMin = Vector2.zero;
            leftChev.rectTransform.offsetMax = Vector2.zero;

            TextMeshProUGUI rightChev = CreateText("RightChevron", rt, "‹", 34f, FactionCommandPalette.UiTransparent, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            rightChev.rectTransform.anchorMin = new Vector2(0.82f, 0f);
            rightChev.rectTransform.anchorMax = new Vector2(1f, 1f);
            rightChev.rectTransform.offsetMin = Vector2.zero;
            rightChev.rectTransform.offsetMax = Vector2.zero;

            // Primary word label
            TextMeshProUGUI mainTxt = CreateText("Word", rt, label, 34f, FactionCommandPalette.IvoryLight, FontStyles.Bold, TextAlignmentOptions.Center);
            mainTxt.characterSpacing = 12f;
            StretchFill(mainTxt.rectTransform, 20f, 16f, 20f, 4f);

            // Subtle tactical subtag underneath (lights up on hover)
            TextMeshProUGUI subTxt = CreateText("Subtag", rt, subtag, 12f, FactionCommandPalette.UiTransparent, FontStyles.Bold, TextAlignmentOptions.Center);
            subTxt.characterSpacing = 5f;
            subTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            subTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            subTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            subTxt.rectTransform.anchoredPosition = new Vector2(0f, 5f);
            subTxt.rectTransform.sizeDelta = new Vector2(0f, 18f);

            UnityEngine.UI.Button btn = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = wash;
            btn.transition = UnityEngine.UI.Selectable.Transition.None;

            HaloWordAnimator anim = rt.gameObject.AddComponent<HaloWordAnimator>();
            anim.Init(wash, topBar, botBar, mainTxt, subTxt, leftChev, rightChev);

            if (onClick != null)
            {
                btn.onClick.AddListener(() =>
                {
                    anim.TriggerSelectFlash();
                    Audio?.PlayConfirm();
                    onClick();
                });
            }
            return btn;
        }

        public static UnityEngine.UI.Button CreateButton(string name, Transform parent, string label, Action onClick,
            bool primary = false, float height = 52f, float fontSize = 18f, bool isBack = false)
        {
            RectTransform rt = CreateRect(name, parent);
            UnityEngine.UI.LayoutElement le = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;

            UnityEngine.UI.Image bg = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            Color normal = primary ? FactionCommandPalette.BrassGold : FactionCommandPalette.UiCardFill;
            Color hover = primary ? FactionCommandPalette.BrassBright : FactionCommandPalette.UiCardHover;
            Color pressed = primary ? FactionCommandPalette.BrassDeep : FactionCommandPalette.CommandSteel;
            bg.color = normal;
            bg.raycastTarget = true;

            UnityEngine.UI.Outline border = rt.gameObject.AddComponent<UnityEngine.UI.Outline>();
            border.effectColor = primary ? FactionCommandPalette.BrassBright : FactionCommandPalette.UiBorderTeal;
            border.effectDistance = new Vector2(1.5f, -1.5f);

            UnityEngine.UI.Button btn = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = bg;
            btn.transition = UnityEngine.UI.Selectable.Transition.None;

            HoverTint tint = rt.gameObject.AddComponent<HoverTint>();
            tint.Init(bg, normal, hover, pressed);

            if (!primary)
            {
                RectTransform accent = CreateRect("AccentBar", rt);
                accent.anchorMin = new Vector2(0f, 0f);
                accent.anchorMax = new Vector2(0f, 1f);
                accent.pivot = new Vector2(0f, 0.5f);
                accent.sizeDelta = new Vector2(4f, 0f);
                UnityEngine.UI.Image aImg = accent.gameObject.AddComponent<UnityEngine.UI.Image>();
                aImg.color = FactionCommandPalette.HaloBlue;
                aImg.raycastTarget = false;
            }

            TextMeshProUGUI txt = CreateText("Label", rt, label, fontSize,
                primary ? FactionCommandPalette.VoidInk : FactionCommandPalette.IvoryLight,
                FontStyles.Bold, primary ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            txt.characterSpacing = 2.5f;
            StretchFill(txt.rectTransform, primary ? 12f : 20f, 4f, 12f, 4f);

            if (onClick != null)
            {
                btn.onClick.AddListener(() =>
                {
                    if (isBack) Audio?.PlayBack();
                    else Audio?.PlayConfirm();
                    onClick();
                });
            }
            return btn;
        }

        public static TextMeshProUGUI CreateSettingCycler(Transform parent, string label, Func<string> getValue, Action<int> onDelta)
        {
            RectTransform row = CreateRect("Row_" + label, parent);
            UnityEngine.UI.LayoutElement le = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 46f;
            le.minHeight = 46f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 16f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;

            TextMeshProUGUI valText = null;
            UnityEngine.UI.Button prevBtn = CreateButton("Prev", row, "<", () =>
            {
                onDelta(-1);
                if (valText != null) valText.text = getValue();
            }, primary: false, height: 40f, fontSize: 18f);
            prevBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 44f;
            prevBtn.GetComponentInChildren<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
            StretchFill(prevBtn.GetComponentInChildren<TextMeshProUGUI>().rectTransform);

            UnityEngine.UI.Image valBg = CreatePanel("ValueBox", row, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.78f), FactionCommandPalette.UiBorderTeal, 1f);
            UnityEngine.UI.LayoutElement valLe = valBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            valLe.preferredWidth = 310f;
            valText = CreateText("Value", valBg.transform, getValue(), 15f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            StretchFill(valText.rectTransform, 8f, 2f, 8f, 2f);

            UnityEngine.UI.Button nextBtn = CreateButton("Next", row, ">", () =>
            {
                onDelta(1);
                if (valText != null) valText.text = getValue();
            }, primary: false, height: 40f, fontSize: 18f);
            nextBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 44f;
            nextBtn.GetComponentInChildren<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
            StretchFill(nextBtn.GetComponentInChildren<TextMeshProUGUI>().rectTransform);

            return valText;
        }

        public static UnityEngine.UI.Slider CreateSettingSlider(Transform parent, string label, float min, float max, float current,
            Func<float, string> format, Action<float> onChanged, out TextMeshProUGUI valueLabel)
        {
            RectTransform row = CreateRect("SliderRow_" + label, parent);
            UnityEngine.UI.LayoutElement le = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 44f;
            le.minHeight = 44f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 16f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;
            lblLe.preferredHeight = 38f;

            RectTransform sliderRt = CreateRect("Slider", row);
            UnityEngine.UI.LayoutElement sLe = sliderRt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            sLe.preferredWidth = 290f;
            sLe.preferredHeight = 28f;

            UnityEngine.UI.Slider slider = sliderRt.gameObject.AddComponent<UnityEngine.UI.Slider>();
            slider.minValue = min;
            slider.maxValue = max;

            UnityEngine.UI.Image trackBg = CreatePanel("Background", sliderRt, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.85f), FactionCommandPalette.UiBorderTeal, 1f);
            trackBg.rectTransform.anchorMin = new Vector2(0f, 0.32f);
            trackBg.rectTransform.anchorMax = new Vector2(1f, 0.68f);
            trackBg.rectTransform.offsetMin = Vector2.zero;
            trackBg.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = CreateRect("FillArea", sliderRt);
            StretchFill(fillArea, 2f, 9f, 2f, 9f);
            UnityEngine.UI.Image fillImg = CreatePanel("Fill", fillArea, FactionCommandPalette.HaloBlue);
            StretchFill(fillImg.rectTransform);
            slider.fillRect = fillImg.rectTransform;

            RectTransform handleArea = CreateRect("HandleSlideArea", sliderRt);
            StretchFill(handleArea, 8f, 0f, 8f, 0f);
            UnityEngine.UI.Image handleImg = CreatePanel("Handle", handleArea, FactionCommandPalette.BrassGold, FactionCommandPalette.BrassBright, 1f);
            handleImg.raycastTarget = true;
            handleImg.rectTransform.sizeDelta = new Vector2(18f, 26f);
            slider.handleRect = handleImg.rectTransform;
            slider.targetGraphic = handleImg;

            TextMeshProUGUI valTxt = CreateText("Value", row, format(current), 15f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            UnityEngine.UI.LayoutElement vLe = valTxt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            vLe.preferredWidth = 90f;
            vLe.preferredHeight = 38f;
            valueLabel = valTxt;

            slider.SetValueWithoutNotify(current);
            slider.onValueChanged.AddListener(v =>
            {
                valTxt.text = format(v);
                onChanged?.Invoke(v);
            });
            return slider;
        }

        public static TMP_InputField CreateInputField(Transform parent, string label, string initialValue, string placeholder, Action<string> onEndEdit)
        {
            RectTransform row = CreateRect("InputRow_" + label, parent);
            UnityEngine.UI.LayoutElement le = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 44f;
            le.minHeight = 44f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 15f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;

            UnityEngine.UI.Image fieldBg = CreatePanel("FieldBg", row, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.88f), FactionCommandPalette.UiBorderTeal, 1.5f);
            fieldBg.raycastTarget = true;
            UnityEngine.UI.LayoutElement fLe = fieldBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            fLe.preferredWidth = 340f;

            RectTransform textArea = CreateRect("TextArea", fieldBg.transform);
            StretchFill(textArea, 12f, 4f, 12f, 4f);
            textArea.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            TextMeshProUGUI phText = CreateText("Placeholder", textArea, placeholder, 15f, FactionCommandPalette.WithAlpha(FactionCommandPalette.MutedAsh, 0.7f), FontStyles.Italic);
            StretchFill(phText.rectTransform);

            TextMeshProUGUI inputText = CreateText("Text", textArea, initialValue ?? "", 15f, FactionCommandPalette.IvoryLight, FontStyles.Normal);
            StretchFill(inputText.rectTransform);

            TMP_InputField field = fieldBg.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = textArea;
            field.textComponent = inputText;
            field.placeholder = phText;
            field.text = initialValue ?? "";
            field.caretColor = FactionCommandPalette.BrassBright;
            field.selectionColor = FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, 0.35f);
            if (onEndEdit != null) field.onEndEdit.AddListener(v => onEndEdit(v));
            return field;
        }

        /// <summary>Smooth slide + fade + scale animator attached to every menu screen for Halo/UaW transitions.</summary>
        public sealed class MenuPageAnimator : MonoBehaviour
        {
            private CanvasGroup _cg;
            private RectTransform _rt;
            private bool _animating;
            private bool _showing;
            private float _t;
            private float _fromX;
            private float _toX;
            private const float Duration = 0.36f;

            private void EnsureRefs()
            {
                if (_cg == null) _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
                if (_rt == null) _rt = GetComponent<RectTransform>();
            }

            public void Show(bool instant, float slideFromX)
            {
                EnsureRefs();
                gameObject.SetActive(true);
                if (instant)
                {
                    _animating = false;
                    _showing = true;
                    _cg.alpha = 1f;
                    _cg.interactable = true;
                    _cg.blocksRaycasts = true;
                    _rt.anchoredPosition = Vector2.zero;
                    _rt.localScale = Vector3.one;
                    return;
                }

                _showing = true;
                _animating = true;
                _t = 0f;
                _fromX = slideFromX;
                _toX = 0f;
                _cg.alpha = 0f;
                _cg.interactable = true;
                _cg.blocksRaycasts = true;
                _rt.anchoredPosition = new Vector2(_fromX, 0f);
                _rt.localScale = new Vector3(0.97f, 0.97f, 1f);
            }

            public void Hide(bool instant, float slideToX)
            {
                EnsureRefs();
                if (instant || !gameObject.activeSelf)
                {
                    _animating = false;
                    _showing = false;
                    _cg.alpha = 0f;
                    _cg.interactable = false;
                    _cg.blocksRaycasts = false;
                    gameObject.SetActive(false);
                    return;
                }

                _showing = false;
                _animating = true;
                _t = 0f;
                _fromX = _rt.anchoredPosition.x;
                _toX = slideToX;
                _cg.interactable = false;
                _cg.blocksRaycasts = false;
            }

            private void Update()
            {
                if (!_animating) return;
                _t = Mathf.Min(1f, _t + Time.unscaledDeltaTime / Duration);
                float ease = 1f - Mathf.Pow(1f - _t, 3f);

                _rt.anchoredPosition = new Vector2(Mathf.Lerp(_fromX, _toX, ease), 0f);
                if (_showing)
                {
                    _cg.alpha = ease;
                    float s = Mathf.Lerp(0.97f, 1f, ease);
                    _rt.localScale = new Vector3(s, s, 1f);
                }
                else
                {
                    _cg.alpha = 1f - ease;
                    float s = Mathf.Lerp(1f, 0.96f, ease);
                    _rt.localScale = new Vector3(s, s, 1f);
                }

                if (_t >= 1f)
                {
                    _animating = false;
                    if (!_showing) gameObject.SetActive(false);
                }
            }
        }

        private sealed class HaloWordAnimator : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            private UnityEngine.UI.Image _wash, _topBar, _botBar;
            private TextMeshProUGUI _word, _sub, _left, _right;
            private float _hoverBlend;
            private float _flash;
            private bool _hovered;
            private bool _pressed;

            public void Init(UnityEngine.UI.Image wash, UnityEngine.UI.Image topBar, UnityEngine.UI.Image botBar,
                TextMeshProUGUI word, TextMeshProUGUI sub, TextMeshProUGUI left, TextMeshProUGUI right)
            {
                _wash = wash;
                _topBar = topBar;
                _botBar = botBar;
                _word = word;
                _sub = sub;
                _left = left;
                _right = right;
            }

            public void TriggerSelectFlash() => _flash = 1f;

            public void OnPointerEnter(PointerEventData eventData)
            {
                _hovered = true;
                Audio?.PlayHover();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _hovered = false;
                _pressed = false;
            }

            public void OnPointerDown(PointerEventData eventData) => _pressed = true;
            public void OnPointerUp(PointerEventData eventData) => _pressed = false;

            private void Update()
            {
                float dt = Time.unscaledDeltaTime;
                _hoverBlend = Mathf.MoveTowards(_hoverBlend, _hovered ? 1f : 0f, dt * 8.5f);
                if (_flash > 0f) _flash = Mathf.Max(0f, _flash - dt * 4f);

                float glow = Mathf.Clamp01(_hoverBlend + _flash * 0.8f);
                float scale = _pressed ? 0.98f : Mathf.Lerp(1f, 1.055f, glow);
                transform.localScale = new Vector3(scale, scale, 1f);

                if (_wash != null)
                {
                    Color c = Color.Lerp(FactionCommandPalette.HaloBlue, FactionCommandPalette.BrassBright, _flash);
                    _wash.color = FactionCommandPalette.WithAlpha(c, glow * 0.16f);
                }
                if (_topBar != null) _topBar.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, glow * 0.72f);
                if (_botBar != null) _botBar.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.BrassGold, glow * 0.72f);
                if (_word != null)
                {
                    _word.color = Color.Lerp(FactionCommandPalette.IvoryLight, FactionCommandPalette.HaloIce, _hoverBlend);
                    if (_flash > 0.01f) _word.color = Color.Lerp(_word.color, FactionCommandPalette.BrassBright, _flash);
                    _word.characterSpacing = Mathf.Lerp(11f, 16f, glow);
                }
                if (_sub != null) _sub.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.TacticalTeal, _hoverBlend * 0.92f);
                if (_left != null)
                {
                    _left.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.BrassBright, glow);
                    _left.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-16f, 0f, glow), 0f);
                }
                if (_right != null)
                {
                    _right.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.BrassBright, glow);
                    _right.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(16f, 0f, glow), 0f);
                }
            }
        }

        /// <summary>Changes a CreateButton button's resting/hover colours (e.g. to mark the active camera layer)
        /// without the hover tint snapping it back to the old colour when the pointer leaves.</summary>
        public static void SetButtonColors(UnityEngine.UI.Button btn, Color normal, Color hover)
        {
            if (btn == null) return;
            HoverTint tint = btn.GetComponent<HoverTint>();
            if (tint != null) tint.SetColors(normal, hover);
            else if (btn.targetGraphic != null) btn.targetGraphic.color = normal;
        }

        private sealed class HoverTint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            private UnityEngine.UI.Image _img;
            private UnityEngine.UI.Selectable _sel;
            private TextMeshProUGUI _label;
            private Color _normal, _hover, _pressed;
            private bool _inside;
            private bool _lastInteractable = true;

            public void Init(UnityEngine.UI.Image img, Color normal, Color hover, Color pressed)
            {
                _img = img;
                _normal = normal;
                _hover = hover;
                _pressed = pressed;
                _sel = GetComponent<UnityEngine.UI.Selectable>();
            }

            public void SetColors(Color normal, Color hover)
            {
                _normal = normal;
                _hover = hover;
                Apply();
            }

            private bool Interactable => _sel == null || _sel.IsInteractable();

            // Buttons use Transition.None, so without this a disabled button looks exactly like a live one.
            private void Apply()
            {
                if (_img == null) return;
                bool on = Interactable;
                Color c = on ? (_inside ? _hover : _normal) : FactionCommandPalette.WithAlpha(_normal, _normal.a * 0.4f);
                _img.color = c;
                if (_label == null) _label = GetComponentInChildren<TextMeshProUGUI>();
                if (_label != null) _label.alpha = on ? 1f : 0.45f;
            }

            private void Update()
            {
                bool on = Interactable;
                if (on == _lastInteractable) return;
                _lastInteractable = on;
                Apply();
            }

            public void OnPointerEnter(PointerEventData eventData) { _inside = true; if (!Interactable) return; Audio?.PlayHover(); Apply(); }
            public void OnPointerExit(PointerEventData eventData) { _inside = false; Apply(); }
            public void OnPointerDown(PointerEventData eventData) { if (_img != null && Interactable) _img.color = _pressed; }
            public void OnPointerUp(PointerEventData eventData) { Apply(); }
        }
    }

    /// <summary>
    /// Synthesizes clean sci-fi Halo/Universe-at-War style menu chimes (hover tick, transition confirm, back)
    /// procedurally at runtime so the menu feels responsive immediately with zero external audio files.
    /// </summary>
    public class MenuAudioSynth : MonoBehaviour
    {
        private AudioSource _source;
        private AudioClip _hoverClip;
        private AudioClip _confirmClip;
        private AudioClip _backClip;
        private float _lastHoverTime;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;

            _hoverClip = BuildTone("UiHover", 0.065f, 680f, 880f, 0.16f);
            _confirmClip = BuildChord("UiConfirm", 0.24f, 440f, 660f, 880f, 0.22f);
            _backClip = BuildTone("UiBack", 0.14f, 520f, 310f, 0.18f);
        }

        public void PlayHover()
        {
            if (_source == null || _hoverClip == null) return;
            if (Time.unscaledTime - _lastHoverTime < 0.045f) return;
            _lastHoverTime = Time.unscaledTime;
            _source.PlayOneShot(_hoverClip, Mathf.Clamp01(GameSettings.SfxVolume * 0.55f));
        }

        public void PlayConfirm()
        {
            if (_source == null || _confirmClip == null) return;
            _source.PlayOneShot(_confirmClip, Mathf.Clamp01(GameSettings.SfxVolume * 0.75f));
        }

        public void PlayBack()
        {
            if (_source == null || _backClip == null) return;
            _source.PlayOneShot(_backClip, Mathf.Clamp01(GameSettings.SfxVolume * 0.65f));
        }

        private static AudioClip BuildTone(string name, float duration, float fStart, float fEnd, float amp)
        {
            const int sr = 44100;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += 2f * Mathf.PI * freq / sr;
                float env = Mathf.Sin(Mathf.Min(1f, t * 8f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.8f);
                data[i] = Mathf.Sin(phase) * env * amp;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildChord(string name, float duration, float f1, float f2, float f3, float amp)
        {
            const int sr = 44100;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float sec = i / (float)sr;
                float env = Mathf.Min(1f, t * 14f) * Mathf.Pow(1f - t, 1.6f);
                float s = (Mathf.Sin(2f * Mathf.PI * f1 * sec) * 0.45f
                         + Mathf.Sin(2f * Mathf.PI * f2 * sec) * 0.35f
                         + Mathf.Sin(2f * Mathf.PI * f3 * sec) * 0.20f);
                data[i] = s * env * amp;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
