# Разница снимков memmap.py: какие базы выделения растут между первым и последним снимком.
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")
base = os.path.dirname(os.path.abspath(__file__))
path = os.path.join(base, sys.argv[1] if len(sys.argv) > 1 else "map_a.jsonl")
snaps = [json.loads(line) for line in open(path, encoding="utf-8")]
MB = 1024 * 1024
print("снимков", len(snaps))
for s in snaps:
    print(s["t"], "личная %.2f МБ" % (s["private"] / MB), "рабочая %.1f" % (s["ws"] / MB), "баз", len(s["groups"]), "сумма %.2f" % (sum(s["groups"].values()) / MB))
a, b = snaps[0], snaps[-1]
keys = set(a["groups"]) | set(b["groups"])
diff = sorted(((b["groups"].get(k, 0) - a["groups"].get(k, 0), k) for k in keys), reverse=True)
print("всего %+.2f МБ" % ((b["private"] - a["private"]) / MB))
print("новые базы: %d на %.2f МБ, исчезли: %d на %.2f МБ" % (
    sum(1 for k in b["groups"] if k not in a["groups"]), sum(v for k, v in b["groups"].items() if k not in a["groups"]) / MB,
    sum(1 for k in a["groups"] if k not in b["groups"]), sum(v for k, v in a["groups"].items() if k not in b["groups"]) / MB))
for d, k in diff[:12]:
    if d:
        print(" +%8.3f МБ %s было %.2f стало %.2f" % (d / MB, k, a["groups"].get(k, 0) / MB, b["groups"].get(k, 0) / MB))
for d, k in diff[-6:]:
    if d < 0:
        print(" %9.3f МБ %s было %.2f стало %.2f" % (d / MB, k, a["groups"].get(k, 0) / MB, b["groups"].get(k, 0) / MB))
print("самые большие базы в конце:")
for k, v in sorted(b["groups"].items(), key=lambda kv: -kv[1])[:12]:
    print(" %8.2f МБ %s" % (v / MB, k))
