"""Check recording cleanup without touching a running Editor or real captures."""
import importlib.util
import signal
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("review_frames", Path(__file__).with_name("review-frames.py"))
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)


class ReviewCleanupTests(unittest.TestCase):
    def test_only_own_directory_is_removed_on_exit(self):
        with tempfile.TemporaryDirectory() as root:
            parent = Path(root) / "Captures" / "Tooling"
            parent.mkdir(parents=True)
            prior = parent / "frames-existing"
            prior.mkdir()
            sentinel = prior / "frame_0000.png"
            sentinel.write_bytes(b"prior")

            def write_frame(folder, frames, fps):
                (folder / "frame_0000.png").write_bytes(b"new")

            def cancel(*_):
                review.cancel(signal.SIGTERM, None)

            for outcome, expected in [(None, None), (RuntimeError, RuntimeError), (cancel, SystemExit)]:
                with (
                    self.subTest(outcome=outcome),
                    mock.patch.object(review, "ROOT", Path(root)),
                    mock.patch.object(sys, "argv", ["review-frames.py"]),
                    mock.patch.object(review.shutil, "which", return_value="available"),
                    mock.patch.object(review, "record", side_effect=write_frame),
                    mock.patch.object(review, "review", side_effect=outcome),
                ):
                    if expected:
                        with self.assertRaises(expected):
                            review.main()
                    else:
                        review.main()
                    self.assertEqual(list(parent.iterdir()), [prior])
                    self.assertEqual(sentinel.read_bytes(), b"prior")


if __name__ == "__main__":
    unittest.main()
