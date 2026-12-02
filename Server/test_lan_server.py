import time
import unittest

from lan_server import Rooms, TIMEOUT


class LanRoomsTest(unittest.TestCase):
    def setUp(self):
        self.rooms = Rooms()
        host = self.rooms.dispatch("create", {"name": "夜市约战"})
        self.room_id = host["room"]["id"]
        self.host = host["token"]

    def call(self, action, token=None, **fields):
        return self.rooms.dispatch(action, {"roomId": self.room_id, "token": token, **fields})

    def started(self):
        guest = self.call("join")["token"]
        self.call("map", self.host, mapIndex=1, mapName="校园广场")
        self.call("ready", guest, ready=True)
        return guest, self.call("start", self.host)["room"]["round"]

    def test_room_lobby_and_map_permissions(self):
        entry = self.rooms.dispatch("list", {})["rooms"][0]
        self.assertEqual(entry["name"], "夜市约战")
        self.assertNotIn("token", entry)
        self.assertFalse(entry["occupied"])
        self.assertTrue(self.call("start", self.host)["error"])

        guest = self.call("join")["token"]
        self.assertTrue(self.call("join")["error"])
        self.assertTrue(self.call("map", guest, mapIndex=1, mapName="校园广场")["error"])
        self.assertEqual(self.call("map", self.host, mapIndex=1, mapName="校园广场")["room"]["mapIndex"], 1)
        self.call("ready", guest, ready=True)
        changed = self.call("map", self.host, mapIndex=0, mapName="夜市屋顶")
        self.assertFalse(changed["room"]["ready"])
        self.assertTrue(self.call("start", self.host)["error"])
        self.call("ready", guest, ready=True)
        self.assertTrue(self.call("start", self.host)["room"]["playing"])
        stopped = self.call("lobby", self.host)["room"]
        self.assertFalse(stopped["playing"])
        self.assertFalse(stopped["ready"])
        self.assertTrue(stopped["occupied"])

    def test_guest_returns_to_lobby_without_leaving(self):
        guest, round_id = self.started()
        self.assertTrue(self.call("lobby", guest, round=round_id - 1)["error"])
        self.assertTrue(self.call("poll", self.host)["room"]["playing"])

        stopped = self.call("lobby", guest, round=round_id)["room"]
        self.assertFalse(stopped["playing"])
        self.assertFalse(stopped["ready"])
        self.assertTrue(stopped["occupied"])
        self.assertEqual(self.call("poll", self.host)["room"], stopped)
        self.assertEqual(self.call("poll", guest)["room"], stopped)

    def test_inputs_retry_and_game_state_relay(self):
        guest, round_id = self.started()
        edge = {"seq": 1, "direction": -1, "attack": 2}
        self.call("sync", guest, round=round_id, inputs=[edge])
        self.call("sync", guest, round=round_id, inputs=[edge])
        frame = {"tick": 42, "p1": {"health": 80}, "p2": {"health": 100}}
        received = self.call("sync", self.host, round=round_id, frame=frame)
        self.assertEqual(received["inputs"], [edge])
        self.assertEqual(self.call("sync", guest, round=round_id)["frame"], frame)
        self.assertEqual(self.call("sync", self.host, round=round_id, ack=1)["inputs"], [])
        self.call("lobby", self.host)
        self.call("ready", guest, ready=True)
        next_round = self.call("start", self.host)["room"]["round"]
        self.assertGreater(next_round, round_id)
        self.call("sync", guest, round=round_id, inputs=[edge])
        self.assertEqual(self.call("sync", self.host, round=next_round)["inputs"], [])

    def test_departure_and_expiration(self):
        guest, _ = self.started()
        self.call("leave", guest)
        self.assertFalse(self.call("poll", self.host)["room"]["occupied"])
        self.assertFalse(self.call("poll", self.host)["room"]["playing"])
        guest = self.call("join")["token"]
        self.rooms.rooms[self.room_id].guest_seen = time.monotonic() - TIMEOUT - 1
        self.assertTrue(self.call("poll", guest)["gone"])
        self.rooms.rooms[self.room_id].host_seen = time.monotonic() - TIMEOUT - 1
        self.assertEqual(self.rooms.dispatch("list", {})["rooms"], [])


if __name__ == "__main__":
    unittest.main()
