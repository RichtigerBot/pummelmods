"""Live 3D preview: a small local web server (127.0.0.1 only) that serves the viewer page (tools/viewer/), the
preview model (GLB from blender_export.py in "viewer" mode) and the current look as JSON. The converter window
changes the look; the page fetches it by long polling and applies it without a new Blender run.
"""
from __future__ import annotations

import json
import mimetypes
import os
import posixpath
import secrets
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

HERE = os.path.dirname(os.path.abspath(__file__))
STATIC = os.path.join(HERE, "viewer")
mimetypes.add_type("text/javascript", ".js")


def viewer_state(spec: dict) -> dict:
    """What the viewer needs from a build spec: per mesh and material slot hidden / discarded UV tiles / hue shift /
    colour, and the blendshape weights (0–100, by FBX index and by name)."""
    meshes = {}
    for mesh, m in spec.get("meshes", {}).items():
        slots = {}
        for name, s in m.get("slots", {}).items():
            slots[name] = {
                "hidden": bool(s.get("hidden")),
                "tiles": [list(t) for t in s.get("discard_tiles", [])],
                "uv": int(s.get("discard_uv", 0)),
                "hue": float(s.get("hue_shift", 0.0)),
                "color": [float(c) for c in (s.get("color") or [1, 1, 1])[:3]],
            }
        meshes[mesh] = {
            "slots": slots,
            "shapesByIndex": {str(k): float(v) for k, v in m.get("blendshapes_by_index", {}).items()},
            "shapesByName": {str(k): float(v) for k, v in m.get("blendshapes_by_name", {}).items()},
        }
    inactive = [mesh for mesh, m in spec.get("meshes", {}).items() if not m.get("active", True)]
    return {"meshes": meshes, "remove": list(spec.get("remove_meshes", [])) + inactive}


class ViewerServer:
    """Serves the viewer under http://127.0.0.1:<port>/<token>/ (the random token keeps other local pages out)."""

    def __init__(self, texts: dict | None = None, port: int = 0):
        self.token = secrets.token_urlsafe(12)
        self.texts = texts or {}
        self.cond = threading.Condition()
        self.version = 0
        self.model_path: str | None = None
        self.model_key: str | None = None
        self.state: dict | None = None
        self.message = ""
        server = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *a):  # quiet
                pass

            def do_GET(self):
                server._handle(self)

        self.httpd = ThreadingHTTPServer(("127.0.0.1", port), Handler)
        self.httpd.daemon_threads = True
        self.thread = threading.Thread(target=self.httpd.serve_forever, daemon=True)
        self.thread.start()

    @property
    def url(self) -> str:
        return f"http://127.0.0.1:{self.httpd.server_address[1]}/{self.token}/"

    def close(self):
        self.httpd.shutdown()
        self.httpd.server_close()

    def _bump(self, **kw):
        with self.cond:
            for k, v in kw.items():
                setattr(self, k, v)
            self.version += 1
            self.cond.notify_all()

    def set_model(self, path: str | None, key: str | None = None):
        self._bump(model_path=path, model_key=(key or (os.path.basename(path) if path else None)))

    def set_state(self, state: dict | None):
        self._bump(state=state)

    def set_message(self, text: str):
        self._bump(message=text)

    def snapshot(self) -> dict:
        with self.cond:
            return {"version": self.version, "model": self.model_key, "state": self.state, "message": self.message,
                    "texts": self.texts}

    def wait(self, since: int, timeout: float = 15.0) -> dict:
        with self.cond:
            self.cond.wait_for(lambda: self.version != since, timeout)
        return self.snapshot()

    # ------------------------------------------------------------ HTTP
    def _handle(self, h: BaseHTTPRequestHandler):
        parts = urlsplit(h.path)
        prefix = f"/{self.token}/"
        if not parts.path.startswith(prefix):
            return self._send(h, 404, b"not found", "text/plain")
        rel = parts.path[len(prefix):] or "index.html"
        if rel == "state":
            try:
                since = int(parse_qs(parts.query).get("since", ["-1"])[0])
            except ValueError:
                since = -1
            data = self.wait(since) if since >= 0 else self.snapshot()
            return self._send(h, 200, json.dumps(data, ensure_ascii=False).encode("utf-8"), "application/json")
        if rel == "model.glb":
            with self.cond:
                path = self.model_path
            if not path or not os.path.isfile(path):
                return self._send(h, 404, b"no model", "text/plain")
            return self._send_file(h, path, "model/gltf-binary")
        path = safe_static(rel)
        if not path:
            return self._send(h, 404, b"not found", "text/plain")
        return self._send_file(h, path, mimetypes.guess_type(path)[0] or "application/octet-stream")

    @staticmethod
    def _send(h, code: int, body: bytes, ctype: str):
        try:
            h.send_response(code)
            h.send_header("Content-Type", ctype)
            h.send_header("Content-Length", str(len(body)))
            h.send_header("Cache-Control", "no-store")
            h.end_headers()
            h.wfile.write(body)
        except (BrokenPipeError, ConnectionResetError):
            pass

    @staticmethod
    def _send_file(h, path: str, ctype: str):
        try:
            size = os.path.getsize(path)
            h.send_response(200)
            h.send_header("Content-Type", ctype)
            h.send_header("Content-Length", str(size))
            h.send_header("Cache-Control", "no-store")
            h.end_headers()
            with open(path, "rb") as f:
                while True:
                    chunk = f.read(1 << 20)
                    if not chunk:
                        break
                    h.wfile.write(chunk)
        except (BrokenPipeError, ConnectionResetError):
            pass


def safe_static(rel: str, root: str = STATIC) -> str | None:
    """Path of a file below the viewer folder, or None (no '..', no absolute paths)."""
    norm = posixpath.normpath("/" + rel.replace("\\", "/")).lstrip("/")
    if not norm or norm.startswith(".."):
        return None
    path = os.path.join(root, *norm.split("/"))
    if not os.path.realpath(path).startswith(os.path.realpath(root) + os.sep) or not os.path.isfile(path):
        return None
    return path


class LiveState:
    """Recomputes the look in a background thread whenever the window changes toggles or hidden parts. Only the newest
    request counts; the parsed project files are kept (avatar_spec.SpecBuilder), so an update takes milliseconds."""

    def __init__(self, server: ViewerServer, log=print):
        self.server = server
        self.log = log
        self.cond = threading.Condition()
        self.pending: dict | None = None
        self.builder = None
        threading.Thread(target=self._run, daemon=True).start()

    def update(self, cfg: dict):
        with self.cond:
            self.pending = cfg
            self.cond.notify()

    def _run(self):
        from avatar_spec import SpecBuilder  # noqa: PLC0415
        while True:
            with self.cond:
                self.cond.wait_for(lambda: self.pending is not None)
                cfg, self.pending = self.pending, None
            try:
                if self.builder is None or self.builder.project != cfg["project"]:
                    self.builder = SpecBuilder(cfg["project"])
                self.server.set_state(viewer_state(self.builder.build(cfg)))
            except Exception as e:  # noqa: BLE001  the preview must not break the window
                self.log(f"3D preview: {type(e).__name__}: {e}")
