using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Webbox.Training
{
    internal sealed class FighterSelectView
    {
        private static readonly Rect FullFrame = new Rect(0, 0, 1, 1);
        private static readonly Rect SpriteCrop = new Rect(0.34f, 0.48f, 0.43f, 0.49f);
        private static readonly Rect AvatarCrop = new Rect(0.07f, 0.25f, 0.86f, 0.69f);
        private static readonly Rect TargetCrop = new Rect(0.22f, 0, 0.56f, 1);

        private readonly VisualElement root;
        private readonly Label mapName;
        private readonly Label fighterBadge;
        private readonly Label fighterName;
        private readonly Label fighterBio;
        private readonly Image fighterImage;
        private readonly VisualElement opponentPanel;
        private readonly Label opponentBadge;
        private readonly Label opponentName;
        private readonly Label opponentBio;
        private readonly Image opponentImage;
        private readonly Button confirmButton;
        private readonly Sprite target;
        private readonly FighterSpritePack[] roster;
        private readonly ScrollView rosterScroll;
        private readonly VisualElement grid;
        private readonly Button[] tiles;

        internal int Columns
        {
            get
            {
                float tileWidth = grid[0].resolvedStyle.width;
                float gridWidth = grid.resolvedStyle.width;
                return tileWidth > 0f && gridWidth > 0f ? Mathf.Max(1, Mathf.FloorToInt(gridWidth / tileWidth)) : 6;
            }
        }

        internal FighterSelectView(VisualElement root, VisualTreeAsset tileTemplate, FighterSpritePack[] roster,
            Sprite target, Action<int> choose, Action back, Action confirm)
        {
            this.root = root.Q("fighter-select");
            this.target = target;
            this.roster = roster;
            mapName = root.Q<Label>("map-name");
            fighterBadge = root.Q<Label>("player-badge");
            fighterName = root.Q<Label>("fighter-name");
            fighterBio = root.Q<Label>("fighter-bio");
            fighterImage = root.Q<Image>("fighter-image");
            opponentPanel = root.Q("target-panel");
            opponentBadge = opponentPanel.Q<Label>("opponent-badge");
            opponentName = opponentPanel.Q<Label>("target-name");
            opponentBio = opponentPanel.Q<Label>("opponent-bio");
            opponentImage = opponentPanel.Q<Image>("target-image");
            rosterScroll = root.Q<ScrollView>("roster-scroll");
            root.Q<Button>("back").clicked += back;
            confirmButton = root.Q<Button>("confirm");
            confirmButton.clicked += confirm;

            grid = root.Q("roster");
            grid.Clear();
            tiles = new Button[roster.Length];
            for (int i = 0; i < roster.Length; i++)
            {
                TemplateContainer slot = tileTemplate.Instantiate();
                slot.AddToClassList("tile-instance");
                Button tile = slot.Q<Button>("fighter-tile");
                Image image = tile.Q<Image>("tile-image");
                bool playable = roster[i].IdlePose != null;
                tile.SetEnabled(playable);
                image.style.display = playable ? DisplayStyle.Flex : DisplayStyle.None;
                tile.Q<Label>("tile-empty").style.display = playable ? DisplayStyle.None : DisplayStyle.Flex;
                if (playable)
                {
                    Sprite portrait = roster[i].Portrait;
                    ShowImage(image, portrait != null ? portrait : roster[i].IdlePose,
                        portrait != null ? AvatarCrop : SpriteCrop);
                    tile.tooltip = roster[i].DisplayName;
                    int index = i;
                    tile.clicked += () => choose(index);
                }
                tiles[i] = tile;
                grid.Add(slot);
            }
        }

        internal void SetVisible(bool visible) =>
            root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        internal void ShowSelection(string map, int first, int second, int scrollTo)
        {
            mapName.text = map;
            fighterBadge.text = "P1";
            opponentBadge.text = "P2";
            ShowFighter(fighterImage, fighterName, fighterBio, first);
            bool multiplayer = second >= 0;
            opponentPanel.EnableInClassList("opponent-player", multiplayer);
            confirmButton.text = multiplayer ? "回车   开始" : "回车   开始训练";
            if (multiplayer)
                ShowFighter(opponentImage, opponentName, opponentBio, second);
            else
            {
                opponentName.text = "训练靶";
                opponentBio.style.display = DisplayStyle.None;
                ShowImage(opponentImage, target, TargetCrop);
            }
            ShowRoster(first, second, scrollTo);
        }

        internal void ShowLanSelection(string map, int first, int second, bool isHost, int scrollTo)
        {
            mapName.text = map;
            fighterBadge.text = isHost ? "P1 · 你" : "P1";
            opponentBadge.text = isHost ? "P2" : "P2 · 你";
            opponentPanel.AddToClassList("opponent-player");
            confirmButton.text = "回车   确认角色";
            ShowFighter(fighterImage, fighterName, fighterBio, first);
            ShowFighter(opponentImage, opponentName, opponentBio, second);
            ShowRoster(first, second, scrollTo);
        }

        private void ShowRoster(int first, int second, int scrollTo)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                tiles[i].EnableInClassList("selected", i == first);
                tiles[i].EnableInClassList("selected-p2", i == second);
            }
            if (scrollTo >= 0)
            {
                // Wait for the visible panel to finish layout before scrolling to its current selection.
                Button selectedTile = tiles[scrollTo];
                rosterScroll.schedule.Execute(() => rosterScroll.ScrollTo(selectedTile));
            }
        }

        private void ShowFighter(Image image, Label name, Label bio, int index)
        {
            if (index < 0)
            {
                name.text = "未选角色";
                bio.style.display = DisplayStyle.None;
                ShowImage(image, null, FullFrame);
                return;
            }

            FighterSpritePack fighter = roster[index];
            name.text = fighter.DisplayName;
            bio.text = fighter.Biography;
            bio.style.display = string.IsNullOrWhiteSpace(bio.text) ? DisplayStyle.None : DisplayStyle.Flex;

            Sprite avatar = fighter.Portrait;
            ShowImage(image, avatar != null ? avatar : fighter.IdlePose, avatar != null ? FullFrame : SpriteCrop);
        }

        private static void ShowImage(Image image, Sprite sprite, Rect crop)
        {
            image.style.visibility = sprite != null ? Visibility.Visible : Visibility.Hidden;
            if (sprite == null)
            {
                image.image = null;
                return;
            }

            Texture2D texture = sprite.texture;
            Rect frame = sprite.rect;
            image.image = texture;
            image.uv = new Rect((frame.x + crop.x * frame.width) / texture.width,
                (frame.y + crop.y * frame.height) / texture.height, crop.width * frame.width / texture.width,
                crop.height * frame.height / texture.height);
        }
    }
}
