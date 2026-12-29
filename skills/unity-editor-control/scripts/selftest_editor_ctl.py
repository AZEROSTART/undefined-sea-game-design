#!/usr/bin/env python3
"""Self-tests for unity_editor_ctl.py capture safety (no Editor or network needed).

Run: python3 scripts/selftest_editor_ctl.py -v
Covers positive publish, default no-overwrite, symlink (file + dangling) rejection, directory conflict,
explicit --overwrite replacing only regular files atomically, and failure paths leaving originals intact.
"""

from __future__ import annotations

import argparse
import io
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
import unity_editor_ctl as ctl  # noqa: E402


PNG = ctl.PNG_MAGIC + b"fake-png-payload"


def capture_args(output_path, overwrite=False, source="screen", camera=None):
    return argparse.Namespace(
        output_path=str(output_path),
        source=source,
        width=1500,
        height=900,
        camera=camera,
        overlay=None,
        overwrite=overwrite,
    )


class CaptureSafetyTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="unity-ctl-selftest-")
        self.root = Path(self.tmp.name)
        self.src = self.root / "src.png"
        self.src.write_bytes(PNG)

    def tearDown(self):
        self.tmp.cleanup()

    def leftovers(self):
        return [p.name for p in self.root.iterdir() if p.name.startswith(".unity-capture-") or ".publish-" in p.name]

    def test_positive_publish_no_overwrite(self):
        dst = self.root / "shot.png"
        size = ctl.publish_capture(self.src, dst, overwrite=False)
        self.assertEqual(size, len(PNG))
        self.assertEqual(dst.read_bytes(), PNG)
        self.assertTrue(self.src.exists())  # source temp untouched by publish_capture
        self.assertEqual(self.leftovers(), [])

    def test_default_refuses_existing_file_and_preserves_original(self):
        dst = self.root / "shot.png"
        dst.write_bytes(b"ORIGINAL")
        with self.assertRaises(ctl.CapturePublishError) as ctx:
            ctl.publish_capture(self.src, dst, overwrite=False)
        self.assertEqual(ctx.exception.code, ctl.EXIT_USAGE)
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")

    def test_refuses_symlink_target_and_preserves_link_and_victim(self):
        victim = self.root / "victim.txt"
        victim.write_bytes(b"KEEP")
        link = self.root / "link.png"
        os.symlink(victim, link)
        for overwrite in (False, True):
            with self.assertRaises(ctl.CapturePublishError) as ctx:
                ctl.publish_capture(self.src, link, overwrite=overwrite)
            self.assertIn("符号链接", str(ctx.exception))
            self.assertTrue(link.is_symlink())
            self.assertEqual(victim.read_bytes(), b"KEEP")

    def test_refuses_dangling_symlink(self):
        victim = self.root / "missing-target"
        link = self.root / "dangling.png"
        os.symlink(victim, link)
        with self.assertRaises(ctl.CapturePublishError):
            ctl.publish_capture(self.src, link, overwrite=False)
        self.assertTrue(link.is_symlink())
        self.assertFalse(victim.exists())

    def test_refuses_directory_target(self):
        dst = self.root / "adir"
        dst.mkdir()
        with self.assertRaises(ctl.CapturePublishError) as ctx:
            ctl.publish_capture(self.src, dst, overwrite=True)
        self.assertIn("目录", str(ctx.exception))
        self.assertTrue(dst.is_dir())

    def test_overwrite_replaces_atomically_after_success(self):
        dst = self.root / "shot.png"
        dst.write_bytes(b"OLD")
        size = ctl.publish_capture(self.src, dst, overwrite=True)
        self.assertEqual(size, len(PNG))
        self.assertEqual(dst.read_bytes(), PNG)
        self.assertEqual(self.leftovers(), [])

    def test_overwrite_failure_preserves_original(self):
        dst = self.root / "shot.png"
        dst.write_bytes(b"ORIGINAL")
        missing = self.root / "does-not-exist.png"
        with self.assertRaises(ctl.CapturePublishError):
            ctl.publish_capture(missing, dst, overwrite=True)
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")
        empty = self.root / "empty.png"
        empty.write_bytes(b"")
        with self.assertRaises(ctl.CapturePublishError):
            ctl.publish_capture(empty, dst, overwrite=True)
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")
        self.assertEqual(self.leftovers(), [])

    def test_cmd_capture_refuses_conflict_and_symlink_before_calling_unity(self):
        dst = self.root / "existing.png"
        dst.write_bytes(b"ORIGINAL")
        called = []
        with mock.patch.object(ctl, "run_capture", side_effect=lambda *a, **k: called.append(a) or (0, "", "")):
            for path, overwrite in ((dst, False), (dst, False)):
                err = io.StringIO()
                with redirect_stderr(err):
                    rc = ctl.cmd_capture("unity", self.root, capture_args(path, overwrite=overwrite))
                self.assertEqual(rc, ctl.EXIT_USAGE)
                self.assertIn("目标已存在", err.getvalue())
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")
        self.assertEqual(called, [])
        victim = self.root / "victim.txt"
        victim.write_bytes(b"KEEP")
        link = self.root / "link.png"
        os.symlink(victim, link)
        with mock.patch.object(ctl, "run_capture", side_effect=lambda *a, **k: called.append(a) or (0, "", "")):
            err = io.StringIO()
            with redirect_stderr(err):
                rc = ctl.cmd_capture("unity", self.root, capture_args(link, overwrite=True))
            self.assertEqual(rc, ctl.EXIT_USAGE)
            self.assertIn("符号链接", err.getvalue())
        self.assertEqual(called, [])
        self.assertEqual(victim.read_bytes(), b"KEEP")
        self.assertTrue(link.is_symlink())
        self.assertEqual(self.leftovers(), [])

    def _fake_capture(self, mode, payload=PNG):
        def fake(cmd, timeout=60):
            out_path = Path(cmd[cmd.index("--output-path") + 1])
            if mode == "write":
                out_path.write_bytes(payload)
                import json
                return 0, json.dumps({"savedPath": str(out_path), "bytes": len(payload), "width": 1500, "height": 900, "source": "screen", "gameViewWidth": 1500, "gameViewHeight": 900}), ""
            return 6, "", "simulated capture failure"
        return fake

    def test_cmd_capture_success_uses_temp_and_publishes(self):
        dst = self.root / "new.png"
        stdout = io.StringIO()
        with mock.patch.object(ctl, "run_capture", side_effect=self._fake_capture("write")):
            with redirect_stdout(stdout):
                rc = ctl.cmd_capture("unity", self.root, capture_args(dst, overwrite=False))
        self.assertEqual(rc, 0)
        self.assertEqual(dst.read_bytes(), PNG)
        self.assertIn('"savedPath"', stdout.getvalue())
        self.assertEqual(self.leftovers(), [])

    def test_cmd_capture_failure_protects_original_and_cleans_temp(self):
        dst = self.root / "existing.png"
        dst.write_bytes(b"ORIGINAL")
        with mock.patch.object(ctl, "run_capture", side_effect=self._fake_capture("fail")):
            err = io.StringIO()
            with redirect_stderr(err):
                rc = ctl.cmd_capture("unity", self.root, capture_args(dst, overwrite=True))
        self.assertEqual(rc, ctl.EXIT_COMMAND_FAILED)
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")
        self.assertEqual(self.leftovers(), [])

    def test_cmd_capture_rejects_non_png_without_touching_original(self):
        dst = self.root / "existing.png"
        dst.write_bytes(b"ORIGINAL")
        with mock.patch.object(ctl, "run_capture", side_effect=self._fake_capture("write", payload=b"not-a-png")):
            err = io.StringIO()
            with redirect_stderr(err):
                rc = ctl.cmd_capture("unity", self.root, capture_args(dst, overwrite=True))
        self.assertEqual(rc, ctl.EXIT_COMMAND_FAILED)
        self.assertIn("PNG", err.getvalue())
        self.assertEqual(dst.read_bytes(), b"ORIGINAL")
        self.assertEqual(self.leftovers(), [])


if __name__ == "__main__":
    unittest.main()
