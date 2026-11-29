"""Finish a pack builder bundle for a release repository.

The pack builder already turns wz_* jars and pack configs into GitHub release assets. The team's other own jars
(OPaC, Seasonal Foliage, and every jar with no public source at all; owner, 29.11.2026) come out as manual rows. This:

  1. makes each such row a GitHub release asset, using the exact bytes from the Lite instance's mods folder
     (same name, same SHA-256 and size, or it stops),
  2. records every own jar that isn't named wz_* in tools/WzSync.Release/approved-jars.tsv as an exact
     path + SHA-256 pair (with --approve; without it, unapproved jars stop the release),
  3. points every GitHub row at the release repository (the official repo, or the owner's fork for TEST releases),
  4. rewrites both manifests and their .sha256 files.

A manual row whose exact bytes match a CurseForge file in the instance's metadata (SHA-1 and size, even when the jar
was renamed on disk) becomes a CurseForge download when its author allows other launchers. A manual row whose exact bytes are on Modrinth (matched by SHA-1 and size, whatever the file is called there) is a
third-party mod and becomes a Modrinth download instead. Rows that are blocked on CurseForge and missing from Modrinth
are third-party mods; they stay manual and stop the release. The release validator still checks everything afterwards.
"""
import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path, PurePosixPath

NO_SOURCE = 'No verified official source metadata'


def curseforge_files(paths):
    by_sha1 = {}
    for path in paths:
        for addon in json.loads(path.read_text(encoding='utf-8-sig')).get('installedAddons', []):
            record = addon.get('installedFile', {})
            for digest in record.get('hashes', []):
                allowed = addon.get('allowModDistribution') is True and record.get('isAvailable') is True
                cdn = str(record.get('downloadUrl', '')).startswith(('https://edge.forgecdn.net/', 'https://mediafilez.forgecdn.net/'))
                if digest.get('type') == 1 and allowed and cdn:
                    by_sha1[digest['value'].casefold()] = (addon, record)
    return by_sha1


def modrinth_files(paths):
    by_sha1 = {}
    for path in paths:
        versions = json.loads(path.read_text(encoding='utf-8-sig'))
        for version in versions if isinstance(versions, list) else [versions]:
            for record in version['files']:
                if record['url'].startswith('https://cdn.modrinth.com/'):
                    by_sha1[record['hashes']['sha1']] = (version['project_id'], record)
    return by_sha1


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
    parser.add_argument('--modrinth-metadata', type=Path, action='append', default=[])
    parser.add_argument('--metadata', type=Path, action='append', default=[], help='CurseForge minecraftinstance.json')
    parser.add_argument('--instance', type=Path, help='the instance folder the pinned tool files are read from')
    parser.add_argument('--pinned', type=Path, help="the launcher's pinned-files.tsv (exact path + SHA-256 pairs)")
    args = parser.parse_args(argv)
    pinned = [line.split('\t') for line in args.pinned.read_text(encoding='utf-8').splitlines()
              if line and not line.startswith('#')] if args.pinned else []

    assets = args.dist / 'sync-assets' / args.version
    assets.mkdir(parents=True, exist_ok=True)
    approved = approved_pairs(args.approved)
    base = f'https://github.com/{args.repository}/releases/download/{args.version}/'
    own, new, from_modrinth, from_curseforge, tools = {}, [], set(), set(), {}
    on_modrinth = modrinth_files(args.modrinth_metadata)
    on_curseforge = curseforge_files(args.metadata)
    for pack in ('full', 'lite'):
        name = f'manifest-{pack}.json'
        manifest = json.loads((args.dist / name).read_text(encoding='utf-8-sig'))
        # Tools pack mods run (ffmpeg, ffprobe, yt-dlp) ship with every release at their pinned paths, from the instance.
        for rel, digest in pinned:
            source = args.instance / rel
            data = source.read_bytes() if source.is_file() else b''
            if hashlib.sha256(data).hexdigest() != digest:
                raise SystemExit(f'{rel}: the instance does not have the pinned build ({digest[:12]}...); fix the instance or update the pin.')
            manifest['files'] = [r for r in manifest['files'] if r['path'] != rel]
            manifest['files'].append({'path': rel, 'sha256': digest, 'size': len(data), 'source': 'github', 'url': None,
                                      'page': None, 'availability': 'download', 'reason': None})
            if rel not in manifest['managed']:
                manifest['managed'].append(rel)
            tools[digest + PurePosixPath(rel).suffix] = source
        for row in manifest['files']:
            path = PurePosixPath(row['path'])
            if row['availability'] == 'manual' and row['reason'] == NO_SOURCE and path.parent.as_posix() == 'mods' and path.suffix == '.jar':
                jar = args.mods / path.name
                data = jar.read_bytes() if jar.is_file() else b''
                if hashlib.sha256(data).hexdigest() != row['sha256'] or len(data) != row['size']:
                    raise SystemExit(f'{row["path"]}: the Lite instance has no jar with the release hash; sync the instance first.')
                sha1 = hashlib.sha1(data).hexdigest()
                found = on_curseforge.get(sha1)
                if found and found[1].get('fileLength') == len(data):
                    addon, record = found
                    row.update(source='curseforge', url=record['downloadUrl'], availability='download', reason=None,
                               page=addon.get('webSiteURL') or f'https://www.curseforge.com/projects/{addon["addonID"]}')
                    from_curseforge.add(row['path'])
                    continue
                found = on_modrinth.get(sha1)
                if found and found[1].get('size') == len(data):
                    project, record = found
                    row.update(source='modrinth', url=record['url'], page='https://modrinth.com/mod/' + project,
                               availability='download', reason=None)
                    from_modrinth.add(row['path'])
                    continue
                own[row['sha256'] + '.jar'] = jar
                if not path.name.startswith('wz_') and (row['path'], row['sha256']) not in approved:
                    new.append((row['path'], row['sha256']))
                row.update(source='github', availability='download', reason=None)
            if row['source'] == 'github':
                row.update(url=base + row['sha256'] + path.suffix, page=f'https://github.com/{args.repository}')
        body = json.dumps(manifest, indent=2, ensure_ascii=False).encode('utf-8')
        (args.dist / name).write_bytes(body)
        (args.dist / (name + '.sha256')).write_bytes(f'{hashlib.sha256(body).hexdigest()}  {name}\n'.encode('ascii'))

    for asset, jar in {**own, **tools}.items():   # one upload per file, even when two paths ship the same bytes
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
    print(json.dumps({'own_jars': len(own), 'newly_approved': [p for p, _ in new], 'from_modrinth': sorted(from_modrinth), 'from_curseforge': sorted(from_curseforge),
                      'tools': [rel for rel, _ in pinned]}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
