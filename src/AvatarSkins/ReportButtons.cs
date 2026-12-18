using System;
using System.IO;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>Task 029: two quiet buttons left and right of the reset button below the radial. "Looks wrong" notes the menu entry used
    /// last (avatar, value, all changed values, picture of the large preview) and can be taken back for a few seconds; the second
    /// one asks for a description first. Files: BepInEx/data/avatar-reports/.</summary>
    internal sealed class ReportButtons
    {
        private const string Field = "AvatarSkinsReport";
        private const float UndoSeconds = 6f;

        internal static string Dir => Path.Combine(BepInEx.Paths.BepInExRootPath, "data", "avatar-reports");
        private static string LogFile => Path.Combine(Dir, "reports.jsonl");

        private ExpressionControl _entry;
        private string _entryAvatar;
        private string _lastId;
        private float _undoUntil;
        private string _status = "";
        private float _statusUntil;
        private string _note = "";
        private bool _focus;
        private GUIStyle _area;

        /// <summary>The description window is open: it has mouse and keyboard.</summary>
        internal bool Writing { get; private set; }

        internal void Close() => Writing = false;

        /// <summary>The player used this entry: a report belongs to it.</summary>
        internal void Used(ExpressionControl c)
        {
            _entry = c;
            _entryAvatar = ExpressionMenu.OwnPath;
        }

        private ExpressionControl Entry => _entry != null && _entryAvatar == ExpressionMenu.OwnPath ? _entry : null;

        private static Rect QuickRect(Vector2 c, float outer) => new Rect(c.x - outer * 0.82f, c.y + outer * 1.08f, outer * 0.42f, outer * 0.09f);
        private static Rect NoteRect(Vector2 c, float outer) => new Rect(c.x + outer * 0.40f, c.y + outer * 1.08f, outer * 0.42f, outer * 0.09f);

        internal bool Covers(Vector2 p, Vector2 c, float outer) => Writing || PerfMonitor.DevTools && QuickRect(c, outer).Contains(p) || NoteRect(c, outer).Contains(p);

        /// <summary>A click at p (screen, y down); true if it hit a button.</summary>
        internal bool Click(Vector2 p, Vector2 c, float outer, string menu, AvatarShowcase view)
        {
            if (QuickRect(c, outer).Contains(p))
            {
                if (_lastId != null && Time.unscaledTime < _undoUntil)
                    Undo();
                else
                    Save("", menu, view);
                return true;
            }
            if (!NoteRect(c, outer).Contains(p))
                return false;
            _note = "";
            Writing = _focus = true;
            return true;
        }

        private void Say(string text)
        {
            _status = text;
            _statusUntil = Time.unscaledTime + UndoSeconds;
        }

        private void Save(string note, string menu, AvatarShowcase view)
        {
            string path = ExpressionMenu.OwnPath;
            if (path == null)
                return;
            try
            {
                var now = DateTime.Now;
                string id = now.ToString("yyyyMMdd-HHmmss-fff");
                var c = Entry;
                var report = ReportLog.Build(id, now, MyPluginInfo.PLUGIN_VERSION, Path.GetFileName(path),
                    File.Exists(path) ? File.GetLastWriteTime(path) : (DateTime?)null, menu, c, c != null ? ExpressionMenu.Get(c) : 0,
                    ExpressionMenu.Data(out _)?.Clean(ExpressionMenu.State()), note);
                Directory.CreateDirectory(Dir);
                byte[] jpg = null;
                try { jpg = view != null ? view.Snapshot() : null; }
                catch (Exception e) { Plugin.Log.LogWarning("report picture: " + e.Message); } // the note counts, not the picture
                if (jpg != null)
                {
                    File.WriteAllBytes(Path.Combine(Dir, id + ".jpg"), jpg);
                    report["image"] = id + ".jpg";
                }
                ReportLog.Append(LogFile, report);
                _lastId = id;
                _undoUntil = Time.unscaledTime + UndoSeconds;
                Say(Loc.F("Noted: {0}", Target()));
                Plugin.Log.LogInfo("avatar report " + id + ": " + Path.GetFileName(path) + ", " + Target());
            }
            catch (Exception e)
            {
                Say(Loc.T("Could not be saved (see log)."));
                Plugin.Log.LogWarning("avatar report: " + e);
            }
        }

        private void Undo()
        {
            try
            {
                ReportLog.Remove(LogFile, _lastId);
                string img = Path.Combine(Dir, _lastId + ".jpg");
                if (File.Exists(img))
                    File.Delete(img);
                Say(Loc.T("Note removed."));
            }
            catch (Exception e) { Plugin.Log.LogWarning("avatar report: " + e.Message); }
            _lastId = null;
        }

        /// <summary>What a report would be about: "Coat: on", or the whole avatar before any entry was used.</summary>
        private string Target()
        {
            var c = Entry;
            return c == null ? Loc.T("whole avatar") : c.Name + ": " + ExpressionMenu.OptionLabel(ReportLog.Option(c, ExpressionMenu.Get(c)));
        }

        internal void Draw(Vector2 c, float outer, int font)
        {
            Rect quick = QuickRect(c, outer), note = NoteRect(c, outer);
            Vector2 m = Event.current.mousePosition;
            bool undo = _lastId != null && Time.unscaledTime < _undoUntil;
            bool overQuick = !Writing && quick.Contains(m), overNote = !Writing && note.Contains(m);
            Button(quick, Loc.T(undo ? "Undo note" : "Looks wrong"), font, overQuick);
            Button(note, Loc.T("Describe…"), font, overNote);
            // one line below: what the buttons are about, only when it matters
            string line = (overQuick && !undo) || overNote ? Loc.F("About: {0}", Target()) : Time.unscaledTime < _statusUntil ? _status : null;
            if (line != null)
                RadialView.Label(new Rect(c.x - outer, note.yMax + outer * 0.02f, outer * 2, font * 1.2f), line, Mathf.RoundToInt(font * 0.72f),
                    RadialView.Hex(RadialView.Theme.TextDim), TextAnchor.MiddleCenter);
        }

        /// <summary>Text only; the frame appears under the mouse, so the pair stays in the background.</summary>
        private static void Button(Rect r, string label, int font, bool hover)
        {
            var t = RadialView.Theme;
            RadialView.Panel(r, RadialView.Hex(hover ? t.PanelRow : t.Panel, hover ? 0.96f : 0.55f), r.height / 2);
            if (hover)
                RadialView.Frame(r, RadialView.Hex(t.Accent, 0.8f), 1.5f, r.height / 2);
            RadialView.Label(r, label, Mathf.RoundToInt(font * 0.72f), hover ? Color.white : RadialView.Hex(t.TextDim, 0.9f), TextAnchor.MiddleCenter);
        }

        /// <summary>The description window over the wheel: Enter saves, Shift+Enter starts a new line, Esc cancels.</summary>
        internal void DrawWindow(Vector2 c, float outer, int font, string menu, AvatarShowcase view)
        {
            if (!Writing)
                return;
            var t = RadialView.Theme;
            var ev = Event.current;
            bool save = false, cancel = false;
            if (ev.type == EventType.KeyDown)
            {
                bool enter = ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter;
                if (ev.keyCode == KeyCode.Escape)
                    cancel = true;
                else if (enter && !ev.shift)
                    save = true;
                if (cancel || save || (ev.character == '\n' && !ev.shift))
                    ev.Use();
            }
            float w = outer * 1.5f, h = outer * 0.92f, pad = outer * 0.07f, line = font * 1.4f;
            var box = new Rect(c.x - w / 2, c.y - h / 2, w, h);
            RadialView.Panel(box, RadialView.Hex(t.Panel, 0.985f), 16f);
            RadialView.Frame(box, RadialView.Hex(t.Accent, 0.7f), 1.5f, 16f);
            RadialView.Label(new Rect(box.x + pad, box.y + pad * 0.8f, w - 2 * pad, line), Loc.T("What looks wrong?"), font, Color.white, TextAnchor.MiddleLeft, true);
            RadialView.Label(new Rect(box.x + pad, box.y + pad * 0.8f + line, w - 2 * pad, line), Target(), Mathf.RoundToInt(font * 0.8f), RadialView.Hex(t.Accent));

            float buttonH = outer * 0.11f, top = box.y + pad * 1.2f + 2 * line;
            var field = new Rect(box.x + pad, top, w - 2 * pad, box.yMax - pad - buttonH - pad * 0.6f - top);
            RadialView.Panel(field, RadialView.Hex(t.PanelRow, 0.6f), 10f);
            if (_area == null)
                _area = new GUIStyle(GUI.skin.label) { wordWrap = true, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip, padding = new RectOffset(12, 12, 10, 10) };
            _area.fontSize = Mathf.RoundToInt(font * 0.85f);
            _area.normal.textColor = _area.hover.textColor = _area.active.textColor = _area.focused.textColor = Color.white;
            GUI.SetNextControlName(Field);
            _note = GUI.TextArea(field, _note, ReportLog.MaxNote, _area);
            if (_focus && ev.type == EventType.Repaint)
            {
                GUI.FocusControl(Field);
                _focus = false;
            }

            float bw = w * 0.27f, by = box.yMax - pad - buttonH;
            var ok = new Rect(box.xMax - pad - bw, by, bw, buttonH);
            var no = new Rect(ok.x - pad * 0.5f - bw, by, bw, buttonH);
            RadialView.Label(new Rect(box.x + pad, by, no.x - box.x - pad, buttonH), Loc.T("Enter saves"), Mathf.RoundToInt(font * 0.7f), RadialView.Hex(t.TextDim));
            Button(no, Loc.T("Cancel"), font, no.Contains(ev.mousePosition));
            Button(ok, Loc.T("Save"), font, ok.Contains(ev.mousePosition));
            save |= GUI.Button(ok, GUIContent.none, GUIStyle.none);
            cancel |= GUI.Button(no, GUIContent.none, GUIStyle.none);
            if (save)
                Save(_note, menu, view);
            if (save || cancel)
            {
                Writing = false;
                GUIUtility.keyboardControl = 0;
            }
        }
    }
}
