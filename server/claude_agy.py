"""Lumi agya a saját Claude-előfizetéssel, a gépre telepített és bejelentkezett Claude Code-on át.

Egyetlen folyamat él, így gyors, és emlékszik a beszélgetésre. Az egyetlen eszköze a netes keresés:
fájlhoz, parancshoz nem fér hozzá, MCP-t és beállítást nem tölt be."""
import json
import os
import queue
import shutil
import subprocess
import tempfile
import threading

MODEL = os.environ.get("LUMI_CLAUDE_MODEL", "claude-opus-5-5")
MAX_TURNS = 40                  # ennyi mondat után tiszta lappal indul, hogy gyors maradjon


class ClaudeBrain:
    def __init__(self, system, schema):
        self.system = system            # függvény: induláskor a friss emlékeket is beleírja
        self.args = ["-p", "--model", MODEL, "--input-format", "stream-json", "--output-format", "stream-json",
                     "--verbose", "--json-schema", json.dumps(schema, ensure_ascii=False),
                     "--tools", "WebSearch", "--allowedTools", "WebSearch", "--strict-mcp-config", "--setting-sources", "", "--disable-slash-commands",
                     "--no-session-persistence", "--permission-mode", "dontAsk", "--effort", "low"]
        self.lock = threading.Lock()
        self.proc, self.turns, self.model = None, 0, ""

    def start(self):
        exe = shutil.which("claude")
        if exe is None:
            raise RuntimeError("a Claude Code nincs telepítve")
        # API-kulcs ne kerüljön át: csak az előfizetés használható, így nem keletkezhet külön számla
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("ANTHROPIC", "CLAUDE"))}
        env["MAX_THINKING_TOKENS"] = "0"
        self.proc = subprocess.Popen([exe, *self.args, "--system-prompt", self.system()], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                     stderr=subprocess.DEVNULL, text=True, encoding="utf-8", env=env,
                                     cwd=tempfile.gettempdir(), creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        self.turns = 0
        self.lines = queue.Queue()
        threading.Thread(target=self._read, args=(self.proc.stdout, self.lines), daemon=True).start()

    @staticmethod
    def _read(pipe, lines):
        for line in pipe:
            lines.put(line)
        lines.put(None)

    @staticmethod
    def logged_in():
        try:
            r = subprocess.run([shutil.which("claude") or "claude", "auth", "status"], capture_output=True, text=True,
                               encoding="utf-8", timeout=40, stdin=subprocess.DEVNULL,
                               creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            return bool(json.loads(r.stdout).get("loggedIn"))
        except (OSError, ValueError, AttributeError, subprocess.TimeoutExpired):
            return False

    def stop(self):
        if self.proc is not None:
            self.proc.kill()
            self.proc = None

    def ask(self, text, timeout=45, image=None):
        with self.lock:
            if self.proc is None or self.proc.poll() is not None or self.turns >= MAX_TURNS:
                self.stop()
                self.start()
            self.turns += 1
            try:
                content = text if image is None else [
                    {"type": "image", "source": {"type": "base64", "media_type": "image/jpeg", "data": image}},
                    {"type": "text", "text": text}]
                msg = {"type": "user", "message": {"role": "user", "content": content}}
                self.proc.stdin.write(json.dumps(msg, ensure_ascii=False) + "\n")
                self.proc.stdin.flush()
                while True:
                    line = self.lines.get(timeout=timeout)
                    if line is None:
                        raise RuntimeError("a Claude-folyamat leállt")
                    event = json.loads(line)
                    if event.get("type") == "assistant":
                        self.model = event.get("message", {}).get("model", "")     # a ténylegesen felelő modell
                    if event.get("type") != "result":
                        continue
                    if event.get("is_error"):
                        raise RuntimeError(str(event.get("result"))[:200])
                    out = event.get("structured_output")
                    return out if isinstance(out, dict) else json.loads(event["result"])
            except Exception:
                self.stop()         # félbemaradt válasz ne keveredjen a következőbe
                raise
