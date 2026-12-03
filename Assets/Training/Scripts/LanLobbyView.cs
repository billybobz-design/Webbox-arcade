using System;
using UnityEngine.UIElements;

namespace Webbox.Training
{
    internal sealed class LanLobbyView
    {
        private readonly VisualElement page;
        private readonly VisualElement browser;
        private readonly VisualElement lobby;
        private readonly ScrollView list;
        private readonly TextField search;
        private readonly TextField name;
        private readonly Button create;
        private readonly Button refresh;
        private readonly Label status;
        private readonly Label roomTitle;
        private readonly Label roomCode;
        private readonly Label hostFighter;
        private readonly Label guestFighter;
        private readonly Label guestStatus;
        private readonly Label mapStatus;
        private readonly Button mapButton;
        private readonly Button fighterButton;
        private readonly Button readyButton;
        private readonly Button leaveButton;
        private readonly LanRoomClient client;
        private readonly FighterSpritePack[] roster;
        private LanRoom[] visibleRooms;
        private bool previouslyPending;

        internal LanLobbyView(VisualElement document, LanRoomClient client, FighterSpritePack[] roster,
            Action back, Action chooseMap, Action chooseFighter)
        {
            this.client = client;
            this.roster = roster;
            page = AddElement(document, "lan-screen");
            var layout = AddElement(page, "lan-layout");
            browser = AddElement(layout, "lan-body");
            var header = AddElement(browser, "lan-header");
            AddLabel(header, "局域网房间", "lan-title");
            AddButton(header, "返回主菜单", back);

            var tools = AddElement(browser, "lan-toolbar");
            search = AddField(tools, "搜索房间名或房间号", 30);
            search.RegisterValueChangedCallback(_ => RenderRooms());
            refresh = AddButton(tools, "刷新列表", client.Refresh);
            list = new ScrollView();
            list.AddToClassList("lan-list");
            browser.Add(list);
            var createRow = AddElement(browser, "lan-toolbar");
            name = AddField(createRow, "新房间名称", 24);
            create = AddButton(createRow, "创建房间", () => client.Create(name.value.Trim()), true);
            name.RegisterValueChangedCallback(_ => UpdateCreate());

            lobby = AddElement(layout, "lan-body");
            var roomHeader = AddElement(lobby, "lan-header");
            roomTitle = AddLabel(roomHeader, "", "lan-title");
            roomCode = AddLabel(roomHeader, "", "lan-accent");
            var players = AddElement(lobby, "lan-players");
            var hostCard = AddElement(players, "lan-player");
            AddLabel(hostCard, "P1  房主", "lan-card-title");
            AddLabel(hostCard, "已加入", "lan-muted");
            hostFighter = AddLabel(hostCard, "", "lan-accent");
            var guestCard = AddElement(players, "lan-player");
            guestCard.AddToClassList("lan-player-two");
            AddLabel(guestCard, "P2  玩家二", "lan-card-title");
            guestStatus = AddLabel(guestCard, "", "lan-muted");
            guestFighter = AddLabel(guestCard, "", "lan-accent");

            var map = AddElement(lobby, "lan-map");
            mapStatus = AddLabel(map, "", "lan-card-title");
            mapButton = AddButton(map, "选择地图", chooseMap);
            var roomActions = AddElement(lobby, "lan-footer");
            leaveButton = AddButton(roomActions, "离开房间", client.Leave);
            fighterButton = AddButton(roomActions, "选择角色", chooseFighter);
            readyButton = AddButton(roomActions, "准备", () =>
            {
                if (client.Room == null)
                    return;
                if (client.IsHost)
                    client.StartMatch();
                else
                    client.SetReady(!client.Room.ready);
            }, true);
            status = AddLabel(layout, "", "lan-status");
            SetVisible(false, false);
        }

        internal void SetVisible(bool visible, bool insideRoom)
        {
            page.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            browser.style.display = insideRoom ? DisplayStyle.None : DisplayStyle.Flex;
            lobby.style.display = insideRoom ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
                Refresh();
        }

        internal void Refresh()
        {
            bool pending = client.CommandPending;
            if (RoomListChanged() || pending != previouslyPending)
                RenderRooms();
            UpdateCreate();
            refresh.SetEnabled(!pending);
            status.text = client.Error;
            LanRoom room = client.Room;
            if (room == null)
                return;

            roomTitle.text = room.name;
            roomCode.text = $"房间号  {room.id}";
            int hostIndex = LanFighterSelection.FindInRoster(room.hostFighter, roster);
            int guestIndex = LanFighterSelection.FindInRoster(room.guestFighter, roster);
            hostFighter.text = FighterCaption(room.hostFighter, hostIndex);
            guestFighter.text = room.occupied ? FighterCaption(room.guestFighter, guestIndex) : "";
            guestStatus.text = !room.occupied ? "等待玩家加入" : room.ready ? "已准备" : "等待准备";
            mapStatus.text = room.mapIndex < 0 ? "等待房主选图" : $"地图  {room.mapName}";
            mapButton.style.display = client.IsHost ? DisplayStyle.Flex : DisplayStyle.None;
            mapButton.SetEnabled(!pending);
            leaveButton.SetEnabled(!pending);
            fighterButton.SetEnabled(!pending);
            int ownIndex = client.IsHost ? hostIndex : guestIndex;
            fighterButton.text = ownIndex >= 0 ? "更换角色" : "选择角色";
            readyButton.text = client.IsHost ? "开始对战" : room.ready ? "取消准备" : "准备";
            bool lineupReady = room.occupied && room.mapIndex >= 0 && hostIndex >= 0 && guestIndex >= 0;
            readyButton.SetEnabled(!pending && (client.IsHost ? lineupReady && room.ready : lineupReady || room.ready));
        }

        private string FighterCaption(LanFighterSelection choice, int index)
        {
            if (index >= 0)
                return roster[index].DisplayName;
            return string.IsNullOrEmpty(choice?.assetName) ? "未选角色" : "角色不可用，请使用同一版本";
        }

        private void UpdateCreate() =>
            create.SetEnabled(!client.CommandPending && !string.IsNullOrWhiteSpace(name.value));

        private bool RoomListChanged()
        {
            LanRoom[] rooms = client.Rooms;
            if (ReferenceEquals(visibleRooms, rooms))
                return false;
            if (visibleRooms == null || visibleRooms.Length != rooms.Length)
                return true;
            for (int i = 0; i < rooms.Length; i++)
            {
                LanRoom a = visibleRooms[i], b = rooms[i];
                if (a.id != b.id || a.name != b.name || a.occupied != b.occupied ||
                    a.playing != b.playing || a.mapName != b.mapName)
                    return true;
            }
            visibleRooms = rooms;
            return false;
        }

        private void RenderRooms()
        {
            visibleRooms = client.Rooms;
            previouslyPending = client.CommandPending;
            list.Clear();
            string query = search.value.Trim();
            int count = 0;
            foreach (LanRoom room in visibleRooms)
            {
                if (!string.IsNullOrEmpty(query) &&
                    room.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    room.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                count++;
                var row = AddElement(list, "lan-room");
                var details = AddElement(row, "lan-room-details");
                AddLabel(details, room.name, "lan-card-title");
                string map = room.mapIndex < 0 ? "未选图" : room.mapName;
                AddLabel(details, $"{room.id}  ·  {map}", "lan-muted");
                AddLabel(row, room.occupied ? "2 / 2" : "1 / 2", "lan-capacity");
                var join = AddButton(row, room.playing ? "对战中" : room.occupied ? "已满" : "加入",
                    () => client.Join(room.id));
                join.SetEnabled(!previouslyPending && !room.playing && !room.occupied);
            }

            if (count == 0)
                AddLabel(list, query.Length > 0 ? "没有符合搜索条件的房间" : "暂无房间，可在下方创建一个", "lan-empty");
        }

        private static VisualElement AddElement(VisualElement parent, string className)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            parent.Add(element);
            return element;
        }

        private static Label AddLabel(VisualElement parent, string text, string className)
        {
            var label = new Label(text) { enableRichText = false };
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        private static Button AddButton(VisualElement parent, string text, Action click, bool primary = false)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList("lan-button");
            if (primary)
                button.AddToClassList("lan-primary");
            parent.Add(button);
            return button;
        }

        private static TextField AddField(VisualElement parent, string label, int maxLength)
        {
            var field = new TextField(label) { maxLength = maxLength };
            field.AddToClassList("lan-field");
            parent.Add(field);
            return field;
        }
    }
}
