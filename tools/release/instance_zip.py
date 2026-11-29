"""Make the pack builder's input match the owner's instance: one modpack, and every jar in it ships.

Takes the CurseForge zip that wz_zips.ps1 builds from pack.lock and replaces its mod list with the instance's own
mods folder: every enabled *.jar there goes in as overrides/mods/<name>, and nothing else does, whatever pack.lock's
columns say (owner, 29.11.2026). The builder then finds each jar's source by its exact bytes: CurseForge metadata from
the instance, Modrinth, or the team's own jars hosted on the release. Configs and other files stay as wz_zips built them.
"""
import argparse
import json
import sys
import zipfile
from pathlib import Path


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('base', type=Path, help='zip from wz_zips.ps1')
    parser.add_argument('--mods', type=Path, required=True, help="the instance's mods folder")
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(argv)

    jars = sorted(p for p in args.mods.iterdir() if p.is_file() and p.suffix == '.jar')
    with zipfile.ZipFile(args.base) as base, zipfile.ZipFile(args.output, 'w', zipfile.ZIP_DEFLATED) as out:
        for item in base.infolist():
            if item.filename == 'manifest.json' or (item.filename.startswith('overrides/mods/') and item.filename.count('/') == 2):
                continue
            out.writestr(item, base.read(item))
        manifest = json.loads(base.read('manifest.json').decode('utf-8-sig'))
        manifest['files'] = []
        out.writestr('manifest.json', json.dumps(manifest, indent=2))
        for jar in jars:
            out.write(jar, 'overrides/mods/' + jar.name)
    print(json.dumps({'jars': len(jars)}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
