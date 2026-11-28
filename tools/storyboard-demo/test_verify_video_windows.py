"""Exercise the short-run video gate without starting Godot."""
import unittest

from verify_video_windows import validate_realtime


class VideoRealtimeGateTests(unittest.TestCase):
    @staticmethod
    def telemetry(updates, unavailable=0, endpoints=True):
        return (f"STORYBOARD_VIDEO_FRAMES mode=declared updates={updates} "
                f"unavailable_ticks={unavailable} endpoints={endpoints}\n")

    def test_accepts_a_bounded_short_window(self):
        validate_realtime(self.telemetry(45, 4), "video-av1-720p30")
        validate_realtime(self.telemetry(90), "video-h264-1080p60")

    def test_rejects_missing_or_frozen_video(self):
        for log in ('', self.telemetry(1), self.telemetry(89), self.telemetry(119, 5), self.telemetry(119, endpoints=False)):
            with self.subTest(log=log), self.assertRaises(RuntimeError):
                validate_realtime(log, "video-h264-1080p60")


if __name__ == '__main__':
    unittest.main()
