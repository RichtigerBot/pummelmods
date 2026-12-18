"""Convert an avatar from a VRChat Unity project into a VRM for Avatar Skins (Pummel Party).

Without arguments a window opens (choose project and avatar). Runs on Windows, macOS and Linux.

  python3 convert.py                                   # window
  python3 convert.py --cli                             # choose in the console
  python3 convert.py --projects [--dir FOLDER]         # list projects found
  python3 convert.py "<project>" --list                # avatars in the project
  python3 convert.py "<project>" out/Name.vrm [--avatar TEXT] [--name NAME] [--hide MAT ...] [--scale 0.9]
                     [--set Param=1 ...] [--maxtex 1024] [--decimate 1.0] [--max-triangles 280000] [--install]
  python3 convert.py tools/avatars/<avatar>.json out/Name.vrm      # old hand-written config
  python3 convert.py "<file>.unitypackage" [--package more.unitypackage] --deps | --list | out/Name.vrm [...]
                                                       # straight from a package: shows what it needs first

Needs: Python 3.9+ with PyYAML, Blender 4.x or newer (searched, else --blender / BLENDER_EXE).
Reads the Unity project only. Language: --lang en|de (default: system language).
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from i18n import YES, T, set_language  # noqa: E402

APP = "avatar-skins"


# ------------------------------------------------------------------ folders and settings

def config_dir() -> str:
    if sys.platform.startswith("win"):
        base = os.environ.get("APPDATA") or os.path.join(os.path.expanduser("~"), "AppData", "Roaming")
    elif sys.platform == "darwin":
        base = os.path.join(os.path.expanduser("~"), "Library", "Application Support")
    else:
        base = os.environ.get("XDG_CONFIG_HOME") or os.path.join(os.path.expanduser("~"), ".config")
    return os.path.join(base, APP)


def cache_dir() -> str:
    """Work folder. Not /tmp: a Flatpak Blender cannot see the system /tmp."""
    if sys.platform.startswith("win"):
        base = os.environ.get("LOCALAPPDATA") or tempfile.gettempdir()
    elif sys.platform == "darwin":
        base = os.path.join(os.path.expanduser("~"), "Library", "Caches")
    else:
        base = os.environ.get("XDG_CACHE_HOME") or os.path.join(os.path.expanduser("~"), ".cache")
    return os.path.join(base, APP)


SETTINGS_FILE = "converter.json"


def load_settings() -> dict:
    try:
        with open(os.path.join(config_dir(), SETTINGS_FILE), encoding="utf-8") as f:
            d = json.load(f)
            return d if isinstance(d, dict) else {}
    except (OSError, ValueError):
        return {}


def save_settings(d: dict) -> None:
    try:
        os.makedirs(config_dir(), exist_ok=True)
        with open(os.path.join(config_dir(), SETTINGS_FILE), "w", encoding="utf-8") as f:
            json.dump(d, f, ensure_ascii=False, indent=1)
    except OSError:
        pass


# ------------------------------------------------------------------ finding Blender

def blender_candidates(platform: str | None = None) -> list[list[str]]:
    """Possible Blender commands, preferred first (only existing ones)."""
    platform = platform or sys.platform
    res: list[list[str]] = []

    def add_file(p):
        if p and os.path.isfile(p) and [p] not in res:
            res.append([p])

    if platform.startswith("win"):
        for root in filter(None, [os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)"), r"C:\Program Files"]):
            for p in sorted(glob.glob(os.path.join(root, "Blender Foundation", "Blender*", "blender.exe")), reverse=True):
                add_file(p)
        for lib in steam_libraries():
            add_file(os.path.join(lib, "steamapps", "common", "Blender", "blender.exe"))
        add_file(shutil.which("blender"))
    elif platform == "darwin":
        add_file("/Applications/Blender.app/Contents/MacOS/Blender")
        add_file(os.path.expanduser("~/Applications/Blender.app/Contents/MacOS/Blender"))
        for lib in steam_libraries():
            add_file(os.path.join(lib, "steamapps", "common", "Blender", "Blender.app", "Contents", "MacOS", "Blender"))
        add_file(shutil.which("blender"))
    else:
        add_file(shutil.which("blender"))
        add_file("/snap/bin/blender")
        for lib in steam_libraries():
            add_file(os.path.join(lib, "steamapps", "common", "Blender", "blender"))
        if shutil.which("flatpak"):
            try:
                r = subprocess.run(["flatpak", "info", "org.blender.Blender"], capture_output=True, timeout=10)
                if r.returncode == 0:
                    res.append(["flatpak", "run", "--command=blender", "org.blender.Blender"])
            except (OSError, subprocess.TimeoutExpired):
                pass
    return res


def blender_command(explicit: str | None = None) -> list[str]:
    """Command for Blender. explicit: path (also blender.exe on Linux → Wine) or empty = search."""
    explicit = explicit or os.environ.get("BLENDER_EXE") or ""
    if explicit:
        if not sys.platform.startswith("win") and explicit.lower().endswith(".exe"):
            if not shutil.which("wine"):
                raise SystemExit(T("Windows Blender given, but Wine is missing: ") + explicit)
            return ["wine", explicit]
        if explicit.startswith("flatpak "):
            return explicit.split()
        if not os.path.isfile(explicit):
            raise SystemExit(T("Blender not found: ") + explicit)
        return [explicit]
    c = blender_candidates()
    if not c:
        raise SystemExit(T("Blender not found. Please install Blender 4.x or newer (blender.org) "
                           "or give the path (--blender or in the window)."))
    return c[0]


def uses_wine(cmd: list[str]) -> bool:
    return bool(cmd) and os.path.basename(cmd[0]).lower().startswith("wine")


def blender_path_arg(cmd: list[str], p: str) -> str:
    return "Z:" + p if uses_wine(cmd) and p.startswith("/") else p


def blender_env(cmd: list[str]) -> dict:
    env = dict(os.environ)
    if uses_wine(cmd):
        env.setdefault("WINEPREFIX", os.path.join(os.path.expanduser("~"), ".cache", "avatar-skins-wine"))
        env.setdefault("WINEDEBUG", "-all")
    return env


# ------------------------------------------------------------------ Steam / game folder

def steam_roots(platform: str | None = None) -> list[str]:
    platform = platform or sys.platform
    h = os.path.expanduser("~")
    roots = []
    if platform.startswith("win"):
        try:
            import winreg  # noqa: PLC0415
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as k:
                roots.append(winreg.QueryValueEx(k, "SteamPath")[0])
        except (OSError, ImportError):
            pass
        roots += [r"C:\Program Files (x86)\Steam", r"C:\Program Files\Steam"]
    elif platform == "darwin":
        roots.append(os.path.join(h, "Library", "Application Support", "Steam"))
    else:
        roots += [os.path.join(h, ".local", "share", "Steam"), os.path.join(h, ".steam", "steam"),
                  os.path.join(h, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam")]
    return [os.path.normpath(r) for r in roots if r and os.path.isdir(r)]


def parse_library_folders(text: str) -> list[str]:
    """libraryfolders.vdf: all "path" entries."""
    return [p.replace("\\\\", "\\") for p in re.findall(r'"path"\s+"([^"]+)"', text)]


def steam_libraries() -> list[str]:
    libs = []
    for r in steam_roots():
        libs.append(r)
        try:
            with open(os.path.join(r, "steamapps", "libraryfolders.vdf"), encoding="utf-8", errors="ignore") as f:
                libs += parse_library_folders(f.read())
        except OSError:
            pass
    seen, res = set(), []
    for lib in libs:
        k = os.path.normcase(os.path.realpath(lib))
        if k not in seen and os.path.isdir(lib):
            seen.add(k)
            res.append(lib)
    return res


def read_mod_folder_setting(cfg_text: str) -> str:
    """Folder setting of the mod ([Avatars] Folder, old [Avatare] Ordner); empty = default."""
    section = ""
    for line in cfg_text.splitlines():
        line = line.strip()
        if line.startswith("["):
            section = line.strip("[]")
            continue
        k, sep, v = line.partition("=")
        if sep and ((section, k.strip()) in (("Avatars", "Folder"), ("Avatare", "Ordner"))) and v.strip():
            return v.strip()
    return ""


def game_avatar_dirs() -> list[str]:
    """Avatar folder of the mod in Pummel Party installations found (with BepInEx)."""
    res = []
    for lib in steam_libraries():
        game = os.path.join(lib, "steamapps", "common", "Pummel Party")
        bep = os.path.join(game, "BepInEx")
        if not os.path.isdir(bep):
            continue
        folder = ""
        try:
            with open(os.path.join(bep, "config", "avatarskins.pummelparty.cfg"), encoding="utf-8", errors="ignore") as f:
                folder = read_mod_folder_setting(f.read())
        except OSError:
            pass
        res.append(folder if folder else os.path.join(bep, "data", "avatar-skins"))
    return res


# ------------------------------------------------------------------ converting

def safe_name(name: str) -> str:
    return re.sub(r'[<>:"/\\|?*\x00-\x1f]', "", name).strip().rstrip(".") or "Avatar"


def is_package(path: str) -> bool:
    return path.lower().endswith(".unitypackage") and os.path.isfile(path)


def package_work_dir(packages: list[str]) -> str:
    from unitypackage import package_key  # noqa: PLC0415
    return os.path.join(cache_dir(), "packages", package_key(packages))


def open_packages(packages: list[str], log=print) -> tuple[str, str]:
    """Unpack .unitypackage file(s) into the cache → (folder usable like a project, dependency report)."""
    from unitypackage import dependencies, extract, format_report  # noqa: PLC0415
    root = extract(packages, package_work_dir(packages), log)
    return root, format_report(dependencies(root), T)


def list_avatars(project: str) -> list[dict]:
    from project_config import Project  # noqa: PLC0415
    return Project(project).candidates()


def analyze(project: str, avatar: str | int | None = None, name: str | None = None, hide=(), scale=1.0, params=None, log=print) -> dict:
    """Build spec (avatar config) from the project; avatar = part of the name or file, or an index."""
    from project_config import build_config  # noqa: PLC0415
    return build_config(project, avatar, name, list(hide), scale, params or {}, log)


def options(cfg: dict) -> dict:
    from project_config import avatar_options  # noqa: PLC0415
    return avatar_options(cfg)


def preview_key(cfg: dict) -> str:
    """Key for the preview image: everything that determines the look."""
    import hashlib  # noqa: PLC0415
    keys = ("fbx", "fx", "expressions", "renderers", "hide_materials", "param_overrides", "remove_meshes", "avatar", "vrcfury", "foreign_paths")
    blob = json.dumps({k: cfg.get(k) for k in keys}, sort_keys=True, ensure_ascii=False)
    return hashlib.sha256(("preview10" + blob).encode("utf-8")).hexdigest()[:24]  # bump when the look changes


def preview_path(cfg: dict) -> str:
    return os.path.join(cache_dir(), "previews", preview_key(cfg) + ".png")


def make_preview(cfg: dict, blender: str | None = None, log=print, cancel=None) -> str:
    """Preview image (PNG) with the chosen toggles; from the cache if already rendered."""
    png = preview_path(cfg)
    if os.path.isfile(png):
        return png
    os.makedirs(os.path.dirname(png), exist_ok=True)
    convert(cfg, None, 512, 1.0, blender, (), log, cancel, preview=png)
    if not os.path.isfile(png):
        raise SystemExit(T("Preview could not be created (output above)"))
    return png


def viewer_key(cfg: dict) -> str:
    """Key for the 3D preview model: only what is fixed in the project; toggles and hidden parts are applied live."""
    import hashlib  # noqa: PLC0415
    keys = ("fbx", "renderers", "avatar", "project")
    blob = json.dumps({k: cfg.get(k) for k in keys}, sort_keys=True, ensure_ascii=False)
    return hashlib.sha256(("viewer8" + blob).encode("utf-8")).hexdigest()[:24]


def viewer_model_path(cfg: dict) -> str:
    return os.path.join(cache_dir(), "viewer", viewer_key(cfg) + ".glb")


def make_viewer_model(cfg: dict, blender: str | None = None, log=print, cancel=None) -> str:
    """Model for the live 3D preview (GLB with all parts and shape keys); from the cache if already exported."""
    glb = viewer_model_path(cfg)
    if os.path.isfile(glb) and os.path.getsize(glb) > 0:
        return glb
    os.makedirs(os.path.dirname(glb), exist_ok=True)
    tmp = glb[:-4] + ".part.glb"  # the glTF exporter insists on .glb
    convert(dict(cfg, param_overrides={}, hide_materials=[]), tmp, 1024, 1.0, blender, (), log, cancel, viewer=True)
    os.replace(tmp, glb)
    return glb


def convert(cfg: dict | str, out: str | None, maxtex=1024, decimate=1.0, blender: str | None = None, install_dirs=(),
            log=print, cancel=None, preview: str | None = None, viewer=False, max_triangles: int | None = None) -> str | None:
    """cfg: avatar config (dict) or path to an old hand-written config. Returns the path of the VRM.
    out=None: only render the preview image, no VRM. viewer=True: write the 3D preview model (GLB) to out."""
    cmd = blender_command(blender)
    os.makedirs(cache_dir(), exist_ok=True)
    work = tempfile.mkdtemp(prefix="convert-", dir=cache_dir())
    try:
        if isinstance(cfg, str):
            cfg_path = cfg
            with open(cfg_path, encoding="utf-8") as f:
                cfg_d = json.load(f)
        else:
            cfg_d = cfg
            cfg_path = os.path.join(work, "config.json")
            with open(cfg_path, "w", encoding="utf-8") as f:
                json.dump(cfg_d, f, ensure_ascii=False, indent=1)
        spec_path = os.path.join(work, "spec.json")
        log("Build spec …")
        run([sys.executable, os.path.join(HERE, "avatar_spec.py"), cfg_path, spec_path], log, cancel)
        if max_triangles is not None:  # otherwise the default in blender_export.MAX_TRIANGLES
            with open(spec_path, encoding="utf-8") as f:
                spec = json.load(f)
            spec["max_triangles"] = int(max_triangles)
            with open(spec_path, "w", encoding="utf-8") as f:
                json.dump(spec, f, ensure_ascii=False)
        script = os.path.join(work, "blender_export.py")
        shutil.copy(os.path.join(HERE, "blender_export.py"), script)
        glb = (out if viewer else os.path.join(work, "avatar.glb")) if out else "-"
        log("Blender: " + " ".join(cmd))
        args = cmd + ["-b", "--factory-startup", "--python", blender_path_arg(cmd, script), "--",
                      blender_path_arg(cmd, spec_path), blender_path_arg(cmd, glb) if out else "-", str(int(maxtex)), str(float(decimate)),
                      blender_path_arg(cmd, preview) if preview else "-"] + (["viewer"] if viewer else [])
        out_lines = run(args, None, cancel, env=blender_env(cmd), check=False)
        for line in out_lines:
            if line.startswith("[export]") and "bones:" not in line and (out or "preview" in line):
                log(line[:200])
        if not out:
            if not (preview and os.path.isfile(preview)):
                report_blender_failure(out_lines, args, log)
            return None
        if not os.path.isfile(glb) or os.path.getsize(glb) == 0:
            report_blender_failure(out_lines, args, log)
            raise SystemExit(T("Blender export failed (output above)"))
        if viewer:
            from vrm_patch import patch_alpha_file  # noqa: PLC0415
            patch_alpha_file(out, spec_path)
            return out
        fbx = cfg_d["fbx"] if "project" in cfg_d else os.path.join(cfg_d["assets"], cfg_d["fbx"])
        out = os.path.abspath(out)
        os.makedirs(os.path.dirname(out), exist_ok=True)
        run([sys.executable, os.path.join(HERE, "vrm_patch.py"), glb, out, cfg_d["name"], fbx + ".meta", spec_path], log, cancel)
        for d in install_dirs:
            os.makedirs(d, exist_ok=True)
            dst = os.path.join(d, os.path.basename(out))
            shutil.copy2(out, dst)
            log("Put into the mod's avatar folder: " + dst)
        if preview and os.path.isfile(preview):
            shutil.copy2(preview, os.path.splitext(out)[0] + ".png")
        log(f"Done: {out} ({os.path.getsize(out) / 1048576:.1f} MB)")
        return out
    finally:
        shutil.rmtree(work, ignore_errors=True)


def blender_log_path() -> str:
    return os.path.join(cache_dir(), "blender-error.log")


def report_blender_failure(lines: list[str], args: list[str], log) -> str:
    """Last lines of a failed Blender run into the log window, the whole output into a file to send along."""
    path = blender_log_path()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write(" ".join(args) + "\n\n" + "\n".join(lines) + "\n")
    if not lines:
        log(T("Blender printed nothing (wrong program or it did not start)."))
    for line in lines[-30:]:
        log(line)
    log(T("Full Blender output: {path}", path=path))
    return path


def run(args, log, cancel=None, env=None, check=True) -> list[str]:
    """Starts a process, passes the output line by line to log (if set) and returns it."""
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0) if sys.platform.startswith("win") else 0
    p = subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, text=True,
                         encoding="utf-8", errors="replace", creationflags=flags)
    lines = []
    for line in p.stdout:
        line = line.rstrip("\r\n")
        lines.append(line)
        if log:
            log(line)
        if cancel is not None and cancel():
            p.kill()
            raise SystemExit(T("Cancelled"))
    p.wait()
    if check and p.returncode != 0:
        if not log:
            for line in lines[-30:]:
                print(line)
        raise SystemExit(T("Step failed ({step}, code {code})", step=os.path.basename(args[1]) if len(args) > 1 else args[0], code=p.returncode))
    return lines


def parse_sets(items) -> dict:
    res = {}
    for s in items or []:
        k, _, v = s.partition("=")
        res[k.strip()] = float(v or 1)
    return res


# ------------------------------------------------------------------ console

def choose(prompt: str, items: list[str]) -> int:
    for i, it in enumerate(items, 1):
        print(f"  {i:2}) {it}")
    while True:
        a = input(f"{prompt} [1-{len(items)}]: ").strip()
        if a.isdigit() and 1 <= int(a) <= len(items):
            return int(a) - 1


def cli(dirs) -> None:
    from projects import find_projects  # noqa: PLC0415
    st = load_settings()
    dirs = list(dirs) + [d for d in st.get("dirs", []) if d not in dirs]
    projs = find_projects(dirs)
    if not projs:
        raise SystemExit(T("No VRChat avatar projects found. Give a folder: --dir <folder with Unity projects>"))
    p = projs[choose(T("Project"), [f"{x['name']}  ({x['unity']}, {x['source']})  {x['path']}" for x in projs])]
    cands = list_avatars(p["path"])
    if not cands:
        raise SystemExit(T("No avatar found in the project"))
    c = cands[0] if len(cands) == 1 else cands[choose("Avatar", [f"{x['label']}  ({os.path.relpath(x['file'], p['path'])})" for x in cands])]
    cfg = analyze(p["path"], cands.index(c))
    name = input(f"Name [{cfg['name']}]: ").strip() or cfg["name"]
    cfg["name"] = name
    out = os.path.join(os.getcwd(), "out", safe_name(name) + ".vrm")
    dirs_game = game_avatar_dirs()
    inst = []
    if dirs_game and input(T("Also put it into the mod's avatar folder ({path})? [y/N]: ", path=dirs_game[0])).strip().lower() in YES:
        inst = [dirs_game[0]]
    convert(cfg, out, blender=st.get("blender"), install_dirs=inst)


def have_yaml() -> bool:
    try:
        import yaml  # noqa: F401, PLC0415
        return True
    except ImportError:
        return False


def install_yaml(log=print) -> bool:
    """Install PyYAML for the current user (pip)."""
    log("Installing PyYAML …")
    r = subprocess.run([sys.executable, "-m", "pip", "install", "--user", "pyyaml"], capture_output=True, text=True)
    if r.returncode != 0:
        r = subprocess.run([sys.executable, "-m", "pip", "install", "--user", "--break-system-packages", "pyyaml"],
                           capture_output=True, text=True)
    log((r.stdout + r.stderr).strip()[-600:])
    import importlib  # noqa: PLC0415
    import site  # noqa: PLC0415
    importlib.invalidate_caches()
    try:
        sys.path.append(site.getusersitepackages())
    except AttributeError:
        pass
    return have_yaml()


def yaml_hint() -> str:
    return T("PyYAML is missing. Install with:  {cmd} -m pip install --user pyyaml", cmd=os.path.basename(sys.executable))


def main(argv) -> None:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("source", nargs="?", help="Unity project or old avatar config (.json)")
    ap.add_argument("out", nargs="?", help="target VRM")
    ap.add_argument("--list", action="store_true", help="list avatars in the project")
    ap.add_argument("--projects", action="store_true", help="list VRChat projects found")
    ap.add_argument("--cli", action="store_true", help="choose in the console instead of a window")
    ap.add_argument("--dir", action="append", default=[], help="extra folder with Unity projects")
    ap.add_argument("--avatar")
    ap.add_argument("--name")
    ap.add_argument("--hide", nargs="*", default=[])
    ap.add_argument("--scale", type=float, default=1.0)
    ap.add_argument("--set", nargs="*", default=[], help="expression parameter, e.g. Horns=0")
    ap.add_argument("--maxtex", type=int, default=int(os.environ.get("MAXTEX", "1024")))
    ap.add_argument("--decimate", type=float, default=float(os.environ.get("DECIMATE", "1.0")))
    ap.add_argument("--max-triangles", type=int, default=None,
                    help="reduce the heaviest meshes to at most this many triangles (default 280000, 0 = off)")
    ap.add_argument("--blender", help="path to Blender (also blender.exe under Wine)")
    ap.add_argument("--install", action="store_true", help="also put the finished VRM into the mod's avatar folder")
    ap.add_argument("--lang", help="language of the window and prompts: en or de (default: system language)")
    ap.add_argument("--package", action="append", default=[],
                    help="another .unitypackage to unpack together with the source (base + outfit, …)")
    ap.add_argument("--deps", action="store_true", help="only show what a .unitypackage needs")
    a = ap.parse_args(argv[1:])
    set_language(a.lang or load_settings().get("language"))
    if not have_yaml() and a.source is not None:
        raise SystemExit(yaml_hint())
    if a.projects:
        from projects import main as pmain  # noqa: PLC0415
        pmain(["projects.py"] + sum((["--dir", d] for d in a.dir), []))
        return
    if a.source is None:
        if not a.cli:
            if not have_yaml():
                try:
                    import tkinter  # noqa: PLC0415
                    from tkinter import messagebox  # noqa: PLC0415
                    r = tkinter.Tk()
                    r.withdraw()
                    ok = messagebox.askyesno(T("Avatar Skins – Converter"), T("The converter needs the Python package PyYAML.\nInstall it now (pip, only for you)?"))
                    r.destroy()
                except Exception:  # noqa: BLE001  no display: ask in the console further down
                    ok = None
                if ok is False or (ok and not install_yaml()):
                    raise SystemExit(yaml_hint())
            try:
                if not have_yaml():
                    raise RuntimeError("PyYAML is missing")
                from converter_gui import run_gui  # noqa: PLC0415
                run_gui(a.dir)
                return
            except Exception as e:  # no display / no tkinter
                print(T("Window not available ({msg}), choosing in the console.", msg=e))
        if not have_yaml() and (input(T("PyYAML is missing. Install it now? [y/N]: ")).strip().lower() not in YES or not install_yaml()):
            raise SystemExit(yaml_hint())
        cli(a.dir)
        return
    packages = ([a.source] if is_package(a.source) else []) + a.package
    if packages:
        missing = [p for p in packages if not is_package(p)]
        if missing:
            ap.error("not a .unitypackage: " + ", ".join(missing))
        a.source, report = open_packages(packages)
        print(report)
        print(T("Note: changes you made in your own Unity project are not in the package."))
        if a.deps:
            return
        print()
    if a.list:
        for c in list_avatars(a.source):
            print(f"{c['label']}\t{c['blueprint']}\t{c['file']}")
        return
    if not a.out:
        ap.error("target VRM missing")
    install = game_avatar_dirs()[:1] if a.install else []
    if a.install and not install:
        print(T("Note: no Pummel Party folder with BepInEx found, only saved to"), a.out)
    if os.path.isdir(a.source):
        cfg = analyze(a.source, a.avatar, a.name, a.hide, a.scale, parse_sets(a.set))
    else:
        cfg = a.source
    convert(cfg, a.out, a.maxtex, a.decimate, a.blender, install, max_triangles=a.max_triangles)


if __name__ == "__main__":
    try:
        main(sys.argv)
    except KeyboardInterrupt:
        sys.exit(130)
