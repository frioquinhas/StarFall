// Tiny helpers to build uGUI in code, in the game's brass-and-indigo style.
using UnityEngine;
using UnityEngine.UI;

namespace Starfall.UI
{
    public static class UiKit
    {
        public static readonly Color Glass = new(.04f, .05f, .11f, .72f);
        public static readonly Color Brass = new(.85f, .64f, .25f);
        public static readonly Color Brass2 = new(.95f, .82f, .54f);
        public static readonly Color Ink = new(.94f, .9f, .82f);
        public static readonly Color Teal = new(.37f, .88f, .78f);
        static Font font;
        public static Font Font => font ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }
        public static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color? color = null)
        {
            var rt = Rect(parent, name, anchor, anchor, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>(); img.color = color ?? Glass;
            return img;
        }
        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, "Texto", anchorMin, anchorMax, new Vector2(.5f, .5f), pos, sizeDelta);
            var t = rt.gameObject.AddComponent<Text>(); t.font = Font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, .8f); sh.effectDistance = new Vector2(1, -1);
            return t;
        }
        public static Button Btn(Transform parent, string text, Vector2 pos, Vector2 size, System.Action onClick, bool primary = true)
        {
            var img = Panel(parent, "Botão " + text, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, size, primary ? Brass : new Color(.15f, .14f, .2f, .9f));
            var b = img.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.onClick.AddListener(() => onClick());
            Label(img.transform, text, 18, primary ? new Color(.1f, .07f, .02f) : Brass2, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, FontStyle.Bold);
            return b;
        }
        public static InputField Field(Transform parent, string label, string value, Vector2 pos, float width)
        {
            Label(parent, label, 14, Brass2, TextAnchor.MiddleLeft, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos + new Vector2(0, 26), new Vector2(width, 20));
            var img = Panel(parent, "Campo " + label, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, new Vector2(width, 36), new Color(0, 0, 0, .45f));
            var txt = Label(img.transform, value, 18, Ink, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, new Vector2(8, 0), new Vector2(-16, 0));
            txt.raycastTarget = true; txt.supportRichText = false;
            var f = img.gameObject.AddComponent<InputField>(); f.textComponent = txt; f.text = value; f.targetGraphic = img;
            return f;
        }
    }
}
