"""Lumi hangja és füle. A gépen Windows-hang és Whisper, a szemüvegen Piper és Canary; mind helyben fut."""
import asyncio
import io
import os
import sys
import tempfile
import threading
import wave
from concurrent.futures import ProcessPoolExecutor
from concurrent.futures.process import BrokenProcessPool
from pathlib import Path

HERE = Path(__file__).parent
CANARY = Path(os.environ.get("LUMI_CANARY", HERE / "canary"))
PIPER = Path(os.environ.get("LUMI_PIPER", HERE / "hang" / "hu_HU-anna-medium.onnx"))
PIPER_PITCH = float(os.environ.get("LUMI_PIPER_PITCH", "1.18"))
VOICE_ENGINE = os.environ.get("LUMI_VOICE_ENGINE", r"C:\HUB\plugins\voice")
PITCH, RATE = 1.55, 1.08          # kis, barátságos lény hangja


# ------------------------------------------------------------------ beszéd, Windows
async def _synth(text):
    from winrt.windows.media.speechsynthesis import SpeechSynthesizer
    from winrt.windows.storage.streams import DataReader
    voice = next((v for v in SpeechSynthesizer.all_voices if v.language.lower() == "hu-hu"), None)
    if voice is None:
        raise RuntimeError("nincs magyar hang telepítve")
    s = SpeechSynthesizer()
    s.voice = voice
    s.options.audio_pitch, s.options.speaking_rate = PITCH, RATE
    stream = await s.synthesize_text_to_stream_async(text)
    reader = DataReader(stream.get_input_stream_at(0))
    await reader.load_async(stream.size)
    buf = bytearray(stream.size)
    reader.read_bytes(buf)
    return bytes(buf)


def _synth_sync(text):
    return asyncio.run(_synth(text))


_tts, _tts_lock = None, threading.Lock()


def _speak_windows(text):
    """A Windows-hang és a Whisper egy folyamatban összeomlik, ezért a hang külön folyamatban él."""
    global _tts
    with _tts_lock:
        for attempt in range(2):
            if _tts is None:
                _tts = ProcessPoolExecutor(1)
            try:
                return _tts.submit(_synth_sync, text).result(timeout=20)
            except BrokenProcessPool:
                _tts = None
                if attempt:
                    raise


# ------------------------------------------------------------------ beszéd, szemüveg
_piper = None


def _speak_piper(text):
    global _piper
    from piper import PiperVoice, SynthesisConfig
    with _tts_lock:
        if _piper is None:
            _piper = PiperVoice.load(str(PIPER))
        out = io.BytesIO()
        with wave.open(out, "wb") as w:
            _piper.synthesize_wav(text, w, syn_config=SynthesisConfig(length_scale=PIPER_PITCH))
    # magasabb hang: lassabban mondatjuk el, és gyorsabban játsszuk le
    data = io.BytesIO(out.getvalue())
    with wave.open(data) as r:
        params, frames = r.getparams(), r.readframes(r.getnframes())
    res = io.BytesIO()
    with wave.open(res, "wb") as w:
        w.setparams(params)
        w.setframerate(int(params.framerate * PIPER_PITCH))
        w.writeframes(frames)
    return res.getvalue()


def speak(text):
    text = str(text)[:700]
    return _speak_windows(text) if sys.platform == "win32" else _speak_piper(text)


# ------------------------------------------------------------------ hallás
_stt, _stt_lock = None, threading.Lock()


def _samples(wav):
    import numpy as np
    with wave.open(io.BytesIO(wav)) as w:
        if w.getsampwidth() != 2:
            raise ValueError("16 bites hang kell")
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
        if w.getnchannels() > 1:
            x = x.reshape(-1, w.getnchannels()).mean(axis=1)
        return w.getframerate(), x


def prepare(rate, x):
    """16 kHz-es, egyenletes hangerejű hang; a halk beszéd így ugyanolyan jól érthető."""
    import numpy as np
    if rate != 16000:
        n = int(len(x) * 16000 / rate)
        x = np.interp(np.arange(n) * rate / 16000, np.arange(len(x)), x).astype(np.float32)
    peak = float(np.abs(x).max()) if len(x) else 0.0
    return x * min(0.5 / peak, 8.0) if peak > 0.003 else x


def _hear_canary(wav):
    """A nyelve magyarra van rögzítve: a magától nyelvet találgató modell a rövid mondatokat angolnak, orosznak vélte."""
    global _stt
    if _stt is None:
        import onnx_asr
        import onnxruntime
        o = onnxruntime.SessionOptions()
        o.intra_op_num_threads = 4
        o.add_session_config_entry("session.intra_op.allow_spinning", "0")     # a kép simasága az első
        _stt = onnx_asr.load_model("nemo-canary-1b-v2", str(CANARY), quantization="int8", sess_options=o,
                                   providers=["CPUExecutionProvider"])
        print("Beszédfelismerés: Canary")
    return str(_stt.recognize(prepare(*_samples(wav)), sample_rate=16000, language="hu")).strip()


def _hear_whisper(wav):
    global _stt
    if VOICE_ENGINE not in sys.path:
        sys.path.insert(0, VOICE_ENGINE)
    import engine
    if _stt is None:
        _stt, device = engine.load_model()
        print("Beszédfelismerés: Whisper,", device)
    fd, path = tempfile.mkstemp(suffix=".wav")
    try:
        with os.fdopen(fd, "wb") as f:
            f.write(wav)
        return engine.transcribe(_stt, engine.decode(path), "hu", hotwords="Lumi")
    finally:
        os.unlink(path)          # a felvétel nem marad a gépen


def hear(wav):
    """WAV -> magyar szöveg. A modell az első híváskor (vagy indításkor) töltődik be."""
    with _stt_lock:
        return _hear_canary(wav) if CANARY.is_dir() else _hear_whisper(wav)
