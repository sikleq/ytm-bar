# Карта памяти процесса только на чтение: выделенная личная память по базам выделения, раз в N секунд.
# Ничего в процессе не меняет. Запуск: python memmap.py <имя.exe> <секунд между снимками> <снимков> <файл>
import ctypes
import ctypes.wintypes as w
import datetime
import json
import subprocess
import sys
import time

kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
psapi = ctypes.WinDLL("psapi", use_last_error=True)


class MBI(ctypes.Structure):
    _fields_ = [("BaseAddress", ctypes.c_uint64), ("AllocationBase", ctypes.c_uint64), ("AllocationProtect", w.DWORD),
                ("PartitionId", w.WORD), ("RegionSize", ctypes.c_uint64), ("State", w.DWORD), ("Protect", w.DWORD), ("Type", w.DWORD)]


class PMC(ctypes.Structure):
    _fields_ = [("cb", w.DWORD), ("PageFaultCount", w.DWORD), ("PeakWorkingSetSize", ctypes.c_size_t), ("WorkingSetSize", ctypes.c_size_t),
                ("QuotaPeakPagedPoolUsage", ctypes.c_size_t), ("QuotaPagedPoolUsage", ctypes.c_size_t), ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
                ("QuotaNonPagedPoolUsage", ctypes.c_size_t), ("PagefileUsage", ctypes.c_size_t), ("PeakPagefileUsage", ctypes.c_size_t),
                ("PrivateUsage", ctypes.c_size_t)]


kernel32.OpenProcess.restype = w.HANDLE
kernel32.VirtualQueryEx.argtypes = [w.HANDLE, ctypes.c_uint64, ctypes.POINTER(MBI), ctypes.c_size_t]
kernel32.VirtualQueryEx.restype = ctypes.c_size_t
psapi.GetProcessMemoryInfo.argtypes = [w.HANDLE, ctypes.POINTER(PMC), w.DWORD]

MEM_COMMIT, MEM_PRIVATE = 0x1000, 0x20000


def find_pid(name):
    out = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {name}", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout
    for line in out.splitlines():
        parts = line.strip().strip('"').split('","')
        if len(parts) > 1 and parts[0].lower() == name.lower():
            return int(parts[1])
    return None


def snapshot(handle):
    groups, addr = {}, 0
    mbi = MBI()
    while kernel32.VirtualQueryEx(handle, addr, ctypes.byref(mbi), ctypes.sizeof(mbi)):
        if mbi.State == MEM_COMMIT and mbi.Type == MEM_PRIVATE:
            base = mbi.AllocationBase
            groups[base] = groups.get(base, 0) + mbi.RegionSize
        next_addr = mbi.BaseAddress + mbi.RegionSize
        if next_addr <= addr:
            break
        addr = next_addr
    return groups


def main():
    name, interval, count, path = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4]
    pid = find_pid(name)
    if not pid:
        raise SystemExit(f"нет процесса {name}")
    handle = kernel32.OpenProcess(0x0400 | 0x0010, False, pid)
    if not handle:
        raise SystemExit(f"OpenProcess: {ctypes.get_last_error()}")
    with open(path, "w", encoding="utf-8") as out:
        for i in range(count):
            pmc = PMC()
            pmc.cb = ctypes.sizeof(pmc)
            psapi.GetProcessMemoryInfo(handle, ctypes.byref(pmc), pmc.cb)
            groups = snapshot(handle)
            out.write(json.dumps({"t": datetime.datetime.now().strftime("%H:%M:%S"), "pid": pid, "private": pmc.PrivateUsage, "ws": pmc.WorkingSetSize,
                                  "groups": {hex(k): v for k, v in groups.items()}}) + "\n")
            out.flush()
            if i < count - 1:
                time.sleep(interval)


main()
