"""Мини-экран: стиль окна (Alt+Tab) и ответы WM_NCHITTEST в разных точках (перетаскивание, растягивание)."""
import ctypes
from ctypes import wintypes

user32 = ctypes.windll.user32
user32.SendMessageW.restype = ctypes.c_ssize_t
user32.SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.GetWindowLongPtrW.restype = ctypes.c_ssize_t
user32.GetWindowLongPtrW.argtypes = [wintypes.HWND, ctypes.c_int]
user32.WindowFromPoint.restype = wintypes.HWND
user32.WindowFromPoint.argtypes = [wintypes.POINT]

WM_NCHITTEST = 0x0084
GWL_EXSTYLE = -20
WS_EX_TOOLWINDOW = 0x80
NAMES = {-1: "TRANSPARENT", 0: "NOWHERE", 1: "CLIENT", 2: "CAPTION", 10: "LEFT", 11: "RIGHT", 12: "TOP",
         13: "TOPLEFT", 14: "TOPRIGHT", 15: "BOTTOM", 16: "BOTTOMLEFT", 17: "BOTTOMRIGHT"}


def find_main():
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def enum(hwnd, _):
        buf = ctypes.create_unicode_buffer(256)
        user32.GetWindowTextW(hwnd, buf, 256)
        if buf.value == "YTM Bar" and user32.IsWindowVisible(hwnd):
            found.append(hwnd)
        return True

    user32.EnumWindows(enum, 0)
    return found[0] if found else None


hwnd = find_main()
r = wintypes.RECT()
user32.GetWindowRect(hwnd, ctypes.byref(r))
ex = user32.GetWindowLongPtrW(hwnd, GWL_EXSTYLE)
print(f"window {r.left},{r.top}-{r.right},{r.bottom}  toolwindow={bool(ex & WS_EX_TOOLWINDOW)}")
cx, cy = (r.left + r.right) // 2, (r.top + r.bottom) // 2
points = {"center": (cx, cy), "top-left ring": (r.left + 2, r.top + 2), "bottom-right ring": (r.right - 3, r.bottom - 3),
          "top-right zone": (r.right - 30, r.top + 20), "top-left zone": (r.left + 30, r.top + 20)}
for name, (x, y) in points.items():
    target = user32.WindowFromPoint(wintypes.POINT(x, y))
    lparam = (y & 0xFFFF) << 16 | (x & 0xFFFF)
    hit = user32.SendMessageW(target, WM_NCHITTEST, 0, lparam)
    buf = ctypes.create_unicode_buffer(128)
    user32.GetClassNameW(target, buf, 128)
    print(f"{name:18} -> {NAMES.get(hit, hit):12} ({buf.value})")
