"""Finish a pack builder bundle for a release repository.

The pack builder already turns wz_* jars and pack configs into GitHub release assets. The team's other own jars
(OPaC, Seasonal Foliage, and every jar with no public source at all; owner, 29.11.2026) come out as manual rows. This:

  1. makes each such row a GitHub release asset, using the exact bytes from the Lite instance's mods folder
     (same name, same SHA-256 and size, or it stops),
  2. records every own jar that isn't named wz_* in tools/WzSync.Release/approved-jars.tsv as an exact
     path + SHA-256 pair (with --approve; without it, unapproved jars stop the release),
  3. points every GitHub row at the release repository (the official repo, or the owner's fork for TEST releases),
  4. rewrites both manifests and their .sha256 files.

Rows that are blocked on CurseForge and missing from Modrinth are third-party mods; they stay manual and stop
the release. The release validator still checks everything afterwards.
"""
import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path, PurePosixPath

NO_SOURCE = 'No verified official source metadata'


def approved_pairs(path):
    pairs = set()
    for line in path.read_text(encoding='utf-8').splitlines():
        if line and not line.startswith('#'):
            name, digest = line.split('\t')
            pairs.add((name, digest))
    return pairs


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dist', type=Path)
    parser.add_argument('--version', required=True)
    parser.add_argument('--repository', required=True, choices=['Flinterino/wz-sync', 'ArielMe1/wz-sync'])
    parser.add_argument('--mods', type=Path, required=True, help="the Lite instance's mods folder")
    parser.add_argument('--approved', type=Path, required=True)
    parser.add_argument('--approve', action='store_true', help='record new own jars in the approved list')
    args = parser.parse_args(argv)

    assets = args.dist / 'sync-assets' / args.version
    assets.mkdir(parents=True, exist_ok=True)
    approved = approved_pairs(args.approved)
    base = f'https://github.com/{args.repository}/releases/download/{args.version}/'
    own, new = {}, []
    for pack in ('full', 'lite'):
        name = f'manifest-{pack}.json'
        manifest = json.loads((args.dist / name).read_text(encoding='utf-8-sig'))
        for row in manifest['files']:
            path = PurePosixPath(row['path'])
            if row['availability'] == 'manual' and row['reason'] == NO_SOURCE and path.parent.as_posix() == 'mods' and path.suffix == '.jar':
                jar = args.mods / path.name
                data = jar.read_bytes() if jar.is_file() else b''
                if hashlib.sha256(data).hexdigest() != row['sha256'] or len(data) != row['size']:
                    raise SystemExit(f'{row["path"]}: the Lite instance has no jar with the release hash; sync the instance first.')
                own[row['sha256'] + '.jar'] = jar
                if not path.name.startswith('wz_') and (row['path'], row['sha256']) not in approved:
                    new.append((row['path'], row['sha256']))
                row.update(source='github', availability='download', reason=None)
            if row['source'] == 'github':
                row.update(url=base + row['sha256'] + path.suffix, page=f'https://github.com/{args.repository}')
        body = json.dumps(manifest, indent=2, ensure_ascii=False).encode('utf-8')
        (args.dist / name).write_bytes(body)
        (args.dist / (name + '.sha256')).write_bytes(f'{hashlib.sha256(body).hexdigest()}  {name}\n'.encode('ascii'))

    for asset, jar in own.items():
        if not (assets / asset).exists():
            shutil.copyfile(jar, assets / asset)
    new = sorted(set(new))
    if new and not args.approve:
        print(json.dumps({'unapproved': [p for p, _ in new]}))
        return 3
    if new:
        with args.approved.open('a', encoding='utf-8', newline='\n') as out:
            for path, digest in new:
                out.write(f'{path}\t{digest}\n')
    print(json.dumps({'own_jars': len(own), 'newly_approved': [p for p, _ in new]}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
