using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using AttackButton = Webbox.Training.TrainingFighter.AttackButton;
using UnityEngine.UIElements;

namespace Webbox.Training
{
    public sealed class TrainingArena : MonoBehaviour
    {
        private enum ScreenMode { MainMenu, MapSelect, FighterSelect, Training, LanBrowser, LanLobby }
        private enum MenuAction { None, Choose, Back, Confirm }
        private enum MatchMenu { Closed, Options, Settings }
        private enum PlayMode { Training, LocalMultiplayer, Lan }

        internal enum RoundPhase { Ready, Fighting, Knockout, Finished }

        [Serializable]
        internal struct RoundScore
        {
            public int number, p1Wins, p2Wins, winner, revision;
            public RoundPhase phase;
        }

        [Serializable]
        private struct TrainingMap
        {
            [SerializeField] private string displayName;
            [SerializeField] private Sprite backdrop;

            public Sprite Backdrop => backdrop;
            public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? backdrop.name : displayName;
        }

        private const float Width = 960f;
        private const float Height = 540f;
        private const float MapMargin = 126f;
        private const float MapPreviewInset = 9f;
        private const float MapCaptionHeight = 49f;
        private const int WinsRequired = 2;
        private const float KnockoutHoldSeconds = 1.55f;
        private const double WaistHoldChordSeconds = .06;
        private const double RisingUppercutChordSeconds = .06;
        private static readonly Rect TrainingButton = new Rect(48, 246, 300, 60);
        private static readonly Rect LocalMultiplayerButton = new Rect(48, 318, 300, 60);
        private static readonly Rect LanButton = new Rect(48, 390, 300, 60);
        private static readonly Rect MapBackButton = new Rect(MapMargin, 429, 128, 42);
        private static readonly Rect MapContinueButton = new Rect(Width - MapMargin - 176, 429, 176, 42);
        private static readonly Rect MatchFirstButton = new Rect(326, 226, 308, 46);
        private static readonly Rect MatchSecondButton = new Rect(326, 282, 308, 46);
        private static readonly Rect FullSprite = new Rect(0, 0, 1, 1);
        private static readonly Color MapPreviewTint = new Color(0.86f, 0.86f, 0.86f).linear;
        private static readonly Color PortraitTint = new Color(.75f, .75f, .75f).linear;
        private static readonly Rect FighterHead = new Rect(0.34f, 0.48f, 0.43f, 0.49f);
        private static readonly Rect TargetHead = new Rect(0.32f, 0.68f, 0.36f, 0.30f);
        private static readonly Color Paper = new Color32(253, 235, 203, 255);
        private static readonly Color Muted = new Color32(173, 153, 161, 255);
        private static readonly Color Ink = new Color32(7, 4, 13, 247);
        private static readonly Color Line = new Color32(47, 24, 44, 255);
        private static readonly Color Brass = new Color32(118, 48, 36, 255);
        private static readonly Color Mint = new Color32(114, 240, 198, 255);
        private static readonly Color Amber = new Color32(255, 191, 108, 255);
        private static readonly Color Coral = new Color32(255, 115, 100, 255);
        private static readonly Color MenuBackground = new Color32(10, 8, 15, 255);
        private static readonly Color MenuButtonBackground = ((Color)new Color32(26, 30, 48, 255)).linear;
        private static readonly Color MenuButtonHover = ((Color)new Color32(70, 38, 47, 255)).linear;
        private static readonly Color MenuButtonBorder = ((Color)new Color32(211, 153, 88, 255)).linear;
        private static readonly Color MapSelectedBorder = ((Color)new Color32(125, 167, 197, 255)).linear;
        private static readonly Color MenuLockedBorder = ((Color)new Color32(64, 55, 76, 255)).linear;
        private static readonly Color MenuKeyBackground = ((Color)new Color32(14, 17, 30, 255)).linear;

        [SerializeField] private Camera stageCamera;
        [SerializeField] private TrainingFighter fighter;
        [SerializeField] private TrainingFighter secondFighter;
        [SerializeField] private TrainingTarget target;
        [SerializeField] private Transform leftBoundary;
        [SerializeField] private Transform rightBoundary;
        [SerializeField] private FighterSpritePack[] selectableFighters;
        [SerializeField] private UIDocument fighterSelectDocument;
        [SerializeField] private VisualTreeAsset fighterTileTemplate;
        [SerializeField] private SpriteRenderer menuBackdrop;
        [SerializeField] private SpriteRenderer stageBackdrop;
        [SerializeField] private TrainingMap[] selectableMaps;
        [SerializeField] private Font uiFont;
        [SerializeField] private string lanServerUrl = "https://localhost:8443";

        private FighterSelectView fighterSelectView;
        private LanRoomClient lan;
        private LanLobbyView lanView;
        private LanRoom displayedLanSelectionRoom;
        private int lanFighterIndex;
        private bool originalRunInBackground;
        private int networkRound;
        private int networkTick;
        private int displayedTick;
        private RoundScore score;
        private int roundRevision;
        private float roundTime;
        private FighterSpritePack[] roster;
        private TrainingMap[] maps;
        private int selectedFighter;
        private int selectedSecondFighter;
        private int selectedMap;
        private PlayMode mode;
        private ScreenMode screen;
        private MatchMenu matchMenu;
        private int matchMenuSelection;
        private (MenuAction Action, int Index) mousePress;
        private bool showBoxes;
        private bool showControls;
        private GUIStyle label;
        private Rect viewport;
        private BufferedPunch primaryPunch;
        private BufferedPunch secondPunch;
        private BufferedPunch primaryUppercut;
        private BufferedPunch secondUppercut;

        private struct BufferedPunch
        {
            public AttackButton button;
            public double expires;
        }

        private string CurrentMapName => maps.Length > 0 ? maps[selectedMap].DisplayName : "夜市屋顶";
        private bool IsMultiplayer => mode != PlayMode.Training;
        private bool IsLan => mode == PlayMode.Lan;

        private void Start()
        {
            originalRunInBackground = Application.runInBackground;
            roster = selectableFighters == null ? Array.Empty<FighterSpritePack>()
                : Array.FindAll(selectableFighters, pack => pack != null);
            maps = selectableMaps == null || stageBackdrop == null ? Array.Empty<TrainingMap>()
                : Array.FindAll(selectableMaps, map => map.Backdrop != null);
            selectedFighter = Array.IndexOf(roster, fighter.SpritePack);
            if (selectedFighter < 0 || roster[selectedFighter].IdlePose == null)
                selectedFighter = Array.FindIndex(roster, pack => pack.IdlePose != null);
            selectedSecondFighter = selectedFighter;
            if (menuBackdrop != null && menuBackdrop.sprite != null)
            {
                Vector2 size = menuBackdrop.sprite.bounds.size;
                float viewHeight = 2f * stageCamera.orthographicSize;
                float scale = Mathf.Max(viewHeight * Width / Height / size.x, viewHeight / size.y);
                menuBackdrop.transform.localScale = new Vector3(scale, scale, 1f);
            }
            if (fighterSelectDocument != null)
            {
                VisualElement root = fighterSelectDocument.rootVisualElement;
                root.Q("fighter-select").style.display = DisplayStyle.None;
                if (selectedFighter >= 0 && fighterSelectDocument.visualTreeAsset != null && fighterTileTemplate != null)
                {
                    fighterSelectView = new FighterSelectView(root, fighterTileTemplate, roster, target.PreviewSprite,
                        index => SelectFighter(index, false), () => ApplyMenuAction(MenuAction.Back, 0),
                        () => ApplyMenuAction(MenuAction.Confirm, 0));
                    if (secondFighter != null)
                    {
                        lan = new LanRoomClient(this, lanServerUrl);
                        lanView = new LanLobbyView(root, lan, roster, () =>
                        {
                            if (!lan.CommandPending)
                            {
                                mode = PlayMode.Training;
                                SetScreen(ScreenMode.MainMenu);
                            }
                        }, ChooseLanMap, ChooseLanFighter);
                    }
                }
            }
            SetScreen(ScreenMode.MainMenu);
            UpdateViewport();
        }

        private void Update()
        {
            UpdateViewport();
            UpdateLan();
            Keyboard keyboard = Keyboard.current;
            if (screen is ScreenMode.LanBrowser or ScreenMode.LanLobby)
                return;
            if (screen != ScreenMode.Training)
            {
                UpdateMenu(keyboard);
                return;
            }

            bool escapePressed = keyboard?.escapeKey.wasPressedThisFrame == true;
            bool toggleControls = keyboard?.pKey.wasPressedThisFrame == true || (showControls && escapePressed);
            if (toggleControls)
            {
                showControls = !showControls;
                ClearPunchBuffers();
                mousePress = default;
            }

            if (showControls || toggleControls)
            {
                if (IsLan)
                    StepLan(default, Time.deltaTime);
                return;
            }

            if (escapePressed)
            {
                SetMatchMenu(matchMenu switch
                {
                    MatchMenu.Closed => MatchMenu.Options,
                    MatchMenu.Settings => MatchMenu.Options,
                    _ => MatchMenu.Closed
                });
                if (IsLan)
                    StepLan(default, Time.deltaTime);
                return;
            }

            if (matchMenu != MatchMenu.Closed)
            {
                UpdateMatchMenu(keyboard);
                if (IsLan && screen == ScreenMode.Training)
                    StepLan(default, Time.deltaTime);
                return;
            }

            if (keyboard != null)
            {
                if (keyboard.hKey.wasPressedThisFrame)
                    showBoxes = !showBoxes;
                if (keyboard.rKey.wasPressedThisFrame && (!IsLan || lan.IsHost))
                {
                    ResetTraining();
                    return;
                }
            }

            double now = Time.unscaledTimeAsDouble;
            LanInput input = ReadInput(keyboard, IsLan && !lan.IsHost ? secondFighter : fighter, now);
            if (IsLan)
                StepLan(input, Time.deltaTime);
            else if (keyboard != null)
                StepTraining(keyboard, input, Time.deltaTime, now);
        }

        private void LateUpdate()
        {
            bool showBlur = screen == ScreenMode.Training && (IsLan || (!showControls && matchMenu == MatchMenu.Closed));
            float deltaTime = Time.unscaledDeltaTime;
            fighter.UpdateMotionBlur(showBlur, deltaTime);
            if (secondFighter != null && secondFighter.isActiveAndEnabled)
                secondFighter.UpdateMotionBlur(showBlur, deltaTime);
            if (target.isActiveAndEnabled)
                target.UpdateMotionBlur(showBlur, deltaTime);
        }

        private void UpdateLan()
        {
            if (lan == null || !IsLan)
                return;

            LanRoom room = lan.Room;
            if (room == null)
            {
                if (screen is ScreenMode.LanLobby or ScreenMode.Training or ScreenMode.MapSelect or ScreenMode.FighterSelect)
                    SetScreen(ScreenMode.LanBrowser);
            }
            else if (room.playing)
            {
                if (screen != ScreenMode.Training || networkRound != room.round)
                {
                    int first = LanFighterSelection.FindInRoster(room.hostFighter, roster);
                    int second = LanFighterSelection.FindInRoster(room.guestFighter, roster);
                    if (room.mapIndex < 0 || room.mapIndex >= maps.Length ||
                        room.mapName != maps[room.mapIndex].DisplayName)
                        lan.LeaveIncompatibleRoom("地图与房主不匹配，请使用同一版本的游戏。");
                    else if (first < 0 || second < 0)
                        lan.LeaveIncompatibleRoom("角色与房主不匹配，请使用同一版本的游戏。");
                    else
                    {
                        selectedMap = room.mapIndex;
                        networkRound = room.round;
                        lan.BeginRound();
                        networkTick = displayedTick = 0;
                        StartTraining(first, second);
                    }
                }
            }
            else if (screen == ScreenMode.FighterSelect)
            {
                if (room != displayedLanSelectionRoom)
                    RefreshFighterSelection(-1);
            }
            else if (screen != ScreenMode.MapSelect && screen != ScreenMode.LanLobby)
                SetScreen(ScreenMode.LanLobby);

            lan.Tick(screen == ScreenMode.LanBrowser);
            if (screen is ScreenMode.LanBrowser or ScreenMode.LanLobby)
                lanView.Refresh();
        }

        private void ChooseLanMap()
        {
            if (!lan.IsHost || lan.Room == null || lan.CommandPending || maps.Length == 0)
                return;
            if (lan.Room.mapIndex >= 0 && lan.Room.mapIndex < maps.Length)
                selectedMap = lan.Room.mapIndex;
            SetScreen(ScreenMode.MapSelect);
        }

        private void ChooseLanFighter()
        {
            LanRoom room = lan.Room;
            if (room == null || room.playing || lan.CommandPending)
                return;

            LanFighterSelection choice = lan.IsHost ? room.hostFighter : room.guestFighter;
            lanFighterIndex = LanFighterSelection.FindInRoster(choice, roster);
            if (lanFighterIndex < 0)
                lanFighterIndex = selectedFighter;
            SetScreen(ScreenMode.FighterSelect);
        }

        private LanInput ReadInput(Keyboard keyboard, TrainingFighter player, double now)
        {
            if (keyboard == null)
            {
                ClearPunchBuffers();
                return default;
            }

            var input = new LanInput
            {
                direction = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                jump = keyboard.wKey.wasPressedThisFrame,
                crouch = keyboard.sKey.isPressed, guard = keyboard.spaceKey.isPressed,
                punchPairHeld = keyboard.jKey.isPressed && keyboard.lKey.isPressed
            };
            input.attack = (int)ReadAttack(player, input, keyboard.jKey, keyboard.lKey, keyboard.kKey, keyboard.iKey,
                ref primaryPunch, now);
            ReadRisingUppercut(player, ref input, keyboard.sKey, keyboard.lKey, keyboard.iKey, ref primaryUppercut, now);
            return input;
        }

        private static void ReadRisingUppercut(TrainingFighter player, ref LanInput input,
            KeyControl crouch, KeyControl rightPunch, KeyControl highKick, ref BufferedPunch buffer, double now)
        {
            if (player.SpritePack?.HasRisingUppercut != true)
                return;

            bool completingChord = crouch.wasPressedThisFrame || rightPunch.wasPressedThisFrame || highKick.wasPressedThisFrame;
            if (completingChord && crouch.isPressed && rightPunch.isPressed && highKick.isPressed)
            {
                input.jump = false;
                input.attack = (int)AttackButton.RisingUppercut;
                buffer = default;
                return;
            }

            if (input.attack is not (0 or (int)AttackButton.HP or (int)AttackButton.HK))
            {
                buffer = default;
                return;
            }

            // Leave time for the remaining keys before acting on a punch or kick.
            if (buffer.button == AttackButton.None && input.attack != 0)
                buffer = new BufferedPunch { button = (AttackButton)input.attack, expires = now + RisingUppercutChordSeconds };

            if (now < buffer.expires)
            {
                input.attack = 0;
                return;
            }

            input.attack = (int)buffer.button;
            buffer = default;
        }

        private AttackButton ReadAttack(TrainingFighter player, LanInput input, KeyControl leftPunch, KeyControl rightPunch,
            KeyControl lowKick, KeyControl highKick, ref BufferedPunch buffer, double now)
        {
            bool leftPressed = leftPunch.wasPressedThisFrame;
            bool rightPressed = rightPunch.wasPressedThisFrame;
            AttackButton punch = leftPressed ? AttackButton.LP : rightPressed ? AttackButton.HP : AttackButton.None;
            AttackButton kick = lowKick.wasPressedThisFrame ? AttackButton.LK
                : highKick.wasPressedThisFrame ? AttackButton.HK : AttackButton.None;
            AttackButton ordinary = punch != AttackButton.None ? punch : kick;
            BufferedPunch pending = buffer;
            buffer = default;

            bool canUseChord = (!IsMultiplayer || score.phase == RoundPhase.Fighting) && player.CanStartWaistHold &&
                input.direction == player.Facing && !input.crouch && !input.guard && !input.jump;
            if (!canUseChord)
                return pending.button != AttackButton.None ? pending.button : ordinary;

            bool bothHeld = input.punchPairHeld;
            bool secondPressed = pending.button == AttackButton.LP ? rightPressed : leftPressed;
            if (bothHeld && ((leftPressed && rightPressed) ||
                (pending.button != AttackButton.None && secondPressed && now <= pending.expires)))
                return AttackButton.WaistHold;

            if (pending.button != AttackButton.None)
            {
                bool pendingHeld = pending.button == AttackButton.LP ? leftPunch.isPressed : rightPunch.isPressed;
                if (!pendingHeld || now >= pending.expires || ordinary != AttackButton.None)
                    return pending.button;

                buffer = pending;
                return AttackButton.None;
            }

            if (punch == AttackButton.None || bothHeld)
                return ordinary;

            buffer = new BufferedPunch { button = punch, expires = now + WaistHoldChordSeconds };
            return AttackButton.None;
        }

        private void ClearPunchBuffers()
        {
            primaryPunch = secondPunch = default;
            primaryUppercut = secondUppercut = default;
        }

        private void StepTraining(Keyboard keyboard, LanInput input, float deltaTime, double now)
        {
            if (IsMultiplayer)
            {
                int direction = (keyboard.rightArrowKey.isPressed ? 1 : 0) -
                    (keyboard.leftArrowKey.isPressed ? 1 : 0);
                var secondInput = new LanInput
                {
                    direction = direction,
                    jump = keyboard.upArrowKey.wasPressedThisFrame, crouch = keyboard.downArrowKey.isPressed,
                    guard = keyboard.rightShiftKey.isPressed,
                    punchPairHeld = keyboard.digit7Key.isPressed && keyboard.digit8Key.isPressed
                };
                secondInput.attack = (int)ReadAttack(secondFighter, secondInput, keyboard.digit7Key, keyboard.digit8Key,
                    keyboard.digit9Key, keyboard.digit0Key, ref secondPunch, now);
                ReadRisingUppercut(secondFighter, ref secondInput, keyboard.downArrowKey, keyboard.digit8Key,
                    keyboard.digit0Key, ref secondUppercut, now);
                StepVersus(input, secondInput, deltaTime);
                return;
            }

            if (fighter.CurrentStance == TrainingFighter.Stance.Rise)
            {
                fighter.StepRise(deltaTime);
                return;
            }
            if (keyboard.gKey.wasPressedThisFrame)
                target.CycleGuard();
            if (keyboard.tKey.wasPressedThisFrame && fighter.Health > 0)
                target.StartProbe(fighter);
            StepFighter(fighter, input, deltaTime, target);
            if (!fighter.HitPaused)
                target.Step(deltaTime, fighter, leftBoundary.position.x, rightBoundary.position.x);
        }

        private void StepVersus(LanInput p1, LanInput p2, float deltaTime)
        {
            switch (score.phase)
            {
                case RoundPhase.Ready:
                    fighter.StepRise(deltaTime);
                    secondFighter.StepRise(deltaTime);
                    roundTime += deltaTime;
                    if (roundTime >= TrainingFighter.RiseSeconds)
                        score.phase = RoundPhase.Fighting;
                    break;
                case RoundPhase.Fighting:
                    if (fighter.Health > 0 && secondFighter.Health > 0)
                        StepFighter(secondFighter, p2, deltaTime, fighter);
                    if (fighter.Health > 0 && secondFighter.Health > 0)
                        StepFighter(fighter, p1, deltaTime, secondFighter);
                    if (fighter.Health > 0 && secondFighter.Health > 0)
                        break;
                    score.winner = fighter.Health == secondFighter.Health ? 0 : fighter.Health > 0 ? 1 : 2;
                    if (score.winner == 1)
                        score.p1Wins++;
                    else if (score.winner == 2)
                        score.p2Wins++;
                    score.phase = RoundPhase.Knockout;
                    roundTime = 0f;
                    break;
                case RoundPhase.Knockout:
                    float left = leftBoundary.position.x;
                    float right = rightBoundary.position.x;
                    fighter.StepAfterRound(deltaTime, left, right);
                    secondFighter.StepAfterRound(deltaTime, left, right);
                    roundTime += deltaTime;
                    if (roundTime < KnockoutHoldSeconds)
                        break;
                    if (score.p1Wins == WinsRequired || score.p2Wins == WinsRequired)
                        score.phase = RoundPhase.Finished;
                    else
                    {
                        score.number++;
                        BeginVersusRound(fighter.Health == 0, secondFighter.Health == 0);
                    }
                    break;
            }
        }

        private void BeginVersusRound(bool riseP1, bool riseP2)
        {
            ClearPunchBuffers();
            fighter.ResetFighter();
            secondFighter.ResetFighter();
            if (riseP1)
                fighter.BeginRise();
            if (riseP2)
                secondFighter.BeginRise();
            score.phase = RoundPhase.Ready;
            score.winner = 0;
            score.revision = ++roundRevision;
            roundTime = 0f;
        }

        private void StepFighter(TrainingFighter player, LanInput input, float deltaTime, ITrainingHitTarget opponent)
        {
            Vector2 previousFeet = player.transform.position;
            float left = leftBoundary.position.x;
            float right = rightBoundary.position.x;
            var attack = input.attack >= (int)TrainingFighter.AttackButton.LP &&
                input.attack <= (int)TrainingFighter.AttackButton.RisingUppercut
                ? (TrainingFighter.AttackButton)input.attack : TrainingFighter.AttackButton.None;
            player.Step(deltaTime, Mathf.Clamp(input.direction, -1, 1), attack,
                input.jump, input.crouch, input.guard, left, right, opponent,
                input.punchPairHeld);
            if (opponent is TrainingFighter other && other.HasBodyCollision)
                player.ResolveBodyCollision(previousFeet, other.BodyBox, left, right);
            else if (opponent is TrainingTarget dummy && !dummy.IsHeld)
                player.ResolveBodyCollision(previousFeet, dummy.BodyBox, left, right);
        }

        private void StepLan(LanInput input, float deltaTime)
        {
            if (lan.IsHost)
            {
                LanInput guest = lan.ReadGuest();
                StepVersus(input, guest.roundRevision == score.revision ? guest : guest.HeldOnly(), deltaTime);

                var frame = lan.HostFrame ?? new LanMatchFrame();
                frame.tick = ++networkTick;
                frame.p1 = fighter.CapturePose();
                frame.p2 = secondFighter.CapturePose();
                frame.score = score;
                lan.HostFrame = frame;
            }
            else
            {
                LanMatchFrame frame = lan.RemoteFrame;
                if (frame != null && frame.tick > displayedTick)
                {
                    displayedTick = frame.tick;
                    if (score.revision != frame.score.revision)
                    {
                        ClearPunchBuffers();
                        fighter.ClearMotionBlur();
                        secondFighter.ClearMotionBlur();
                        input = input.HeldOnly();
                    }
                    score = frame.score;
                    fighter.ApplyPose(frame.p1);
                    secondFighter.ApplyPose(frame.p2);
                }
                if (score.phase != RoundPhase.Fighting)
                    input = input.HeldOnly();
                input.roundRevision = score.revision;
                lan.SampleGuest(input);
            }
        }

        private void UpdateMenu(Keyboard keyboard)
        {
            if (keyboard != null)
            {
                if (screen == ScreenMode.MainMenu)
                {
                    int move = (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame ? 1 : 0) -
                        (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame ? 1 : 0);
                    int modes = lanView != null ? 3 : secondFighter != null ? 2 : 1;
                    mode = (PlayMode)(((int)mode + move + modes) % modes);
                }
                else
                {
                    if (keyboard.escapeKey.wasPressedThisFrame)
                    {
                        ApplyMenuAction(MenuAction.Back, 0);
                        return;
                    }

                    int next = keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame ? 1 : 0;
                    int previous = keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame ? 1 : 0;
                    if (screen == ScreenMode.MapSelect)
                        selectedMap = (selectedMap + next - previous + maps.Length) % maps.Length;
                    else if (mode == PlayMode.LocalMultiplayer)
                    {
                        MoveFighterSelection(DirectionPressed(keyboard.aKey, keyboard.dKey),
                            DirectionPressed(keyboard.wKey, keyboard.sKey), false);
                        MoveFighterSelection(DirectionPressed(keyboard.leftArrowKey, keyboard.rightArrowKey),
                            DirectionPressed(keyboard.upArrowKey, keyboard.downArrowKey), true);
                    }
                    else
                    {
                        int vertical = (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame ? 1 : 0) -
                            (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame ? 1 : 0);
                        MoveFighterSelection(next - previous, vertical, false);
                    }
                }

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    ApplyMenuAction(MenuAction.Confirm, (int)mode);
                    return;
                }
            }

            if (screen != ScreenMode.FighterSelect)
                UpdateMenuMouse();
        }

        private void SetMatchMenu(MatchMenu next)
        {
            ClearPunchBuffers();
            matchMenu = next;
            matchMenuSelection = 0;
            mousePress = default;
        }

        private void UpdateMatchMenu(Keyboard keyboard)
        {
            if (keyboard != null)
            {
                if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame ||
                    keyboard.wKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
                    matchMenuSelection = 1 - matchMenuSelection;

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    ApplyMatchMenuAction(matchMenuSelection);
                    return;
                }
            }

            UpdateMenuMouse();
        }

        private void ApplyMatchMenuAction(int index)
        {
            if (matchMenu == MatchMenu.Settings)
            {
                if (index == 0)
                    showBoxes = !showBoxes;
                else
                    SetMatchMenu(MatchMenu.Options);
            }
            else if (index == 0)
                SetMatchMenu(MatchMenu.Settings);
            else if (!IsLan)
                SetScreen(ScreenMode.MainMenu);
            else if (!lan.CommandPending)
                lan.ReturnToLobby();
        }

        private void UpdateMenuMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            if (mouse.leftButton.wasPressedThisFrame)
                mousePress = GetMenuAction(mouse);

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                var release = GetMenuAction(mouse);
                if (mousePress == release)
                    ApplyMenuAction(release.Action, release.Index);
                mousePress = default;
            }
        }

        private static int DirectionPressed(KeyControl negative, KeyControl positive) =>
            (positive.wasPressedThisFrame ? 1 : 0) - (negative.wasPressedThisFrame ? 1 : 0);

        private void MoveFighterSelection(int horizontal, int vertical, bool secondPlayer)
        {
            if (horizontal == 0 && vertical == 0)
                return;

            int index = IsLan ? lanFighterIndex : secondPlayer ? selectedSecondFighter : selectedFighter;
            if (horizontal == 0)
            {
                int next = FindFighterInOtherRow(index, vertical);
                if (next != index)
                    SelectFighter(next, secondPlayer);
                return;
            }

            do
            {
                index = (index + horizontal + roster.Length) % roster.Length;
            } while (roster[index].IdlePose == null);
            SelectFighter(index, secondPlayer);
        }

        private int FindFighterInOtherRow(int index, int direction)
        {
            int columns = fighterSelectView.Columns;
            int startRow = index / columns;
            int column = index % columns;
            int rows = (roster.Length + columns - 1) / columns;
            for (int offset = 1; offset < rows; offset++)
            {
                int row = (startRow + direction * offset + rows) % rows;
                int first = row * columns;
                int end = Mathf.Min(first + columns, roster.Length);
                int nearest = -1;
                int distance = columns;
                for (int candidate = first; candidate < end; candidate++)
                {
                    int gap = Mathf.Abs(candidate - first - column);
                    if (gap < distance && roster[candidate].IdlePose != null)
                    {
                        nearest = candidate;
                        distance = gap;
                    }
                }
                if (nearest >= 0)
                    return nearest;
            }
            return index;
        }

        private void SelectFighter(int index, bool secondPlayer)
        {
            if (IsLan)
                lanFighterIndex = index;
            else if (secondPlayer)
                selectedSecondFighter = index;
            else
                selectedFighter = index;
            RefreshFighterSelection(index);
        }

        private void RefreshFighterSelection(int scrollTo)
        {
            if (IsLan)
            {
                LanRoom room = lan.Room;
                if (room == null)
                    return;
                displayedLanSelectionRoom = room;
                int first = lan.IsHost ? lanFighterIndex : LanFighterSelection.FindInRoster(room.hostFighter, roster);
                int second = !lan.IsHost ? lanFighterIndex : LanFighterSelection.FindInRoster(room.guestFighter, roster);
                fighterSelectView.ShowLanSelection(room.mapIndex >= 0 ? room.mapName : "尚未选图",
                    first, second, lan.IsHost, scrollTo);
            }
            else
                fighterSelectView.ShowSelection(CurrentMapName, selectedFighter,
                    IsMultiplayer ? selectedSecondFighter : -1, scrollTo);
        }

        private (MenuAction Action, int Index) GetMenuAction(Mouse mouse)
        {
            if (mouse == null || viewport.width <= 0f)
                return default;

            Vector2 pointer = mouse.position.ReadValue();
            float scale = viewport.width / Width;
            Vector2 position = new Vector2(pointer.x - viewport.x, Screen.height - pointer.y - viewport.y) / scale;
            if (screen == ScreenMode.Training)
            {
                if (MatchFirstButton.Contains(position))
                    return (MenuAction.Confirm, 0);
                if (MatchSecondButton.Contains(position))
                    return (MenuAction.Confirm, 1);
                return default;
            }

            if (screen == ScreenMode.MainMenu)
            {
                if (TrainingButton.Contains(position))
                    return (MenuAction.Confirm, (int)PlayMode.Training);
                if (secondFighter != null && LocalMultiplayerButton.Contains(position))
                    return (MenuAction.Confirm, (int)PlayMode.LocalMultiplayer);
                if (lanView != null && LanButton.Contains(position))
                    return (MenuAction.Confirm, (int)PlayMode.Lan);
                return default;
            }

            if (MapBackButton.Contains(position))
                return (MenuAction.Back, 0);
            if (MapContinueButton.Contains(position))
                return (MenuAction.Confirm, 0);
            for (int i = 0; i < maps.Length; i++)
            {
                if (MapCard(i).Contains(position))
                    return (MenuAction.Choose, i);
            }
            return default;
        }

        private void ApplyMenuAction(MenuAction action, int index)
        {
            if (screen == ScreenMode.Training)
            {
                if (action == MenuAction.Confirm)
                    ApplyMatchMenuAction(index);
                return;
            }

            switch (action)
            {
                case MenuAction.Choose:
                    selectedMap = index;
                    break;
                case MenuAction.Back:
                    if (IsLan && screen is (ScreenMode.MapSelect or ScreenMode.FighterSelect))
                        SetScreen(ScreenMode.LanLobby);
                    else
                        SetScreen(screen == ScreenMode.FighterSelect && maps.Length > 0
                            ? ScreenMode.MapSelect : ScreenMode.MainMenu);
                    break;
                case MenuAction.Confirm:
                    if (screen == ScreenMode.MainMenu)
                    {
                        mode = (PlayMode)index;
                        if (IsLan)
                        {
                            lan.Refresh();
                            SetScreen(ScreenMode.LanBrowser);
                            break;
                        }
                    }
                    if (IsLan && screen == ScreenMode.MapSelect)
                    {
                        lan.SetMap(selectedMap, CurrentMapName);
                        SetScreen(ScreenMode.LanLobby);
                        break;
                    }
                    if (IsLan && screen == ScreenMode.FighterSelect)
                    {
                        if (lan.Room?.playing == false && !lan.CommandPending)
                        {
                            lan.SetFighter(lanFighterIndex, roster[lanFighterIndex].name);
                            SetScreen(ScreenMode.LanLobby);
                        }
                        break;
                    }
                    if (screen == ScreenMode.MainMenu && maps.Length > 0)
                        SetScreen(ScreenMode.MapSelect);
                    else if (screen != ScreenMode.FighterSelect && fighterSelectView != null)
                        SetScreen(ScreenMode.FighterSelect);
                    else
                        StartTraining(selectedFighter, IsMultiplayer ? selectedSecondFighter : -1);
                    break;
            }
        }

        private void StartTraining(int first, int second)
        {
            if (maps.Length > 0)
                stageBackdrop.sprite = maps[selectedMap].Backdrop;
            if (first >= 0)
                fighter.SelectSpritePack(roster[first]);
            SetScreen(ScreenMode.Training);
            if (second >= 0)
                secondFighter.SelectSpritePack(roster[second]);
            ResetTraining();
        }

        private void SetScreen(ScreenMode next)
        {
            screen = next;
            showControls = false;
            Application.runInBackground = originalRunInBackground || (IsLan && next != ScreenMode.MainMenu);
            SetMatchMenu(MatchMenu.Closed);
            target.gameObject.SetActive(next == ScreenMode.Training && !IsMultiplayer);
            if (secondFighter != null)
                secondFighter.gameObject.SetActive(next == ScreenMode.Training && IsMultiplayer);
            bool lanMenu = next is ScreenMode.LanBrowser or ScreenMode.LanLobby;
            if (fighterSelectDocument != null)
                fighterSelectDocument.rootVisualElement.style.display =
                    next == ScreenMode.FighterSelect || lanMenu ? DisplayStyle.Flex : DisplayStyle.None;
            fighterSelectView?.SetVisible(next == ScreenMode.FighterSelect);
            lanView?.SetVisible(lanMenu, next == ScreenMode.LanLobby);
            if (next == ScreenMode.FighterSelect)
                RefreshFighterSelection(IsLan ? lanFighterIndex : selectedFighter);
            if (menuBackdrop != null)
                menuBackdrop.enabled = next == ScreenMode.MainMenu && menuBackdrop.sprite != null;
        }

        private void ResetTraining()
        {
            if (IsMultiplayer)
            {
                score = new RoundScore { number = 1 };
                BeginVersusRound(false, false);
            }
            else
            {
                bool rise = fighter.Health == 0;
                ClearPunchBuffers();
                fighter.ResetFighter();
                target.ResetTarget();
                if (rise)
                    fighter.BeginRise();
            }
        }

        private void UpdateViewport()
        {
            float scale = Mathf.Min(Screen.width / Width, Screen.height / Height);
            float width = Width * scale;
            float height = Height * scale;
            viewport = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            if (Screen.width > 0 && Screen.height > 0 && stageCamera.pixelRect != viewport)
                stageCamera.pixelRect = viewport;
        }

        private void OnGUI()
        {
            if (screen is ScreenMode.FighterSelect or ScreenMode.LanBrowser or ScreenMode.LanLobby ||
                Event.current.type != EventType.Repaint || viewport.width <= 0f)
                return;
            label ??= new GUIStyle(GUI.skin.label) { clipping = TextClipping.Clip, font = uiFont };

            Matrix4x4 originalMatrix = GUI.matrix;
            Color originalColor = GUI.color;

            Color letterbox = screen switch
            {
                ScreenMode.Training => Ink,
                ScreenMode.MapSelect => MenuKeyBackground,
                _ => MenuBackground
            };
            Fill(0, 0, Screen.width, viewport.yMin, letterbox);
            Fill(0, viewport.yMax, Screen.width, Screen.height - viewport.yMax, letterbox);
            Fill(0, viewport.yMin, viewport.xMin, viewport.height, letterbox);
            Fill(viewport.xMax, viewport.yMin, Screen.width - viewport.xMax, viewport.height, letterbox);

            float scale = viewport.width / Width;
            GUI.matrix = Matrix4x4.TRS(new Vector3(viewport.x, viewport.y, 0), Quaternion.identity,
                new Vector3(scale, scale, 1f));

            if (screen == ScreenMode.Training)
            {
                DrawHeader();
                Rect opponentHurtbox = IsMultiplayer ? secondFighter.Hurtbox : target.Hurtbox;
                if (IsMultiplayer && fighter.Health > 0)
                    DrawFighterMarker(fighter.Hurtbox, "P1", Amber);
                if (!IsMultiplayer || secondFighter.Health > 0)
                    DrawFighterMarker(opponentHurtbox, IsMultiplayer ? "P2" : "训练靶", IsMultiplayer ? Mint : Amber);
                if (showBoxes)
                {
                    if (!IsMultiplayer || secondFighter.CanBeHit)
                        DrawWorldBox(opponentHurtbox, Mint, "受击框");
                    if (fighter.Phase == TrainingFighter.PunchPhase.Active)
                        DrawWorldBox(fighter.Hitbox, Coral, "攻击框");
                }
                DrawImpact(fighter.Impact);
                DrawImpact(IsMultiplayer ? secondFighter.Impact : target.Impact);
                if (IsMultiplayer)
                {
                    DrawVersusStatus();
                    Fill(814, 502, 118, 30, Ink);
                    Key(820, 506, "P", "操作键位", 23);
                }
                else
                    DrawFooter(fighter);
                if (showControls)
                    DrawControlsOverlay();
                else if (matchMenu == MatchMenu.Closed)
                    DrawMoveHint();
                else
                    DrawMatchMenu();
            }
            else if (screen == ScreenMode.MapSelect)
            {
                DrawMapSelect();
            }
            else
            {
                DrawMenu();
            }

            GUI.matrix = originalMatrix;
            GUI.color = originalColor;
        }

        private void DrawMenu()
        {
            if (menuBackdrop == null || !menuBackdrop.enabled)
                Fill(0, 0, Width, Height, MenuBackground);

            Fill(48, 144, 48, 3, Amber);
            Text(46, 153, 304, 76, "格线拳击", 54, Paper, true);

            var hover = GetMenuAction(Mouse.current);
            DrawModeButton(TrainingButton, "靶场", "单人", mode == PlayMode.Training, hover == (MenuAction.Confirm, (int)PlayMode.Training));
            if (secondFighter != null)
                DrawModeButton(LocalMultiplayerButton, "本地双人", "", mode == PlayMode.LocalMultiplayer,
                    hover == (MenuAction.Confirm, (int)PlayMode.LocalMultiplayer));
            if (lanView != null)
                DrawModeButton(LanButton, "局域网", "房间", IsLan, hover == (MenuAction.Confirm, (int)PlayMode.Lan));
        }

        private void DrawMatchMenu()
        {
            bool settings = matchMenu == MatchMenu.Settings;
            bool returning = IsLan && lan.CommandPending;
            string first = settings ? (showBoxes ? "判定框：开" : "判定框：关") : "设置";
            string second = settings ? "返回" : !IsLan ? "返回主菜单" : returning ? "正在返回房间…" : "返回房间";
            string hint = settings ? "Esc  返回" : "Esc  继续";
            if (!settings && IsLan)
                hint = !string.IsNullOrEmpty(lan.Error) ? lan.Error : "联机对局仍在进行   ·   Esc  关闭";

            Fill(0, 0, Width, Height, new Color(0f, 0f, 0f, .66f));
            Fill(284, 147, 392, 246, MenuButtonBorder);
            Fill(286, 149, 388, 242, MenuKeyBackground);
            Text(302, 162, 356, 52, settings ? "设置" : IsLan ? "对局菜单" : "暂停",
                30, Paper, true, TextAnchor.MiddleCenter);

            var hover = GetMenuAction(Mouse.current);
            DrawSelectButton(MatchFirstButton, first, hover == (MenuAction.Confirm, 0), matchMenuSelection == 0);
            DrawSelectButton(MatchSecondButton, second, hover == (MenuAction.Confirm, 1), matchMenuSelection == 1);
            Text(296, 345, 368, 30, hint, 12, Muted, true, TextAnchor.MiddleCenter);
        }

        private void DrawControlsOverlay()
        {
            bool localDuel = mode == PlayMode.LocalMultiplayer;
            float width = localDuel ? 864f : 620f;
            float left = (Width - width) / 2f;
            float cardLeft = left + 20f;
            float cardWidth = localDuel ? (width - 54f) / 2f : width - 40f;
            Fill(0, 0, Width, Height, new Color(0f, 0f, 0f, .66f));
            Fill(left, 24, width, 492, MenuButtonBorder);
            Fill(left + 2, 26, width - 4, 488, MenuKeyBackground);
            Text(cardLeft, 36, 240, 42, "操作键位", 30, Paper, true);
            Text(left + width - 220, 38, 200, 40, "P / Esc  关闭", 14, Amber, true, TextAnchor.MiddleRight);
            Fill(cardLeft, 85, width - 40, 2, Brass.linear);

            if (localDuel)
            {
                DrawPlayerControls(cardLeft, cardWidth, fighter, secondFighter, "P1", false, Amber);
                DrawPlayerControls(cardLeft + cardWidth + 14f, cardWidth, secondFighter, fighter, "P2", true, Mint);
            }
            else if (IsLan && !lan.IsHost)
                DrawPlayerControls(cardLeft, cardWidth, secondFighter, fighter, "你 · P2", false, Mint);
            else
                DrawPlayerControls(cardLeft, cardWidth, fighter, IsLan ? secondFighter : null,
                    IsLan ? "你 · P1" : "P1", false, Amber);

            Fill(cardLeft, 451, width - 40, 1, Line);
            string shortcuts = IsLan && !lan.IsHost ? "H  判定框   ·   Esc  对局菜单" : "R  重置   ·   H  判定框   ·   Esc  对局菜单";
            if (!IsMultiplayer)
                shortcuts += "   ·   G  切换靶子防御   ·   T  靶子出招 / 模拟挣脱";
            Text(cardLeft, 456, width - 40, 24, shortcuts, 13, Paper, false);
            Text(cardLeft, 483, width - 40, 20,
                IsLan ? "前 / 后以对手方向为准   ·   联机对局仍在进行" : "前 / 后以对手方向为准",
                12, Muted, false);
        }

        private void DrawPlayerControls(float x, float width, TrainingFighter player, TrainingFighter opponent,
            string slot, bool arrowKeys, Color accent)
        {
            FighterSpritePack pack = player.SpritePack;
            string jump = arrowKeys ? "↑" : "W";
            string crouch = arrowKeys ? "↓" : "S";
            string guard = arrowKeys ? "右 Shift" : "Space";
            string leftPunch = arrowKeys ? "7" : "J";
            string rightPunch = arrowKeys ? "8" : "L";
            string lowKick = arrowKeys ? "9" : "K";
            string highKick = arrowKeys ? "0" : "I";

            Fill(x, 97, width, 31, MenuButtonBackground);
            Fill(x, 97, 3, 31, accent);
            Text(x + 12, 97, width - 24, 31, $"{slot} · {pack?.DisplayName ?? "拳手"}", 16, Paper, true);
            float y = 148;
            Text(x + 12, 128, width - 24, 20, "基本操作", 12, accent, true);
            DrawControlRow(x, width, ref y, "左右移动", arrowKeys ? "← / →" : "A / D");
            DrawControlRow(x, width, ref y, "跳跃 / 下蹲", $"{jump} / {crouch}");
            DrawControlRow(x, width, ref y, "站防 / 蹲防", $"{guard} / {crouch} + {guard}");
            DrawControlRow(x, width, ref y, "左拳 / 右拳", $"{leftPunch} / {rightPunch}");
            DrawControlRow(x, width, ref y, "下踢 / 上踢", $"{lowKick} / {highKick}");

            Text(x + 12, y + 2, width - 24, 20, "招式与技能", 12, accent, true);
            y += 22;
            DrawControlRow(x, width, ref y, "蹲拳 / 上勾拳", $"{crouch} + {leftPunch} / {crouch} + {rightPunch}");
            DrawControlRow(x, width, ref y, "扫腿 / 回旋踢", $"后 + {lowKick} / 后 + {highKick}");
            DrawControlRow(x, width, ref y, "跳拳 / 跳踢", $"空中 {leftPunch}、{rightPunch} / {lowKick}、{highKick}");
            if (pack?.HasCrouchLowKick == true && pack.HasCrouchHighKick)
                DrawControlRow(x, width, ref y, "蹲姿低踢 / 高踢", $"{crouch} + {lowKick} / {crouch} + {highKick}");
            else if (pack?.HasCrouchLowKick == true)
                DrawControlRow(x, width, ref y, "蹲姿低踢", $"{crouch} + {lowKick}");
            else if (pack?.HasCrouchHighKick == true)
                DrawControlRow(x, width, ref y, "蹲姿高踢", $"{crouch} + {highKick}");
            if (pack?.HasThrow == true)
                DrawControlRow(x, width, ref y, "投技（贴身）", $"前 + {leftPunch}");
            if (pack?.HasWaistHold == true)
                DrawControlRow(x, width, ref y, "抱腰锁（贴身）", $"按住 前 + {leftPunch} + {rightPunch}");
            if (pack?.HasRisingUppercut == true)
                DrawControlRow(x, width, ref y, "升龙拳（可破锁）", $"{crouch} + {rightPunch} + {highKick}");
            if (opponent?.SpritePack?.HasWaistHold == true)
                DrawControlRow(x, width, ref y, "挣脱抱腰锁", $"连按 {jump} 三次");
        }

        private void DrawControlRow(float x, float width, ref float y, string action, string keys)
        {
            Fill(x + 12, y + 20, width - 24, 1, Line);
            Text(x + 12, y, 162, 21, action, 13, Paper, false);
            Text(x + 174, y, width - 186, 21, keys, 13, Paper, true, TextAnchor.MiddleRight);
            y += 21;
        }

        private void DrawModeButton(Rect button, string title, string hint, bool selected, bool hovered)
        {
            Fill(button.x, button.y, button.width, button.height, selected ? MenuButtonBorder : MenuLockedBorder);
            Fill(button.x + 3, button.y + 2, button.width - 5, button.height - 4,
                selected || hovered ? MenuButtonHover : MenuButtonBackground);
            Text(button.x + 16, button.y, button.width - 96, button.height, title, 19, Paper, true);
            if (string.IsNullOrEmpty(hint))
                return;
            Fill(button.xMax - 81, button.center.y - 13, 65, 26, MenuKeyBackground);
            Text(button.xMax - 81, button.center.y - 13, 65, 26, hint, 12, selected ? Amber : Muted, true,
                TextAnchor.MiddleCenter);
        }

        private Rect MapCard(int index)
        {
            const float gap = 34f;
            float width = Mathf.Min(337f, (Width - 2 * MapMargin - gap * (maps.Length - 1)) / maps.Length);
            float totalWidth = maps.Length * (width + gap) - gap;
            float previewHeight = (width - 2 * MapPreviewInset) * Height / Width;
            return new Rect((Width - totalWidth) / 2 + index * (width + gap), 138f, width,
                MapPreviewInset + previewHeight + MapCaptionHeight);
        }

        private void DrawMapSelect()
        {
            DrawSelectionHeader("选择地图", IsLan ? "房主选图" : IsMultiplayer ? "本地双人" : "靶场", MapMargin, 33f);
            var hover = GetMenuAction(Mouse.current);
            for (int i = 0; i < maps.Length; i++)
            {
                Rect card = MapCard(i);
                bool selected = i == selectedMap;
                bool hovered = hover.Action == MenuAction.Choose && hover.Index == i;
                Color border = hovered ? MenuButtonBorder : selected ? MapSelectedBorder : MenuLockedBorder;
                Fill(card.x, card.y, card.width, card.height, border);
                Fill(card.x + 2, card.y + 2, card.width - 4, card.height - 4, MenuButtonBackground);
                float previewWidth = card.width - 2 * MapPreviewInset;
                float captionTop = card.yMax - MapCaptionHeight;
                DrawSpritePreview(maps[i].Backdrop,
                    new Rect(card.x + MapPreviewInset, card.y + MapPreviewInset, previewWidth,
                        card.height - MapPreviewInset - MapCaptionHeight), FullSprite, MapPreviewTint);
                Fill(card.x + MapPreviewInset, captionTop + 4, previewWidth, 1, border);
                Text(card.x + 15, captionTop + 5, card.width - 30, MapCaptionHeight - 7, maps[i].DisplayName, 17,
                    selected ? Paper : Muted, true);
            }

            DrawSelectionButtons(IsLan ? "回车   确认地图" : "回车   继续", hover.Action, 477f);
        }

        private void DrawSelectionHeader(string heading, string context, float margin = 32f, float top = 23f)
        {
            Fill(0, 0, Width, Height, MenuKeyBackground);
            Text(margin, top, Width - 2 * margin - 276, 54, heading, 33, Paper, true);
            Text(Width - margin - 308, top + 1, 308, 53, context, 15, Amber, true, TextAnchor.MiddleRight);
            Fill(margin, top + 55, Width - 2 * margin, 2, Brass.linear);
        }

        private void DrawSelectionButtons(string confirmLabel, MenuAction hover, float hintY)
        {
            DrawSelectButton(MapBackButton, "Esc   返回", hover == MenuAction.Back, false);
            DrawSelectButton(MapContinueButton, confirmLabel, hover == MenuAction.Confirm, true);
            Text(258, hintY, 444, 26, "左右方向键 / A、D", 12, Muted, true, TextAnchor.MiddleCenter);
        }

        private static void DrawSpritePreview(Sprite sprite, Rect area, Rect crop, Color? tint = null)
        {
            if (sprite == null)
                return;

            Rect source = sprite.rect;
            source = new Rect(source.x + crop.x * source.width, source.y + crop.y * source.height,
                crop.width * source.width, crop.height * source.height);
            Texture2D texture = sprite.texture;
            float scale = Mathf.Min(area.width / source.width, area.height / source.height);
            float width = source.width * scale;
            float height = source.height * scale;
            Rect destination = new Rect(area.center.x - width / 2f, area.yMax - height, width, height);
            Rect uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            GUI.color = tint ?? Color.white;
            GUI.DrawTextureWithTexCoords(destination, texture, uv);
        }

        private void DrawSelectButton(Rect button, string title, bool hovered, bool primary)
        {
            Fill(button.x, button.y, button.width, button.height,
                hovered || primary ? MenuButtonBorder : MenuLockedBorder);
            Fill(button.x + 2, button.y + 2, button.width - 4, button.height - 4,
                hovered || primary ? MenuButtonHover : MenuButtonBackground);
            Text(button.x + 4, button.y, button.width - 8, button.height, title, 14,
                Paper, true, TextAnchor.MiddleCenter);
        }

        private void DrawHeader()
        {
            DrawFighterHealth(fighter, IsLan && lan.IsHost ? "你 · P1" : "P1", false, Mint);
            if (IsMultiplayer)
            {
                DrawFighterHealth(secondFighter, IsLan && !lan.IsHost ? "你 · P2" : "P2", true, Coral);
                DrawRoundWins(104, score.p1Wins, Mint);
                DrawRoundWins(818, score.p2Wins, Coral);
                Text(406, 28, 148, 32, $"第 {score.number} 回合", 14, Paper, true, TextAnchor.MiddleCenter);
            }
            else
            {
                DrawHealthPanel(target, "训练靶", target.PreviewSprite, TargetHead, true, Amber);
                Fill(548, 98, 384, 47, Ink);
                Text(558, 99, 364, 22, $"G 换靶防御 [{target.GuardName}]   T 靶出招 [{target.ProbeName}]", 12,
                    target.PreparingProbe ? Coral : Paper, true);
                Text(558, 121, 364, 19, "S+K/I 蹲踢 · 后+K/I 扫腿/回旋踢 · 贴身前+J 投技", 11, Muted, true);
            }
        }

        private void DrawRoundWins(float x, int wins, Color accent)
        {
            for (int i = 0; i < WinsRequired; i++)
            {
                Fill(x + 21 * i, 111, 17, 9, Ink);
                Fill(x + 21 * i + 2, 113, 13, 5, i < wins ? accent : Muted);
            }
        }

        private void DrawFighterHealth(TrainingFighter player, string slot, bool right, Color accent)
        {
            FighterSpritePack pack = player.SpritePack;
            Sprite portrait = pack != null ? pack.Portrait : null;
            string name = pack != null ? $"{slot}  {pack.DisplayName}" : slot;
            DrawHealthPanel(player, name, portrait != null ? portrait : pack?.IdlePose,
                portrait != null ? FullSprite : FighterHead, right, accent);
            if (!IsMultiplayer && player.PunchFatigueRatio > 0f)
            {
                const float x = 104f;
                Fill(x, 89, 124, 17, Ink);
                Text(x + 4, 89, 37, 17, "疲劳", 11, Paper, true);
                Fill(x + 40, 95, 79, 5, Line);
                Fill(x + 40, 95, 79 * player.PunchFatigueRatio, 5, Amber);
            }
        }

        private void DrawHealthPanel(ITrainingHitTarget participant, string name, Sprite portrait, Rect crop,
            bool right, Color accent)
        {
            const float panelWidth = 366f;
            const float portraitSize = 66f;
            const float barWidth = 279f;
            float panelX = right ? Width - 28f - panelWidth : 28f;
            float portraitX = right ? panelX + panelWidth - portraitSize : panelX;
            float barX = right ? panelX + 10f : panelX + portraitSize + 10f;
            Fill(panelX, 22, panelWidth, 66, Ink);
            Fill(panelX, 22, panelWidth, 2, accent);
            Fill(portraitX, 22, portraitSize, portraitSize, Line);
            Fill(portraitX + 2, 24, portraitSize - 4, portraitSize - 4, Ink);
            DrawSpritePreview(portrait, new Rect(portraitX + 4, 26, portraitSize - 8, portraitSize - 8), crop,
                participant is TrainingFighter ? PortraitTint : null);

            Text(barX, 29, barWidth - 68, 22, name, 15, Paper, true);
            Text(barX + barWidth - 70, 29, 70, 22, $"{participant.Health} / {participant.MaxHealth}", 13, Paper,
                true, TextAnchor.MiddleRight);

            float ratio = Mathf.Clamp01((float)participant.Health / Mathf.Max(1, participant.MaxHealth));
            float filled = barWidth * ratio;
            float fillX = right ? barX + barWidth - filled : barX;
            Fill(barX, 57, barWidth, 19, Line);
            Fill(fillX, 57, filled, 19, ratio <= .25f ? Coral : accent);
            Fill(fillX, 73, filled, 3, Brass);
        }

        private void DrawFighterMarker(Rect hurtbox, string name, Color accent)
        {
            Vector2 anchor = Project(new Vector2(hurtbox.center.x, hurtbox.yMax));
            Fill(anchor.x - 29, anchor.y - 45, 58, 22, Ink);
            Text(anchor.x - 29, anchor.y - 45, 58, 22, name, 11, accent, true, TextAnchor.MiddleCenter);
            Fill(anchor.x - 1, anchor.y - 23, 2, 10, accent);
        }

        private void DrawImpact(TrainingImpact impact)
        {
            float intensity = Mathf.Clamp01(impact.intensity);
            if (intensity <= 0f)
                return;

            Vector2 center = Project(impact.position);
            if (!impact.blocked)
            {
                float size = (impact.heavy ? 60f : 41f) * Mathf.Lerp(1.25f, .8f, intensity);
                DrawSpritePreview(target.ImpactSprite, new Rect(center.x - size / 2, center.y - size / 2, size, size),
                    new Rect(16f / 96f, 33f / 72f, 26f / 96f, 23f / 72f),
                    new Color(1f, 1f, 1f, intensity));
                return;
            }

            float spread = Mathf.Lerp(22f, 8f, intensity);
            Color light = new Color(.58f, .82f, 1f, intensity);
            Fill(center.x - 3f, center.y - 9f, 6f, 18f, light);
            for (int side = -1; side <= 1; side += 2)
            {
                Fill(center.x + side * spread - 3f, center.y - spread * .67f - 2f, 6f, 4f, light);
                Fill(center.x + side * spread - 3f, center.y + spread * .67f - 2f, 6f, 4f, light);
            }
        }

        private void DrawVersusStatus()
        {
            string status = IsLan ? lan.Error : "";
            if (string.IsNullOrEmpty(status))
                status = IsLan && !lan.IsHost && displayedTick == 0 ? "等待房主同步" : score.phase switch
                {
                    RoundPhase.Ready => $"第 {score.number} 回合 · 准备",
                    RoundPhase.Knockout => score.winner == 0 ? "本回合平局" : $"KO · P{score.winner} 拿下本回合",
                    RoundPhase.Finished => $"P{score.winner} 赢得比赛 · {score.p1Wins}–{score.p2Wins}",
                    _ => ""
                };
            if (string.IsNullOrEmpty(status))
                return;

            Fill(274, 153, 412, 76, Ink);
            Text(282, 155, 396, 45, status, 20, Paper, true, TextAnchor.MiddleCenter);
            if (score.phase == RoundPhase.Finished)
                Text(282, 198, 396, 24, IsLan && !lan.IsHost ? "等待房主再战    ·    Esc  菜单" :
                    "R  再战    ·    Esc  菜单", 12, Muted, true, TextAnchor.MiddleCenter);
        }

        private void DrawFooter(TrainingFighter player)
        {
            Fill(0, 465, Width, 75, Ink);
            Fill(0, 465, Width, 2, Brass);
            Key(28, 476, "A / D", "移动", 43);
            Key(147, 476, "W", "跳跃", 23);
            Key(251, 476, "S", "下蹲", 23);
            Key(355, 476, "Space", "格挡", 47);
            Key(480, 476, "R", "重置", 23);
            Key(28, 506, "J", "左拳", 24);
            Key(147, 506, "L", "右拳", 24);
            Key(251, 506, "K", "下踢", 24);
            Key(355, 506, "I", "上踢", 24);
            Key(480, 506, "H", "判定框", 23, showBoxes);
            Key(704, 476, "P", "操作键位", 23);
            Key(816, 476, "Esc", "菜单", 37);

            Fill(585, 479, 1, 46, Line);
            string punch = player.CurrentPunch switch
            {
                TrainingFighter.PunchKind.LowPunch => "低拳",
                TrainingFighter.PunchKind.HighPunch => "高拳",
                TrainingFighter.PunchKind.LowKick => "低踢",
                TrainingFighter.PunchKind.HighKick => "高踢",
                TrainingFighter.PunchKind.CrouchPunch => "蹲拳",
                TrainingFighter.PunchKind.Uppercut => "上勾拳",
                TrainingFighter.PunchKind.Sweep => "扫腿",
                TrainingFighter.PunchKind.Roundhouse => "回旋踢",
                TrainingFighter.PunchKind.JumpPunch => "跳拳",
                TrainingFighter.PunchKind.JumpKick => "跳踢",
                TrainingFighter.PunchKind.CrouchLowKick => "蹲姿低踢",
                TrainingFighter.PunchKind.CrouchHighKick => "蹲姿高踢",
                TrainingFighter.PunchKind.Throw => "投技",
                TrainingFighter.PunchKind.WaistHold => "抱腰锁",
                TrainingFighter.PunchKind.RisingUppercut => "升龙拳",
                _ => ""
            };
            Text(604, 477, 96, 17, punch, 12, Muted, true);
            var phase = player.Phase;
            string state = phase switch
            {
                TrainingFighter.PunchPhase.Windup => "前摇",
                TrainingFighter.PunchPhase.Active => "命中窗口",
                TrainingFighter.PunchPhase.Recovery => "收招",
                TrainingFighter.PunchPhase.Holding => "背后锁定",
                TrainingFighter.PunchPhase.Crossing => "绕到身后",
                _ => player.CurrentStance switch
                {
                    TrainingFighter.Stance.Walk => "移动",
                    TrainingFighter.Stance.Guard => "站防",
                    TrainingFighter.Stance.CrouchGuard => "蹲防",
                    TrainingFighter.Stance.Crouch => "下蹲",
                    TrainingFighter.Stance.Jump => "跳跃",
                    TrainingFighter.Stance.Land => "落地",
                    TrainingFighter.Stance.Held => "被锁定",
                    _ => "就绪"
                }
            };
            if (player.InHitStun)
                state = "受击硬直";
            else if (player.InBlockStun)
                state = "格挡硬直";
            Color phaseColor = phase == TrainingFighter.PunchPhase.Active || player.InHitStun ? Coral : Mint;
            Text(592, 495, 155, 27, state, 18, phaseColor, true);
            for (int i = 1; i <= 3; i++)
                Fill(750 + (i - 1) * 25, 508, 21, 4, (int)phase == i ? phaseColor : Line);

            string result = player.LastResult switch
            {
                "HIT" => "命中",
                "BLOCK" => "格挡",
                "HURT" => "受击",
                "MISS" => "落空",
                _ => ""
            };
            if (!string.IsNullOrEmpty(result))
                Text(839, 495, 93, 27, result, 18, result == "落空" ? Muted : Amber, true,
                    TextAnchor.MiddleRight);
        }

        private void DrawMoveHint()
        {
            string hint;
            if (IsLan)
            {
                TrainingFighter player = lan.IsHost ? fighter : secondFighter;
                if (score.phase != RoundPhase.Fighting || player.SpritePack?.HasRisingUppercut != true)
                    return;
                hint = "S + L + I 升龙拳 · 被锁时破锁击倒";
            }
            else if (IsMultiplayer)
            {
                if (score.phase != RoundPhase.Fighting)
                    return;
                bool p1Uppercut = fighter.SpritePack?.HasRisingUppercut == true;
                bool p2Uppercut = secondFighter.SpritePack?.HasRisingUppercut == true;
                if (!p1Uppercut && !p2Uppercut)
                    return;
                string keys = p1Uppercut && p2Uppercut ? "P1 S + L + I / P2 ↓ + 8 + 0"
                    : p1Uppercut ? "P1 S + L + I" : "P2 ↓ + 8 + 0";
                hint = $"{keys} 升龙拳 · 被锁时破锁击倒";
            }
            else if (fighter.SpritePack?.HasRisingUppercut == true)
                hint = "升龙拳 · S + L + I · 命中时大幅击退";
            else if (fighter.Phase == TrainingFighter.PunchPhase.Crossing)
                hint = "XYY 正在绕到对手身后";
            else if (fighter.CurrentStance == TrainingFighter.Stance.Held)
                hint = "P1 被锁住 · 连按 W 三次挣脱";
            else if (target.IsHeld)
                hint = "按住组合键维持锁定 · T 模拟挣脱";
            else
            {
                if (fighter.SpritePack?.HasWaistHold != true)
                    return;
                hint = "抱腰锁 · 贴身按住 P1 前 + J + L";
            }

            Fill(250, 431, 460, 25, Ink);
            Text(260, 431, 440, 25, hint, 13, Paper, true, TextAnchor.MiddleCenter);
        }

        private void Key(float x, float y, string key, string action, float keyWidth, bool highlighted = false)
        {
            Color color = highlighted ? Mint : Paper;
            Fill(x, y, keyWidth, 22, Line);
            Fill(x + 1, y + 1, keyWidth - 2, 20, Ink);
            Text(x, y, keyWidth, 22, key, 12, color, true, TextAnchor.MiddleCenter);
            Text(x + keyWidth + 8, y, 110, 22, action, 12, highlighted ? Mint : Muted, true);
        }

        private void DrawWorldBox(Rect box, Color color, string name)
        {
            Vector2 topLeft = Project(new Vector2(box.xMin, box.yMax));
            Vector2 bottomRight = Project(new Vector2(box.xMax, box.yMin));
            Rect rect = Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y);
            Color fill = color;
            fill.a = 0.2f;
            Fill(rect.x, rect.y, rect.width, rect.height, fill);
            Fill(rect.x, rect.y, rect.width, 2, color);
            Fill(rect.x, rect.yMax - 2, rect.width, 2, color);
            Fill(rect.x, rect.y, 2, rect.height, color);
            Fill(rect.xMax - 2, rect.y, 2, rect.height, color);
            Fill(rect.x, rect.y - 19, 40, 17, Ink);
            Text(rect.x, rect.y - 19, 40, 17, name, 11, color, true, TextAnchor.MiddleCenter);
        }

        private Vector2 Project(Vector2 world)
        {
            Vector3 point = stageCamera.WorldToViewportPoint(world);
            return new Vector2(point.x * Width, (1 - point.y) * Height);
        }

        private static void Fill(float x, float y, float w, float h, Color color)
        {
            if (w <= 0f || h <= 0f)
                return;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        }

        private void Text(float x, float y, float w, float h, string text, int size, Color color,
            bool bold, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            GUI.color = Color.white;
            label.normal.textColor = color;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = anchor;
            GUI.Label(new Rect(x, y, w, h), text, label);
        }
    }
}
