"""Клик по виджету без движения мыши: WM_LBUTTONDOWN/UP в окно виджета (координаты внутри окна, DIP=px при 100%).

python click_widget.py [x] [y]   (по умолчанию 40,24 — блок с названием)
"""
import ctypes
import sys
import time
from ctypes import wintypes

user32 = ctypes.windll.user32
user32.FindWindowW.restype = wintypes.HWND
user32.FindWindowExW.restype = wintypes.HWND
user32.FindWindowExW.argtypes = [wintypes.HWND, wintypes.HWND, wintypes.LPCWSTR, wintypes.LPCWSTR]
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]

WM_MOUSEMOVE, WM_LBUTTONDOWN, WM_LBUTTONUP = 0x0200, 0x0201, 0x0202
x = int(sys.argv[1]) if len(sys.argv) > 1 else 40
y = int(sys.argv[2]) if len(sys.argv) > 2 else 24

taskbar = user32.FindWindowW("Shell_TrayWnd", None)
widget = user32.FindWindowExW(taskbar, None, None, "YTM Bar Widget")
if not widget:
    sys.exit("виджет не найден")
lparam = (y << 16) | x
for msg, wparam in ((WM_MOUSEMOVE, 0), (WM_LBUTTONDOWN, 1), (WM_LBUTTONUP, 0)):
    user32.PostMessageW(widget, msg, wparam, lparam)
    time.sleep(0.05)
print("clicked", x, y)
