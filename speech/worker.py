"""One local utterance per process. JSON lines out, 'stop' on stdin to finish."""
import io
import json
import math
import os
from pathlib import Path
import sys
import threading
import time
import wave
from array import array

os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1")
LIMIT = 20


def report(state, text=""):
    print(json.dumps({"state": state, "text": text}), flush=True)


def microphone():
    import sounddevice as sd
    rate = int(sd.query_devices(kind="input")["default_samplerate"])
    frames = rate // 50
    done = threading.Event()

    def stop_on_input():
        # Parent exit also closes the pipe. Never keep capturing after that.
        if os.read(0, 64).strip() != b"stop":
            os._exit(1)
        done.set()

    data = bytearray()
    voiced = quiet = 0
    with sd.RawInputStream(samplerate=rate, channels=1, dtype="int16", blocksize=frames) as mic:
        threading.Thread(target=stop_on_input, daemon=True).start()
        report("listening")
        start = time.monotonic()
        while not done.is_set() and time.monotonic() - start < LIMIT and len(data) < LIMIT * rate * 2:
            block, overflow = mic.read(frames)
            if overflow:
                raise RuntimeError("overflow")
            data.extend(block)
            samples = array("h")
            samples.frombytes(block)
            rms = math.sqrt(sum(x*x for x in samples) / len(samples))
            if rms > 260:
                voiced += 1
                quiet = 0
            else:
                quiet += 1
                if voiced < 6:
                    voiced = 0
            if voiced >= 6 and quiet >= 65:
                break
    stream = io.BytesIO()
    with wave.open(stream, "wb") as wav:
        wav.setparams((1, 2, rate, 0, "NONE", ""))
        wav.writeframes(data)
    stream.seek(0)
    return stream


def read_pcm(path):
    if path.stat().st_size > 16 * 1024**2:
        raise ValueError()
    with wave.open(str(path), "rb") as wav:
        rate = wav.getframerate()
        if (wav.getsampwidth() != 2 or wav.getnchannels() not in (1, 2)
                or not 8000 <= rate <= 96000 or wav.getnframes() > rate * LIMIT):
            raise ValueError()
        data = wav.readframes(wav.getnframes())
        if len(data) != wav.getnframes() * wav.getnchannels() * 2:
            raise ValueError()
        buf = io.BytesIO()
        with wave.open(buf, "wb") as out:
            out.setparams(wav.getparams())
            out.writeframes(data)
        buf.seek(0)
        return buf


def transcribe(stream):
    import numpy as np
    from faster_whisper import WhisperModel
    import av
    with av.open(stream, mode="r", format="wav") as source:
        convert = av.AudioResampler(format="fltp", layout="mono", rate=16000)
        chunks = [out.to_ndarray().ravel() for frame in source.decode(audio=0)
                  for out in convert.resample(frame)]
        chunks.extend(out.to_ndarray().ravel() for out in convert.resample(None))
    if not chunks:
        return ""
    audio = np.concatenate(chunks)
    if len(audio) < 4000 or np.max(np.abs(audio)) < 0.006:
        return ""
    model = WhisperModel(str(Path(__file__).parent / "model"), device="cpu",
                         compute_type="int8", cpu_threads=4, local_files_only=True)
    parts, _ = model.transcribe(audio, language="zh", beam_size=5, temperature=0,
                                condition_on_previous_text=False, vad_filter=True,
                                vad_parameters={"min_silence_duration_ms": 500},
                                initial_prompt="简体中文。打开记事本，写诗、四行诗、小诗、古诗、七言绝句。浏览器设置。")
    return "".join(part.text for part in parts).strip()


if __name__ == "__main__":
    try:
        if len(sys.argv) == 3 and sys.argv[1] == "--wav":
            audio_file = read_pcm(Path(sys.argv[2]))
        elif sys.argv[1:] == ["--mic"]:
            audio_file = microphone()
        else:
            sys.exit(2)
    except Exception:
        report("device" if sys.argv[1:] == ["--mic"] else "format")
        sys.exit(1)
    report("processing")
    try:
        result = transcribe(audio_file)
        report("done" if result else "silence", result)
    except Exception:
        report("error")
        sys.exit(1)
