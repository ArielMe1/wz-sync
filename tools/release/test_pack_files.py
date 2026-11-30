import tempfile
import unittest
from pathlib import Path

import pack_files


class PackFilesTests(unittest.TestCase):
    def test_asset_extension_matches_the_launcher(self):
        # .NET Path.GetExtension, kept only when it is plain letters, digits, _ or -.
        self.assertEqual(pack_files.extension('config/a.toml'), '.toml')
        self.assertEqual(pack_files.extension('config/burnt/.burnt_seed'), '.burnt_seed')
        self.assertEqual(pack_files.extension('config/create-client.toml_backup1'), '.toml_backup1')
        self.assertEqual(pack_files.extension('config/README'), '')
        self.assertEqual(pack_files.extension('config/odd.'), '')
        self.assertEqual(pack_files.extension('config/a.b c'), '')

    def test_selection_matches_the_player_zips(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for rel in ['config/a.toml', 'config/a.toml.bak', 'config/b.old', 'config/c.orig_2', 'config/livinghorizon/x.png',
                        'config/QuantifiedAPI/cache/y.json', 'kubejs/startup_scripts/s.js', 'resourcepacks/p.zip',
                        'shaderpacks/s.zip.txt', '.analoglib/bin/yt-dlp.exe', 'vista_ffmpeg_bin/ffmpeg.exe',
                        'options.txt', 'vista_ffmpeg_sources.json', 'saves/w/level.dat']:
                (root / rel).parent.mkdir(parents=True, exist_ok=True)
                (root / rel).write_text('x')
            for folder in ['datapacks', 'vista_web_content_cache']:
                (root / folder).mkdir()
            chosen = pack_files.select(root, None)
            # Never options.txt: players keep their own settings (owner, 30.11.2026).
            self.assertEqual(sorted(chosen), ['.analoglib/bin/yt-dlp.exe', 'config/a.toml', 'kubejs/startup_scripts/s.js',
                                              'resourcepacks/p.zip', 'shaderpacks/s.zip.txt',
                                              'vista_ffmpeg_bin/ffmpeg.exe', 'vista_ffmpeg_sources.json'])

    def test_a_missing_ticked_folder_stops(self):
        with tempfile.TemporaryDirectory() as temp:
            with self.assertRaises(SystemExit):
                pack_files.select(Path(temp), None)


if __name__ == '__main__':
    unittest.main()
