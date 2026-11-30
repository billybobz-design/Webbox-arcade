using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace Webbox.Training
{
    public sealed class TrainingArena : MonoBehaviour
    {
        private enum ScreenMode { MainMenu, MapSelect, FighterSelect, Training }
        private enum MenuAction { None, Choose, Back, Confirm }
        private enum PlayMode { Training, LocalMultiplayer }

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
        private static readonly Rect TrainingButton = new Rect(48, 246, 300, 60);
        private static readonly Rect LocalMultiplayerButton = new Rect(48, 318, 300, 60);
        private static readonly Rect MapBackButton = new Rect(MapMargin, 429, 128, 42);
        private static readonly Rect MapContinueButton = new Rect(Width - MapMargin - 176, 429, 176, 42);
        private static readonly Rect FullSprite = new Rect(0, 0, 1, 1);
        private static readonly Color MapPreviewTint = new Color(0.86f, 0.86f, 0.86f).linear;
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

        private FighterSelectView fighterSelectView;
        private FighterSpritePack[] roster;
        private TrainingMap[] maps;
        private int selectedFighter;
        private int selectedSecondFighter;
        private int selectedMap;
        private PlayMode mode;
        private ScreenMode screen;
        private (MenuAction Action, int Index) mousePress;
        private bool showBoxes;
        private GUIStyle label;
        private Rect viewport;

        private string CurrentMapName => maps.Length > 0 ? maps[selectedMap].DisplayName : "夜市屋顶";
        private bool IsMultiplayer => mode == PlayMode.LocalMultiplayer;

        private void Start()
        {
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
                root.style.display = DisplayStyle.None;
                if (selectedFighter >= 0 && fighterSelectDocument.visualTreeAsset != null && fighterTileTemplate != null)
                {
                    fighterSelectView = new FighterSelectView(root, fighterTileTemplate, roster, target.PreviewSprite,
                        index => SelectFighter(index, false), () => ApplyMenuAction(MenuAction.Back, 0),
                        () => ApplyMenuAction(MenuAction.Confirm, 0));
                }
            }
            SetScreen(ScreenMode.MainMenu);
            UpdateViewport();
        }

        private void Update()
        {
            UpdateViewport();

            Keyboard keyboard = Keyboard.current;
            if (screen != ScreenMode.Training)
            {
                UpdateMenu(keyboard);
                return;
            }

            if (keyboard == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetScreen(fighterSelectView != null ? ScreenMode.FighterSelect :
                    maps.Length > 0 ? ScreenMode.MapSelect : ScreenMode.MainMenu);
                return;
            }

            if (keyboard.hKey.wasPressedThisFrame)
                showBoxes = !showBoxes;

            if (keyboard.rKey.wasPressedThisFrame)
            {
                ResetTraining();
                return;
            }

            StepTraining(keyboard, Time.deltaTime);
        }

        private void StepTraining(Keyboard keyboard, float deltaTime)
        {
            int direction = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float leftEdge = leftBoundary.position.x;
            float rightEdge = rightBoundary.position.x;
            if (IsMultiplayer)
            {
                int secondDirection = (keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0);
                secondFighter.Step(deltaTime, secondDirection, TrainingFighter.AttackButton.None,
                    keyboard.upArrowKey.wasPressedThisFrame, keyboard.downArrowKey.isPressed, false, leftEdge, rightEdge, fighter);
            }
            else
            {
                if (keyboard.gKey.wasPressedThisFrame)
                    target.CycleGuard();
                if (keyboard.tKey.wasPressedThisFrame)
                    target.StartProbe(fighter);
            }

            var attack = keyboard.jKey.wasPressedThisFrame ? TrainingFighter.AttackButton.LP
                : keyboard.kKey.wasPressedThisFrame ? TrainingFighter.AttackButton.HP
                : keyboard.uKey.wasPressedThisFrame ? TrainingFighter.AttackButton.LK
                : keyboard.iKey.wasPressedThisFrame ? TrainingFighter.AttackButton.HK
                : TrainingFighter.AttackButton.None;
            fighter.Step(deltaTime, direction, attack, keyboard.wKey.wasPressedThisFrame,
                keyboard.sKey.isPressed, keyboard.spaceKey.isPressed, leftEdge, rightEdge,
                IsMultiplayer ? secondFighter : (ITrainingHitTarget)target);
            if (!IsMultiplayer && !fighter.HitPaused)
                target.Step(deltaTime, fighter);
        }

        private void UpdateMenu(Keyboard keyboard)
        {
            if (keyboard != null)
            {
                if (screen == ScreenMode.MainMenu)
                {
                    if (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame)
                        mode = PlayMode.Training;
                    if (secondFighter != null && (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame))
                        mode = PlayMode.LocalMultiplayer;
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
                    else if (IsMultiplayer)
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

            if (screen == ScreenMode.FighterSelect)
                return;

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

            int index = secondPlayer ? selectedSecondFighter : selectedFighter;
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
            if (secondPlayer)
                selectedSecondFighter = index;
            else
                selectedFighter = index;
            RefreshFighterSelection(index);
        }

        private void RefreshFighterSelection(int scrollTo)
        {
            fighterSelectView.ShowSelection(CurrentMapName, roster, selectedFighter,
                IsMultiplayer ? selectedSecondFighter : -1, scrollTo);
        }

        private (MenuAction Action, int Index) GetMenuAction(Mouse mouse)
        {
            if (mouse == null || viewport.width <= 0f)
                return default;

            Vector2 pointer = mouse.position.ReadValue();
            float scale = viewport.width / Width;
            Vector2 position = new Vector2(pointer.x - viewport.x, Screen.height - pointer.y - viewport.y) / scale;
            if (screen == ScreenMode.MainMenu)
            {
                if (TrainingButton.Contains(position))
                    return (MenuAction.Confirm, (int)PlayMode.Training);
                if (secondFighter != null && LocalMultiplayerButton.Contains(position))
                    return (MenuAction.Confirm, (int)PlayMode.LocalMultiplayer);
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
            switch (action)
            {
                case MenuAction.Choose:
                    selectedMap = index;
                    break;
                case MenuAction.Back:
                    SetScreen(screen == ScreenMode.FighterSelect && maps.Length > 0
                        ? ScreenMode.MapSelect : ScreenMode.MainMenu);
                    break;
                case MenuAction.Confirm:
                    if (screen == ScreenMode.MainMenu)
                        mode = (PlayMode)index;
                    if (screen == ScreenMode.MainMenu && maps.Length > 0)
                        SetScreen(ScreenMode.MapSelect);
                    else if (screen != ScreenMode.FighterSelect && fighterSelectView != null)
                        SetScreen(ScreenMode.FighterSelect);
                    else
                        StartTraining();
                    break;
            }
        }

        private void StartTraining()
        {
            if (maps.Length > 0)
                stageBackdrop.sprite = maps[selectedMap].Backdrop;
            if (selectedFighter >= 0)
                fighter.SelectSpritePack(roster[selectedFighter]);
            showBoxes = false;
            SetScreen(ScreenMode.Training);
            if (IsMultiplayer && selectedSecondFighter >= 0)
                secondFighter.SelectSpritePack(roster[selectedSecondFighter]);
            ResetTraining();
        }

        private void SetScreen(ScreenMode next)
        {
            screen = next;
            mousePress = default;
            target.gameObject.SetActive(next == ScreenMode.Training && !IsMultiplayer);
            if (secondFighter != null)
                secondFighter.gameObject.SetActive(next == ScreenMode.Training && IsMultiplayer);
            fighterSelectView?.SetVisible(next == ScreenMode.FighterSelect);
            if (next == ScreenMode.FighterSelect)
                RefreshFighterSelection(selectedFighter);
            if (menuBackdrop != null)
                menuBackdrop.enabled = next == ScreenMode.MainMenu && menuBackdrop.sprite != null;
        }

        private void ResetTraining()
        {
            fighter.ResetFighter();
            if (IsMultiplayer)
                secondFighter.ResetFighter();
            else
                target.ResetTarget();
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
            if (screen == ScreenMode.FighterSelect || Event.current.type != EventType.Repaint || viewport.width <= 0f)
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
                if (IsMultiplayer)
                    DrawFighterMarker(fighter.Hurtbox, "P1", Amber);
                DrawFighterMarker(opponentHurtbox, IsMultiplayer ? "P2" : "训练靶", IsMultiplayer ? Mint : Amber);
                if (showBoxes)
                {
                    DrawWorldBox(opponentHurtbox, Mint, "受击框");
                    if (fighter.Phase == TrainingFighter.PunchPhase.Active)
                        DrawWorldBox(fighter.Hitbox, Coral, "攻击框");
                }
                if (!IsMultiplayer)
                    DrawFooter();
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
            DrawModeButton(TrainingButton, "靶场", "单人", !IsMultiplayer, hover == (MenuAction.Confirm, (int)PlayMode.Training));
            if (secondFighter != null)
                DrawModeButton(LocalMultiplayerButton, "本地双人", "", IsMultiplayer,
                    hover == (MenuAction.Confirm, (int)PlayMode.LocalMultiplayer));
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
            DrawSelectionHeader("选择地图", IsMultiplayer ? "本地双人" : "靶场", MapMargin, 33f);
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

            DrawSelectionButtons("回车   继续", hover.Action, 477f);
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
            DrawFighterHealth(fighter, "P1", false, Mint);
            if (IsMultiplayer)
                DrawFighterHealth(secondFighter, "P2", true, Coral);
            else
            {
                DrawHealthPanel(target, "训练靶", target.PreviewSprite, TargetHead, true, Amber);
                Fill(548, 98, 384, 47, Ink);
                Text(558, 99, 364, 22, $"G 换靶防御 [{target.GuardName}]   T 靶出招 [{target.ProbeName}]", 12,
                    target.PreparingProbe ? Coral : Paper, true);
                Text(558, 121, 364, 19, "S+U/I 蹲踢 · 后+U/I 扫腿/回旋踢 · 贴身前+J 投技", 11, Muted, true);
            }
        }

        private void DrawFighterHealth(TrainingFighter player, string slot, bool right, Color accent)
        {
            FighterSpritePack pack = player.SpritePack;
            Sprite portrait = pack != null ? pack.Portrait : null;
            string name = pack != null ? $"{slot}  {pack.DisplayName}" : slot;
            DrawHealthPanel(player, name, portrait != null ? portrait : pack?.IdlePose,
                portrait != null ? FullSprite : FighterHead, right, accent);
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
            DrawSpritePreview(portrait, new Rect(portraitX + 4, 26, portraitSize - 8, portraitSize - 8), crop);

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

        private void DrawFooter()
        {
            Fill(0, 465, Width, 75, Ink);
            Fill(0, 465, Width, 2, Brass);
            Key(28, 476, "A / D", "移动", 43);
            Key(147, 476, "W", "跳跃", 23);
            Key(251, 476, "S", "下蹲", 23);
            Key(355, 476, "Space", "格挡", 47);
            Key(480, 476, "R", "重置", 23);
            Key(28, 506, "J", "低拳 LP", 24);
            Key(147, 506, "K", "高拳 HP", 24);
            Key(251, 506, "U", "低踢 LK", 24);
            Key(355, 506, "I", "高踢 HK", 24);
            Key(480, 506, "H", "判定框", 23, showBoxes);

            Fill(585, 479, 1, 46, Line);
            string punch = fighter.CurrentPunch switch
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
                TrainingFighter.PunchKind.Signature => "追风拳",
                TrainingFighter.PunchKind.CrouchLowKick => "蹲姿低踢",
                TrainingFighter.PunchKind.CrouchHighKick => "蹲姿高踢",
                TrainingFighter.PunchKind.Throw => "投技",
                _ => ""
            };
            Text(604, 477, 145, 17, punch, 12, Muted, true);
            var phase = fighter.Phase;
            string state = phase switch
            {
                TrainingFighter.PunchPhase.Windup => "前摇",
                TrainingFighter.PunchPhase.Active => "命中窗口",
                TrainingFighter.PunchPhase.Recovery => "收招",
                _ => fighter.CurrentStance switch
                {
                    TrainingFighter.Stance.Walk => "移动",
                    TrainingFighter.Stance.Guard => "站防",
                    TrainingFighter.Stance.CrouchGuard => "蹲防",
                    TrainingFighter.Stance.Crouch => "下蹲",
                    TrainingFighter.Stance.Jump => "跳跃",
                    TrainingFighter.Stance.Land => "落地",
                    _ => "就绪"
                }
            };
            Color phaseColor = phase == TrainingFighter.PunchPhase.Active ? Coral : Mint;
            Text(592, 495, 155, 27, state, 18, phaseColor, true);
            for (int i = 1; i <= 3; i++)
                Fill(750 + (i - 1) * 25, 508, 21, 4, (int)phase == i ? phaseColor : Line);

            string result = fighter.LastResult switch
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
