using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pinosaur.Exhibition
{
    // Positions are pixels relative to the centre of a 1280 × 720 artboard.
    public sealed class ExhibitView
    {
        public static readonly Color Ink = new Color32(10, 18, 23, 255);
        public static readonly Color Panel = new Color32(24, 43, 49, 255);
        public static readonly Color Mint = new Color32(128, 244, 205, 255);
        public static readonly Color Muted = new Color32(157, 179, 179, 255);
        public static readonly Color Alert = new Color32(255, 153, 103, 255);
        public readonly RectTransform Root;
        static TMP_FontAsset terminalFont;
        internal static TMP_FontAsset TerminalFont => terminalFont ? terminalFont :
            (terminalFont=Resources.Load<TMP_FontAsset>("ExhibitTerminal"));
        readonly Camera camera;
        readonly List<Choice> choices = new();
        readonly Image cursor;
        Choice active;
        float hover;
        bool fired;

        sealed class Choice
        {
            public Image surface;
            public Action action;
        }
        public ExhibitView(Camera camera, Transform parent)
        {
            this.camera = camera;
            var canvas = new GameObject("Exhibition display", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(parent, false);
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.sortingOrder = 10;
            Root = (RectTransform)canvas.transform;
            Root.sizeDelta = new Vector2(1280,720);
            Root.localScale = Vector3.one * .01f;
            cursor = Box("Fingertip", 0,0,12,12, Mint);
            cursor.gameObject.SetActive(false);
        }
        RectTransform Place(string name, float x, float y, float w, float h)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(Root,false);
            r.anchoredPosition = new Vector2(x,y);
            r.sizeDelta = new Vector2(w,h);
            return r;
        }
        public Image Box(string name, float x, float y, float w, float h, Color color)
        {
            var img = Place(name,x,y,w,h).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }
        public RawImage Photo(string name, float x, float y, float w, float h, Texture tex)
        {
            var img = Place(name,x,y,w,h).gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            return img;
        }
        public TextMeshProUGUI Text(string text, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = Place("Text",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = TerminalFont;
            t.text = text; t.fontSize = size; t.color = color;
            t.alignment = align; t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }
        public void Button(string title, float x,float y,float w,float h, Action action)
        {
            var box = Box(title,x,y,w,h,Panel);
            Text(title,x,y,w,h,Mathf.Min(23,h * .46f),Color.white);
            choices.Add(new Choice{surface=box,action=action});
        }
        public void Tick(ExhibitInput input)
        {
            Vector2 pixel = default;
            bool visible = choices.Count > 0 && input && input.Pointer(out pixel);
            cursor.gameObject.SetActive(visible);
            Choice hit = null;
            if (visible)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,pixel,camera,out var tip);
                cursor.rectTransform.anchoredPosition = tip;
                cursor.transform.SetAsLastSibling();
                foreach (var option in choices)
                    if (RectTransformUtility.RectangleContainsScreenPoint(option.surface.rectTransform,pixel,camera))
                    { hit = option; break; }
            }
            if (hit != active)
            {
                if (active != null) active.surface.color = Panel;
                active = hit; hover = 0; fired = false;
            }
            if (hit == null || fired) return;
            hover += Time.unscaledDeltaTime;
            hit.surface.color = Color.Lerp(Panel, new Color(.12f,.43f,.37f),hover/.7f);
            if (hover >= .7f || (input.IsSimulated && Input.GetMouseButtonDown(0)))
            { fired = true; hit.action(); }
        }
        public void Clear()
        {
            active=null; choices.Clear();
            for(int i=Root.childCount-1;i>=0;i--)
            {
                var child=Root.GetChild(i);
                if(child == cursor.transform) continue;
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }
}
