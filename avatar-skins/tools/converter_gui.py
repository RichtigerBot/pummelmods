"""Window for the converter (tkinter, part of Python): choose a project, choose an avatar, set parts and
toggles, convert. Start: python3 convert.py"""
from __future__ import annotations

import os
import queue
import sys
import threading
import time
import tkinter as tk
import webbrowser
from tkinter import filedialog, messagebox, ttk

import convert
import i18n
from i18n import T

TEXSIZES = ["512", "1024", "2048", "4096"]
TRISIZES = ["150000", "200000", "280000", "0"]  # 0 = keep all; the mod hides avatars above 300000 by default


class ScrollFrame(ttk.Frame):
    """Frame with a vertical scrollbar for long lists (parts, toggles)."""

    def __init__(self, master, height=130):
        super().__init__(master)
        self.canvas = tk.Canvas(self, height=height, highlightthickness=0, borderwidth=0)
        sb = ttk.Scrollbar(self, orient="vertical", command=self.canvas.yview)
        self.inner = ttk.Frame(self.canvas)
        self.inner.bind("<Configure>", lambda e: self.canvas.configure(scrollregion=self.canvas.bbox("all")))
        self._win = self.canvas.create_window((0, 0), window=self.inner, anchor="nw")
        self.canvas.bind("<Configure>", lambda e: self.canvas.itemconfigure(self._win, width=e.width))
        self.canvas.configure(yscrollcommand=sb.set)
        self.canvas.pack(side="left", fill="both", expand=True)
        sb.pack(side="right", fill="y")
        for w in (self.canvas, self.inner):
            w.bind("<Enter>", lambda e: self._bind_wheel(True))
            w.bind("<Leave>", lambda e: self._bind_wheel(False))

    def _bind_wheel(self, on):
        if on:
            self.canvas.bind_all("<MouseWheel>", lambda e: self.canvas.yview_scroll(int(-e.delta / 120) or (-1 if e.delta > 0 else 1), "units"))
            self.canvas.bind_all("<Button-4>", lambda e: self.canvas.yview_scroll(-1, "units"))
            self.canvas.bind_all("<Button-5>", lambda e: self.canvas.yview_scroll(1, "units"))
        else:
            for ev in ("<MouseWheel>", "<Button-4>", "<Button-5>"):
                self.canvas.unbind_all(ev)

    def clear(self):
        for w in self.inner.winfo_children():
            w.destroy()
        self.canvas.yview_moveto(0)


class App:
    def __init__(self, root: tk.Tk, extra_dirs):
        self.root = root
        self.st = convert.load_settings()
        self.dirs = list(dict.fromkeys(list(extra_dirs) + self.st.get("dirs", [])))
        self.q: queue.Queue = queue.Queue()
        self.projects: list[dict] = []
        self.cands: list[dict] = []
        self.cfg: dict | None = None
        self.opts: dict | None = None
        self.busy = False
        self.job = ""
        self.cancel = False
        self.hide_vars: dict[str, tk.BooleanVar] = {}
        self.param_widgets: dict[str, tuple] = {}  # parameter -> (kind, variable, mapping)
        self.game_dirs = convert.game_avatar_dirs()
        self.viewer = None  # viewer.ViewerServer, started on first use of the 3D preview
        self.live = None
        self._viewer_opened = False
        self._change_job = None
        root.title(T("Avatar Skins – Converter"))
        root.geometry("1280x900")
        root.minsize(900, 600)
        self._build()
        self.root.after(80, self._poll)
        self.refresh_projects()

    # ------------------------------------------------------------ layout
    def _build(self):
        pad = {"padx": 6, "pady": 4}
        top = ttk.Panedwindow(self.root, orient="horizontal")
        top.pack(fill="both", expand=True, **pad)

        # projects
        lf = ttk.Labelframe(top, text=T("1. VRChat project"))
        top.add(lf, weight=3)
        row = ttk.Frame(lf)
        row.pack(fill="x", **pad)
        ttk.Label(row, text=T("Search:")).pack(side="left")
        self.search = tk.StringVar()
        self.search.trace_add("write", lambda *_: self._fill_projects())
        ttk.Entry(row, textvariable=self.search).pack(side="left", fill="x", expand=True, padx=4)
        ttk.Button(row, text=T("Add folder …"), command=self.add_dir).pack(side="left")
        ttk.Button(row, text=T("Search again"), command=self.refresh_projects).pack(side="left", padx=(4, 0))
        cols = ("name", "unity", "date", "src")
        self.ptree = ttk.Treeview(lf, columns=cols, show="headings", selectmode="browse", height=8)
        for c, t, w in zip(cols, (T("Project"), "Unity", T("Modified"), T("Source")), (230, 90, 90, 110)):
            self.ptree.heading(c, text=t)
            self.ptree.column(c, width=w, stretch=(c == "name"))
        self.ptree.pack(fill="both", expand=True, **pad)
        self.ptree.bind("<<TreeviewSelect>>", lambda e: self.on_project())
        self.ppath = ttk.Label(lf, text="", foreground="gray")
        self.ppath.pack(fill="x", **pad)

        # avatars
        af = ttk.Labelframe(top, text="2. Avatar")
        top.add(af, weight=2)
        self.alist = tk.Listbox(af, exportselection=False, height=8)
        self.alist.pack(fill="both", expand=True, **pad)
        self.alist.bind("<<ListboxSelect>>", lambda e: self.on_avatar())
        self.ainfo = ttk.Label(af, text=T("Choose a project"), foreground="gray", wraplength=360)
        self.ainfo.pack(fill="x", **pad)

        # preview
        vf = ttk.Labelframe(top, text=T("Preview"))
        top.add(vf, weight=1)
        mrow = ttk.Frame(vf)
        mrow.pack(fill="x", padx=6, pady=(4, 0))
        self.pvmode = tk.StringVar(value=self.st.get("preview_mode", "image"))
        for val, lab in (("image", T("Image")), ("3d", T("3D (browser, live)"))):
            ttk.Radiobutton(mrow, text=lab, value=val, variable=self.pvmode, command=self.on_preview_mode).pack(side="left", padx=(0, 8))
        self.pv = ttk.Label(vf, text=T("Choose an avatar"), anchor="center", foreground="gray", width=36)
        self.pv.pack(fill="both", expand=True, padx=6, pady=4)
        self.pvbtn = ttk.Button(vf, text=T("Update preview"), command=self.on_preview_button)
        self.pvbtn.pack(pady=(0, 6))
        self._pvimg = None

        # settings
        mid = ttk.Labelframe(self.root, text=T("3. Settings"))
        mid.pack(fill="both", expand=True, **pad)
        r1 = ttk.Frame(mid)
        r1.pack(fill="x", **pad)
        ttk.Label(r1, text=T("Name:")).pack(side="left")
        self.name = tk.StringVar()
        ttk.Entry(r1, textvariable=self.name, width=28).pack(side="left", padx=4)
        ttk.Label(r1, text=T("Scale:")).pack(side="left", padx=(12, 0))
        self.scale = tk.DoubleVar(value=1.0)
        ttk.Spinbox(r1, from_=0.3, to=3.0, increment=0.05, textvariable=self.scale, width=6).pack(side="left", padx=4)
        ttk.Label(r1, text=T("Textures up to:")).pack(side="left", padx=(12, 0))
        self.maxtex = tk.StringVar(value=str(self.st.get("maxtex", 1024)))
        ttk.Combobox(r1, values=TEXSIZES, textvariable=self.maxtex, width=6, state="readonly").pack(side="left", padx=4)
        ttk.Label(r1, text="px").pack(side="left")
        ttk.Label(r1, text=T("Triangles up to:")).pack(side="left", padx=(12, 0))
        self.maxtris = tk.StringVar(value=str(self.st.get("maxtris", 280000)))
        ttk.Combobox(r1, values=TRISIZES, textvariable=self.maxtris, width=8).pack(side="left", padx=4)

        cols2 = ttk.Frame(mid)
        cols2.pack(fill="both", expand=True, **pad)
        tf = ttk.Labelframe(cols2, text=T("Toggles from the expressions menu (checked = entry on, as in VRChat)"))
        tf.pack(side="left", fill="both", expand=True, padx=(0, 4))
        self.tog = ScrollFrame(tf)
        self.tog.pack(fill="both", expand=True, padx=4, pady=4)
        self.allparams = tk.BooleanVar(value=False)
        ttk.Checkbutton(tf, text=T("Show all parameters (also without a menu entry)"), variable=self.allparams,
                        command=self._fill_options).pack(anchor="w", padx=4)
        hf = ttk.Labelframe(cols2, text=T("Hide parts (materials)"))
        hf.pack(side="left", fill="both", expand=True, padx=(4, 0))
        self.hid = ScrollFrame(hf)
        self.hid.pack(fill="both", expand=True, padx=4, pady=4)

        # output
        bot = ttk.Labelframe(self.root, text=T("4. Convert"))
        bot.pack(fill="x", **pad)
        r2 = ttk.Frame(bot)
        r2.pack(fill="x", **pad)
        ttk.Label(r2, text=T("Save to:")).pack(side="left")
        self.outdir = tk.StringVar(value=self.st.get("outdir") or os.path.join(os.path.expanduser("~"), "AvatarSkins"))
        ttk.Entry(r2, textvariable=self.outdir).pack(side="left", fill="x", expand=True, padx=4)
        ttk.Button(r2, text="…", width=3, command=self.pick_outdir).pack(side="left")
        r3 = ttk.Frame(bot)
        r3.pack(fill="x", **pad)
        self.install = tk.BooleanVar(value=bool(self.st.get("install", True)) and bool(self.game_dirs))
        cb = ttk.Checkbutton(r3, variable=self.install,
                             text=T("Also put it into the mod's avatar folder: {path}", path=self.game_dirs[0]) if self.game_dirs
                             else T("Mod avatar folder not found (Pummel Party with BepInEx)"))
        cb.pack(side="left")
        if not self.game_dirs:
            cb.state(["disabled"])
        r4 = ttk.Frame(bot)
        r4.pack(fill="x", **pad)
        ttk.Label(r4, text="Blender:").pack(side="left")
        self.blender = tk.StringVar(value=self.st.get("blender", ""))
        ttk.Entry(r4, textvariable=self.blender).pack(side="left", fill="x", expand=True, padx=4)
        ttk.Button(r4, text="…", width=3, command=self.pick_blender).pack(side="left")
        found = convert.blender_candidates()
        self.binfo = ttk.Label(r4, foreground="gray",
                               text=T("empty = found: {cmd}", cmd=" ".join(found[0])) if found else T("not found, please enter the path"))
        self.binfo.pack(side="left", padx=6)
        r5 = ttk.Frame(bot)
        r5.pack(fill="x", **pad)
        self.go = ttk.Button(r5, text=T("Convert"), command=self.start_convert)
        self.go.pack(side="left")
        self.stop = ttk.Button(r5, text=T("Cancel"), command=self.do_cancel, state="disabled")
        self.stop.pack(side="left", padx=4)
        self.prog = ttk.Progressbar(r5, mode="indeterminate")
        self.prog.pack(side="left", fill="x", expand=True, padx=6)
        ttk.Label(r5, text=T("Language (after restart):")).pack(side="left", padx=(12, 4))
        names = {"auto": "auto", "en": "English", "de": "Deutsch"}
        self.lang = tk.StringVar(value=names.get(self.st.get("language", "auto"), "auto"))
        lc = ttk.Combobox(r5, values=list(names.values()), textvariable=self.lang, width=9, state="readonly")
        lc.pack(side="left")
        lc.bind("<<ComboboxSelected>>", lambda e: self.save(language={v: k for k, v in names.items()}[self.lang.get()]))
        self.log = tk.Text(self.root, height=7, wrap="none", state="disabled")
        self.log.pack(fill="both", expand=False, padx=6, pady=(0, 6))

    # ------------------------------------------------------------ helpers
    def write(self, line: str):
        self.q.put(("log", line))

    def _poll(self):
        try:
            while True:
                kind, val = self.q.get_nowait()
                if kind == "log":
                    self.log.configure(state="normal")
                    self.log.insert("end", val + "\n")
                    self.log.see("end")
                    self.log.configure(state="disabled")
                elif callable(val):
                    val()
        except queue.Empty:
            pass
        self.root.after(80, self._poll)

    def bg(self, fn, done=None, label="", job=""):
        """fn in the background; then done(result) in the window thread. Errors go to the log."""
        self.job = job
        self._busy(True, label)

        def work():
            try:
                res = fn()
                self.q.put(("call", lambda: (self._busy(False), done and done(res))))
            except SystemExit as e:
                self.write(T("Error: {msg}", msg=e))
                self.q.put(("call", lambda: self._busy(False)))
            except Exception as e:  # noqa: BLE001
                self.write(T("Error: {msg}", msg=f"{type(e).__name__}: {e}"))
                self.q.put(("call", lambda: self._busy(False)))
        threading.Thread(target=work, daemon=True).start()

    def _busy(self, on, label=""):
        self.busy = on
        if on:
            self.prog.start(12)
            self.go.state(["disabled"])
            if label:
                self.write(label)
        else:
            self.prog.stop()
            self.go.state(["!disabled"])
            self.stop.state(["disabled"])

    def save(self, **kw):
        self.st.update(kw)
        convert.save_settings(self.st)

    # ------------------------------------------------------------ projects
    def refresh_projects(self):
        from projects import find_projects  # noqa: PLC0415
        dirs = list(self.dirs)
        self.bg(lambda: find_projects(dirs), self._got_projects, T("Searching VRChat projects …"))

    def _got_projects(self, res):
        self.projects = res
        self.write(T("{n} project(s) found.", n=len(res)) + ("" if res else T(" Use “Add folder …” to choose the folder with your Unity projects.")))
        self._fill_projects()
        last = self.st.get("project")
        for iid in self.ptree.get_children():
            if self.projects[int(iid)]["path"] == last:
                self.ptree.selection_set(iid)
                self.ptree.see(iid)
                break

    def _fill_projects(self):
        f = self.search.get().lower()
        self.ptree.delete(*self.ptree.get_children())
        for i, p in enumerate(self.projects):
            if f and f not in (p["name"] + " " + p["path"]).lower():
                continue
            when = time.strftime("%Y-%m-%d", time.localtime(p["modified"])) if p["modified"] else ""
            self.ptree.insert("", "end", iid=str(i), values=(p["name"], p["unity"], when, p["source"].replace("Folder", T("Folder"))))

    def add_dir(self):
        d = filedialog.askdirectory(title=T("Folder with Unity projects"))
        if d:
            if d not in self.dirs:
                self.dirs.append(d)
                self.save(dirs=self.dirs)
            self.refresh_projects()

    def current_project(self):
        sel = self.ptree.selection()
        return self.projects[int(sel[0])] if sel else None

    def _interrupt_preview(self, retry) -> bool:
        """If only a preview is running: cancel it and call retry again afterwards."""
        if self.busy and self.job in ("preview", "viewer"):
            self.cancel = True
            self.root.after(300, retry)
            return True
        return False

    def on_project(self):
        p = self.current_project()
        if self._interrupt_preview(self.on_project):
            return
        if not p or self.busy:
            return
        self.ppath.configure(text=p["path"])
        self.save(project=p["path"])
        self.alist.delete(0, "end")
        self.ainfo.configure(text=T("searching avatars …"))
        self._clear_options()
        self.bg(lambda: convert.list_avatars(p["path"]), lambda res: self._got_avatars(p, res), T("Avatars in {name} …", name=p["name"]))

    def _got_avatars(self, p, cands):
        self.cands = cands
        for c in cands:
            rel = os.path.relpath(c["file"], p["path"])
            self.alist.insert("end", f"{c['label']}   ({rel})" + (T("  · uploaded") if c["blueprint"].startswith("avtr_") else ""))
        if not cands:
            from project_config import EMPTY_PROJECT, has_avatar_files  # noqa: PLC0415
            self.ainfo.configure(text=T("No avatar (VRCAvatarDescriptor) found.") if has_avatar_files(p["path"]) else T(EMPTY_PROJECT))
            return
        self.ainfo.configure(text=T("{n} avatar(s). ", n=len(cands)) + (T("Selected automatically.") if len(cands) == 1 else T("Please choose.")))
        idx = 0
        last = self.st.get("avatars", {}).get(p["path"], {}).get("_last")
        for i, c in enumerate(cands):
            if c["label"] == last:
                idx = i
        self.alist.selection_set(idx)
        self.alist.see(idx)
        self.on_avatar()

    # ------------------------------------------------------------ Avatar
    def on_avatar(self):
        p = self.current_project()
        sel = self.alist.curselection()
        if self._interrupt_preview(self.on_avatar):
            return
        if not p or not sel or self.busy:
            return
        i = sel[0]
        c = self.cands[i]
        self._clear_options()

        def work():
            cfg = convert.analyze(p["path"], i, log=self.write)
            return cfg, convert.options(cfg)
        self.bg(work, lambda r: self._got_options(p, c, *r), T("Reading {name} …", name=c["label"]))

    def _avatar_key(self, p, c):
        return p["path"], c["label"]

    def _got_options(self, p, c, cfg, opts):
        self.cfg, self.opts = cfg, opts
        saved = self.st.get("avatars", {}).get(p["path"], {}).get(c["label"], {})
        self.name.set(saved.get("name") or cfg["name"])
        self.scale.set(saved.get("scale", 1.0))
        self._saved = saved
        self._fill_options()
        n = len(opts["menu"])
        self.ainfo.configure(text=T("{name}: {menu} toggles in the menu, {params} parameters, {mats} materials.",
                                        name=c["label"], menu=n, params=len(opts["params"]), mats=len(opts["materials"])))
        self.refresh_preview()

    def _clear_options(self):
        self.cfg = self.opts = None
        if self.viewer:
            self.viewer.set_state(None)
        self.tog.clear()
        self.hid.clear()
        self.hide_vars.clear()
        self.param_widgets.clear()

    def _fill_options(self):
        if not self.opts:
            return
        saved = getattr(self, "_saved", {}) or {}
        sparams = saved.get("params", {})
        self.tog.clear()
        self.param_widgets.clear()
        params = {p["name"]: p for p in self.opts["params"]}
        groups: dict[str, list[dict]] = {}
        for m in self.opts["menu"]:
            groups.setdefault(m["param"], []).append(m)
        fr = self.tog.inner
        row = 0
        bold = ("TkDefaultFont", 9, "bold")
        section = None
        for pname, entries in groups.items():
            p = params[pname]
            head, _, short = entries[0]["label"].rpartition(" / ")
            if head != section:
                section = head
                ttk.Label(fr, text=head or T("Menu"), font=bold).grid(row=row, column=0, columnspan=2, sticky="w", pady=(6 if row else 0, 0))
                row += 1
            for e in entries:
                e["short"] = e["label"].rpartition(" / ")[2]
            cur = float(sparams.get(pname, p["default"]))
            kinds = {e["kind"] for e in entries}
            if "radial" in kinds:
                v = tk.DoubleVar(value=cur)
                ttk.Label(fr, text="   " + entries[0]["short"]).grid(row=row, column=0, sticky="w")
                ttk.Scale(fr, from_=0, to=1, variable=v).grid(row=row, column=1, sticky="ew", padx=4)
                v.trace_add("write", self._changed)
                self.param_widgets[pname] = ("float", v, None)
            elif len(entries) == 1:
                e = entries[0]
                v = tk.BooleanVar(value=abs(cur - e["value"]) < 1e-6)
                ttk.Checkbutton(fr, text=e["short"], variable=v).grid(row=row, column=0, columnspan=2, sticky="w", padx=(12, 0))
                v.trace_add("write", self._changed)
                off = 0.0 if e["value"] != 0 else 1.0
                self.param_widgets[pname] = ("toggle", v, (e["value"], off))
            else:
                labels = [T("(off)")] + [e["short"] for e in entries]
                values = [0.0] + [e["value"] for e in entries]
                sel = next((lab for lab, val in zip(labels, values) if abs(val - cur) < 1e-6), labels[0])
                v = tk.StringVar(value=sel)
                ttk.Label(fr, text="   " + pname).grid(row=row, column=0, sticky="w")
                ttk.Combobox(fr, values=labels, textvariable=v, state="readonly").grid(row=row, column=1, sticky="ew", padx=4)
                v.trace_add("write", self._changed)
                self.param_widgets[pname] = ("choice", v, dict(zip(labels, values)))
            row += 1
        if self.allparams.get():
            ttk.Label(fr, text=T("More parameters"), font=bold).grid(row=row, column=0, columnspan=2, sticky="w", pady=(6, 0))
            row += 1
            for p in self.opts["params"]:
                if p["name"] in groups:
                    continue
                cur = float(sparams.get(p["name"], p["default"]))
                if p["type"] == "bool":
                    v = tk.BooleanVar(value=cur >= 0.5)
                    ttk.Checkbutton(fr, text=p["name"], variable=v).grid(row=row, column=0, columnspan=2, sticky="w")
                    v.trace_add("write", self._changed)
                    self.param_widgets[p["name"]] = ("toggle", v, (1.0, 0.0))
                else:
                    v = tk.StringVar(value=f"{cur:g}")
                    ttk.Label(fr, text=f"{p['name']} ({p['type']})").grid(row=row, column=0, sticky="w")
                    ttk.Entry(fr, textvariable=v, width=8).grid(row=row, column=1, sticky="w", padx=4)
                    v.trace_add("write", self._changed)
                    self.param_widgets[p["name"]] = ("number", v, None)
                row += 1
        if row == 0:
            ttk.Label(fr, text=T("No toggles found in the expressions menu."), foreground="gray").grid(row=0, column=0, sticky="w")
        fr.columnconfigure(1, weight=1)

        self.hid.clear()
        self.hide_vars.clear()
        shide = set(saved.get("hide", self.cfg.get("hide_materials", []) if self.cfg else []))
        for i, m in enumerate(self.opts["materials"]):
            v = tk.BooleanVar(value=m in shide)
            ttk.Checkbutton(self.hid.inner, text=m, variable=v).grid(row=i // 2, column=i % 2, sticky="w", padx=(0, 12))
            v.trace_add("write", self._changed)
            self.hide_vars[m] = v
        self._changed()

    def chosen_params(self) -> dict:
        """Only values that differ from the default."""
        defaults = {p["name"]: p["default"] for p in (self.opts or {}).get("params", [])}
        res = {}
        for name, (kind, var, extra) in self.param_widgets.items():
            if kind == "toggle":
                val = extra[0] if var.get() else extra[1]
            elif kind == "choice":
                val = extra.get(var.get(), 0.0)
            elif kind == "number":
                try:
                    val = float(var.get())
                except ValueError:
                    continue
            else:
                val = float(var.get())
            if abs(val - defaults.get(name, 0.0)) > 1e-6:
                res[name] = round(val, 4)
        return res

    # ------------------------------------------------------------ preview
    def current_cfg(self) -> dict | None:
        if not self.cfg:
            return None
        try:
            scale = float(self.scale.get())
        except (ValueError, tk.TclError):
            scale = 1.0
        hide = [m for m, v in self.hide_vars.items() if v.get()]
        return dict(self.cfg, name=convert.safe_name(self.name.get()), scale=scale, hide_materials=hide,
                    param_overrides=self.chosen_params())

    def show_preview(self, png: str | None):
        if self.pvmode.get() == "3d":
            return
        if not png or not os.path.isfile(png):
            self._pvimg = None
            self.pv.configure(image="", text=T("no preview"))
            return
        try:
            img = tk.PhotoImage(file=png)
            k = max(1, -(-max(img.width(), img.height()) // 300))  # shrink to about 300 px
            img = img.subsample(k, k) if k > 1 else img
        except tk.TclError as e:
            self.pv.configure(image="", text=T("Image not readable: {msg}", msg=e))
            return
        self._pvimg = img
        self.pv.configure(image=img, text="")

    def on_preview_mode(self):
        self.save(preview_mode=self.pvmode.get())
        self.refresh_preview()

    def on_preview_button(self):
        if self.pvmode.get() == "3d":
            self.start_viewer(open_browser=True)
        else:
            self.start_preview(force=True)

    def refresh_preview(self):
        if self.pvmode.get() == "3d":
            self.pvbtn.configure(text=T("Open in browser"))
            self.start_viewer()
        else:
            self.pvbtn.configure(text=T("Update preview"))
            self.start_preview()

    def _changed(self, *_):
        """A toggle or hidden part changed: update the 3D preview right away (debounced)."""
        if self.pvmode.get() != "3d" or not self.live:
            return
        if self._change_job:
            self.root.after_cancel(self._change_job)
        self._change_job = self.root.after(120, self._push_state)

    def _push_state(self):
        self._change_job = None
        cfg = self.current_cfg()
        if cfg and self.live:
            self.live.update(cfg)

    def _ensure_viewer(self):
        if self.viewer:
            return
        import viewer  # noqa: PLC0415
        texts = {k: T(v) for k, v in (
            ("title", "Avatar Skins – 3D preview"), ("hint", "Drag: rotate · Wheel: zoom · Right drag: move"),
            ("reset", "Reset view"), ("loading", "Loading model …"), ("waiting", "Choose an avatar in the converter."),
            ("disconnected", "No connection to the converter.\nIs the converter window still open?"),
            ("failed", "Model could not be loaded"))}
        self.viewer = viewer.ViewerServer(texts)
        self.live = viewer.LiveState(self.viewer, self.write)

    def start_viewer(self, open_browser=False):
        cfg = self.current_cfg()
        self._pvimg = None
        self._ensure_viewer()
        url = self.viewer.url
        self.pv.configure(image="", text=T("3D preview in the browser:\n{url}\n\nToggles here apply immediately.", url=url))
        if open_browser or not self._viewer_opened:
            self._viewer_opened = True
            webbrowser.open(url)
        if not cfg:
            return
        self.live.update(cfg)
        glb = convert.viewer_model_path(cfg)
        if os.path.isfile(glb):
            self.viewer.set_message("")
            self.viewer.set_model(glb, os.path.basename(glb))
            return
        if self.busy:
            return
        self.viewer.set_message(T("Preparing the 3D model …\n(Blender, about 10–30 s, only the first time)"))
        blender = self.blender.get().strip() or None
        self.cancel = False
        self.stop.state(["!disabled"])

        def done(path):
            self.viewer.set_message("")
            self.viewer.set_model(path, os.path.basename(path))
        def work():
            try:
                return convert.make_viewer_model(cfg, blender, self.write, lambda: self.cancel)
            except BaseException:
                self.viewer.set_message(T("The 3D model could not be created (details in the converter window)."))
                raise
        self.bg(work, done, T("Preparing the 3D model …"), job="viewer")

    def start_preview(self, force=False):
        cfg = self.current_cfg()
        if not cfg or self.busy:
            return
        png = convert.preview_path(cfg)
        if os.path.isfile(png):
            self.show_preview(png)
            return
        if not force and not self.st.get("autopreview", True):
            return
        self.pv.configure(image="", text=T("Rendering preview …\n(Blender, about 10–20 s)"))
        blender = self.blender.get().strip() or None
        self.cancel = False
        self.stop.state(["!disabled"])
        self.bg(lambda: convert.make_preview(cfg, blender, self.write, lambda: self.cancel), self.show_preview,
                T("Rendering preview …"), job="preview")

    # ------------------------------------------------------------ converting
    def pick_outdir(self):
        d = filedialog.askdirectory(title=T("Save to:").rstrip(":"), initialdir=self.outdir.get() or None)
        if d:
            self.outdir.set(d)

    def pick_blender(self):
        f = filedialog.askopenfilename(title=T("Choose Blender"))
        if f:
            self.blender.set(f)

    def do_cancel(self):
        self.cancel = True

    def start_convert(self):
        p = self.current_project()
        sel = self.alist.curselection()
        if not p or not sel or not self.cfg:
            messagebox.showinfo(T("Converter"), T("Please choose a project and an avatar first."))
            return
        c = self.cands[sel[0]]
        cfg = self.current_cfg()
        name, scale, hide, params = cfg["name"], cfg["scale"], cfg["hide_materials"], cfg["param_overrides"]
        png = convert.preview_path(cfg)
        os.makedirs(os.path.dirname(png), exist_ok=True)
        outdir = self.outdir.get().strip() or os.path.join(os.path.expanduser("~"), "AvatarSkins")
        out = os.path.join(outdir, name + ".vrm")
        inst = self.game_dirs[:1] if self.install.get() and self.game_dirs else []
        maxtex = int(self.maxtex.get() or 1024)
        try:
            maxtris = max(0, int(self.maxtris.get().strip() or 280000))
        except ValueError:
            maxtris = 280000
        blender = self.blender.get().strip() or None
        avatars = self.st.setdefault("avatars", {})
        pa = avatars.setdefault(p["path"], {})
        pa["_last"] = c["label"]
        pa[c["label"]] = {"name": name, "scale": scale, "hide": hide, "params": params}
        self.save(outdir=outdir, install=bool(self.install.get()), maxtex=maxtex, maxtris=maxtris, blender=self.blender.get().strip())
        if os.path.exists(out) and not messagebox.askyesno(T("Converter"), T("{path} already exists. Replace it?", path=out)):
            return
        self.cancel = False
        self.stop.state(["!disabled"])
        if params:
            self.write(T("Toggles: ") + ", ".join(f"{k}={v:g}" for k, v in params.items()))
        if hide:
            self.write(T("Hidden: ") + ", ".join(hide))
        self.bg(lambda: convert.convert(cfg, out, maxtex, 1.0, blender, inst, self.write, lambda: self.cancel, preview=png, max_triangles=maxtris),
                lambda res: self.show_preview(png) or messagebox.showinfo(T("Converter"), T("Done:\n{path}", path=res) + (T("\n\nAlso placed in:\n{path}", path=inst[0]) if inst else "")),
                T("Converting {name} (takes a few minutes) …", name=name))


def run_gui(extra_dirs=()):
    root = tk.Tk()
    try:
        ttk.Style().theme_use("clam" if sys.platform.startswith("linux") else ttk.Style().theme_use())
    except tk.TclError:
        pass
    App(root, extra_dirs)
    root.mainloop()


if __name__ == "__main__":
    i18n.set_language(convert.load_settings().get("language"))
    run_gui(sys.argv[1:])
