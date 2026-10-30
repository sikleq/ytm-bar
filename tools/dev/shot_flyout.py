"""Снимок всплывающего окна YTM Bar (ищется по заголовку «YTM Bar Player») вместе с панелью задач под ним."""
import ctypes
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab

user32 = ctypes.windll.user32
user32.FindWindowW.restype = wintypes.HWND
hwnd = user32.FindWindowW(None, "YTM Bar Player")
r = wintypes.RECT()
if not hwnd or not user32.IsWindowVisible(hwnd):
    raise SystemExit("всплывающее окно не открыто")
user32.GetWindowRect(hwnd, ctypes.byref(r))
print("flyout:", r.left, r.top, r.right, r.bottom)
out = Path(__file__).parent / "flyout_shot.png"
ImageGrab.grab(bbox=(r.left - 10, r.top - 10, r.right + 10, 1080), all_screens=True).save(out)
print(out)
