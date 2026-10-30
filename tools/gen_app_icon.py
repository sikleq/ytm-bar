"""Иконка приложения: тающая пластинка под звёздным небом (индиго → розовый), выбор владельца 30.10.2026.

Пишет:
  assets/app-icon.svg, assets/app-icon-paused.svg  - исходники
  src/YtmBar/Assets/app.ico                         - 16…256 px для exe, окна и трея (музыка играет)
  src/YtmBar/Assets/app-paused.ico                  - значок трея на паузе: тусклее, с жёлтым значком паузы
  assets/app-icon-preview.png                       - все размеры рядом, для проверки глазом

Запуск: python tools/gen_app_icon.py
"""
import io
from pathlib import Path

from PIL import Image
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

# Пластинка: верх — круг, низ стекает каплями разной длины; самая длинная уходит в лужу.
MELT = ("M16 42 A32 32 0 0 1 80 42 C80 52 78 56 76 58 C74 61 75 66 74 70 C73 75 68 75 68 70 C68 66 67 63 64 63 "
        "C61 63 60 68 60 74 L60 86 L52 86 L52 70 C52 66 50 65 48 65 C45 65 44 68 43 72 C42 76 36 76 36 71 "
        "C36 66 35 62 32 62 C29 62 28 66 27 68 C25 72 20 70 21 65 C22 60 16 52 16 42 Z")

DEFS = f"""
  <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#312e81"/><stop offset="1" stop-color="#db2777"/></linearGradient>
  <linearGradient id="milky" x1="0" y1="1" x2="1" y2="0"><stop offset="0" stop-color="#f9a8d4" stop-opacity="0"/><stop offset=".5" stop-color="#fce7f3" stop-opacity=".3"/><stop offset="1" stop-color="#f9a8d4" stop-opacity="0"/></linearGradient>
  <linearGradient id="vin" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#52525b"/><stop offset=".45" stop-color="#0a0a0a"/><stop offset="1" stop-color="#27272a"/></linearGradient>
  <linearGradient id="label" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#67e8f9"/><stop offset="1" stop-color="#0891b2"/></linearGradient>
  <path id="melt" d="{MELT}"/>
  <clipPath id="mc"><use href="#melt"/></clipPath>
  <path id="star" d="M0 -3 L.7 -.7 L3 0 L.7 .7 L0 3 L-.7 .7 L-3 0 L-.7 -.7 Z" fill="#fff"/>"""

STARS = """
  <g fill="#fff"><circle cx="12" cy="14" r=".7"/><circle cx="22" cy="9" r=".5"/><circle cx="30" cy="20" r=".6" opacity=".7"/>
    <circle cx="62" cy="8" r=".6"/><circle cx="70" cy="16" r=".5" opacity=".6"/><circle cx="86" cy="22" r=".8"/>
    <circle cx="84" cy="44" r=".6" opacity=".7"/><circle cx="10" cy="40" r=".6"/><circle cx="8" cy="60" r=".5" opacity=".6"/>
    <circle cx="88" cy="62" r=".5"/><circle cx="14" cy="76" r=".6" opacity=".7"/><circle cx="82" cy="76" r=".7" opacity=".8"/>
    <circle cx="40" cy="7" r=".4"/><circle cx="54" cy="12" r=".4" opacity=".6"/><circle cx="20" cy="52" r=".4" opacity=".6"/>
    <circle cx="78" cy="34" r=".4"/>
    <use href="#star" transform="translate(78 10) scale(1.1)"/><use href="#star" transform="translate(14 26) scale(.8)"/>
    <use href="#star" transform="translate(88 52) scale(.7)"/></g>"""

RECORD = """
  <ellipse cx="56" cy="87" rx="26" ry="5" fill="#09090b"/>
  <ellipse cx="56" cy="86.5" rx="18" ry="2.6" fill="none" stroke="#f472b6" stroke-width=".8" opacity=".8"/>
  <use href="#melt" fill="url(#vin)"/>
  <g clip-path="url(#mc)" fill="none" stroke="#71717a" stroke-width=".7" opacity=".7">
    <circle cx="48" cy="42" r="28"/><circle cx="48" cy="42" r="24"/><circle cx="48" cy="42" r="20"/><circle cx="48" cy="42" r="16"/></g>
  <path d="M24 30 A28 28 0 0 1 42 15" stroke="#fff" stroke-width="2.5" fill="none" opacity=".55" stroke-linecap="round"/>
  <path d="M71 62 V68" stroke="#fff" stroke-width="1.3" opacity=".4" stroke-linecap="round"/>
  <path d="M55 70 V80" stroke="#fff" stroke-width="1.3" opacity=".4" stroke-linecap="round"/>
  <path d="M40 77 q0 3 2 3 q2 0 2-3 q0-2-2-5 q-2 3-2 5z" fill="#0a0a0a"/>"""


def svg(body: str) -> str:
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="4 4 88 88"><defs>{DEFS}</defs>{body}</svg>'


PLAYING = svg(f"""
  <rect x="4" y="4" width="88" height="88" rx="22" fill="url(#sky)"/>
  <path d="M4 70 L92 8 L92 28 L4 90 Z" fill="url(#milky)"/>{STARS}{RECORD}
  <circle cx="48" cy="42" r="10" fill="url(#label)"/>
  <path d="M45.5 38 L52 42 L45.5 46 Z" fill="#082f49"/>""")

# Пауза: та же картинка, но небо и пластинка тусклее, ярлык серый, в углу жёлтый значок паузы.
PAUSED = svg(f"""
  <rect x="4" y="4" width="88" height="88" rx="22" fill="url(#sky)" opacity=".45"/>
  <g opacity=".7">{STARS}{RECORD}</g>
  <circle cx="48" cy="42" r="10" fill="#71717a"/>
  <circle cx="72" cy="72" r="20" fill="#f59e0b"/>
  <rect x="64" y="62" width="6" height="20" rx="1.8" fill="#1c1917"/>
  <rect x="74" y="62" width="6" height="20" rx="1.8" fill="#1c1917"/>""")


def render(page, source: str) -> list[Image.Image]:
    frames = []
    for size in SIZES:
        page.set_viewport_size({"width": size, "height": size})
        sized = source.replace("<svg ", f'<svg width="{size}" height="{size}" ', 1)
        page.set_content(f'<html><body style="margin:0;background:transparent">{sized}</body></html>')
        frames.append(Image.open(io.BytesIO(page.screenshot(omit_background=True))).convert("RGBA"))
    return frames


def save_ico(frames: list[Image.Image], out: Path) -> None:
    frames[-1].save(out, format="ICO", sizes=[(s, s) for s in SIZES], append_images=frames[:-1])


(ROOT / "assets").mkdir(exist_ok=True)
(ROOT / "assets/app-icon.svg").write_text(PLAYING, "utf-8")
(ROOT / "assets/app-icon-paused.svg").write_text(PAUSED, "utf-8")

with sync_playwright() as p:
    page = p.chromium.launch().new_page()
    playing = render(page, PLAYING)
    paused = render(page, PAUSED)

save_ico(playing, ROOT / "src/YtmBar/Assets/app.ico")
save_ico(paused, ROOT / "src/YtmBar/Assets/app-paused.ico")

preview = Image.new("RGBA", (sum(SIZES) + 10 * len(SIZES), 2 * 256 + 10), (32, 32, 32, 255))
for row, frames in enumerate((playing, paused)):
    x = 0
    for f in frames:
        preview.paste(f, (x, row * 266 + (256 - f.height) // 2), f)
        x += f.width + 10
preview.save(ROOT / "assets/app-icon-preview.png")
print("app.ico, app-paused.ico:", ", ".join(map(str, SIZES)))
