"""Собирает иконки из assets/icons/*.svg (Material Symbols, Apache 2.0) в ресурсы приложения.

Пишет:
  src/YtmBar/Resources/Icons.xaml    - Geometry для WPF (ключ Icon.<имя>)
  src/YtmBar/Assets/icons.js         - те же пути для скрипта внутри страницы

Запуск: python tools/gen_icons.py
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "assets" / "icons"
XAML = ROOT / "src" / "YtmBar" / "Resources" / "Icons.xaml"
JS = ROOT / "src" / "YtmBar" / "Assets" / "icons.js"

PATH_RE = re.compile(r'<path d="([^"]+)"')


def icon_name(file: Path) -> str:
    # play_arrow-fill.svg -> PlayArrow
    base = file.stem.removesuffix("-fill")
    return "".join(part.capitalize() for part in base.split("_"))


def load_icons() -> dict[str, str]:
    icons = {}
    for file in sorted(SRC.glob("*.svg")):
        paths = PATH_RE.findall(file.read_text("utf-8"))
        if len(paths) != 1:
            raise SystemExit(f"{file.name}: ожидался один <path>, найдено {len(paths)}")
        icons[icon_name(file)] = paths[0]
    return icons


def write_xaml(icons: dict[str, str]) -> None:
    # Material Symbols рисуются в viewBox "0 -960 960 960": сдвигаем на +960 по Y.
    lines = [
        '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
        "    <!-- Сгенерировано tools/gen_icons.py, руками не править -->",
    ]
    for name, d in icons.items():
        lines += [
            f'    <PathGeometry x:Key="Icon.{name}" Figures="{d}">',
            "        <PathGeometry.Transform><TranslateTransform Y=\"960\" /></PathGeometry.Transform>",
            "    </PathGeometry>",
        ]
    lines.append("</ResourceDictionary>")
    XAML.parent.mkdir(parents=True, exist_ok=True)
    XAML.write_text("\n".join(lines) + "\n", "utf-8")


def write_js(icons: dict[str, str]) -> None:
    JS.parent.mkdir(parents=True, exist_ok=True)
    JS.write_text(
        "// Сгенерировано tools/gen_icons.py, руками не править\n"
        f"const YTM_BAR_ICONS = {json.dumps(icons, indent=1)};\n",
        "utf-8",
    )


if __name__ == "__main__":
    found = load_icons()
    write_xaml(found)
    write_js(found)
    print(f"{len(found)} иконок: {', '.join(found)}")
