"""Review a short, silent BarGame Play Mode recording in disposable storage."""
import argparse
import json
import shutil
import signal
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def record(folder: Path, frames: int, fps: int) -> None:
    subprocess.run([
        "unity", "command", "script", "run", "--project-path", str(ROOT),
        "--file", "tools/RecordFrames.cs", "--entry", "RecordFrames.Start",
        "--args", json.dumps([folder.name, frames, fps]),
    ], cwd=ROOT, timeout=25, check=True)
    deadline = time.monotonic() + 32
    while not (folder / "finished").exists():
        if time.monotonic() > deadline:
            raise TimeoutError("Check Unity Recorder and the Editor console.")
        time.sleep(.2)
    if len(list(folder.glob("frame_*.png"))) != frames:
        raise RuntimeError("Incomplete recording. Check the Game view and Editor console.")


def review(folder: Path, frames: int, fps: int) -> None:
    video = folder / "review.mp4"
    subprocess.run([
        "ffmpeg", "-nostdin", "-v", "error", "-n", "-framerate", str(fps),
        "-i", str(folder / "frame_%04d.png"), "-c:v", "libx264", "-pix_fmt", "yuv420p",
        "-threads", "4", str(video),
    ], timeout=25, check=True)
    result = subprocess.check_output([
        "ffprobe", "-v", "error", "-count_frames", "-show_entries",
        "stream=codec_name,width,height,avg_frame_rate,nb_read_frames,duration",
        "-of", "json", str(video),
    ], timeout=15, text=True)
    stream, = json.loads(result)["streams"]
    print(stream)
    if int(stream["nb_read_frames"]) != frames or stream["avg_frame_rate"] != f"{fps}/1":
        raise RuntimeError("Encoded clip does not match the requested frames and rate.")
    if sys.stdin.isatty():
        print(f"Review {video} or frame_*.png in the same directory.", flush=True)
        input("Press Enter after review to delete the recording. ")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--frames", type=int, default=24)
    parser.add_argument("--fps", type=int, default=24)
    args = parser.parse_args()
    if not 1 <= args.fps <= 60 or not 1 <= args.frames <= 5 * args.fps:
        parser.error("Choose 1-60 fps and at most five seconds.")
    for name in ("unity", "ffmpeg", "ffprobe"):
        if not shutil.which(name):
            parser.error(f"Missing {name} on PATH")
    parent = ROOT / "Captures" / "Tooling"
    parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="frames-", dir=parent) as scratch:
        folder = Path(scratch)
        print(f"Temporary recording in {folder}", flush=True)
        record(folder, args.frames, args.fps)
        review(folder, args.frames, args.fps)


def cancel(signum, _frame):
    # Unwind TemporaryDirectory on runner cancellation or terminal hangup.
    raise SystemExit(128 + signum)


if __name__ == "__main__":
    signal.signal(signal.SIGTERM, cancel)
    if hasattr(signal, "SIGHUP"):
        signal.signal(signal.SIGHUP, cancel)
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        raise SystemExit(130) from None
    except (OSError, RuntimeError, subprocess.SubprocessError) as error:
        raise SystemExit(str(error)) from error
