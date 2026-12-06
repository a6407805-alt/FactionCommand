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
    /// Reusable uGUI + TextMeshPro UI factory styled strictly with FactionCommandPalette.
    /// Guarantees proper CanvasScaler, InputSystemUIInputModule EventSystem, non-blocking decorative images,
    /// and crisp tactical brass/teal styling.
    /// </summary>
    public static class MenuUiKit
    {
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
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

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

        public static UnityEngine.UI.Button CreateButton(string name, Transform parent, string label, Action onClick,
            bool primary = false, float height = 54f, float fontSize = 20f)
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
            UnityEngine.UI.ColorBlock cb = btn.colors;
            cb.normalColor = FactionCommandPalette.IvoryLight;
            cb.highlightedColor = FactionCommandPalette.IvoryLight;
            cb.pressedColor = FactionCommandPalette.MutedAsh;
            cb.selectedColor = FactionCommandPalette.IvoryLight;
            cb.disabledColor = FactionCommandPalette.WithAlpha(FactionCommandPalette.MutedAsh, 0.45f);
            btn.colors = cb;

            // Use explicit hover tint handler so colors stay true to palette
            HoverTint tint = rt.gameObject.AddComponent<HoverTint>();
            tint.Init(bg, normal, hover, pressed);

            // Accent bar on left of non-primary buttons
            if (!primary)
            {
                RectTransform accent = CreateRect("AccentBar", rt);
                accent.anchorMin = new Vector2(0f, 0f);
                accent.anchorMax = new Vector2(0f, 1f);
                accent.pivot = new Vector2(0f, 0.5f);
                accent.sizeDelta = new Vector2(4f, 0f);
                UnityEngine.UI.Image aImg = accent.gameObject.AddComponent<UnityEngine.UI.Image>();
                aImg.color = FactionCommandPalette.TacticalTeal;
                aImg.raycastTarget = false;
            }

            TextMeshProUGUI txt = CreateText("Label", rt, label, fontSize,
                primary ? FactionCommandPalette.VoidInk : FactionCommandPalette.IvoryLight,
                FontStyles.Bold, primary ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            StretchFill(txt.rectTransform, primary ? 12f : 22f, 4f, 12f, 4f);

            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static TextMeshProUGUI CreateSettingCycler(Transform parent, string label, Func<string> getValue, Action<int> onDelta)
        {
            RectTransform row = CreateRect("Row_" + label, parent);
            UnityEngine.UI.LayoutElement le = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 48f;
            le.minHeight = 48f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 17f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;

            TextMeshProUGUI valText = null;
            UnityEngine.UI.Button prevBtn = CreateButton("Prev", row, "<", () =>
            {
                onDelta(-1);
                if (valText != null) valText.text = getValue();
            }, primary: false, height: 42f, fontSize: 18f);
            prevBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 46f;
            prevBtn.GetComponentInChildren<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
            StretchFill(prevBtn.GetComponentInChildren<TextMeshProUGUI>().rectTransform);

            UnityEngine.UI.Image valBg = CreatePanel("ValueBox", row, FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, 0.7f), FactionCommandPalette.UiBorderTeal, 1f);
            UnityEngine.UI.LayoutElement valLe = valBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            valLe.preferredWidth = 300f;
            valText = CreateText("Value", valBg.transform, getValue(), 16f, FactionCommandPalette.TacticalTeal, FontStyles.Bold, TextAlignmentOptions.Center);
            StretchFill(valText.rectTransform, 8f, 2f, 8f, 2f);

            UnityEngine.UI.Button nextBtn = CreateButton("Next", row, ">", () =>
            {
                onDelta(1);
                if (valText != null) valText.text = getValue();
            }, primary: false, height: 42f, fontSize: 18f);
            nextBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 46f;
            nextBtn.GetComponentInChildren<TextMeshProUGUI>().alignment = TextAlignmentOptions.Center;
            StretchFill(nextBtn.GetComponentInChildren<TextMeshProUGUI>().rectTransform);

            return valText;
        }

        public static UnityEngine.UI.Slider CreateSettingSlider(Transform parent, string label, float min, float max, float current,
            Func<float, string> format, Action<float> onChanged, out TextMeshProUGUI valueLabel)
        {
            RectTransform row = CreateRect("SliderRow_" + label, parent);
            UnityEngine.UI.LayoutElement le = row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 46f;
            le.minHeight = 46f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 17f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;
            lblLe.preferredHeight = 40f;

            // Slider container
            RectTransform sliderRt = CreateRect("Slider", row);
            UnityEngine.UI.LayoutElement sLe = sliderRt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            sLe.preferredWidth = 290f;
            sLe.preferredHeight = 28f;

            UnityEngine.UI.Slider slider = sliderRt.gameObject.AddComponent<UnityEngine.UI.Slider>();
            slider.minValue = min;
            slider.maxValue = max;

            // Track background
            UnityEngine.UI.Image trackBg = CreatePanel("Background", sliderRt, FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, 0.85f), FactionCommandPalette.UiBorderTeal, 1f);
            trackBg.rectTransform.anchorMin = new Vector2(0f, 0.32f);
            trackBg.rectTransform.anchorMax = new Vector2(1f, 0.68f);
            trackBg.rectTransform.offsetMin = Vector2.zero;
            trackBg.rectTransform.offsetMax = Vector2.zero;

            // Fill area
            RectTransform fillArea = CreateRect("FillArea", sliderRt);
            StretchFill(fillArea, 2f, 9f, 2f, 9f);
            UnityEngine.UI.Image fillImg = CreatePanel("Fill", fillArea, FactionCommandPalette.TacticalTeal);
            StretchFill(fillImg.rectTransform);
            slider.fillRect = fillImg.rectTransform;

            // Handle slide area
            RectTransform handleArea = CreateRect("HandleSlideArea", sliderRt);
            StretchFill(handleArea, 8f, 0f, 8f, 0f);
            UnityEngine.UI.Image handleImg = CreatePanel("Handle", handleArea, FactionCommandPalette.BrassGold, FactionCommandPalette.BrassBright, 1f);
            handleImg.raycastTarget = true;
            handleImg.rectTransform.sizeDelta = new Vector2(18f, 26f);
            slider.handleRect = handleImg.rectTransform;
            slider.targetGraphic = handleImg;

            TextMeshProUGUI valTxt = CreateText("Value", row, format(current), 16f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            UnityEngine.UI.LayoutElement vLe = valTxt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            vLe.preferredWidth = 96f;
            vLe.preferredHeight = 40f;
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
            le.preferredHeight = 46f;
            le.minHeight = 46f;

            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            TextMeshProUGUI lbl = CreateText("Title", row, label, 16f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            UnityEngine.UI.LayoutElement lblLe = lbl.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLe.flexibleWidth = 1f;

            UnityEngine.UI.Image fieldBg = CreatePanel("FieldBg", row, FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, 0.88f), FactionCommandPalette.UiBorderTeal, 1.5f);
            fieldBg.raycastTarget = true;
            UnityEngine.UI.LayoutElement fLe = fieldBg.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            fLe.preferredWidth = 340f;

            RectTransform textArea = CreateRect("TextArea", fieldBg.transform);
            StretchFill(textArea, 12f, 4f, 12f, 4f);
            textArea.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            TextMeshProUGUI phText = CreateText("Placeholder", textArea, placeholder, 16f, FactionCommandPalette.WithAlpha(FactionCommandPalette.MutedAsh, 0.7f), FontStyles.Italic);
            StretchFill(phText.rectTransform);

            TextMeshProUGUI inputText = CreateText("Text", textArea, initialValue ?? "", 16f, FactionCommandPalette.IvoryLight, FontStyles.Normal);
            StretchFill(inputText.rectTransform);

            TMP_InputField field = fieldBg.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = textArea;
            field.textComponent = inputText;
            field.placeholder = phText;
            field.text = initialValue ?? "";
            field.caretColor = FactionCommandPalette.BrassBright;
            field.selectionColor = FactionCommandPalette.WithAlpha(FactionCommandPalette.TacticalTeal, 0.35f);
            if (onEndEdit != null) field.onEndEdit.AddListener(v => onEndEdit(v));
            return field;
        }

        private sealed class HoverTint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            private UnityEngine.UI.Image _img;
            private Color _normal, _hover, _pressed;
            private bool _inside;

            public void Init(UnityEngine.UI.Image img, Color normal, Color hover, Color pressed)
            {
                _img = img;
                _normal = normal;
                _hover = hover;
                _pressed = pressed;
            }

            public void OnPointerEnter(PointerEventData eventData) { _inside = true; if (_img != null) _img.color = _hover; }
            public void OnPointerExit(PointerEventData eventData) { _inside = false; if (_img != null) _img.color = _normal; }
            public void OnPointerDown(PointerEventData eventData) { if (_img != null) _img.color = _pressed; }
            public void OnPointerUp(PointerEventData eventData) { if (_img != null) _img.color = _inside ? _hover : _normal; }
        }
    }
}
