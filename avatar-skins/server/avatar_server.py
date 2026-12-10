"""File store for Avatar Skins: avatars are downloaded from here instead of slowly over Steam P2P.

Files are addressed by their SHA-256 (the same checksum the mod announces in the lobby), so a file can never be
swapped unnoticed and the host's approval keeps applying to exactly that file. The server knows nothing about
approvals; it only stores and serves files. Upload and download need the group token, because the avatars are
licensed models that are only shared within the group.

    HEAD/GET /v1/avatars/<sha256>   file (Range "bytes=N-" for resuming)
    PUT      /v1/avatars/<sha256>   upload (checked: size, glTF, checksum, triangles)
    GET      /v1/health             status (no token needed)

Python standard library only. Configuration via environment variables (see env.example).
"""
from __future__ import annotations

import hashlib
import hmac
import json
import os
import re
import struct
import sys
import threading
import time
from dataclasses import dataclass, field
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

AVATAR_PATH = re.compile(r"^/v1/avatars/([0-9a-f]{64})$")
STEAM_ID = re.compile(r"^\d{1,20}$")
CHUNK = 1 << 16


@dataclass
class Config:
    data_dir: str
    token: str
    max_bytes: int = 40 * 1024 * 1024
    max_total: int = 5 * 1024 ** 3
    max_triangles: int = 300_000
    uploads_per_day: int = 20
    keep_days: int = 90

    @staticmethod
    def from_env(env=os.environ) -> "Config":
        def num(name, default, cast=int):
            v = env.get(name, "").strip()
            return cast(v) if v else default
        return Config(
            data_dir=env.get("AVS_DATA", "/data"),
            token=env.get("AVS_TOKEN", ""),
            max_bytes=num("AVS_MAX_MB", 40) * 1024 * 1024,
            max_total=int(num("AVS_MAX_TOTAL_GB", 5.0, float) * 1024 ** 3),
            max_triangles=num("AVS_MAX_TRIANGLES", 300_000),
            uploads_per_day=num("AVS_UPLOADS_PER_DAY", 20),
            keep_days=num("AVS_KEEP_DAYS", 90),
        )


def glb_triangles(head: bytes) -> int:
    """Triangle count from the JSON chunk of a glb (indexed or not, mode 4 = triangles only)."""
    if len(head) < 20 or head[:4] != b"glTF":
        raise ValueError("not a glb file")
    length, ctype = struct.unpack_from("<II", head, 12)
    if ctype != 0x4E4F534A or 20 + length > len(head):
        raise ValueError("glb without JSON chunk")
    js = json.loads(head[20:20 + length].decode("utf-8"))
    acc = js.get("accessors", [])
    tris = 0
    for mesh in js.get("meshes", []):
        for p in mesh.get("primitives", []):
            if p.get("mode", 4) != 4:
                continue
            src = p.get("indices", p.get("attributes", {}).get("POSITION"))
            if isinstance(src, int) and 0 <= src < len(acc):
                tris += int(acc[src].get("count", 0)) // 3
    return tris


@dataclass
class Store:
    cfg: Config
    _lock: threading.Lock = field(default_factory=threading.Lock)
    _uploads: dict = field(default_factory=dict)  # steam id / address -> [timestamps]

    def __post_init__(self):
        os.makedirs(self.tmp_dir, exist_ok=True)

    @property
    def tmp_dir(self) -> str:
        return os.path.join(self.cfg.data_dir, "tmp")

    def path(self, sha: str) -> str:
        return os.path.join(self.cfg.data_dir, sha + ".vrm")

    def files(self) -> list[str]:
        return [os.path.join(self.cfg.data_dir, f) for f in os.listdir(self.cfg.data_dir) if f.endswith(".vrm")]

    def total(self) -> int:
        return sum(os.path.getsize(f) for f in self.files())

    def allow_upload(self, who: str, now: float) -> bool:
        with self._lock:
            recent = [t for t in self._uploads.get(who, []) if now - t < 86400]
            if len(recent) >= self.cfg.uploads_per_day:
                self._uploads[who] = recent
                return False
            recent.append(now)
            self._uploads[who] = recent
            return True

    def cleanup(self, now: float | None = None) -> int:
        """Delete avatars not downloaded for keep_days (mtime = last download) and leftover temp files."""
        now = time.time() if now is None else now
        removed = 0
        for f in self.files():
            if now - os.path.getmtime(f) > self.cfg.keep_days * 86400:
                os.remove(f)
                removed += 1
        for f in os.listdir(self.tmp_dir):
            p = os.path.join(self.tmp_dir, f)
            if now - os.path.getmtime(p) > 3600:
                os.remove(p)
        return removed


class Handler(BaseHTTPRequestHandler):
    server_version = "AvatarSkinsStore/1"
    store: Store  # set by make_server

    # ------------------------------------------------------------------ helpers

    def log_message(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (time.strftime("%Y-%m-%d %H:%M:%S"), fmt % args))

    def _reply(self, code: int, body: dict | None = None):
        data = json.dumps(body).encode() if body is not None else b""
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        if data and self.command != "HEAD":
            self.wfile.write(data)

    def _authorized(self) -> bool:
        got = self.headers.get("Authorization", "")
        want = "Bearer " + self.store.cfg.token
        return bool(self.store.cfg.token) and hmac.compare_digest(got.encode(), want.encode())

    def _who(self) -> str:
        sid = self.headers.get("X-Steam-Id", "")
        return sid if STEAM_ID.match(sid) else self.client_address[0]

    def _sha(self) -> str | None:
        m = AVATAR_PATH.match(self.path.split("?", 1)[0])
        return m.group(1) if m else None

    # ------------------------------------------------------------------ methods

    def do_GET(self):
        if self.path == "/v1/health":
            return self._reply(200, {"ok": True, "files": len(self.store.files())})
        self._serve(send_body=True)

    def do_HEAD(self):
        self._serve(send_body=False)

    def _serve(self, send_body: bool):
        sha = self._sha()
        if sha is None:
            return self._reply(404, {"error": "not found"})
        if not self._authorized():
            return self._reply(401, {"error": "token missing or wrong"})
        path = self.store.path(sha)
        if not os.path.isfile(path):
            return self._reply(404, {"error": "unknown avatar"})
        size = os.path.getsize(path)
        start = 0
        rng = re.match(r"^bytes=(\d+)-$", self.headers.get("Range", ""))
        if rng:
            start = int(rng.group(1))
            if start >= size:
                self.send_response(416)
                self.send_header("Content-Range", f"bytes */{size}")
                self.send_header("Content-Length", "0")
                self.end_headers()
                return
        self.send_response(206 if start else 200)
        self.send_header("Content-Type", "model/gltf-binary")
        self.send_header("Content-Length", str(size - start))
        self.send_header("Accept-Ranges", "bytes")
        if start:
            self.send_header("Content-Range", f"bytes {start}-{size - 1}/{size}")
        self.end_headers()
        if not send_body:
            return
        os.utime(path, None)  # last download, for cleanup
        with open(path, "rb") as f:
            f.seek(start)
            while True:
                b = f.read(CHUNK)
                if not b:
                    break
                self.wfile.write(b)

    def do_PUT(self):
        sha = self._sha()
        if sha is None:
            return self._reply(404, {"error": "not found"})
        self.close_connection = True  # the body may stay unread on errors
        if not self._authorized():
            return self._reply(401, {"error": "token missing or wrong"})
        cfg = self.store.cfg
        length = self.headers.get("Content-Length")
        if length is None or not length.isdigit():
            return self._reply(411, {"error": "Content-Length needed"})
        length = int(length)
        if length > cfg.max_bytes:
            return self._reply(413, {"error": f"larger than {cfg.max_bytes // 1048576} MB"})
        path = self.store.path(sha)
        if os.path.isfile(path):
            return self._reply(200, {"status": "exists"})
        if self.store.total() + length > cfg.max_total:
            return self._reply(507, {"error": "server storage full"})
        who = self._who()
        if not self.store.allow_upload(who, time.time()):
            return self._reply(429, {"error": f"more than {cfg.uploads_per_day} uploads per day"})
        tmp = os.path.join(self.store.tmp_dir, f"{sha}.{threading.get_ident()}.part")
        h = hashlib.sha256()
        head = bytearray()
        try:
            with open(tmp, "wb") as out:
                left = length
                while left > 0:
                    b = self.rfile.read(min(CHUNK, left))
                    if not b:
                        raise ConnectionError("upload incomplete")
                    left -= len(b)
                    h.update(b)
                    if len(head) < 4 * 1024 * 1024:
                        head += b[:4 * 1024 * 1024 - len(head)]
                    out.write(b)
            if h.hexdigest() != sha:
                return self._reply(422, {"error": "checksum does not match"})
            try:
                tris = glb_triangles(bytes(head))
            except (ValueError, UnicodeDecodeError, json.JSONDecodeError, struct.error) as e:
                return self._reply(422, {"error": f"not a VRM/glb file ({e})"})
            if tris > cfg.max_triangles:
                return self._reply(422, {"error": f"{tris} triangles, limit {cfg.max_triangles}"})
            os.replace(tmp, path)
            self.log_message("upload %s… %d KB, %d triangles, from %s", sha[:12], length // 1024, tris, who)
            return self._reply(201, {"status": "stored", "triangles": tris})
        except ConnectionError as e:
            self.log_message("upload %s… aborted: %s", sha[:12], e)
        finally:
            if os.path.exists(tmp):
                os.remove(tmp)


def make_server(cfg: Config, host: str = "0.0.0.0", port: int = 8080) -> ThreadingHTTPServer:
    if not cfg.token or len(cfg.token) < 16:
        raise SystemExit("AVS_TOKEN must be set (at least 16 characters).")
    os.makedirs(cfg.data_dir, exist_ok=True)
    store = Store(cfg)
    handler = type("BoundHandler", (Handler,), {"store": store})
    srv = ThreadingHTTPServer((host, port), handler)
    srv.daemon_threads = True
    srv.store = store
    return srv


def main():
    cfg = Config.from_env()
    port = int(os.environ.get("AVS_PORT", "8080"))
    srv = make_server(cfg, port=port)

    def janitor():
        while True:
            try:
                n = srv.store.cleanup()
                if n:
                    print(f"cleanup: {n} old avatars removed", file=sys.stderr, flush=True)
            except OSError as e:
                print(f"cleanup failed: {e}", file=sys.stderr, flush=True)
            time.sleep(3600)

    threading.Thread(target=janitor, daemon=True).start()
    print(f"Avatar store on port {port}, data {cfg.data_dir}, {len(srv.store.files())} files", file=sys.stderr, flush=True)
    srv.serve_forever()


if __name__ == "__main__":
    main()
