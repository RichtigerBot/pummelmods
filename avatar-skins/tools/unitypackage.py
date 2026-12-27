"""Read a .unitypackage: unpack it safely into a work folder and report what it needs.

A .unitypackage is a tar.gz with one folder per asset GUID: `pathname` (Assets/...), `asset`, `asset.meta`.
Unpacked into <work>/Assets/... (plus an empty ProjectSettings) it looks like a Unity project for the converter.

The package itself does not list its dependencies. They are derived from references into the void:
- m_Script / m_Shader / m_SourcePrefab GUIDs that are not in the package → known VRChat packages
  (table package_guids.json, built from installed VPM packages; GUIDs stay the same across versions)
- minimum version: the oldest known version that contains every GUID used
- Poiyomi: version from the locked shaders in the package ("Poiyomi 9.2.79")
- Unity: unityVersion entries in the assets

  python3 unitypackage.py <package> [<package> ...]            # report
  python3 unitypackage.py --build-table <folder with Unity projects>   # rebuild package_guids.json
"""
from __future__ import annotations

import collections
import glob
import hashlib
import json
import os
import re
import shutil
import sys
import tarfile

HERE = os.path.dirname(os.path.abspath(__file__))
TABLE = os.path.join(HERE, "package_guids.json")
MARKER = ".avatar-skins-package.json"

# packages for worlds or tools that never belong to an avatar
IGNORED_PACKAGES = ("com.vrchat.worlds", "com.cyan.", "dev.onevr.", "com.vrchat.core.vpm-resolver", "com.vrcfury.temp")
TABLE_EXTS = (".cs", ".dll", ".shader", ".prefab")
YAML_EXTS = (".mat", ".prefab", ".unity", ".controller", ".asset", ".anim", ".overridecontroller", ".mask")
_GUID = re.compile(rb"^guid: ([0-9a-f]{32})", re.M)
_REF = re.compile(rb"m_(Script|Shader|SourcePrefab): \{fileID: -?\d+, guid: ([0-9a-f]{32})")
_TEX = re.compile(rb"m_Texture: \{fileID: -?\d+, guid: ([0-9a-f]{32})")
_POI = re.compile(rb"Poiyomi (\d+\.\d+(?:\.\d+)?)")
_UNITY = re.compile(rb"unityVersion: (\d+\.\d+\.\d+\w*)")
BUILTIN = "0000000000000000"  # Unity's own resources (f000…, e000…)


def version_key(v: str) -> tuple:
    return tuple(int(x) if x.isdigit() else 0 for x in re.split(r"[.\-]", v or "0"))


# ------------------------------------------------------------------ reading and unpacking

def safe_relpath(pathname: str) -> str | None:
    """Assets/... path from the package → relative path, or None if it could leave the target folder."""
    p = (pathname or "").strip().replace("\\", "/")
    parts = [x for x in p.split("/") if x not in ("", ".")]
    if not parts or p.startswith("/") or ".." in parts or ":" in parts[0] or parts[0] not in ("Assets", "Packages"):
        return None
    return "/".join(parts)


def stage_package(path: str, staging: str) -> dict[str, dict]:
    """Stream the package into staging/<guid>/ (no whole package in memory).
    GUID → {"path": relpath or None, "pathname": raw, "asset": file or None, "meta": file or None}."""
    ent: dict[str, dict] = {}
    with tarfile.open(path, "r|gz") as t:
        for m in t:
            if not m.isfile():
                continue
            g, _, f = m.name.lstrip("./").partition("/")
            if f not in ("pathname", "asset", "asset.meta") or not re.fullmatch(r"[0-9a-f]{32}", g):
                continue
            e = ent.setdefault(g, {"asset": None, "meta": None, "pathname": ""})
            src = t.extractfile(m)
            if f == "pathname":
                data = src.read(65536)
                e["pathname"] = data.decode("utf-8", "replace").splitlines()[0] if data.strip() else ""
                continue
            os.makedirs(os.path.join(staging, g), exist_ok=True)
            out = os.path.join(staging, g, f)
            with open(out, "wb") as fh:
                shutil.copyfileobj(src, fh, 1 << 20)
            e["asset" if f == "asset" else "meta"] = out
    for e in ent.values():
        e["path"] = safe_relpath(e["pathname"])
    return ent


def package_key(paths: list[str]) -> str:
    h = hashlib.sha1()
    for p in paths:
        st = os.stat(p)
        h.update(f"{os.path.abspath(p)}|{st.st_size}|{int(st.st_mtime)}\n".encode())
    return h.hexdigest()[:16]


def extract(paths: list[str], dest: str, log=print) -> str:
    """Unpack one or more packages (later ones win) into dest. Reuses an earlier unpack of the same files."""
    key = package_key(paths)
    marker = os.path.join(dest, MARKER)
    try:
        with open(marker, encoding="utf-8") as f:
            if json.load(f).get("key") == key:
                return dest
    except (OSError, ValueError):
        pass
    if os.path.isdir(dest):
        shutil.rmtree(dest)
    os.makedirs(os.path.join(dest, "ProjectSettings"), exist_ok=True)
    root = os.path.realpath(dest)
    skipped, n = [], 0
    staging = os.path.join(dest, ".staging")
    for p in paths:
        log(f"Unpacking {os.path.basename(p)} …")
        for e in stage_package(p, staging).values():
            rel = e["path"]
            if rel is None:
                if e["pathname"]:
                    skipped.append(e["pathname"])
                continue
            out = os.path.join(dest, *rel.split("/"))
            if not os.path.realpath(out).startswith(root + os.sep):
                skipped.append(e["pathname"])
                continue
            if e["asset"] is not None:
                os.makedirs(os.path.dirname(out), exist_ok=True)
                os.replace(e["asset"], out)
                n += 1
            else:
                os.makedirs(out, exist_ok=True)
            if e["meta"] is not None:
                os.makedirs(os.path.dirname(out), exist_ok=True)
                os.replace(e["meta"], out + ".meta")
        shutil.rmtree(staging, ignore_errors=True)
    if skipped:
        log(f"Skipped {len(skipped)} unsafe path(s), e.g. {skipped[0]!r}")
    with open(marker, "w", encoding="utf-8") as f:
        json.dump({"key": key, "packages": [os.path.abspath(p) for p in paths], "files": n}, f)
    return dest


# ------------------------------------------------------------------ table of known packages

def load_table(path: str = TABLE) -> dict:
    try:
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {"packages": {}, "guids": {}}


def build_table(package_dirs: list[str]) -> dict:
    """Installed VPM packages (folders with package.json) → {"packages": {id: {name, versions}}, "guids": {guid: [id, since]}}.
    since = oldest seen version containing the GUID, "" if it is in the oldest seen version already."""
    seen: dict[str, dict] = {}
    where: dict[str, dict[str, set]] = collections.defaultdict(lambda: collections.defaultdict(set))
    for pdir in package_dirs:
        try:
            with open(os.path.join(pdir, "package.json"), encoding="utf-8-sig") as f:
                d = json.load(f)
        except (OSError, ValueError):
            continue
        pid, ver = d.get("name"), str(d.get("version") or "")
        if not pid or pid.startswith(IGNORED_PACKAGES):
            continue
        info = seen.setdefault(pid, {"name": d.get("displayName") or pid, "versions": set()})
        if ver in info["versions"]:
            continue
        info["versions"].add(ver)
        for dp, _, fs in os.walk(pdir):
            for f in fs:
                if not f.endswith(".meta") or not f[:-5].lower().endswith(TABLE_EXTS):
                    continue
                try:
                    with open(os.path.join(dp, f), "rb") as fh:
                        m = _GUID.search(fh.read(4096))
                except OSError:
                    continue
                if m:
                    where[m.group(1).decode()][pid].add(ver)
    guids = {}
    for g, by_pkg in where.items():
        pid = max(by_pkg, key=lambda k: len(by_pkg[k]))  # the package that carries it in most versions
        oldest = min(seen[pid]["versions"], key=version_key)
        since = min(by_pkg[pid], key=version_key)
        guids[g] = [pid, "" if since == oldest else since]
    pkgs = {k: {"name": v["name"], "versions": sorted(v["versions"], key=version_key)} for k, v in seen.items()}
    return {"packages": dict(sorted(pkgs.items())), "guids": dict(sorted(guids.items()))}


# ------------------------------------------------------------------ report

def dependencies(root: str, table: dict | None = None) -> dict:
    """What the unpacked package (or project) under root references but does not contain."""
    table = table if table is not None else load_table()
    present: set[str] = set()
    yaml_files = []
    poi: dict[str, set] = collections.defaultdict(set)   # package id → versions of its locked shaders
    unity: set[str] = set()
    for dp, _, fs in os.walk(os.path.join(root, "Assets")):
        for f in fs:
            p = os.path.join(dp, f)
            low = f.lower()
            if low.endswith(".meta"):
                try:
                    with open(p, "rb") as fh:
                        m = _GUID.search(fh.read(4096))
                except OSError:
                    continue
                if m:
                    present.add(m.group(1).decode())
            elif low.endswith(YAML_EXTS):
                yaml_files.append(p)
            elif low.endswith(".shader"):
                try:
                    with open(p, "rb") as fh:
                        head = fh.read(8192)
                except OSError:
                    continue
                if b"Locked/" in head and (m := _POI.search(head)):
                    poi["poiyomi-pro" if b"Poiyomi Pro" in head else "com.poiyomi.toon"].add(m.group(1).decode())
    used: dict[str, dict] = {}          # package id → {"files": set, "since": set}
    unknown: dict[str, set] = collections.defaultdict(set)   # kind → guids
    textures: set[str] = set()
    for p in yaml_files:
        try:
            with open(p, "rb") as fh:
                b = fh.read()
        except OSError:
            continue
        if not b.startswith(b"%YAML"):
            continue
        unity.update(v.decode() for v in _UNITY.findall(b))
        for kind, g in _REF.findall(b):
            g = g.decode()
            if g in present or g.startswith(BUILTIN):
                continue
            hit = table.get("guids", {}).get(g)
            if hit:
                u = used.setdefault(hit[0], {"files": set(), "since": set()})
                u["files"].add(os.path.relpath(p, root))
                if hit[1]:
                    u["since"].add(hit[1])
            else:
                unknown[kind.decode()].add(g)
        if p.lower().endswith(".mat"):
            textures.update(g.decode() for g in _TEX.findall(b) if g.decode() not in present and not g.startswith(BUILTIN.encode()))
    pk = table.get("packages", {})
    packages = []
    for pid, u in used.items():
        packages.append({
            "id": pid,
            "name": pk.get(pid, {}).get("name", pid),
            "min_version": max(u["since"], key=version_key) if u["since"] else "",
            "files": len(u["files"]),
        })
    for pid, versions in poi.items():
        e = next((x for x in packages if x["id"] == pid), None)
        if e is None:
            e = {"id": pid, "name": pk.get(pid, {}).get("name", "Poiyomi"), "min_version": "", "files": 0}
            packages.append(e)
        e["locked_versions"] = sorted(versions, key=version_key)
    packages.sort(key=lambda x: x["id"])
    return {
        "unity": max(unity, key=version_key) if unity else "",
        "packages": packages,
        "unknown_scripts": len(unknown.get("Script", ())),
        "unknown_shaders": len(unknown.get("Shader", ())),
        "missing_prefabs": len(unknown.get("SourcePrefab", ())),
        "missing_textures": len(textures),
    }


def format_report(r: dict, T=lambda s, **kw: s.format(**kw) if kw else s) -> str:
    lines = [T("Needed to open this package in Unity:")]
    if r["unity"]:
        lines.append("  - Unity " + r["unity"])
    for p in r["packages"]:
        v = T("at least {v}", v=p["min_version"]) if p["min_version"] else T("version unknown, the current one should do")
        if p.get("locked_versions"):
            v += "; " + T("materials locked with {v}", v=", ".join(p["locked_versions"]))
        lines.append(f"  - {p['name']} ({p['id']}): {v}")
    if not r["packages"] and not r["unity"]:
        lines.append("  " + T("nothing found"))
    extra = []
    if r["unknown_scripts"]:
        extra.append(T("{n} script(s) of unknown packages", n=r["unknown_scripts"]))
    if r["unknown_shaders"]:
        extra.append(T("{n} shader(s) not in the package", n=r["unknown_shaders"]))
    if r["missing_prefabs"]:
        extra.append(T("{n} prefab(s) not in the package", n=r["missing_prefabs"]))
    if r["missing_textures"]:
        extra.append(T("{n} texture(s) not in the package", n=r["missing_textures"]))
    if extra:
        lines.append(T("Also referenced but missing: ") + ", ".join(extra) + ".")
    lines.append(T("The converter itself does not need these packages: it reads the settings straight from the files. "
                   "Missing shaders or textures may change the look."))
    return "\n".join(lines)


def main(argv) -> None:
    import argparse  # noqa: PLC0415
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("packages", nargs="*")
    ap.add_argument("--build-table", metavar="DIR", action="append", default=[],
                    help="folder with Unity projects; their Packages/* become the table")
    ap.add_argument("--work", help="unpack here (default: converter cache)")
    a = ap.parse_args(argv[1:])
    if a.build_table:
        dirs = sorted({os.path.dirname(p) for d in a.build_table for p in glob.glob(os.path.join(d, "*", "Packages", "*", "package.json"))})
        t = build_table(dirs)
        # packages that are no VPM package (Poiyomi Pro comes as a .unitypackage) stay from the current table
        old = load_table()
        gone = {pid for pid in old.get("packages", {}) if pid not in t["packages"]}
        t["packages"].update({pid: old["packages"][pid] for pid in gone})
        t["guids"].update({g: e for g, e in old.get("guids", {}).items() if e[0] in gone and g not in t["guids"]})
        with open(TABLE, "w", encoding="utf-8") as f:
            json.dump(t, f, separators=(",", ":"), sort_keys=True)
        print(f"{len(t['guids'])} GUIDs from {len(t['packages'])} packages → {TABLE}")
        return
    if not a.packages:
        ap.error("no package given")
    from convert import package_work_dir  # noqa: PLC0415
    root = extract(a.packages, a.work or package_work_dir(a.packages))
    print(format_report(dependencies(root)))


if __name__ == "__main__":
    main(sys.argv)
