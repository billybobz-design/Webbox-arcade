#!/usr/bin/env python3
"""Serve the Webbox Web build and its LAN rooms on one HTTP origin."""

import argparse
import json
import secrets
import threading
import time
from dataclasses import dataclass, field
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit


TIMEOUT = 15
API = "/api/lan/"


@dataclass
class Room:
    name: str
    host: str = field(default_factory=lambda: secrets.token_urlsafe(24))
    guest: str = ""
    host_seen: float = field(default_factory=time.monotonic)
    guest_seen: float = 0
    ready: bool = False
    map_index: int = -1
    map_name: str = ""
    host_fighter: dict | None = None
    guest_fighter: dict | None = None
    setup_revision: int = 0
    playing: bool = False
    round: int = 0
    inputs: list = field(default_factory=list)
    last_input: int = 0
    frame: dict | None = None

    def summary(self, room_id):
        return dict(id=room_id, name=self.name, occupied=bool(self.guest), ready=self.ready,
                    playing=self.playing, mapIndex=self.map_index, mapName=self.map_name,
                    hostFighter=self.host_fighter, guestFighter=self.guest_fighter,
                    setupRevision=self.setup_revision, round=self.round)

    def change_setup(self):
        self.ready = False
        self.setup_revision += 1

    def stop(self):
        self.change_setup()
        self.playing = False
        self.inputs.clear()
        self.last_input = 0
        self.frame = None

    def drop_guest(self):
        self.guest = ""
        self.guest_fighter = None
        self.stop()


class Rooms:
    def __init__(self):
        self.rooms = {}
        self.lock = threading.Lock()

    def dispatch(self, action, data):
        with self.lock:
            now = time.monotonic()
            for room_id, room in list(self.rooms.items()):
                if now - room.host_seen > TIMEOUT:
                    del self.rooms[room_id]
                elif room.guest and now - room.guest_seen > TIMEOUT:
                    room.drop_guest()
            return self._dispatch(action, data, now)

    def _dispatch(self, action, data, now):
        if action == "list":
            return dict(rooms=[r.summary(k) for k, r in self.rooms.items()])

        room_id = data.get("roomId")
        if action == "create":
            name = data.get("name")
            if not isinstance(name, str) or not 1 <= len(name.strip()) <= 24:
                return dict(error="请输入 1 到 24 个字符的房间名。")
            if any(not ch.isprintable() for ch in name):
                return dict(error="房间名中含有不可显示的字符。")
            if len(self.rooms) >= 64:
                return dict(error="房间数量已达上限。")
            room_id = secrets.token_hex(3).upper()
            while room_id in self.rooms:
                room_id = secrets.token_hex(3).upper()
            room = self.rooms[room_id] = Room(name.strip())
            return dict(room=room.summary(room_id), token=room.host, host=True)

        room = self.rooms.get(room_id) if isinstance(room_id, str) else None
        if room is None:
            return dict(error="房间已经关闭。", gone=True)
        if action == "join":
            if room.guest or room.playing:
                return dict(error="这个房间已满或正在对战。")
            room.guest = secrets.token_urlsafe(24)
            room.guest_seen = now
            return dict(room=room.summary(room_id), token=room.guest, host=False)

        token = data.get("token")
        host = token == room.host
        if not host and (not room.guest or token != room.guest):
            return dict(error="你已离开这个房间。", gone=True)
        if host:
            room.host_seen = now
        else:
            room.guest_seen = now

        error = ""
        if action == "leave":
            if host:
                del self.rooms[room_id]
            else:
                room.drop_guest()
            return {}
        if action == "map" and host and not room.playing:
            index, name = data.get("mapIndex"), data.get("mapName")
            if type(index) is not int or not 0 <= index < 64 or not isinstance(name, str) or not 1 <= len(name) <= 40:
                error = "地图不可用，请重新选择。"
            else:
                if (index, name) != (room.map_index, room.map_name):
                    room.change_setup()
                room.map_index, room.map_name = index, name
        elif action == "fighter" and not room.playing:
            choice = data.get("fighter")
            index = choice.get("index") if isinstance(choice, dict) else None
            name = choice.get("assetName") if isinstance(choice, dict) else None
            if (type(index) is not int or not 0 <= index <= 2**31 - 1 or
                    not isinstance(name, str) or not 1 <= len(name) <= 128 or
                    not name.strip() or not name.isprintable()):
                error = "角色不可用，请重新选择。"
            else:
                choice = {"index": index, "assetName": name}
                current = room.host_fighter if host else room.guest_fighter
                if choice != current:
                    room.change_setup()
                    if host:
                        room.host_fighter = choice
                    else:
                        room.guest_fighter = choice
        elif action == "ready" and not host and not room.playing:
            if data.get("ready") is not True:
                room.ready = False
            elif room.map_index < 0 or room.host_fighter is None or room.guest_fighter is None:
                error = "请先选定地图，并等双方选好角色。"
            elif data.get("setupRevision") != room.setup_revision:
                error = "房间设置已更新，请确认后重新准备。"
            else:
                room.ready = True
        elif action == "start" and host and not room.playing:
            if (not room.guest or not room.ready or room.map_index < 0 or
                    room.host_fighter is None or room.guest_fighter is None):
                error = "请选定地图和双方角色，并等玩家二准备。"
            elif data.get("setupRevision") != room.setup_revision:
                error = "房间设置已更新，请确认后再开始。"
            else:
                room.stop()
                room.playing = True
                room.round += 1
        elif action == "lobby" and (host or (room.playing and data.get("round") == room.round)):
            room.stop()
        elif action == "sync" and room.playing and data.get("round") == room.round:
            if host:
                ack = data.get("ack", 0)
                if type(ack) is int and 0 <= ack <= room.last_input:
                    room.inputs = [value for value in room.inputs if value["seq"] > ack]
                frame = data.get("frame")
                if isinstance(frame, dict):
                    room.frame = frame
            else:
                inputs = data.get("inputs")
                if isinstance(inputs, list):
                    for value in inputs[:128]:
                        if not isinstance(value, dict) or type(value.get("seq")) is not int:
                            continue
                        seq = value["seq"]
                        if seq != room.last_input + 1 or len(room.inputs) >= 128:
                            continue
                        room.inputs.append(value)
                        room.last_input = seq
        elif action not in {"poll", "sync"}:
            error = "现在不能执行这项操作。"

        return dict(room=room.summary(room_id), host=host, error=error,
                    ack=room.last_input if room.playing else 0,
                    inputs=room.inputs.copy() if host and room.playing else [],
                    frame=room.frame if room.playing and not host else None)


class WebboxHandler(SimpleHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map, ".wasm": "application/wasm",
                      ".data": "application/octet-stream"}
    rooms = Rooms()

    def do_GET(self):
        path = urlsplit(self.path).path
        if path.startswith(API):
            if path == API + "list":
                self.reply(self.rooms.dispatch("list", {}))
            else:
                self.reply(dict(error="接口不存在。"), 404)
            return
        super().do_GET()

    def do_POST(self):
        action = urlsplit(self.path).path.removeprefix(API)
        if not self.path.startswith(API) or action not in {
            "create", "join", "map", "fighter", "ready", "start", "lobby", "leave", "poll", "sync"
        }:
            self.reply(dict(error="接口不存在。"), 404)
            return
        try:
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 32768:
                raise ValueError("invalid size")
            data = json.loads(self.rfile.read(size))
            if not isinstance(data, dict):
                raise ValueError("expected object")
        except (ValueError, UnicodeError):
            self.close_connection = True
            self.reply(dict(error="请求格式不正确。"), 400)
            return
        self.reply(self.rooms.dispatch(action, data))

    def reply(self, body, status=200):
        encoded = json.dumps(body, ensure_ascii=False, separators=(",", ":")).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(encoded)))
        self.end_headers()
        try:
            self.wfile.write(encoded)
        except (BrokenPipeError, ConnectionResetError):
            pass

    def log_message(self, format, *args):
        if not self.path.startswith(API):
            super().log_message(format, *args)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bind", default="0.0.0.0")
    parser.add_argument("--port", type=int, default=8080)
    parser.add_argument("--directory", type=Path,
                        default=Path(__file__).resolve().parents[1] / "Builds" / "Web")
    opts = parser.parse_args()
    handler = partial(WebboxHandler, directory=str(opts.directory.resolve()))
    with ThreadingHTTPServer((opts.bind, opts.port), handler) as server:
        print(f"Webbox LAN listening on {opts.bind}:{server.server_address[1]}", flush=True)
        server.serve_forever()
