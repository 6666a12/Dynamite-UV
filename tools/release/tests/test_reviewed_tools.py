"""Offline regressions for the reviewed helper-tool boundaries; no downloads or asset generation."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]


def load(name, relative):
    spec = importlib.util.spec_from_file_location(name, ROOT / relative)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class ReviewedToolTests(unittest.TestCase):
    def test_architecture_boundary_is_recursive(self):
        checker = load('architecture_check', 'tools/architecture/check.py')
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for relative in ['presentation/Direct.cs', 'presentation/game/One.cs', 'presentation/game/hud/Deep.cs']:
                path = root / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('GameSession', encoding='utf-8')
            policy = dict(projects={}, source_roots=['presentation'], pure_roots=[],
                          source_boundaries=[dict(files=['presentation/**/*.cs'], forbidden='GameSession', reason='forbidden')])
            errors, _, _ = checker.inspect(root, policy)
            self.assertEqual(len(errors), 3)

    def test_architecture_source_sizes_are_informational(self):
        checker = load('architecture_check', 'tools/architecture/check.py')
        policy = json.loads(checker.POLICY.read_text(encoding='utf-8'))
        policy.update(projects={}, source_roots=['presentation'])
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            game = root / 'presentation/game'
            game.mkdir(parents=True)
            for name, length in [('GameplayNoteRenderer.cs', 1100), ('GameplayNoteRenderer.Draw.cs', 200)]:
                (game / name).write_text('public partial class GameplayNoteRenderer {}\n' + '// filler\n' * (length - 1),
                                         encoding='utf-8')
            errors, sizes, totals = checker.inspect(root, policy)
            self.assertEqual(errors, [])
            self.assertEqual(sizes[0], (1100, 'presentation/game/GameplayNoteRenderer.cs'))
            self.assertEqual(totals['GameplayNoteRenderer'], 1300)

            # The same large source still fails if it crosses a real dependency boundary.
            draw = game / 'GameplayNoteRenderer.Draw.cs'
            draw.write_text('using Alias = JudgeEngine;\n' + draw.read_text(encoding='utf-8'), encoding='utf-8')
            errors, _, _ = checker.inspect(root, policy)
            self.assertTrue(any('render components must not depend' in error for error in errors))

    def test_asset_allowlist_excludes_stale_and_outcomes(self):
        # Only load the pure output-list function, without importing Pillow or running generation.
        import ast
        source = ast.parse((ROOT / 'tools/grade-assets/build_runtime_results.py').read_text(encoding='utf-8'))
        function = next(node for node in source.body if isinstance(node, ast.FunctionDef) and node.name == 'runtime_assets')
        namespace = {'DEST': Path('results'), 'SOURCES': dict.fromkeys(['omega', 'X', 'Y', 'S', 'A', 'B', 'C', 'D'])}
        exec(compile(ast.Module(body=[function], type_ignores=[]), '<runtime_assets>', 'exec'), namespace)
        assets = namespace['runtime_assets']()
        self.assertEqual(len(assets), 29)
        self.assertEqual(len(set(assets)), 29)
        self.assertNotIn(Path('results/outcomes/frame.png'), assets)
        self.assertNotIn(Path('results/stale.svg'), assets)


if __name__ == '__main__':
    unittest.main()
