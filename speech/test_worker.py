"""No hardware access. Exercise the CFFI format returned by RawInputStream."""
import io
import runpy
import sys
import unittest
import wave
from pathlib import Path
from unittest.mock import patch

import sounddevice as sd
from cffi import FFI

worker = runpy.run_path(str(Path(__file__).with_name("worker.py")))
ffi = FFI()


class FakeInput:
    def __init__(self, levels):
        self.levels = iter(levels)
        self.closed = False

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.closed = True

    def read(self, frames):
        value = next(self.levels)
        return ffi.buffer(ffi.new("short[]", [value] * frames)), False


class TestCapture(unittest.TestCase):
    def capture(self, levels):
        mic = FakeInput(levels)
        with patch.object(sd, "query_devices", return_value={"default_samplerate": 16000}), \
                patch.object(sd, "RawInputStream", return_value=mic), \
                patch("threading.Thread.start"), patch.object(sys, "stdout", io.StringIO()):
            audio = worker["microphone"]()
        self.assertTrue(mic.closed)
        with wave.open(audio, "rb") as wav:
            self.assertEqual(wav.getframerate(), 16000)
            return wav.getnframes() // 320

    def test_pause_after_utterance(self):
        self.assertEqual(self.capture([1200]*15+[0]*80), 15+65)

    def test_short_noise_not_an_utterance(self):
        self.assertEqual(self.capture([1300]*3+[0]*90+[750]*9+[0]*80), 3+90+9+65)

    def test_hard_limit(self):
        self.assertEqual(self.capture([1000]*1200), 1000)

    def test_explicit_stop(self):
        with patch("os.read", return_value=b"stop\r\n"), \
                patch("threading.Thread.start", lambda t: t.run()):
            mic = FakeInput([])
            with patch.object(sd, "query_devices", return_value={"default_samplerate": 16000}), \
                    patch.object(sd, "RawInputStream", return_value=mic), \
                    patch.object(sys, "stdout", io.StringIO()):
                worker["microphone"]()
            self.assertTrue(mic.closed)


if __name__ == "__main__":
    unittest.main()
