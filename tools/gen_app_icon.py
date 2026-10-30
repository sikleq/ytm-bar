"""Иконка приложения: белый эквалайзер Material «graphic_eq» (Apache 2.0) на скруглённом квадрате с градиентом «закат».

Пишет:
  assets/app-icon.svg            - исходник
  src/YtmBar/Assets/app.ico      - 16…256 px для exe, окна и трея
  assets/app-icon-preview.png    - все размеры рядом, для проверки глазом

Запуск: python tools/gen_app_icon.py
"""
import io
import re
from pathlib import Path

from PIL import Image
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
GLYPH = Path.home() / "tools/icons/node_modules/@material-symbols/svg-400/rounded/graphic_eq.svg"
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

glyph = re.search(r'<path d="([^"]+)"', GLYPH.read_text("utf-8")).group(1)
# 256×256: квадрат со скруглением 22%, градиент как у полосок «закат», глиф 62% по центру.
SVG = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
  <defs>
    <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#FF4E8C"/>
      <stop offset="1" stop-color="#FF9F43"/>
    </linearGradient>
    <linearGradient id="shine" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0" stop-color="#FFFFFF" stop-opacity="0.22"/>
      <stop offset="0.5" stop-color="#FFFFFF" stop-opacity="0"/>
    </linearGradient>
  </defs>
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#g)"/>
  <rect x="8" y="8" width="240" height="240" rx="56" fill="url(#shine)"/>
  <!-- Глиф крупнее (72%) и толще (обводка 44 из 960), иначе на 16–24 px полоски теряются -->
  <g transform="translate(35.4 35.4) scale(0.192)">
    <path transform="translate(0 960)" fill="#FFFFFF" stroke="#FFFFFF" stroke-width="44" stroke-linejoin="round" d="{glyph}"/>
  </g>
</svg>"""

(ROOT / "assets").mkdir(exist_ok=True)
(ROOT / "assets/app-icon.svg").write_text(SVG, "utf-8")

frames = []
with sync_playwright() as p:
    page = p.chromium.launch().new_page()
    for size in SIZES:
        page.set_viewport_size({"width": size, "height": size})
        page.set_content(f'<html><body style="margin:0;background:transparent">{SVG.replace("<svg ", f"<svg width=\"{size}\" height=\"{size}\" ")}</body></html>')
        frames.append(Image.open(io.BytesIO(page.screenshot(omit_background=True))).convert("RGBA"))

out = ROOT / "src/YtmBar/Assets/app.ico"
frames[-1].save(out, format="ICO", sizes=[(s, s) for s in SIZES], append_images=frames[:-1])

preview = Image.new("RGBA", (sum(SIZES) + 10 * len(SIZES), 256), (32, 32, 32, 255))
x = 0
for f in frames:
    preview.paste(f, (x, (256 - f.height) // 2), f)
    x += f.width + 10
preview.save(ROOT / "assets/app-icon-preview.png")
print(f"{out} ({', '.join(map(str, SIZES))})")
