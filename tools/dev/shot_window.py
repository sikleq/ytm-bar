"""Снимок окна YTM Bar целиком, даже если оно закрыто другими окнами (PrintWindow с PW_RENDERFULLCONTENT).

В отличие от cdp_check.py (снимок страницы) показывает полосы прокрутки и рамку окна: так проверяются отступы
у краёв. Пишет window.png и window_corner.png (правый нижний угол, увеличен в 3 раза) рядом со скриптом.

python tools/dev/shot_window.py
"""
import ctypes
import ctypes.wintypes as wt
import subprocess
from pathlib import Path

from PIL import Image

HERE = Path(__file__).parent
PW_RENDERFULLCONTENT = 2

user32 = ctypes.windll.user32
gdi32 = ctypes.windll.gdi32
user32.SetProcessDPIAware()
pid = int(subprocess.check_output(["powershell", "-NoProfile", "-Command",
                                   "(Get-Process YtmBar | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1).Id"]).strip())
windows = []


@ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
def collect(hwnd, _):
    owner = wt.DWORD()
    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
    if owner.value == pid and user32.IsWindowVisible(hwnd):
        r = wt.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        windows.append((hwnd, r.right - r.left, r.bottom - r.top))
    return True


class BITMAPINFOHEADER(ctypes.Structure):
    _fields_ = [("biSize", wt.DWORD), ("biWidth", wt.LONG), ("biHeight", wt.LONG), ("biPlanes", wt.WORD),
                ("biBitCount", wt.WORD), ("biCompression", wt.DWORD), ("biSizeImage", wt.DWORD),
                ("biXPelsPerMeter", wt.LONG), ("biYPelsPerMeter", wt.LONG), ("biClrUsed", wt.DWORD),
                ("biClrImportant", wt.DWORD)]


user32.EnumWindows(collect, 0)
hwnd, w, h = max(windows, key=lambda x: x[1] * x[2])  # главное окно — самое большое
hdc = user32.GetWindowDC(hwnd)
mem = gdi32.CreateCompatibleDC(hdc)
bmp = gdi32.CreateCompatibleBitmap(hdc, w, h)
gdi32.SelectObject(mem, bmp)
user32.PrintWindow(hwnd, mem, PW_RENDERFULLCONTENT)
info = BITMAPINFOHEADER(ctypes.sizeof(BITMAPINFOHEADER), w, -h, 1, 32, 0, 0, 0, 0, 0, 0)
buf = ctypes.create_string_buffer(w * h * 4)
gdi32.GetDIBits(mem, bmp, 0, h, buf, ctypes.byref(info), 0)
gdi32.DeleteObject(bmp)
gdi32.DeleteDC(mem)
user32.ReleaseDC(hwnd, hdc)

img = Image.frombuffer("RGBA", (w, h), buf, "raw", "BGRA", 0, 1).convert("RGB")
img.save(HERE / "window.png")
img.crop((w - 240, h - 110, w, h)).resize((720, 330), Image.NEAREST).save(HERE / "window_corner.png")
print(f"{w}x{h}: {HERE / 'window.png'}")
