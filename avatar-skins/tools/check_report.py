"""Overview (HTML) of the avatar check: pictures from the game plus the data check (task 028).

    python3 check_report.py <game>/BepInEx/data/avatar-check -d ../out/check/daten.json -o ../out/check/uebersicht.html

Entries to look at come first. The page only links the pictures, it stays next to them on this computer.
"""
from __future__ import annotations

import argparse
import html
import json
import os
import sys
from urllib.parse import quote

FLAGS = {"pink": "Shader-Fehler (Pink)", "gone": "Avatar fast verschwunden", "white": "viel reines Weiß", "same": "keine sichtbare Änderung"}
CSS = """body{font:15px system-ui;margin:20px;background:#15191f;color:#dfe6ee}a{color:#5fd6cf}summary{cursor:pointer;font-size:18px;
padding:6px 0}.n{color:#9aa7b5;font-size:13px}.g{display:flex;flex-wrap:wrap;gap:12px}.c{background:#1f2630;border-radius:8px;padding:8px;
width:470px}.c.f{outline:2px solid #e0a13c}.c img{width:232px}.t{font-weight:600}.w{color:#f0b95a}.bad{outline:3px solid #e05555!important}
#bar{position:sticky;top:0;background:#15191f;padding:8px 0;z-index:1}button,textarea{font:inherit}textarea{width:100%;height:120px}
body.only .c:not(.f){display:none}"""
JS = """const K='avatar-check',bad=new Set(JSON.parse(localStorage.getItem(K)||'[]'));
const cards=[...document.querySelectorAll('.c')];
function show(){cards.forEach(c=>{const b=bad.has(c.dataset.id);c.classList.toggle('bad',b);c.querySelector('input').checked=b});
document.getElementById('list').value=[...bad].join('\\n')}
cards.forEach(c=>c.querySelector('input').onchange=e=>{e.target.checked?bad.add(c.dataset.id):bad.delete(c.dataset.id);
localStorage.setItem(K,JSON.stringify([...bad]));show()});
document.getElementById('only').onchange=e=>document.body.classList.toggle('only',e.target.checked);show();"""


def load(folder: str) -> dict:
    """{avatar: result.json}; unreadable ones as an error, so that they are not overlooked."""
    res = {}
    for name in sorted(os.listdir(folder), key=str.lower):
        p = os.path.join(folder, name, "result.json")
        if not os.path.isfile(p):
            continue
        try:
            with open(p, encoding="utf-8-sig") as f:
                res[name] = json.load(f)
        except (OSError, ValueError) as e:
            res[name] = {"error": str(e)}
    return res


def label(shot: dict) -> str:
    path = shot.get("path") or ""
    name = " / ".join(x for x in ([path] if isinstance(path, str) else list(path)) + [shot["name"]] if x)
    return f"{name}: {shot['option'] or shot['value']}"


def card(avatar: str, shot: dict, link: str) -> str:
    e = html.escape
    flag = shot.get("flag")
    img = "".join(f'<a href="{e(link + quote(shot[k]))}"><img loading="lazy" src="{e(link + quote(shot[k]))}" alt="{t}"></a>'
                  for k, t in (("before", "vorher"), ("image", "nachher")))
    extra = f'<div class="n">dazu an: {e(shot["with"])}</div>' if shot.get("with") else ""
    warn = f'<div class="w">{e(FLAGS.get(flag, flag))}</div>' if flag else ""
    return (f'<div class="c{" f" if flag else ""}" data-id="{e(avatar + " | " + label(shot))}"><label class="t"><input type="checkbox"> '
            f'{e(label(shot))}</label>{warn}{extra}{img}</div>')


def page(results: dict, data: dict, link) -> str:
    """link(avatar) = address of its picture folder, ending in /."""
    e = html.escape
    def weight(name):
        r = results[name]
        return (0 if "error" in r else 1, -sum(bool(s.get("flag")) for s in r.get("shots", [])), name.lower())
    parts = []
    for name in sorted(results, key=weight):
        r = results[name]
        found = data.get(name, {}).get("findings", [])
        notes = "".join(f"<li>{e(f['level'])}: {e(f['entry'])}: {e(f['text'])}</li>" for f in found)
        notes = f"<details><summary class=n>Datenprüfung: {len(found)}</summary><ul class=n>{notes}</ul></details>" if found else ""
        if "error" in r:
            parts.append(f'<details open><summary>{e(name)} <span class="w">Fehler: {e(str(r["error"]))}</span></summary>{notes}</details>')
            continue
        shots = sorted(r.get("shots", []), key=lambda s: list(FLAGS).index(s["flag"]) if s.get("flag") in FLAGS else len(FLAGS))
        n = sum(bool(s.get("flag")) for s in shots)
        base = f'<img loading="lazy" src="{e(link(name))}base.jpg" alt="Standard" height="230">'
        pink = ' <span class="w">Pink schon im Standard</span>' if r.get("pink", 0) > 50 else ""
        parts.append(f'<details><summary>{e(name)} <span class="n">{r.get("controls", 0)} Einträge, {len(shots)} Bilder, '
                     f'<b>{n} ansehen</b></span>{pink}</summary>{base}{notes}<div class="g">'
                     + "".join(card(name, s, link(name)) for s in shots) + "</div></details>")
    total = sum(len(r.get("shots", [])) for r in results.values())
    marked = sum(bool(s.get("flag")) for r in results.values() for s in r.get("shots", []))
    missing = sorted(set(data) - set(results))
    rest = f'<p class="w">Noch nicht im Spiel geprüft: {e(", ".join(missing))}</p>' if missing else ""
    return (f'<!DOCTYPE html><html lang="de"><meta charset="utf-8"><title>Avatar-Prüfung</title><style>{CSS}</style><h1>Avatar-Prüfung</h1>'
            f'<p>{len(results)} Avatare, {total} Bilder, {marked} zum Ansehen. Links vorher, rechts nachher, je vorn und hinten.</p>{rest}'
            f'<div id="bar"><label><input type="checkbox" id="only"> nur auffällige</label></div>{"".join(parts)}'
            f'<h2>Als falsch angehakt</h2><textarea id="list" readonly></textarea><script>{JS}</script></html>')


def main(argv) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("folder", help="BepInEx/data/avatar-check of the game")
    ap.add_argument("-d", "--data", help="daten.json of check_avatars.py")
    ap.add_argument("-o", "--out", default="uebersicht.html")
    a = ap.parse_args(argv[1:])
    data = {}
    if a.data:
        with open(a.data, encoding="utf-8") as f:
            data = json.load(f)
    results = load(a.folder)
    root = "file://" + quote(os.path.abspath(a.folder)) + "/"
    with open(a.out, "w", encoding="utf-8") as f:
        f.write(page(results, data, lambda n: root + quote(n) + "/"))
    print(f"{len(results)} avatars -> {a.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
