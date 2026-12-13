"""Keep the independently published website within its curated asset boundary."""
from __future__ import annotations

import importlib.util
from pathlib import Path
import tempfile
import unittest
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[3]


def load_tool(name: str):
    spec = importlib.util.spec_from_file_location(name, ROOT / 'tools/site' / f'{name}.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class WebsiteTests(unittest.TestCase):
    def test_curated_payload_and_links(self) -> None:
        self.assertEqual([], load_tool('check').check())

    def test_wrong_language_switch_and_cross_language_navigation_are_reported(self) -> None:
        check = load_tool('check')
        pages = {path.resolve(): check.Page(path) for path in check.SITE.rglob('*.html')}
        guide = pages[(check.SITE / 'en/guide.html').resolve()]
        guide.language_links = [('zh-CN', '../index.html')]
        guide.navigation.append('../guide.html#edit')
        issues = check.edition_errors(pages)
        self.assertTrue(any('incorrect language switch' in issue for issue in issues))
        self.assertTrue(any('navigation leaves the selected language' in issue for issue in issues))

    def test_both_editions_keep_deep_links(self) -> None:
        check = load_tool('check')
        pages = {path.resolve(): check.Page(path) for path in check.SITE.rglob('*.html')}
        pages[(check.SITE / 'en/guide.html').resolve()].ids.discard('batch-panel')
        issues = check.edition_errors(pages)
        self.assertTrue(any('missing guide sections' in issue and 'batch-panel' in issue for issue in issues))

    def test_both_manuals_link_screenshots_and_sections(self) -> None:
        check = load_tool('check')
        illustrations = {'editor-workspace.webp', 'editor-placement.webp', 'editor-hold.webp'}
        for directory in check.EDITIONS.values():
            page = check.Page(check.SITE / directory / 'guide.html')
            with self.subTest(path=page.path):
                urls = map(urlsplit, page.navigation)
                targets = {check.local_target(page.path, url.path) for url in urls
                           if url.path and not url.netloc and not url.scheme}
                assets = check.SITE / 'assets'
                self.assertTrue({assets / name for name in illustrations} <= targets)
                self.assertTrue({'#' + anchor for anchor in check.GUIDE_ANCHORS} <= set(page.navigation))

    def test_chinese_coverage_tracks_html_entities_and_dynamic_copy(self) -> None:
        check = load_tool('check')
        css = (check.SITE / 'assets/site.css').read_text(encoding='utf-8')
        assets = [{'path': check.CJK_FONT, 'extraCharacters': '龘'}]
        with tempfile.TemporaryDirectory(prefix='du-site-cjk-') as directory:
            site = Path(directory)
            (site / 'guide.html').write_text('<p>中文 ABC 123 &#x9F98;</p>', encoding='utf-8')
            (site / 'guide.js').write_text("const status = '。';", encoding='utf-8')
            self.assertEqual(set(map(ord, '中文龘。')), check.site_cjk(site))
            self.assertEqual([], check.typography_errors(site, css, assets))
            self.assertTrue(any('U+9F98' in issue for issue in check.typography_errors(site, css, [
                {'path': check.CJK_FONT, 'extraCharacters': ''},
            ])))
            wrong_order = css.replace("'Space Grotesk','Dyna UV CJK'", "'Dyna UV CJK','Space Grotesk'")
            self.assertIn('expected a local Chinese-only font face after Space Grotesk',
                          check.typography_errors(site, wrong_order, assets))

    def test_play_guide_navigation_and_sections(self) -> None:
        check = load_tool('check')
        pages = {path.resolve(): check.Page(path) for path in check.SITE.rglob('*.html')}
        for directory in check.EDITIONS.values():
            play = pages[(check.SITE / directory / 'play.html').resolve()]
            self.assertTrue({'#' + anchor for anchor in check.PLAY_ANCHORS} <= set(play.navigation))
        play.ids.discard('controls')
        home = pages[(check.SITE / 'index.html').resolve()]
        home.navigation = [href for href in home.navigation if urlsplit(href).path != 'play.html']
        issues = check.edition_errors(pages)
        self.assertTrue(any('no link to play.html' in issue for issue in issues))
        self.assertTrue(any('missing game guide sections' in issue and 'controls' in issue for issue in issues))

    def test_license_line_endings_are_portable_but_content_is_checked(self) -> None:
        check = load_tool('check')
        with tempfile.TemporaryDirectory(prefix='du-site-eol-') as directory:
            path = Path(directory) / 'license.txt'
            path.write_bytes(b'Copyright\r\nLicense\r\n')
            self.assertEqual(b'Copyright\nLicense\n', check.asset_bytes(path))
            path.write_bytes(b'Copyright\nLicense\n')
            self.assertEqual(b'Copyright\nLicense\n', check.asset_bytes(path))
            path.write_bytes(b'Changed license\n')
            self.assertNotEqual(b'Copyright\nLicense\n', check.asset_bytes(path))
            binary = path.with_suffix('.woff2')
            binary.write_bytes(b'Binary\r\n')
            self.assertEqual(b'Binary\r\n', check.asset_bytes(binary))

    def test_pages_publishes_only_site(self) -> None:
        workflow = (ROOT / '.github/workflows/pages.yml').read_text(encoding='utf-8')
        self.assertIn('path: site\n', workflow)
        self.assertNotIn('path: .\n', workflow)
        self.assertIn('python -B tools/site/check.py', workflow)
        self.assertIn('pages: write', workflow)


if __name__ == '__main__':
    unittest.main()
