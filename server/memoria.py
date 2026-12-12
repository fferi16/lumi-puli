"""Lumi tartós memóriája: megjegyzett tények és az utolsó beszélgetés, egy helyi fájlban."""
import json
import os
import threading
import time
from pathlib import Path

FILE = Path(os.environ.get("LUMI_MEMORY", Path(__file__).with_name("memoria.json")))
MAX_FACTS, MAX_TALK = 200, 24


class Memory:
    def __init__(self, path=FILE):
        self.path, self.lock = Path(path), threading.Lock()
        self.facts, self.talk = [], []
        try:
            d = json.loads(self.path.read_text(encoding="utf-8"))
            self.facts = [str(f) for f in d.get("tenyek", [])][-MAX_FACTS:]
            self.talk = [[str(x) for x in t[:3]] for t in d.get("beszelgetes", []) if len(t) >= 3][-MAX_TALK:]
        except FileNotFoundError:
            pass
        except (OSError, ValueError, AttributeError, TypeError) as e:
            # a sérült fájlt félreteszi, nem írja felül
            print("A memória nem olvasható, félretéve:", repr(e))
            try:
                self.path.replace(self.path.with_suffix(f".serult-{int(time.time())}.json"))
            except OSError:
                pass

    def add(self, said, speech, remember=(), forget=()):
        with self.lock:
            drop = {str(f).strip().casefold() for f in forget or ()}
            self.facts = [f for f in self.facts if f.casefold() not in drop]
            known = {f.casefold() for f in self.facts}
            for f in remember or ():
                f = str(f).strip()[:200]
                if f and f.casefold() not in known:
                    self.facts.append(f)
                    known.add(f.casefold())
            self.facts = self.facts[-MAX_FACTS:]
            self.talk = (self.talk + [[time.strftime("%Y-%m-%d %H:%M"), said, speech]])[-MAX_TALK:]
            tmp = self.path.with_suffix(".tmp")
            tmp.write_text(json.dumps({"tenyek": self.facts, "beszelgetes": self.talk}, ensure_ascii=False, indent=1),
                           encoding="utf-8")
            tmp.replace(self.path)

    def prompt(self):
        with self.lock:
            facts = "\n".join("- " + f for f in self.facts) or "(még semmi)"
            talk = "\n".join(f"[{t}] Felhasználó: {a}\n[{t}] Lumi: {b}" for t, a, b in self.talk) or "(még nem beszéltetek)"
        return f"\n\nAMIRE EMLÉKSZEL (tények):\n{facts}\n\nA LEGUTÓBBI BESZÉLGETÉS:\n{talk}"
