import hashlib
import http.client
import json
import os
import struct
import sys
import tempfile
import threading
import time
import unittest

sys.path.insert(0, os.path.dirname(__file__))
from avatar_server import Config, glb_triangles, make_server  # noqa: E402

TOKEN = "test-token-0123456789"


def glb(triangles: int = 2, pad: int = 0) -> bytes:
    """Small glb with one indexed triangle primitive."""
    js = {"asset": {"version": "2.0"}, "accessors": [{"count": triangles * 3}],
          "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "indices": 0},
                                     {"attributes": {"POSITION": 0}, "mode": 1}]}]}
    j = json.dumps(js).encode()
    j += b" " * (-len(j) % 4)
    body = struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", pad, 0x004E4942) + b"\0" * pad
    return b"glTF" + struct.pack("<II", 2, 12 + len(body)) + body


class ServerTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        cfg = Config(data_dir=self.dir.name, token=TOKEN, max_bytes=64 * 1024, max_total=200 * 1024,
                     max_triangles=1000, uploads_per_day=3)
        self.srv = make_server(cfg, "127.0.0.1", 0)
        self.port = self.srv.server_address[1]
        threading.Thread(target=self.srv.serve_forever, daemon=True).start()

    def tearDown(self):
        self.srv.shutdown()
        self.srv.server_close()
        self.dir.cleanup()

    def req(self, method, path, body=None, token=TOKEN, headers=None):
        c = http.client.HTTPConnection("127.0.0.1", self.port, timeout=5)
        h = dict(headers or {})
        if token:
            h["Authorization"] = "Bearer " + token
        c.request(method, path, body=body, headers=h)
        r = c.getresponse()
        data = r.read()
        c.close()
        return r.status, data, r

    def put(self, data, sha=None, **kw):
        sha = sha or hashlib.sha256(data).hexdigest()
        return self.req("PUT", f"/v1/avatars/{sha}", data, headers={"X-Steam-Id": "76561198000000001"}, **kw)

    def test_upload_then_download(self):
        data = glb(5, pad=1000)
        sha = hashlib.sha256(data).hexdigest()
        self.assertEqual(self.req("HEAD", f"/v1/avatars/{sha}")[0], 404)
        status, body, _ = self.put(data)
        self.assertEqual(status, 201, body)
        self.assertEqual(json.loads(body)["triangles"], 5)
        self.assertEqual(self.put(data)[0], 200)  # already there
        status, got, r = self.req("GET", f"/v1/avatars/{sha}")
        self.assertEqual((status, got), (200, data))
        self.assertEqual(r.getheader("Content-Type"), "model/gltf-binary")
        status, part, r = self.req("GET", f"/v1/avatars/{sha}", headers={"Range": "bytes=100-"})
        self.assertEqual((status, part), (206, data[100:]))
        self.assertEqual(r.getheader("Content-Range"), f"bytes 100-{len(data) - 1}/{len(data)}")
        self.assertEqual(self.req("GET", f"/v1/avatars/{sha}", headers={"Range": f"bytes={len(data)}-"})[0], 416)
        self.assertEqual(self.req("HEAD", f"/v1/avatars/{sha}")[0], 200)

    def test_token_needed(self):
        data = glb()
        sha = hashlib.sha256(data).hexdigest()
        self.assertEqual(self.put(data, token=None)[0], 401)
        self.assertEqual(self.put(data, token="wrong-token-0123456789")[0], 401)
        self.assertEqual(self.put(data)[0], 201)
        self.assertEqual(self.req("GET", f"/v1/avatars/{sha}", token=None)[0], 401)
        status, body, _ = self.req("GET", "/v1/health", token=None)
        self.assertEqual((status, json.loads(body)), (200, {"ok": True, "files": 1}))

    def test_rejects_bad_uploads(self):
        data = glb()
        self.assertEqual(self.put(data, sha="0" * 64)[0], 422)  # checksum
        not_glb = b"x" * 100
        self.assertEqual(self.put(not_glb)[0], 422)
        self.assertEqual(self.put(glb(2000))[0], 422)  # too many triangles
        self.assertEqual(self.put(glb(1, pad=70 * 1024))[0], 413)  # too large
        self.assertEqual(self.req("PUT", "/v1/avatars/xyz", b"a")[0], 404)
        self.assertEqual(os.listdir(os.path.join(self.dir.name, "tmp")), [])
        self.assertEqual([f for f in os.listdir(self.dir.name) if f.endswith(".vrm")], [])

    def test_limits_per_day_and_total(self):
        for i in range(3):
            self.assertEqual(self.put(glb(1, pad=4 * i))[0], 201)
        self.assertEqual(self.put(glb(1, pad=100))[0], 429)

    def test_storage_full(self):
        self.srv.store.cfg.uploads_per_day = 100
        for i in range(3):
            self.assertEqual(self.put(glb(1, pad=60 * 1024 + 4 * i))[0], 201)
        self.assertEqual(self.put(glb(1, pad=60 * 1024 + 40))[0], 507)

    def test_cleanup_removes_unused(self):
        data = glb()
        self.put(data)
        path = os.path.join(self.dir.name, hashlib.sha256(data).hexdigest() + ".vrm")
        old = time.time() - 100 * 86400
        os.utime(path, (old, old))
        self.assertEqual(self.srv.store.cleanup(), 1)
        self.assertFalse(os.path.exists(path))

    def test_download_refreshes_age(self):
        data = glb()
        sha = hashlib.sha256(data).hexdigest()
        self.put(data)
        path = os.path.join(self.dir.name, sha + ".vrm")
        old = time.time() - 100 * 86400
        os.utime(path, (old, old))
        self.req("GET", f"/v1/avatars/{sha}")
        self.assertEqual(self.srv.store.cleanup(), 0)


class HelperTests(unittest.TestCase):
    def test_triangles(self):
        self.assertEqual(glb_triangles(glb(7)), 7)
        with self.assertRaises(ValueError):
            glb_triangles(b"nope" * 10)

    def test_config_from_env(self):
        c = Config.from_env({"AVS_TOKEN": "t", "AVS_MAX_MB": "10", "AVS_MAX_TOTAL_GB": "0.5", "AVS_DATA": "/x"})
        self.assertEqual((c.token, c.max_bytes, c.max_total, c.data_dir), ("t", 10 * 1048576, 1024 ** 3 // 2, "/x"))

    def test_short_token_refused(self):
        with self.assertRaises(SystemExit):
            make_server(Config(data_dir=tempfile.gettempdir(), token="short"), "127.0.0.1", 0)


if __name__ == "__main__":
    unittest.main()
