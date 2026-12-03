using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Text;
using UnityEngine.Networking;
#endif

namespace Webbox.Training
{
    [Serializable]
    internal sealed class LanRoom
    {
        public string id;
        public string name;
        public bool occupied;
        public bool ready;
        public bool playing;
        public int mapIndex;
        public string mapName;
        public LanFighterSelection hostFighter;
        public LanFighterSelection guestFighter;
        public int setupRevision;
        public int round;
    }

    [Serializable]
    internal sealed class LanFighterSelection
    {
        public int index;
        public string assetName;

        internal static int FindInRoster(LanFighterSelection selection, FighterSpritePack[] roster) =>
            selection != null && selection.index >= 0 && selection.index < roster.Length &&
            roster[selection.index].IdlePose != null && roster[selection.index].name == selection.assetName
                ? selection.index : -1;
    }

    [Serializable]
    internal struct LanInput
    {
        public int seq;
        public int roundRevision;
        public int direction;
        public int attack;
        public bool jump;
        public bool crouch;
        public bool guard;
        public bool punchPairHeld;

        internal bool MatchesHeld(LanInput other) =>
            direction == other.direction && crouch == other.crouch && guard == other.guard &&
            punchPairHeld == other.punchPairHeld;

        internal LanInput HeldOnly() => new()
        {
            direction = direction, crouch = crouch, guard = guard, punchPairHeld = punchPairHeld
        };
    }

    [Serializable]
    internal sealed class LanMatchFrame
    {
        public int tick;
        public TrainingFighter.NetworkPose p1;
        public TrainingFighter.NetworkPose p2;
        public TrainingArena.RoundScore score;
    }

    internal sealed class LanRoomClient
    {
        [Serializable]
        private sealed class Request
        {
            public string roomId;
            public string token;
            public string name;
            public int mapIndex;
            public string mapName;
            public LanFighterSelection fighter;
            public int setupRevision;
            public bool ready;
            public int round;
            public int ack;
            public LanInput[] inputs;
            public LanMatchFrame frame;
        }

        [Serializable]
        private sealed class Reply
        {
            public LanRoom room;
            public LanRoom[] rooms;
            public string token;
            public bool host;
            public int ack;
            public LanInput[] inputs;
            public LanMatchFrame frame;
            public string error;
            public bool gone;
        }

        private readonly MonoBehaviour runner;
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int WebboxLanRequest(string action, string body);
        [DllImport("__Internal")] private static extern string WebboxLanReceive(int request);
#else
        private readonly string endpoint;
#endif
        private string token;
        private string queuedAction;
        private Request queuedRequest;
        private bool running;
        private string leaveNotice;
        private string runningAction;
        private float nextRequest;
        private float lastReply;
        private int inputSequence;
        private int guestReceived;
        private int guestApplied;
        private LanInput guestHeld;
        private LanInput guestPrevious;
        private readonly List<LanInput> outgoing = new();
        private readonly Queue<LanInput> incoming = new();

        internal LanRoom Room { get; private set; }
        internal LanRoom[] Rooms { get; private set; } = Array.Empty<LanRoom>();
        internal bool IsHost { get; private set; }
        internal bool CommandPending => queuedAction != null ||
            (running && runningAction is not ("list" or "poll" or "sync"));
        internal string Error { get; private set; } = "";
        internal LanMatchFrame HostFrame { get; set; }
        internal LanMatchFrame RemoteFrame { get; private set; }

        internal LanRoomClient(MonoBehaviour runner, string server)
        {
            this.runner = runner;
#if !UNITY_WEBGL || UNITY_EDITOR
            if (Uri.TryCreate(server, UriKind.Absolute, out Uri address) && address.Scheme == Uri.UriSchemeHttps)
                endpoint = server.TrimEnd('/') + "/api/lan/";
#endif
        }

        internal void Create(string name) => Queue("create", new Request { name = name });
        internal void Join(string id) => Queue("join", new Request { roomId = id });
        internal void SetMap(int index, string name) => Queue("map", new Request { mapIndex = index, mapName = name });
        internal void SetFighter(int index, string assetName) => Queue("fighter", new Request
        {
            fighter = new LanFighterSelection { index = index, assetName = assetName }
        });
        internal void SetReady(bool ready) => Queue("ready", new Request { ready = ready, setupRevision = Room.setupRevision });
        internal void StartMatch() => Queue("start", new Request { setupRevision = Room.setupRevision });
        internal void ReturnToLobby() => Queue("lobby", new Request { round = Room.round });
        internal void Leave() => Queue("leave", new Request());
        internal void LeaveIncompatibleRoom(string reason)
        {
            if (CommandPending)
                return;
            leaveNotice = reason;
            Leave();
        }
        internal void Refresh() => nextRequest = 0f;

        private void Queue(string action, Request request)
        {
            if (CommandPending)
                return;
            queuedAction = action;
            queuedRequest = request;
            Error = "";
        }

        internal void BeginRound()
        {
            inputSequence = guestReceived = guestApplied = 0;
            guestHeld = guestPrevious = default;
            outgoing.Clear();
            incoming.Clear();
            HostFrame = RemoteFrame = null;
        }

        internal void SampleGuest(LanInput input)
        {
            if (input.MatchesHeld(guestPrevious) && input.attack == 0 && !input.jump)
                return;
            if (outgoing.Count >= 128)
                return;
            guestPrevious = input.HeldOnly();
            input.seq = ++inputSequence;
            outgoing.Add(input);
        }

        internal LanInput ReadGuest()
        {
            if (incoming.Count == 0)
                return guestHeld;
            LanInput current = incoming.Dequeue();
            guestHeld = current.HeldOnly();
            guestApplied = current.seq;
            return current;
        }

        internal void Tick(bool browse)
        {
            if (running)
                return;
            if (queuedAction != null)
            {
                string action = queuedAction;
                Request request = queuedRequest;
                queuedAction = null;
                queuedRequest = null;
                runner.StartCoroutine(Send(action, request));
                return;
            }

            float now = Time.unscaledTime;
            if (now < nextRequest)
                return;
            if (Room != null)
            {
                if (now - lastReply > 12f)
                {
                    ClearRoom();
                    Error = "与房间断开连接，请重新加入。";
                    return;
                }
                if (Room.playing)
                    runner.StartCoroutine(Send("sync", new Request
                    {
                        round = Room.round,
                        ack = guestApplied,
                        frame = IsHost ? HostFrame : null,
                        inputs = IsHost ? null : outgoing.ToArray()
                    }));
                else
                    runner.StartCoroutine(Send("poll", new Request()));
            }
            else if (browse)
                runner.StartCoroutine(Send("list", null));
        }

        private IEnumerator Send(string action, Request body)
        {
            running = true;
            runningAction = action;
            nextRequest = Time.unscaledTime + (action == "sync" ? 1f / 30f : action == "list" ? 1f : 0.35f);
            if (body != null && action is not ("create" or "join"))
            {
                body.roomId = Room?.id;
                body.token = token;
            }

            string json = body == null ? "" : JsonUtility.ToJson(body);
            string response = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            int handle = WebboxLanRequest(action, json);
            while ((response = WebboxLanReceive(handle)) == null)
                yield return null;
#else
            if (endpoint == null)
            {
                running = false;
                Error = "请在 Training Arena 填写受信任的 HTTPS 联机服务地址。";
                yield break;
            }
            using (var request = new UnityWebRequest(endpoint + action, body == null ? "GET" : "POST")
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 3
            })
            {
                if (body != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    request.SetRequestHeader("Content-Type", "application/json");
                }
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                    response = request.downloadHandler.text;
            }
#endif
            running = false;
            Reply reply = null;
            if (!string.IsNullOrEmpty(response))
            {
                try { reply = JsonUtility.FromJson<Reply>(response); }
                catch (ArgumentException) { }
            }
            if (reply == null)
            {
                Error = "连不上局域网服务器，请检查地址和服务。";
                if (action == "leave" && queuedAction == null)
                {
                    ClearRoom();
                    Error = leaveNotice ?? Error;
                    leaveNotice = null;
                }
                nextRequest = Time.unscaledTime + 1f;
                yield break;
            }

            lastReply = Time.unscaledTime;
            if (reply.gone || action == "leave")
            {
                ClearRoom();
                Error = leaveNotice ?? reply.error ?? "";
                leaveNotice = null;
                yield break;
            }
            if (!string.IsNullOrEmpty(reply.error))
                Error = reply.error;
            else if (action is not ("poll" or "sync"))
                Error = "";
            else if (Error == "连不上局域网服务器，请检查地址和服务。")
                Error = "";

            if (action == "list")
                Rooms = reply.rooms ?? Array.Empty<LanRoom>();
            if (!string.IsNullOrEmpty(reply.room?.id))
            {
                Room = reply.room;
                IsHost = reply.host;
            }
            if (!string.IsNullOrEmpty(reply.token))
                token = reply.token;
            if (action == "sync")
            {
                if (IsHost && reply.inputs != null)
                {
                    foreach (LanInput input in reply.inputs)
                    {
                        if (input.seq <= guestReceived)
                            continue;
                        guestReceived = input.seq;
                        incoming.Enqueue(input);
                    }
                }
                else if (!IsHost)
                {
                    outgoing.RemoveAll(input => input.seq <= reply.ack);
                    if (reply.frame != null)
                        RemoteFrame = reply.frame;
                }
            }
        }

        private void ClearRoom()
        {
            Room = null;
            token = null;
            IsHost = false;
            Rooms = Array.Empty<LanRoom>();
            BeginRound();
            Refresh();
        }
    }
}
