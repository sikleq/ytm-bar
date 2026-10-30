"""Реальные границы иконок Material (viewBox 0 -960 960 960): помогает выровнять разные по высоте глифы.

python tools/icon_bounds.py SmartDisplay OpenInNew ...   (имена из Resources/Icons.xaml; без имён — все)
"""
import json
import re
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
icons = json.loads(re.search(r"=\s*(\{.*\});", (ROOT / "src/YtmBar/Assets/icons.js").read_text("utf-8"), re.S).group(1))
names = sys.argv[1:] or list(icons)
svg = "".join(f'<svg viewBox="0 -960 960 960" width="96" height="96"><path id="{n}" d="{icons[n]}"/></svg>' for n in names)
with sync_playwright() as p:
    page = p.chromium.launch().new_page()
    page.set_content(svg)
    for n in names:
        b = page.evaluate(f"(() => {{ const r = document.getElementById('{n}').getBBox(); return [r.x, r.y + 960, r.width, r.height]; }})()")
        x, y, w, h = (round(v) for v in b)
        print(f"{n:20} x {x:4}..{x + w:4}  y {y:4}..{y + h:4}  ({w}x{h})")
