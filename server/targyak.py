"""Amit Lumi egyszer már összerakott: a kész tárgyak egy helyi fájlban, hogy legközelebb ne kelljen újra kitalálni."""
import json
import os
import threading
from pathlib import Path

from memoria import FILE

PATH = Path(os.environ.get("LUMI_PROPS", FILE.with_name("targyak.json")))
MAX = 80


class Toys:
    def __init__(self, path=PATH):
        self.path, self.lock = Path(path), threading.Lock()
        self.items = []                      # [{"name", "use", "parts"}], a legutóbb használt a végén
        try:
            d = json.loads(self.path.read_text(encoding="utf-8"))
            self.items = [{"name": str(x["name"]), "use": str(x["use"]), "parts": list(x["parts"])} for x in d if x["parts"]][-MAX:]
        except FileNotFoundError:
            pass
        except (OSError, ValueError, TypeError, KeyError) as e:
            print("A kész tárgyak nem olvashatók, üres listával indul:", repr(e))

    def names(self):
        with self.lock:
            return [f"{x['name']} ({x['use']})" for x in reversed(self.items)]

    def get(self, name, use):
        """Elsősorban ugyanarra a célra készült, különben ugyanaz a tárgy más célra."""
        key = name.strip().casefold()
        with self.lock:
            same = [x for x in self.items if x["name"].casefold() == key]
            hit = next((x for x in same if x["use"] == use), same[-1] if same else None)
            return hit["parts"] if hit else []

    def put(self, name, use, parts):
        key = name.strip().casefold()
        with self.lock:
            self.items = [x for x in self.items if (x["name"].casefold(), x["use"]) != (key, use)]
            self.items = (self.items + [{"name": name.strip(), "use": use, "parts": parts}])[-MAX:]
            try:
                tmp = self.path.with_suffix(".tmp")
                tmp.write_text(json.dumps(self.items, ensure_ascii=False), encoding="utf-8")
                tmp.replace(self.path)
            except OSError as e:
                print("A tárgy mentése nem sikerült:", repr(e))
