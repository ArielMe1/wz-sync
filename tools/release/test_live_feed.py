import hashlib
import json
import tempfile
import unittest
from pathlib import Path

import live_feed

H = lambda c: c * 64


def row(path, sha, source='curseforge', url='https://edge.forgecdn.net/files/1/2/x.jar'):
    return {'path': path, 'sha256': sha, 'size': 1, 'source': source, 'url': url, 'page': None, 'availability': 'download', 'reason': None}


class LiveFeedTests(unittest.TestCase):
    def test_every_current_jar_ships_and_old_names_are_managed(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            bundle = root / 'dist'
            (bundle / 'sync-assets' / 'b1').mkdir(parents=True)
            (bundle / 'sync-assets' / 'b1' / (H('c') + '.jar')).write_bytes(b'own')
            whole = {'schema': 1, 'pack': 'lite', 'version': 'b1', 'minecraft': '1.21.1', 'loader': 'neoforge-21.1.265', 'managed': ['mods/', 'config/a.toml'],
                     'files': [row('mods/kept.jar', H('a'), url='https://new.example/kept.jar'), row('mods/new-cf.jar', H('b')),
                               row('mods/wz_own.jar', H('c'), 'github', 'https://github.com/Flinterino/wz-sync/releases/download/b1/x.jar'),
                               row('config/a.toml', H('d'), 'github')]}
            (bundle / 'manifest-lite.json').write_text(json.dumps(whole), encoding='utf-8')
            previous = {'managed': ['mods/kept.jar', 'mods/old-1.jar'], 'files': [row('mods/kept.jar', H('a'), url='https://edge.forgecdn.net/files/9/9/kept.jar')]}
            (root / 'prev.json').write_text(json.dumps(previous), encoding='utf-8')
            (root / 'retired.txt').write_text('# old\nold-2.jar\n', encoding='utf-8')
            out = root / 'out'
            self.assertEqual(live_feed.main([str(bundle), '--previous', str(root / 'prev.json'), '--version', 'v7',
                                             '--retired', str(root / 'retired.txt'), '--retire', 'gone.jar', '--output', str(out)]), 0)
            lite = json.loads((out / 'manifest-lite.json').read_text(encoding='utf-8'))
            self.assertEqual(lite['version'], 'v7')
            self.assertEqual(lite['managed'], ['mods/gone.jar', 'mods/kept.jar', 'mods/new-cf.jar', 'mods/old-1.jar', 'mods/old-2.jar', 'mods/wz_own.jar'])
            files = {r['path']: r for r in lite['files']}
            self.assertEqual(set(files), {'mods/kept.jar', 'mods/new-cf.jar', 'mods/wz_own.jar'})      # configs are not managed
            self.assertEqual(files['mods/kept.jar']['url'], 'https://edge.forgecdn.net/files/9/9/kept.jar')  # shipped row kept
            self.assertEqual(files['mods/wz_own.jar']['url'], f'https://github.com/Flinterino/wz-sync/releases/download/v7/{H("c")}.jar')
            self.assertTrue((out / 'sync-assets' / 'v7' / (H('c') + '.jar')).is_file())
            body = (out / 'manifest-lite.json').read_bytes()
            self.assertEqual((out / 'manifest-lite.json.sha256').read_text(), hashlib.sha256(body).hexdigest() + '  manifest-lite.json\n')

    def test_manual_rows_stop_the_feed(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / 'dist').mkdir()
            manual = dict(row('mods/x.jar', H('a')), availability='manual', url=None)
            (root / 'dist' / 'manifest-lite.json').write_text(json.dumps({'version': 'b1', 'files': [manual]}), encoding='utf-8')
            (root / 'prev.json').write_text(json.dumps({'managed': [], 'files': []}), encoding='utf-8')
            with self.assertRaises(SystemExit):
                live_feed.main([str(root / 'dist'), '--previous', str(root / 'prev.json'), '--version', 'v7', '--output', str(root / 'out')])


if __name__ == '__main__':
    unittest.main()
