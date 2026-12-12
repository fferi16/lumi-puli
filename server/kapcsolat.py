"""Összeköti a Questet Lumi szerverével: kábelen és Wi-Fin is.

A gép kapcsolódik a szemüveghez (adb), ezért a gépen nem kell kaput nyitni a hálózat felé.
A kábelre csak a szemüveg újraindítása után van egyszer szükség."""
import json
import re
import shutil
import subprocess
import time
from pathlib import Path

SAVED = Path(__file__).with_name("szemuveg.json")
WIFI_PORT = 5555


def adb(*args, timeout=12):
    exe = shutil.which("adb")
    if exe is None:
        return ""
    try:
        r = subprocess.run([exe, *args], capture_output=True, text=True, encoding="utf-8", errors="replace",
                           timeout=timeout, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        return r.stdout
    except subprocess.TimeoutExpired:
        return ""


def devices(run=adb):
    """{azonosító: állapot}, pl. {'192.168.1.5:5555': 'device'}"""
    return dict(re.findall(r"^(\S+)\t(\w+)", run("devices"), re.M))


def load():
    try:
        ip = json.loads(SAVED.read_text(encoding="utf-8")).get("ip", "")
        return ip if re.fullmatch(r"[\d.]{7,15}", ip) else ""
    except (OSError, ValueError, AttributeError):
        return ""


def step(run=adb, saved=load, save=lambda ip: SAVED.write_text(json.dumps({"ip": ip}), encoding="utf-8"), port=8790):
    """Egy kör; visszaadja, hogyan érhető el a szemüveg: 'Wi-Fi', 'kábel' vagy ''."""
    dev = devices(run)
    ip = saved()
    # csak Quest, más androidos eszközhöz (pl. telefon) nem nyúl
    usb = [d for d, s in dev.items() if s == "device" and ":" not in d
           and "Quest" in run("-s", d, "shell", "getprop", "ro.product.model")]
    if usb:
        m = re.search(r"inet (\d+\.\d+\.\d+\.\d+)", run("-s", usb[0], "shell", "ip", "-f", "inet", "addr", "show", "wlan0"))
        if m and m[1] != ip:
            ip = m[1]
            save(ip)
        if ip and run("-s", usb[0], "shell", "getprop", "service.adb.tcp.port").strip() != str(WIFI_PORT):
            run("-s", usb[0], "tcpip", str(WIFI_PORT))
            return "kábel"                       # a szemüveg újraindítja a kapcsolatot, a következő kör folytatja
    wifi = f"{ip}:{WIFI_PORT}" if ip else ""
    if wifi and dev.get(wifi) != "device":
        if wifi in dev:
            run("disconnect", wifi)              # beragadt kapcsolat (elaludt a szemüveg)
        run("connect", wifi)
        dev = devices(run)
    for name, target in (("Wi-Fi", wifi), ("kábel", usb[0] if usb else "")):
        if target and dev.get(target) == "device":
            if f"tcp:{port} tcp:{port}" not in run("-s", target, "reverse", "--list"):
                run("-s", target, "reverse", f"tcp:{port}", f"tcp:{port}")
            return name
    return ""


def keep(port):
    last = None
    while True:
        try:
            now = step(port=port)
        except OSError as e:
            now, _ = "", print("Kapcsolathiba:", repr(e))
        if now != last:
            print("Szemüveg:", f"kapcsolódva ({now})" if now else
                  "nem elérhető. Kapcsold be, és ha újraindult, dugd be egyszer a kábelt.")
            last = now
        time.sleep(5)
