"""Build a live-compatible update feed for players on the CurseForge-profile launcher.

A live feed doesn't take over the whole mods folder (that would remove players' own extra mods); it manages a list of
paths. To make sure players end up with the same jars as the one modpack:

  * every jar of the pack is in the feed's files (so a mod added to the pack is never missed, whatever its source),
  * every jar that is no longer in the pack but once shipped is managed without a file, so old versions get removed:
    the previous feed's managed paths, the jar names in tools/release/retired-jars.txt, and any --retire names,
  * a file the previous feed already shipped with the same bytes from the same kind of source keeps its exact row
    (a mod whose author blocks other launchers on CurseForge moves to the same file on Modrinth),
  * configs are not managed, so players keep their own settings,
  * the pinned tool files (ffmpeg, ffprobe, yt-dlp) are left out: the CurseForge-profile launcher only accepts mods and
    a fixed config list, and players on it get those files from the /client_pack zip.

Input is a whole-pack bundle from Publish-LitePack.ps1 (builder + own_jars.py); its own jars are re-hosted on the new
release. Writes manifest-full.json, manifest-lite.json, their .sha256 files and sync-assets/<version>/.
"""
import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path, PurePosixPath

KEYS = ['path', 'url', 'sha256', 'size', 'source', 'page', 'availability', 'reason']


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('bundle', type=Path, help='whole-pack bundle folder (dist)')
    parser.add_argument('--previous', type=Path, required=True, help="the previous live feed's manifest-lite.json")
    parser.add_argument('--version', required=True)
    parser.add_argument('--repository', default='Flinterino/wz-sync')
    parser.add_argument('--retired', type=Path, action='append', default=[], help='file of old jar names, one per line')
    parser.add_argument('--retire', action='append', default=[], help='an old jar name')
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(argv)

    whole = json.loads((args.bundle / 'manifest-lite.json').read_text(encoding='utf-8-sig'))
    bundle_assets = args.bundle / 'sync-assets' / whole['version']
    previous = json.loads(args.previous.read_text(encoding='utf-8-sig'))
    shipped = {row['path']: row for row in previous['files']}

    current = [row for row in whole['files'] if row['path'].startswith('mods/')]
    if any(row['availability'] != 'download' for row in current):
        raise SystemExit('The bundle still has manual files; fix them before building a live feed.')
    current_paths = {row['path'] for row in current}
    retired = set(previous['managed'])
    for listing in args.retired:
        retired.update('mods/' + line.strip() for line in listing.read_text(encoding='utf-8').splitlines()
                       if line.strip() and not line.startswith('#'))
    retired.update('mods/' + name for name in args.retire)
    retired = {path for path in retired if path.startswith('mods/') and path.count('/') == 1 and path.endswith('.jar')}
    managed = sorted(current_paths | retired)

    assets = args.output / 'sync-assets' / args.version
    assets.mkdir(parents=True)
    files = []
    for row in sorted(current, key=lambda r: r['path']):
        keep = shipped.get(row['path'])
        row = dict(keep) if keep and keep['sha256'] == row['sha256'] and keep['source'] == row['source'] else dict(row)
        if row['source'] == 'github':
            asset = row['sha256'] + PurePosixPath(row['path']).suffix
            row['url'] = f'https://github.com/{args.repository}/releases/download/{args.version}/{asset}'
            shutil.copyfile(bundle_assets / asset, assets / asset)
        files.append({key: row.get(key) for key in KEYS})

    for pack in ('full', 'lite'):
        body = json.dumps({'schema': 1, 'pack': pack, 'version': args.version, 'minecraft': whole['minecraft'],
                           'loader': whole['loader'], 'managed': managed, 'files': files}, indent=2, ensure_ascii=False).encode('utf-8')
        (args.output / f'manifest-{pack}.json').write_bytes(body)
        (args.output / f'manifest-{pack}.json.sha256').write_bytes(f'{hashlib.sha256(body).hexdigest()}  manifest-{pack}.json\n'.encode('ascii'))

    added = sorted(current_paths - {p for p in shipped})
    removed = sorted(p for p in shipped if p not in current_paths)
    print(json.dumps({'files': len(files), 'managed': len(managed), 'new_or_changed_paths': added, 'removed_paths': removed,
                      'sources': {s: sum(1 for f in files if f['source'] == s) for s in sorted({f['source'] for f in files})}}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
