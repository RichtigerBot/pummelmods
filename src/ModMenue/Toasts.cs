using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ModMenue
{
    /// <summary>Short hints at the top of the screen, opaque and in the menu's style. Other mods use them via <see cref="Api.Toast"/>.</summary>
    internal static class Toasts
    {
        private const int Max = 3;
        private const float Fade = 0.25f;

        private sealed class Item
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Start, End;
        }

        private static GameObject _root;
        private static readonly List<Item> Items = new List<Item>();

        public static void Show(string text, float seconds)
        {
            if (string.IsNullOrEmpty(text))
                return;
            Style.Ensure();
            EnsureRoot();
            while (Items.Count >= Max)
                Remove(0);

            float now = Time.unscaledTime;
            RectTransform rt = Ui.Rect("Toast", _root.transform, Vector2.zero, new Vector2(600f, 74f));
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            Image bg = Ui.Img("Bg", rt, Style.Box, Style.Window);
            Ui.Stretch(bg.rectTransform, -10f);
            Image stripe = Ui.Img("Stripe", rt, Style.BoxFlat, Style.Selected);
            stripe.rectTransform.anchorMin = new Vector2(0f, 0f);
            stripe.rectTransform.anchorMax = new Vector2(0f, 1f);
            stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
            stripe.rectTransform.sizeDelta = new Vector2(22f, -16f);
            stripe.rectTransform.anchoredPosition = new Vector2(10f, 0f);
            TextMeshProUGUI label = Ui.Text("Text", rt, text, 30f, Color.white, TextAlignmentOptions.Center, true);
            Ui.Stretch(label.rectTransform, 44f, 8f);
            label.enableWordWrapping = true;

            // width by text, at most 1200
            Vector2 pref = label.GetPreferredValues(text, 1100f, 0f);
            float w = Mathf.Clamp(pref.x + 110f, 360f, 1200f);
            float h = Mathf.Max(74f, pref.y + 30f);
            rt.sizeDelta = new Vector2(w, h);

            Items.Add(new Item { Rect = rt, Group = group, Start = now, End = now + Mathf.Max(1f, seconds) });
            _root.SetActive(true);
        }

        public static void Tick()
        {
            if (_root == null || Items.Count == 0)
                return;
            float now = Time.unscaledTime;
            for (int i = Items.Count - 1; i >= 0; i--)
                if (now >= Items[i].End + Fade)
                    Remove(i);
            float y = -36f;
            foreach (Item it in Items)
            {
                float a = Mathf.Min(Mathf.Clamp01((now - it.Start) / Fade), Mathf.Clamp01((it.End + Fade - now) / Fade));
                it.Group.alpha = a;
                float pop = 1f + 0.08f * Mathf.Clamp01(1f - (now - it.Start) / 0.18f);
                it.Rect.localScale = new Vector3(pop, pop, 1f);
                it.Rect.anchoredPosition = new Vector2(0f, y - it.Rect.sizeDelta.y / 2f + (1f - a) * 30f);
                y -= it.Rect.sizeDelta.y + 12f;
            }
            if (Items.Count == 0)
                _root.SetActive(false);
        }

        public static void Destroy()
        {
            if (_root != null)
                Object.Destroy(_root);
            _root = null;
            Items.Clear();
        }

        private static void Remove(int i)
        {
            if (Items[i].Rect != null)
                Object.Destroy(Items[i].Rect.gameObject);
            Items.RemoveAt(i);
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            _root = new GameObject("ModMenue.Toasts");
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1001;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
        }
    }
}
