"""Regression coverage for detailed chart report generation using only synthetic input."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = Path("tools/chart_stats.py")
SUMMARY = Path("tools/chart_stats_report.md")
SUMMARY_BYTES = b"# Synthetic stand-in for the tracked desensitized summary\n"
FIXTURE_NAME = "fixture_Map_1.1 - Synthetic [Casual].asset.json"


class ChartStatsTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="chart-stats-tests-")
        self.addCleanup(temp.cleanup)
        self.scratch = Path(temp.name)
        self.checkout = self.scratch / "checkout"
        (self.checkout / "tools").mkdir(parents=True)
        shutil.copyfile(ROOT / ".gitignore", self.checkout / ".gitignore")
        shutil.copyfile(ROOT / SCRIPT, self.checkout / SCRIPT)
        (self.checkout / SUMMARY).write_bytes(SUMMARY_BYTES)
        self.git("init", "-q", "--template=")
        self.git("add", "--", ".gitignore", str(SCRIPT), str(SUMMARY))
        self.index_status = self.git("status", "--porcelain", "--untracked-files=all").stdout

        self.charts = self.scratch / "charts"
        self.charts.mkdir()
        (self.charts / FIXTURE_NAME).write_text(json.dumps({
            "Baked_TotalMainNote": 1,
            "NotesCenter": [dict(Id=123, Type=1, Position=2, Width=1, BarTime=1, Baked_Second=2)],
            "NoteSystem__DropSpeeds": [dict(BarTime=1, Value=0.75)],
            "TimeLine": {"BakedBarSections": [dict(BPM=120, BarTime=0, Seconds=0)]},
        }), encoding="utf-8")

    def git(self, *args):
        return subprocess.run(["git", "-c", "core.autocrlf=false", *args], cwd=self.checkout,
                              check=True, capture_output=True, text=True)

    def invoke(self, *args):
        return subprocess.run([sys.executable, "-B", "-X", "utf8", str(SCRIPT),
                               "--charts", str(self.charts), *args], cwd=self.checkout,
                              capture_output=True, encoding="utf-8")

    def assert_checkout_unchanged(self):
        self.assertEqual((self.checkout / SUMMARY).read_bytes(), SUMMARY_BYTES)
        self.assertEqual(self.git("status", "--porcelain", "--untracked-files=all").stdout,
                         self.index_status)

    def test_requires_explicit_output(self):
        result = self.invoke()
        self.assertEqual(result.returncode, 2, result.stderr)
        self.assertIn("required: --out", result.stderr)
        self.assert_checkout_unchanged()

    def test_requires_explicit_input_even_with_an_allowed_output(self):
        output = self.scratch / "implicit-input.md"
        result = subprocess.run([sys.executable, "-B", "-X", "utf8", str(SCRIPT),
                                 "--out", str(output)], cwd=self.checkout,
                                capture_output=True, encoding="utf-8")
        self.assertEqual(result.returncode, 2, result.stderr)
        self.assertIn("required: --charts", result.stderr)
        self.assertFalse(output.exists())
        self.assert_checkout_unchanged()

    def test_rejects_tracked_and_unignored_checkout_paths(self):
        for path in (SUMMARY, self.checkout / SUMMARY, Path("tools/new-report.md")):
            with self.subTest(path=path):
                result = self.invoke("--out", str(path))
                self.assertEqual(result.returncode, 2, result.stderr)
                self.assertIn("--out must be outside", result.stderr)
                self.assert_checkout_unchanged()

    def test_generates_detailed_reports_only_in_private_locations(self):
        private_report = self.checkout / ".tmp/chart-stats/report.md"
        private_report.parent.mkdir(parents=True)
        relative_report = private_report.relative_to(self.checkout)
        self.git("check-ignore", "--", str(relative_report))
        outside_report = self.scratch / "report.md"
        for destination in (relative_report, outside_report):
            with self.subTest(destination=destination):
                result = self.invoke("--out", str(destination))
                self.assertEqual(result.returncode, 0, result.stderr)
                report = (self.checkout / destination).read_text(encoding="utf-8")
                self.assertIn(FIXTURE_NAME, report)
                self.assertIn('"Value": 0.75', report)
                self.assertIn('"Id": 123', report)
                self.assertIn("不推断实际判定档", report)
                self.assertNotIn("大多数谱面", report)
                self.assert_checkout_unchanged()

    def test_never_replaces_existing_report(self):
        destination = self.scratch / "previous.md"
        destination.write_bytes(b"previous report\n")
        result = self.invoke("--out", str(destination))
        self.assertEqual(result.returncode, 2, result.stderr)
        self.assertIn("--out must name a new file", result.stderr)
        self.assertEqual(destination.read_bytes(), b"previous report\n")
        self.assert_checkout_unchanged()
