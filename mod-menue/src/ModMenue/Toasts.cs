using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using ModMenue.Logic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ModMenue
{
    /// <summary>
    /// Notifications at the top of the screen, built like the buttons of the main menu: icon tile in the mod's colour,
    /// mod name and text beside it. Other mods use them via <see cref="Api.Notify"/>; cards with a title and buttons that
    /// stay as long as they are needed via <see cref="Api.Card"/>.
    /// </summary>
    internal static class Toasts
    {
        private const int Max = 3;
        private const float FadeIn = 0.22f, FadeOut = 0.3f, Gap = 12f, Top = 32f;
        private const float MinH = Style.NoteTile, MinW = 340f, MaxText = 900f;
        private const float ButtonH = 50f, ButtonGap = 10f;
        /// <summary>A card its mod has not asked for during this many frames goes away.</summary>
        private const int StaleFrames = 3;

        private sealed class Item
        {
            public string Guid, Text, Kind;
            // only cards: id of the mod, title, buttons
            public string Id, Title;
            public string[] Labels = new string[0];
            public Action<int> Pressed;
            public int LastFrame;
            public readonly List<CardButton> Buttons = new List<CardButton>();
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Start, End;
            /// <summary>Current distance from the top; moves up smoothly when one above disappears.</summary>
            public float Y;
        }

        private static GameObject _root;
        private static readonly List<Item> Items = new List<Item>();

        public static void Show(string guid, string text, string kind, float seconds)
        {
            if (string.IsNullOrEmpty(text))
                return;
            float now = Time.unscaledTime, end = now + Mathf.Max(1f, seconds);
            Item same = Items.Find(i => i.Id == null && i.Guid == guid && i.Text == text && now < i.End);
            if (same != null)
            {
                same.End = Mathf.Max(same.End, end);
                return;
            }
            while (Items.Count(i => i.Id == null) >= Max)
                Remove(Items.FindIndex(i => i.Id == null));
            Add(new Item { Guid = guid, Text = text, Kind = kind, Start = now, End = end });
        }

        /// <summary>Show a card or keep it alive; changed texts are taken over in place.</summary>
        public static void Card(string id, string guid, string title, string text, string kind, string[] buttons, Action<int> pressed)
        {
            buttons = buttons ?? new string[0];
            Item item = Items.Find(i => i.Id == id && i.Guid == guid);
            if (item == null)
            {
                Add(item = new Item
                {
                    Id = id, Guid = guid, Title = title, Text = text ?? "", Kind = kind, Labels = buttons, Start = Time.unscaledTime,
                });
            }
            else if (item.Title != title || item.Text != (text ?? "") || item.Kind != kind || !item.Labels.SequenceEqual(buttons))
            {
                item.Title = title;
                item.Text = text ?? "";
                item.Kind = kind;
                item.Labels = buttons;
                UnityEngine.Object.Destroy(item.Rect.gameObject);
                item.Buttons.Clear();
                Build(item);
            }
            item.Pressed = pressed;
            item.LastFrame = Time.frameCount;
            item.End = float.MaxValue;
        }

        /// <summary>The mouse is over a card with buttons: the menu below ignores it.</summary>
        public static bool Covers(Vector2 mouse) => Items.Exists(i => i.Buttons.Count > 0 && Ui.Hit(i.Rect, mouse));

        private static void Add(Item item)
        {
            Style.Ensure();
            EnsureRoot();
            // before building: a text created below an inactive object has not run its Awake yet and measures a tenth of its size
            _root.SetActive(true);
            item.Y = NextY();
            Build(item);
            Items.Add(item);
        }

        private static void Build(Item item)
        {
            string mod = item.Guid != null && Chainloader.PluginInfos.TryGetValue(item.Guid, out var info)
                ? NameFormat.PluginTitle(info.Metadata.Name) : null;

            RectTransform rt = item.Rect = Ui.Rect("Note", _root.transform, Vector2.zero, new Vector2(MinW, MinH));
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            item.Group = rt.gameObject.AddComponent<CanvasGroup>();
            item.Group.blocksRaycasts = item.Group.interactable = item.Labels.Length > 0;
            item.Group.alpha = 0f;

            Image plate = Ui.Img("Plate", rt, Style.NotePlate, Style.Bar);
            plate.raycastTarget = item.Labels.Length > 0; // keeps clicks on a card away from the game's buttons below
            Ui.Stretch(plate.rectTransform);
            Image tile = Ui.Fill("Tile", rt, Style.Facets, Style.ColorOf(item.Guid));
            tile.rectTransform.anchorMin = Vector2.zero;
            tile.rectTransform.anchorMax = new Vector2(0f, 1f);
            tile.rectTransform.offsetMin = new Vector2(3f, 3f);
            tile.rectTransform.offsetMax = new Vector2(Style.NoteTile + 2f, -3f);
            Ui.Stretch(Ui.Img("Frame", rt, Style.NoteFrame, Style.Line).rectTransform);
            IconKind icon = item.Kind == "ok" ? IconKind.Check : item.Kind == "warn" ? IconKind.Warning
                : item.Guid == null ? IconKind.Info : Icons.ForPlugin(item.Guid);
            Ui.Img("Icon", tile.transform, Style.Icon(icon), Color.white).rectTransform.sizeDelta = new Vector2(48f, 48f);

            // lines from top to bottom, the width follows the widest
            const float left = Style.NoteTile + 24f, right = 40f;
            var lines = new List<(TextMeshProUGUI Label, float H)>();
            float width = 0f, height = 0f;
            void Line(string text, float size, Color color, bool shadowed)
            {
                if (string.IsNullOrEmpty(text))
                    return;
                TextMeshProUGUI l = Ui.Text("Text", rt, text, size, color, TextAlignmentOptions.TopLeft, shadowed);
                l.enableWordWrapping = true;
                l.richText = item.Id == null; // cards show names of players as they are
                Vector2 pref = l.GetPreferredValues(text, MaxText, 0f);
                width = Mathf.Max(width, Mathf.Min(pref.x, MaxText) + 4f);
                height += pref.y;
                lines.Add((l, pref.y));
            }
            Line(mod, 19f, Style.TextDim, false);
            Line(item.Title, 33f, Style.Text, true);
            Line(item.Text, item.Title != null ? 25f : 29f, Style.Text, true);

            float buttonsW = -ButtonGap;
            foreach (string label in item.Labels)
            {
                var b = new CardButton(rt, label);
                item.Buttons.Add(b);
                buttonsW += b.Width + ButtonGap;
            }
            float buttonsH = item.Buttons.Count > 0 ? ButtonH + 14f : 0f;
            float w = Mathf.Max(MinW, left + Mathf.Max(width, buttonsW) + right);
            float h = Mathf.Max(MinH, height + buttonsH + (item.Buttons.Count > 0 ? 34f : 20f));
            rt.sizeDelta = new Vector2(w, h);
            float y = (h - height - buttonsH) / 2f;
            foreach (var line in lines)
            {
                TopLeft(line.Label.rectTransform, left, y, w - left - right, line.H);
                y += line.H;
            }
            float x = left;
            foreach (CardButton b in item.Buttons)
            {
                TopLeft(b.Rect, x, y + 14f, b.Width, ButtonH);
                x += b.Width + ButtonGap;
            }
        }

        /// <summary>Button of a card like in the bottom bar of the lobby: "+" in front = green, "-" = red, otherwise grey.</summary>
        private sealed class CardButton
        {
            public readonly RectTransform Rect;
            public readonly float Width;
            private readonly Image _bg, _edge;
            private readonly TextMeshProUGUI _label;
            private readonly Color _color;

            public CardButton(Transform parent, string label)
            {
                char mark = label.Length > 1 ? label[0] : ' ';
                _color = mark == '+' ? Style.On : mark == '-' ? Style.Off : Style.Text;
                if (mark == '+' || mark == '-')
                    label = label.Substring(1);
                Rect = Ui.Rect("Button", parent, Vector2.zero, Vector2.zero);
                _bg = Ui.Fill("Bg", Rect, null, Style.Field);
                Ui.Stretch(_bg.rectTransform);
                _edge = Ui.Img("Edge", Rect, Style.Thin, _color);
                Ui.Stretch(_edge.rectTransform);
                _label = Ui.Text("Label", Rect, label, 27f, _color, TextAlignmentOptions.Center, true);
                Ui.Stretch(_label.rectTransform);
                Width = Mathf.Max(130f, _label.GetPreferredValues(label, MaxText, 0f).x + 44f);
            }

            public void Refresh(bool hover)
            {
                _bg.color = hover ? Style.Darker(_color, 0.75f) : Style.Field;
                _edge.color = hover ? Color.white : _color;
                _label.color = hover ? Color.white : _color;
            }
        }

        private static void Click(Vector2 mouse)
        {
            foreach (Item item in Items)
                for (int i = 0; i < item.Buttons.Count; i++)
                    if (Time.frameCount - item.LastFrame <= StaleFrames && Ui.Hit(item.Buttons[i].Rect, mouse))
                    {
                        item.Pressed?.Invoke(i);
                        return; // the mod may have shown something new: the list can be different now
                    }
        }

        private static void TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static float NextY()
        {
            float y = Top;
            foreach (Item it in Items)
                y += it.Rect.sizeDelta.y + Gap;
            return y;
        }

        public static void Tick()
        {
            if (_root == null || Items.Count == 0)
                return;
            float now = Time.unscaledTime;
            Vector2 mouse = Input.mousePosition;
            foreach (Item it in Items)
            {
                if (it.Id != null && it.End > now && Time.frameCount - it.LastFrame > StaleFrames)
                    it.End = now;
                foreach (CardButton b in it.Buttons)
                    b.Refresh(Ui.Hit(b.Rect, mouse));
            }
            for (int i = Items.Count - 1; i >= 0; i--)
                if (now >= Items[i].End + FadeOut)
                    Remove(i);
            float target = Top;
            foreach (Item it in Items)
            {
                it.Y = Mathf.Lerp(it.Y, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                target += it.Rect.sizeDelta.y + Gap;
                float a = Mathf.Min(Mathf.Clamp01((now - it.Start) / FadeIn), Mathf.Clamp01((it.End + FadeOut - now) / FadeOut));
                a = 1f - (1f - a) * (1f - a);
                it.Group.alpha = a;
                it.Rect.anchoredPosition = new Vector2(0f, -it.Y + (1f - a) * 40f); // slides in from above
            }
            if (Items.Count == 0)
                _root.SetActive(false);
            else if (Input.GetMouseButtonDown(0))
                Click(mouse);
        }

        public static void Destroy()
        {
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
            Items.Clear();
        }

        private static void Remove(int i)
        {
            if (Items[i].Rect != null)
                UnityEngine.Object.Destroy(Items[i].Rect.gameObject);
            Items.RemoveAt(i);
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            _root = new GameObject("ModMenue.Toasts");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1001;
            _root.AddComponent<GraphicRaycaster>();
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
        }
    }
}
