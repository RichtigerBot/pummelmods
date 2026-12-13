using System;
using HarmonyLib;
using HostTools.Logic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HostTools
{
    /// <summary>
    /// Task 021: in the map view an arrow in the game's style points to the player on turn: thick outline,
    /// player colour, bounces above their figure. If they are off screen, the arrow sits at the screen edge and points in their
    /// direction. Above it their name in the game's font (copy of the map view title).
    /// Applies to the own spectator look-around and to the game's look-around. Display only, purely local.
    /// </summary>
    internal static class TurnArrow
    {
        private const float HeadHeight = 2.4f;
        private const float TipPivotY = 16f / ArrowArt.Size; // tip incl. rounding, from the bottom

        private static GameObject _root;
        private static RectTransform _arrowHolder, _arrowBody, _nameRect;
        private static RawImage _fillImage;
        private static TextMeshProUGUI _name;
        private static bool _hooked, _nameFailed;

        public static void Init()
        {
            if (_hooked)
                return;
            Camera.onPreCull += OnPreCull;
            _hooked = true;
        }

        public static void Shutdown()
        {
            if (_hooked)
                Camera.onPreCull -= OnPreCull;
            _hooked = false;
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
        }

        /// <summary>From Plugin.LateUpdate: hide when not needed.</summary>
        public static void LateUpdate()
        {
            if (_root != null && _root.activeSelf && !ShouldShow(out _, out _))
                _root.SetActive(false);
        }

        private static bool ShouldShow(out BoardPlayer cur, out BoardCamera cam)
        {
            GameBoardController board = GameManager.partyGameMode == PartyGameMode.BoardGame ? GameManager.Board : null;
            cur = board != null ? board.CurPlayer : null;
            cam = board != null ? board.boardCamera : null;
            if (cur == null || cur.GamePlayer == null || cam == null || cam.Cam == null)
                return false;
            return LookAroundView.IsViewing || cur.PlayerState == BoardPlayerState.ViewingMap;
        }

        /// <summary>Right before the board camera renders: the camera is final then (also the own view).</summary>
        private static void OnPreCull(Camera camera)
        {
            try
            {
                if (!ShouldShow(out BoardPlayer cur, out BoardCamera boardCam) || camera != boardCam.Cam)
                    return;
                Ensure();
                _root.SetActive(true);
                Place(camera, cur);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Arrow: " + e);
                if (_root != null)
                    _root.SetActive(false);
            }
        }

        private static void Place(Camera camera, BoardPlayer cur)
        {
            float scale = Screen.height / 1080f;
            float size = 92f * scale, margin = 80f * scale;
            Vector3 sp = camera.WorldToScreenPoint(cur.transform.position + Vector3.up * HeadHeight);
            ArrowSpot spot = ArrowPlacement.Compute(sp.x, Screen.height - sp.y, sp.z < 0f, Screen.width, Screen.height, margin);
            float t = Time.unscaledTime;

            Color color = cur.GamePlayer.Color.uiColor;
            color.a = 1f;
            _fillImage.color = color;

            // arrow: tip at the target, rotated as computed (UI rotates counter-clockwise)
            _arrowHolder.anchoredPosition = new Vector2(spot.X, Screen.height - spot.Y);
            _arrowHolder.localEulerAngles = new Vector3(0f, 0f, -spot.Angle);
            _arrowBody.sizeDelta = new Vector2(size, size);
            float hop, sx, sy;
            if (spot.OnScreen)
            {
                // bouncing ball: high above the figure, short squash on landing
                float b = Mathf.Abs(Mathf.Sin(t * 4.2f));
                hop = b * 16f * scale;
                float squash = 1f - Mathf.Clamp01(b * 4f);
                sx = 1f + 0.12f * squash;
                sy = 1f - 0.14f * squash;
            }
            else
            {
                // at the edge: nudge towards the player and pulse
                hop = (0.5f + 0.5f * Mathf.Sin(t * 6f)) * 10f * scale;
                sx = sy = 1f + 0.06f * Mathf.Sin(t * 6f);
            }
            _arrowBody.anchoredPosition = new Vector2(0f, hop);
            _arrowBody.localScale = new Vector3(sx, sy, 1f);

            if (_name == null)
                return;
            _name.text = cur.GamePlayer.Name ?? "";
            _name.color = color;
            _name.fontSize = 36f * scale;
            Vector2 c;
            if (spot.OnScreen)
                c = new Vector2(spot.X, spot.Y - size * (1f - TipPivotY) - hop - 26f * scale);
            else
            {
                Vector2 toCenter = new Vector2(Screen.width / 2f - spot.X, Screen.height / 2f - spot.Y).normalized;
                c = new Vector2(spot.X, spot.Y) + toCenter * (size * 1.2f + 40f * scale);
            }
            _nameRect.anchoredPosition = new Vector2(c.x, Screen.height - c.y);
        }

        private static void Ensure()
        {
            if (_root != null)
                return;
            _root = new GameObject("HostTools.TurnArrow");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            var art = new ArrowArt();
            _arrowHolder = NewRect("Arrow", _root.transform);
            _arrowBody = NewRect("Body", _arrowHolder);
            _arrowBody.anchorMin = _arrowBody.anchorMax = new Vector2(0.5f, 0.5f);
            _arrowBody.pivot = new Vector2(0.5f, TipPivotY);
            Layer("Back", art.Back);
            _fillImage = Layer("Fill", art.Fill);
            Layer("Gloss", art.Gloss);

            CreateName();
        }

        private static RawImage Layer(string name, byte[] rgba)
        {
            var tex = new Texture2D(ArrowArt.Size, ArrowArt.Size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.LoadRawTextureData(rgba);
            tex.Apply(false, true);
            RectTransform rt = NewRect(name, _arrowBody);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Name in the game's font: copy the map view title (font, material with outline).</summary>
        private static void CreateName()
        {
            if (_nameFailed)
                return;
            try
            {
                var mapView = Traverse.Create(GameManager.UIController).Field("map_view_ui").GetValue<UIMapView>();
                var title = mapView != null ? Traverse.Create(mapView).Field("m_viewingMapText").GetValue<TextMeshProUGUI>() : null;
                if (title == null)
                    throw new InvalidOperationException("map view title not found");
                GameObject copy = UnityEngine.Object.Instantiate(title.gameObject, _root.transform, false);
                copy.name = "Name";
                copy.SetActive(true);
                foreach (Transform child in copy.transform)
                    UnityEngine.Object.Destroy(child.gameObject);
                foreach (var behaviour in copy.GetComponents<MonoBehaviour>())
                    if (!(behaviour is TextMeshProUGUI))
                        UnityEngine.Object.Destroy(behaviour); // e.g. a translator that resets the text
                _name = copy.GetComponent<TextMeshProUGUI>();
                _name.enableAutoSizing = false;
                _name.alignment = TextAlignmentOptions.Center;
                _name.enableWordWrapping = false;
                _name.overflowMode = TextOverflowModes.Overflow;
                _name.raycastTarget = false;
                _nameRect = (RectTransform)copy.transform;
                _nameRect.anchorMin = _nameRect.anchorMax = Vector2.zero;
                _nameRect.pivot = new Vector2(0.5f, 0.5f);
                _nameRect.sizeDelta = new Vector2(800f, 100f);
                _nameRect.localRotation = Quaternion.identity;
                _nameRect.localScale = Vector3.one;
            }
            catch (Exception e)
            {
                _nameFailed = true;
                _name = null;
                Plugin.Log.LogWarning("Arrow: name without the game font is not possible, left out: " + e.Message);
            }
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            return rt;
        }
    }
}
