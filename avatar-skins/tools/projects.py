"""Find VRChat avatar projects (Unity) on this computer. Read-only.

Sources, merged (duplicate paths once):
- VRChat Creator Companion / ALCOM: settings.json ("userProjects") and vcc.liteDb (paths via text search)
- Unity Hub: projects-v1.json
- extra folders (argument/setting): Unity projects up to three levels deep
- on Linux/macOS also mounted Windows drives (dual boot): their VCC/Hub lists,
  Windows paths (C:\\...) are mapped to the mount point

A VRChat avatar project is a Unity project with the avatar SDK (com.vrchat.avatars in
Packages/vpm-manifest.json or Packages/manifest.json, or the old SDK under Assets/VRCSDK).

  python3 projects.py [--dir FOLDER ...] [--all]
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import re
import sys
import time

AVATAR_PACKAGE = "com.vrchat.avatars"


def home() -> str:
    return os.path.expanduser("~")


def is_unity_project(path: str) -> bool:
    return os.path.isdir(os.path.join(path, "Assets")) and os.path.isdir(os.path.join(path, "ProjectSettings"))


def is_avatar_project(path: str) -> bool:
    for f in ("vpm-manifest.json", "manifest.json"):
        p = os.path.join(path, "Packages", f)
        try:
            with open(p, encoding="utf-8", errors="ignore") as fh:
                if AVATAR_PACKAGE in fh.read():
                    return True
        except OSError:
            pass
    return os.path.isdir(os.path.join(path, "Assets", "VRCSDK")) or \
        os.path.isdir(os.path.join(path, "Packages", AVATAR_PACKAGE))


def unity_version(path: str) -> str:
    try:
        with open(os.path.join(path, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8", errors="ignore") as f:
            m = re.search(r"m_EditorVersion:\s*(\S+)", f.read())
            return m.group(1) if m else ""
    except OSError:
        return ""


def modified(path: str) -> float:
    best = 0.0
    for sub in ("Assets", "ProjectSettings", "Packages"):
        try:
            best = max(best, os.path.getmtime(os.path.join(path, sub)))
        except OSError:
            pass
    return best


# ------------------------------------------------------------------ list locations

def registry_dirs(user_root: str | None = None, platform: str | None = None) -> dict[str, list[str]]:
    """Folders with the project lists. user_root = user folder (default: own)."""
    platform = platform or sys.platform
    h = user_root or home()
    if platform.startswith("win"):
        local = os.environ.get("LOCALAPPDATA") if user_root is None else None
        roaming = os.environ.get("APPDATA") if user_root is None else None
        local = local or os.path.join(h, "AppData", "Local")
        roaming = roaming or os.path.join(h, "AppData", "Roaming")
        return {"vcc": [os.path.join(local, "VRChatCreatorCompanion")], "hub": [os.path.join(roaming, "UnityHub")]}
    if platform == "darwin":
        sup = os.path.join(h, "Library", "Application Support")
        return {"vcc": [os.path.join(sup, "VRChatCreatorCompanion"), os.path.join(sup, "com.anatawa12.vrc-get")],
                "hub": [os.path.join(sup, "UnityHub")]}
    data = os.environ.get("XDG_DATA_HOME") if user_root is None else None
    conf = os.environ.get("XDG_CONFIG_HOME") if user_root is None else None
    data = data or os.path.join(h, ".local", "share")
    conf = conf or os.path.join(h, ".config")
    return {"vcc": [os.path.join(data, "VRChatCreatorCompanion"), os.path.join(data, "ALCOM")],
            "hub": [os.path.join(conf, "UnityHub")]}


def windows_user_roots() -> list[tuple[str, str]]:
    """Mounted Windows drives (Linux/macOS): (drive root, user folder)."""
    if sys.platform.startswith("win"):
        return []
    res = []
    for pat in ("/run/media/*/*", "/media/*/*", "/mnt/*", "/Volumes/*"):
        for root in glob.glob(pat):
            users = os.path.join(root, "Users")
            try:
                if not os.path.isdir(os.path.join(root, "Windows")) and not os.path.isdir(users):
                    continue
                for u in os.listdir(users):
                    if u in ("Public", "Default", "Default User", "All Users"):
                        continue
                    p = os.path.join(users, u)
                    if os.path.isdir(os.path.join(p, "AppData")):
                        res.append((root, p))
            except OSError:
                continue
    return res


def map_windows_path(p: str, drive_root: str | None) -> str:
    """C:\\Users\\x\\Proj → <drive_root>/Users/x/Proj (only when a drive is given)."""
    if drive_root and re.match(r"^[A-Za-z]:[\\/]", p):
        return os.path.join(drive_root, *re.split(r"[\\/]+", p[3:]))
    return p


# ------------------------------------------------------------------ reading the lists

def read_hub(path: str) -> list[str]:
    """Unity Hub projects-v1.json: {"data": {"<path>": {"path": ...}}}."""
    try:
        with open(path, encoding="utf-8", errors="ignore") as f:
            d = json.load(f)
    except (OSError, ValueError):
        return []
    data = d.get("data", d) if isinstance(d, dict) else {}
    res = []
    for k, v in (data.items() if isinstance(data, dict) else []):
        p = v.get("path") if isinstance(v, dict) else None
        res.append(p or k)
    return res


def read_vcc_settings(path: str) -> list[str]:
    try:
        with open(path, encoding="utf-8-sig", errors="ignore") as f:
            d = json.load(f)
    except (OSError, ValueError):
        return []
    return [p for p in d.get("userProjects", []) if isinstance(p, str)]


_PATH_RE = re.compile(r"(?:[A-Za-z]:[\\/]|/)[^\x00-\x1f\"<>|]{2,400}")


def read_litedb(path: str) -> list[str]:
    """vcc.liteDb is a binary format; project paths are stored in it as text (UTF-8)."""
    try:
        with open(path, "rb") as f:
            raw = f.read(64 * 1024 * 1024)
    except OSError:
        return []
    txt = raw.decode("utf-8", errors="replace")
    return [m.group(0).rstrip() for m in _PATH_RE.finditer(txt)]


def registry_paths(dirs: dict[str, list[str]], drive_root: str | None = None) -> list[tuple[str, str]]:
    """(path, source) from all lists in the given folders."""
    res = []
    for d in dirs.get("vcc", []):
        for p in read_vcc_settings(os.path.join(d, "settings.json")):
            res.append((map_windows_path(p, drive_root), "VCC"))
        for p in read_litedb(os.path.join(d, "vcc.liteDb")):
            res.append((map_windows_path(p, drive_root), "VCC"))
    for d in dirs.get("hub", []):
        for p in read_hub(os.path.join(d, "projects-v1.json")):
            res.append((map_windows_path(p, drive_root), "Unity Hub"))
    return res


def scan_dir(root: str, depth: int = 3) -> list[str]:
    res = []
    if not os.path.isdir(root):
        return res
    if is_unity_project(root):
        return [root]
    if depth <= 0:
        return res
    try:
        entries = sorted(os.listdir(root))
    except OSError:
        return res
    for e in entries:
        if e.startswith(".") or e in ("Library", "node_modules"):
            continue
        p = os.path.join(root, e)
        if os.path.isdir(p):
            res.extend(scan_dir(p, depth - 1))
    return res


def norm_key(p: str) -> str:
    p = os.path.normpath(p)
    return p.lower() if sys.platform.startswith("win") or sys.platform == "darwin" else p


def find_projects(extra_dirs=(), include_all=False, include_windows_drives=True) -> list[dict]:
    """All projects found, newest first. include_all: also Unity projects without the avatar SDK."""
    cands: list[tuple[str, str]] = registry_paths(registry_dirs())
    if include_windows_drives:
        for drive, user in windows_user_roots():
            cands += registry_paths(registry_dirs(user, "win32"), drive)
    for d in extra_dirs:
        cands += [(p, "Folder") for p in scan_dir(os.path.expanduser(d))]
    seen = {}
    for p, src in cands:
        p = p.strip().rstrip("\\/")
        if not p:
            continue
        k = norm_key(p)
        if k in seen:
            if src not in seen[k]["source"]:
                seen[k]["source"] += ", " + src
            continue
        if not is_unity_project(p):
            continue
        avatar = is_avatar_project(p)
        if not avatar and not include_all:
            continue
        seen[k] = {"name": os.path.basename(os.path.normpath(p)), "path": os.path.normpath(p), "unity": unity_version(p),
                   "modified": modified(p), "source": src, "avatar_sdk": avatar}
    return sorted(seen.values(), key=lambda x: -x["modified"])


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--dir", action="append", default=[], help="extra folder with Unity projects")
    ap.add_argument("--all", action="store_true", help="also Unity projects without the avatar SDK")
    a = ap.parse_args(argv[1:])
    for p in find_projects(a.dir, a.all):
        when = time.strftime("%Y-%m-%d", time.localtime(p["modified"])) if p["modified"] else "-"
        print(f"{p['name']}\t{p['unity']}\t{when}\t{p['source']}\t{p['path']}")


if __name__ == "__main__":
    main(sys.argv)
