using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using HostTools.Logic;
using I2.Loc;
using UnityEngine;

namespace HostTools
{
    /// <summary>
    /// Task 021: spectators can look around the board freely with the game's look-around key ("View Map", R or
    /// the same controller button), even when another player is on turn. Purely local.
    ///
    /// Camera: the game keeps controlling its camera unchanged (no commands are suppressed). The mod only sets the
    /// camera to its own view after the camera update and gives the game its own position back wherever it
    /// evaluates the camera (camera update, WithinDistance). So the game never waits for a
    /// camera that does not arrive.
    /// UI: the same as when looking around on your own turn (map view window, input help, score board off). Whatever the game
    /// wants to change on this UI meanwhile is remembered and applied when it ends.
    /// </summary>
    internal static class LookAroundView
    {
        private const float EnterAngle = 55f, EnterDist = 1.45f, Transition = 0.5f;

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<KeyboardShortcut> _extraKey;

        private static readonly LookAround State = new LookAround();
        private static readonly Blend EnterBlend = new Blend(Transition);
        private static readonly Blend ExitBlend = new Blend(Transition);

        private static bool _own;              // own calls bypass the patches
        private static GamePlayer _controller; // who controls the view
        private static BoardCamera _cam;

        // own view
        private static Vector3 _focus;
        private static float _targetHeight, _angleFrom, _distFrom, _dist, _distTarget;
        private static bool _exiting;
        private static Vector3 _exitFromPos;
        private static Quaternion _exitFromRot;

        // camera override
        private static bool _overriding;
        private static Vector3 _gamePos, _appliedPos;
        private static Quaternion _gameRot, _appliedRot;

        private static readonly AccessTools.FieldRef<BoardCamera, float> CurAngle = AccessTools.FieldRefAccess<BoardCamera, float>("m_currentCameraAngle");
        private static readonly AccessTools.FieldRef<BoardCamera, float> CurDist = AccessTools.FieldRefAccess<BoardCamera, float>("m_currentDistanceScale");
        private static readonly AccessTools.FieldRef<BoardCamera, Vector3> LastTarget = AccessTools.FieldRefAccess<BoardCamera, Vector3>("lastTargetposition");

        /// <summary>The own look-around view as a spectator is open.</summary>
        public static bool IsViewing => State.Active;

        public static void Bind(ConfigFile cfg)
        {
            const string s = "LookAround";
            _enabled = cfg.Bind(s, "Enabled", true,
                MenuText.Desc("Auf dem Brett auch dann frei umschauen, wenn ein anderer Spieler am Zug ist. Taste: die Belegung „View Map“ aus den Spiel-Einstellungen (R bzw. dieselbe Controller-Taste). Nur lokal, ändert nichts am Spiel.",
                    "Umschauen als Zuschauer (Freedom to roam)", "Look around while spectating (Freedom to roam)",
                    "Look around the board freely even when another player is on turn. Key: the game binding View Map (R or the same controller button). Local only, changes nothing in the game. Every player needs the mod for this.", "Umschauen", "Freedom to roam"));
            _extraKey = cfg.Bind(s, "Key", KeyboardShortcut.Empty,
                MenuText.Desc("Zusätzliche Tastatur-Taste fürs Umschauen als Zuschauer. Leer = nur die Spielbelegung „View Map“.",
                    "Zusätzliche Taste", "Extra key",
                    "Additional keyboard key for looking around while spectating. Empty = only the game binding View Map."));
        }

        /// <summary>From Plugin.Update.</summary>
        public static void Update()
        {
            GameBoardController board = GameManager.partyGameMode == PartyGameMode.BoardGame ? GameManager.Board : null;
            if (board == null || board.boardCamera == null)
            {
                if (State.Active || _overriding)
                    Clear();
                return;
            }
            if (_cam != null && _cam != board.boardCamera)
                Clear();

            bool onBoard = LookAround.IsAllowedBoardState(board.BoardState.ToString()) && GameManager.CurMap != null;
            BoardPlayer cur = board.CurPlayer;
            bool localTurn = cur != null && cur.GamePlayer != null && cur.GamePlayer.IsLocalPlayer && !cur.GamePlayer.IsAI;
            GamePlayer presser = Pressed();

            switch (State.Step(_enabled.Value, onBoard, localTurn, presser != null))
            {
                case LookAroundStep.Enter:
                    Enter(board.boardCamera, presser);
                    break;
                case LookAroundStep.Exit:
                    Exit();
                    break;
                default:
                    if (State.Active)
                        Move();
                    break;
            }

            if (_exiting && ExitBlend.Done(Time.time))
                StopOverride();
            else if (_overriding)
                ApplyView();
        }

        /// <summary>From Plugin.LateUpdate: cover the camera commands the game gave during the frame.</summary>
        public static void LateUpdate()
        {
            if (_overriding && _cam != null)
                ApplyView();
        }

        /// <summary>Which local human player pressed the look-around key (otherwise null).</summary>
        private static GamePlayer Pressed()
        {
            List<GamePlayer> players = GameManager.GetLocalNonAIPlayers();
            if (players == null || players.Count == 0)
                return null;
            foreach (GamePlayer p in players)
                if (p?.RewiredPlayer != null && p.RewiredPlayer.GetButtonDown(InputActions.ViewMap))
                    return p;
            if (_extraKey.Value.MainKey != KeyCode.None && _extraKey.Value.IsDown())
                return players[0];
            return null;
        }

        private static void Enter(BoardCamera cam, GamePlayer presser)
        {
            if (_overriding && _cam != cam)
                StopOverride();
            bool wasExiting = _exiting;
            _cam = cam;
            _controller = presser;
            _exiting = false;
            if (wasExiting && _overriding)
            {
                // switched on again while fading back: continue where the view is right now
                _angleFrom = Vector3.Angle(_appliedRot * Vector3.forward, Vector3.ProjectOnPlane(_appliedRot * Vector3.forward, Vector3.up));
                _distFrom = _dist;
            }
            else
            {
                _focus = LastTarget(cam);
                _angleFrom = CurAngle(cam);
                _distFrom = CurDist(cam);
            }
            _targetHeight = _focus.y;
            _dist = _distFrom;
            _distTarget = EnterDist;
            EnterBlend.Start(Time.time);
            Ui.Enter(presser);
            ApplyView();
            Plugin.Log.LogInfo("Look around: on");
        }

        private static void Exit()
        {
            Ui.Exit();
            _exiting = true;
            _exitFromPos = _appliedPos;
            _exitFromRot = _appliedRot;
            ExitBlend.Start(Time.time);
            _controller = null;
            Plugin.Log.LogInfo("Look around: off (" + State.LastExitReason + ")");
        }

        private static void Clear()
        {
            State.Reset();
            Ui.Forget();
            _overriding = false; // the camera no longer belongs to the board or is about to be destroyed
            _exiting = false;
            _controller = null;
            _cam = null;
        }

        /// <summary>Movement like the game's look-around (BoardPlayer, state ViewingMap).</summary>
        private static void Move()
        {
            if (GameManager.IsGamePaused || _controller?.RewiredPlayer == null)
                return;
            var input = _controller.RewiredPlayer;
            ViewPose(out Vector3 camPos, out Quaternion camRot);
            Vector3 forward = camRot * Vector3.forward;

            var dir = new Vector3(input.GetAxis(InputActions.Horizontal), 0f, input.GetAxis(InputActions.Vertical));
            dir = dir.normalized * Mathf.Clamp(dir.magnitude, -1f, 1f);
            Vector3 pos = _focus + dir * 12f * Time.deltaTime;
            if (Physics.BoxCast(camPos + Vector3.up * 100f + Vector3.forward * 5f, new Vector3(0.5f, 1f, 5f), Vector3.down,
                    out RaycastHit hit, Quaternion.identity, 200f, 3072))
                _targetHeight = hit.point.y;
            pos.y = Mathf.Lerp(pos.y, _targetHeight, 2f * Time.deltaTime);
            Rect ext = GameManager.CurMap.mapExtents;
            pos.x = Mathf.Clamp(pos.x, ext.xMin, ext.xMax);
            pos.z = Mathf.Clamp(pos.z, ext.yMin, ext.yMax);
            _focus = pos;

            if (!EnterBlend.Done(Time.time))
                return;
            float zoom = 0f;
            int mask = GameManager.GetTargetItemLayerMask();
            if (input.GetButton(InputActions.MapZoomIn) && !Physics.Raycast(camPos, forward, 8f, mask))
                zoom -= Time.deltaTime;
            if (input.GetButton(InputActions.MapZoomOut) && !Physics.Raycast(camPos, -forward, 8f, mask))
                zoom += Time.deltaTime;
            if (Physics.Raycast(camPos, forward, 6f, mask))
                zoom += 1.2f * Time.deltaTime;
            _distTarget = Mathf.Clamp(_distTarget + zoom, 0f, 2f);
            _dist = Mathf.Lerp(_dist, _distTarget, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        /// <summary>Camera pose of the own view (like BoardCamera.GetTargetOffset).</summary>
        private static void ViewPose(out Vector3 pos, out Quaternion rot)
        {
            float k = _cam.curve.Evaluate(EnterBlend.Progress(Time.time));
            float angle = Mathf.Lerp(_angleFrom, EnterAngle, k);
            float dist = EnterBlend.Done(Time.time) ? _dist : Mathf.Lerp(_distFrom, _distTarget, k);
            if (!EnterBlend.Done(Time.time))
                _dist = dist;
            Vector3 v = Quaternion.AngleAxis(angle, Vector3.right) * Vector3.back;
            rot = Quaternion.LookRotation(-v);
            pos = _focus + v * (_cam.cameraDistance * dist);
        }

        // --- override the camera without taking it away from the game ---

        private static void ApplyView()
        {
            Transform t = _cam.transform;
            SyncGamePose(t);
            Vector3 pos;
            Quaternion rot;
            if (_exiting)
            {
                float k = _cam.curve.Evaluate(ExitBlend.Progress(Time.time));
                pos = Vector3.Lerp(_exitFromPos, _gamePos, k);
                rot = Quaternion.Slerp(_exitFromRot, _gameRot, k);
            }
            else
                ViewPose(out pos, out rot);
            if (!_overriding)
            {
                _gamePos = t.position;
                _gameRot = t.rotation;
                _overriding = true;
            }
            t.SetPositionAndRotation(pos, rot);
            _appliedPos = t.position;
            _appliedRot = t.rotation;
        }

        /// <summary>If the game set the camera itself since the last override, that is its new position.</summary>
        private static void SyncGamePose(Transform t)
        {
            if (_overriding && (t.position != _appliedPos || t.rotation != _appliedRot))
            {
                _gamePos = t.position;
                _gameRot = t.rotation;
            }
        }

        private static void RestoreGamePose(Transform t)
        {
            SyncGamePose(t);
            t.SetPositionAndRotation(_gamePos, _gameRot);
        }

        private static void StopOverride()
        {
            if (_overriding && _cam != null)
                RestoreGamePose(_cam.transform);
            _overriding = false;
            _exiting = false;
            _cam = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.Start))]
        private static void BoardStart() => Clear();

        /// <summary>The game's camera update keeps calculating with its own position.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(BoardCamera), nameof(BoardCamera.Update))]
        private static void CamUpdateStart(BoardCamera __instance, out bool __state)
        {
            __state = _overriding && __instance == _cam;
            if (__state)
                RestoreGamePose(__instance.transform);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BoardCamera), nameof(BoardCamera.Update))]
        private static void CamUpdateEnd(BoardCamera __instance, bool __state)
        {
            if (!__state || !_overriding)
                return;
            _gamePos = __instance.transform.position;
            _gameRot = __instance.transform.rotation;
            ApplyView();
        }

        /// <summary>The game partly waits until its camera has arrived: check with its position, not with the view.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(BoardCamera), nameof(BoardCamera.WithinDistance))]
        private static void WithinStart(BoardCamera __instance, out bool __state)
        {
            __state = _overriding && __instance == _cam;
            if (__state)
                RestoreGamePose(__instance.transform);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BoardCamera), nameof(BoardCamera.WithinDistance))]
        private static void WithinEnd(BoardCamera __instance, bool __state)
        {
            if (!__state || !_overriding)
                return;
            _gamePos = __instance.transform.position;
            _gameRot = __instance.transform.rotation;
            ApplyView();
        }

        // --- UI like the game's look-around ---

        private static void Own(Action a)
        {
            _own = true;
            try { a(); }
            finally { _own = false; }
        }

        private static bool HoldUi => State.Active && !_own;

        internal static class Ui
        {
            private static bool _saved;
            private static bool _map, _trophy, _score, _controlsHidden;
            private static string _title;
            private static GamePlayer _inputPlayer;
            private static object _curHelp;
            private static Action<GameUIController> _helpReplay;

            public static void Enter(GamePlayer presser)
            {
                GameUIController ui = GameManager.UIController;
                if (ui == null)
                    return;
                try
                {
                    var tui = Traverse.Create(ui);
                    var mapView = tui.Field("map_view_ui").GetValue<UIMapView>();
                    var controls = tui.Field("board_controls").GetValue<UIBoardControls>();
                    var trophy = tui.Field("trophyCurrencyCountUI").GetValue<Component>();
                    var scores = Traverse.Create(tui.Field("score_board").GetValue()).Field("m_scoreGameObjects").GetValue<List<GameObject>>();
                    _map = mapView != null && mapView.gameObject.activeSelf;
                    _title = mapView != null ? Traverse.Create(Traverse.Create(mapView).Field("m_viewingMapText").GetValue()).Property("text").GetValue<string>() : null;
                    _trophy = trophy != null && trophy.gameObject.activeSelf;
                    _score = scores == null || scores.Count == 0 || scores[0] == null || scores[0].activeSelf;
                    var tc = Traverse.Create(controls);
                    _inputPlayer = tc.Field("player").GetValue<GamePlayer>();
                    _controlsHidden = tc.Field("hidden").GetValue<bool>();
                    _curHelp = tc.Field("curInputHelp").GetValue();
                    _helpReplay = null;
                    _saved = true;

                    Own(() =>
                    {
                        ui.HideTrophyCurrencyCount();
                        ui.HideScoreBoard();
                        ui.ShowMapViewUI();
                        ui.SetMapViewUITitle(presser.Name + " " + LocalizationManager.GetTranslation("Viewing Map"));
                        ui.SetInputPlayer(presser);
                        ui.ShowBoardControls();
                        ui.SetBoardInputHelpType(BoardInputType.MapView);
                    });
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Look around: UI not taken over: " + e);
                }
            }

            public static void Exit()
            {
                GameUIController ui = GameManager.UIController;
                if (!_saved || ui == null)
                {
                    _saved = false;
                    return;
                }
                _saved = false;
                try
                {
                    Own(() =>
                    {
                        if (_map) ui.ShowMapViewUI(); else ui.HideMapViewUI();
                        if (_title != null) ui.SetMapViewUITitle(_title);
                        if (_trophy) ui.ShowTrophyCurrencyCount(); else ui.HideTrophyCurrencyCount();
                        if (_score) ui.ShowScoreBoard(); else ui.HideScoreBoard();
                        var tc = Traverse.Create(Traverse.Create(ui).Field("board_controls").GetValue());
                        if (_inputPlayer != null)
                            ui.SetInputPlayer(_inputPlayer);
                        if (_helpReplay != null)
                            _helpReplay(ui);
                        else
                        {
                            tc.Field("curInputHelp").SetValue(_curHelp);
                            if (_inputPlayer != null && _inputPlayer.IsLocalPlayer && !_inputPlayer.IsAI)
                                tc.Method("UpdateInputHelp").GetValue();
                        }
                        if (_controlsHidden) ui.HideBoardControls(); else ui.ShowBoardControls();
                    });
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("Look around: UI not reset: " + e);
                }
                _inputPlayer = null;
                _curHelp = null;
                _helpReplay = null;
            }

            public static void Forget()
            {
                _saved = false;
                _inputPlayer = null;
                _curHelp = null;
                _helpReplay = null;
            }

            // What the game wants to change on the UI while looking around: remember it, apply it when it ends.
            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.ShowScoreBoard))]
            private static bool ShowScore() => Keep(() => _score = true);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.HideScoreBoard))]
            private static bool HideScore() => Keep(() => _score = false);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.ShowTrophyCurrencyCount))]
            private static bool ShowTrophy() => Keep(() => _trophy = true);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.HideTrophyCurrencyCount))]
            private static bool HideTrophy() => Keep(() => _trophy = false);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.ShowMapViewUI))]
            private static bool ShowMap() => Keep(() => _map = true);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.HideMapViewUI))]
            private static bool HideMap() => Keep(() => _map = false);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.SetMapViewUITitle))]
            private static bool Title(string text) => Keep(() => _title = text);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.ShowBoardControls))]
            private static bool ShowControls() => Keep(() => _controlsHidden = false);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.HideBoardControls))]
            private static bool HideControls() => Keep(() => _controlsHidden = true);

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.SetInputPlayer))]
            private static bool InputPlayer(GamePlayer player) => Keep(() =>
            {
                if (player == null)
                    return;
                _inputPlayer = player;
                _controlsHidden = !player.IsLocalPlayer || player.IsAI; // like UIBoardControls.SetPlayer
            });

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.SetBoardInputHelpType))]
            private static bool HelpType(BoardInputType input_type) => Keep(() => _helpReplay = ui => ui.SetBoardInputHelpType(input_type));

            [HarmonyPrefix, HarmonyPatch(typeof(GameUIController), nameof(GameUIController.SetBoardInputHelp))]
            private static bool Help(InputHelp inputHelp) => Keep(() => _helpReplay = ui => ui.SetBoardInputHelp(inputHelp));

            private static bool Keep(Action remember)
            {
                if (!HoldUi || !_saved)
                    return true;
                remember();
                return false;
            }
        }
    }
}
