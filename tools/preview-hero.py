"""Render the current face and hairstyle in four views without changing game assets."""
import argparse
import subprocess
import sys

sys.dont_write_bytecode = True
from asset_pipeline import ROOT, publish_files, workspace_temporary_directory


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", nargs="?", type=int, choices=range(1, 8), default=1)
    stage = parser.parse_args().stage
    destination = ROOT / "Captures" / "HeroPreview"
    with workspace_temporary_directory("hero-preview-") as scratch:
        command = [sys.executable, "tools/run-blender.py", "tools/build-player-corruption-portraits.py"]
        outputs = []
        for view in ("face", "three-quarter", "profile", "rear"):
            path = scratch / f"stage{stage}-{view}.png"
            command.extend(["--expect", str(path)])
            outputs.append((path, destination / path.name))
        command.extend(["--", "--head-preview", str(stage), "--review-dir", str(scratch)])
        subprocess.run(command, cwd=ROOT, check=True)
        publish_files(outputs)
    print("Hero preview saved in", destination)


if __name__ == "__main__":
    main()
