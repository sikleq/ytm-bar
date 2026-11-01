"""Плавность бегущей строки: как равномерно текст идёт во времени. Снимает строку исполнителя и ищет её сдвиг между кадрами.

python marquee_pace.py [секунд]  -> на панели должна бежать строка. Ничего не нажимает.
"""
import sys
import time

import numpy as np
from PIL import ImageGrab

SECONDS = float(sys.argv[1]) if len(sys.argv) > 1 else 8
BOX = (205, 1056, 380, 1072)


def profile():
    return np.asarray(ImageGrab.grab(BOX).convert("L"), dtype=float).sum(axis=0)


def shift(a, b, limit=14):
    best, at = 1e18, 0
    for s in range(0, limit):
        d = ((a[s:] - b[: len(b) - s]) ** 2).mean()
        if d < best:
            best, at = d, s
    return at


samples = []
prev = profile()
t_prev = time.perf_counter()
end = t_prev + SECONDS
total = 0
while time.perf_counter() < end:
    now_prof = profile()
    t = time.perf_counter()
    s = shift(prev, now_prof)
    if s < 14:
        total += s
        samples.append((t - t_prev, s))
    prev, t_prev = now_prof, t

steps = np.array([s for _, s in samples], dtype=float)
gaps = np.array([g for g, _ in samples])
moving = steps > 0
print(f"кадров {len(samples)}, средний промежуток {gaps.mean() * 1000:.0f} мс, сдвиг всего {total} точек")
speed = steps[moving] / gaps[moving] if moving.any() else np.array([0.0])
print(f"скорость точек в секунду: средняя {speed.mean():.1f}, разброс {speed.std():.1f}")
print(f"кадров без движения {int((~moving).sum())}, самый большой шаг {int(steps.max())}")
