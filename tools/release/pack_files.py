"""Ship every file of the owner's CurseForge export with a whole-pack release (owner, 29.11.2026: "I want these releases
to match!").

Picks files exactly like ProjectPrime's tools/wz_zips.ps1 builds the player zips, from the instance:
  config, kubejs, datapacks, resourcepacks, shaderpacks, .analoglib, vista_ffmpeg_bin (whole folders, recursively),
  vista_ffmpeg_sources.json, and diorama/config.json from the pack repo,
  leaving out backups (.bak/.old/.orig) and the runtime caches config/livinghorizon/ and config/QuantifiedAPI/cache/.
Never options.txt (owner, 30.11.2026): players keep their own settings. New players get the owner's options and keybinds
from config/defaultoptions/, which the DefaultOptions mod turns into options.txt on the first start.
vista_web_content_cache is an empty folder the launcher creates itself.

Rows: the pinned tools (ffmpeg, ffprobe, yt-dlp) must match the launcher's pins. Resource packs, shaderpacks and datapacks
come from CurseForge or Modrinth when their exact bytes are there; otherwise they're hosted on the release as approved
exact path + SHA-256 pairs (like own jars). Everything else (configs, scripts, options) is the pack's own and hosted.
The manifests scope mods/, config/ and kubejs/ whole and list every other file exactly, so players' own resource packs,
shaders and the rest are never touched. Files the zip ships but the launcher's policy refuses are reported.
"""
import argparse
import hashlib
import json
import re
import shutil
import sys
from pathlib import Path

DIRS = ['config', 'kubejs', 'datapacks', 'resourcepacks', 'shaderpacks', '.analoglib', 'vista_ffmpeg_bin', 'vista_web_content_cache']
FILES = ['vista_ffmpeg_sources.json']
SKIP = re.compile(r'\.(bak|old|orig)([_\-.\d]|$)|/config/livinghorizon/|/config/QuantifiedAPI/cache/', re.I)   # same as wz_zips.ps1
OWNED = ('mods/', 'config/', 'kubejs/')
APPROVAL = ('resourcepacks/', 'shaderpacks/', 'datapacks/')
PRIVATE = {'servers.dat', 'servers.dat_old', 'usercache.json', 'usernamecache.json', 'launcher_accounts.json', 'local.env'}
PROGRAMS = {'.exe', '.dll', '.com', '.bat', '.cmd', '.ps1', '.vbs', '.vbe', '.jse', '.wsf', '.wsh', '.scr', '.msi', '.msp', '.lnk',
            '.cpl', '.hta', '.msc', '.sys', '.pif', '.reg'}


def extension(path):
    """Same as the launcher's asset extension: .NET's Path.GetExtension when it is plain letters/digits/_/-, else none."""
    name = path.rsplit('/', 1)[-1]
    dot = name.rfind('.')
    ext = name[dot:] if 0 <= dot < len(name) - 1 else ''
    return ext if re.fullmatch(r'\.[A-Za-z0-9_-]{1,32}', ext) else ''


def lines(path):
    return [line.split('\t') for line in path.read_text(encoding='utf-8').splitlines() if line and not line.startswith('#')]


def by_sha1_curseforge(paths):
    found = {}
    for path in paths:
        for addon in json.loads(path.read_text(encoding='utf-8-sig')).get('installedAddons', []):
            record = addon.get('installedFile', {})
            if addon.get('allowModDistribution') is True and record.get('isAvailable') is True and \
                    str(record.get('downloadUrl', '')).startswith(('https://edge.forgecdn.net/', 'https://mediafilez.forgecdn.net/')):
                for digest in record.get('hashes', []):
                    if digest.get('type') == 1:
                        found[digest['value'].casefold()] = (addon, record)
    return found


def by_sha1_modrinth(paths):
    found = {}
    for path in paths:
        versions = json.loads(path.read_text(encoding='utf-8-sig'))
        for version in versions if isinstance(versions, list) else [versions]:
            for record in version['files']:
                if record['url'].startswith('https://cdn.modrinth.com/'):
                    found[record['hashes']['sha1']] = (version['project_id'], record)
    return found


def select(instance, repo_overrides):
    chosen = {}
    for folder in DIRS:
        base = instance / folder
        if not base.is_dir():
            raise SystemExit(f'Ticked folder missing in the instance: {base}')
        for file in sorted(base.rglob('*')):
            if file.is_file():
                rel = file.relative_to(instance).as_posix()
                if not SKIP.search('/' + rel):
                    chosen[rel] = file
    for name in FILES:
        if not (instance / name).is_file():
            raise SystemExit(f'Ticked file missing in the instance: {instance / name}')
        chosen[name] = instance / name
    diorama = repo_overrides / 'diorama' / 'config.json' if repo_overrides else None
    if diorama and diorama.is_file():
        chosen['diorama/config.json'] = diorama
    return chosen


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dist', type=Path)
    parser.add_argument('--version', required=True)
    parser.add_argument('--repository', required=True, choices=['Flinterino/wz-sync', 'ArielMe1/wz-sync'])
    parser.add_argument('--instance', type=Path, required=True)
    parser.add_argument('--repo-overrides', type=Path, help="the pack repo's pack-overrides folder (diorama/config.json)")
    parser.add_argument('--pinned', type=Path, required=True, help="the launcher's pinned-files.tsv")
    parser.add_argument('--approved', type=Path, required=True)
    parser.add_argument('--approve', action='store_true')
    parser.add_argument('--metadata', type=Path, action='append', default=[])
    parser.add_argument('--modrinth-metadata', type=Path, action='append', default=[])
    args = parser.parse_args(argv)

    pinned = dict(lines(args.pinned))
    approved = {tuple(pair) for pair in lines(args.approved)}
    curseforge, modrinth = by_sha1_curseforge(args.metadata), by_sha1_modrinth(args.modrinth_metadata)
    base = f'https://github.com/{args.repository}/releases/download/{args.version}/'
    assets = args.dist / 'sync-assets' / args.version
    assets.mkdir(parents=True, exist_ok=True)

    rows, hosted, refused, new_approvals = [], {}, [], []
    for rel, file in select(args.instance, args.repo_overrides).items():
        name = rel.rsplit('/', 1)[-1]
        ext = name[name.rfind('.'):].lower() if '.' in name else ''
        private = name.casefold() in PRIVATE and rel != 'config/defaultoptions/servers.dat'   # the pack's default server list
        if private or (ext in PROGRAMS and rel not in pinned):
            refused.append(rel)
            continue
        data = file.read_bytes()
        sha256, sha1 = hashlib.sha256(data).hexdigest(), hashlib.sha1(data).hexdigest()
        if rel in pinned and pinned[rel] != sha256:
            raise SystemExit(f'{rel}: the instance does not have the pinned build ({pinned[rel][:12]}...); fix the instance or update the pin.')
        row = {'path': rel, 'url': None, 'sha256': sha256, 'size': len(data), 'source': 'github', 'page': None,
               'availability': 'download', 'reason': None}
        if rel.startswith(APPROVAL) and sha1 in curseforge and curseforge[sha1][1].get('fileLength') == len(data):
            addon, record = curseforge[sha1]
            row.update(source='curseforge', url=record['downloadUrl'], page=addon.get('webSiteURL'))
        elif rel.startswith(APPROVAL) and sha1 in modrinth and modrinth[sha1][1].get('size') == len(data):
            project, record = modrinth[sha1]
            row.update(source='modrinth', url=record['url'], page='https://modrinth.com/project/' + project)
        else:
            if rel.startswith(APPROVAL) and (rel, sha256) not in approved:
                new_approvals.append((rel, sha256))
            asset = sha256 + extension(rel)
            row.update(url=base + asset, page=f'https://github.com/{args.repository}')
            if data:   # an empty file has no asset: GitHub refuses zero-byte uploads and the launcher creates it itself
                hosted[asset] = file
        rows.append(row)

    if new_approvals and not args.approve:
        print(json.dumps({'unapproved': [p for p, _ in new_approvals]}))
        return 3
    if new_approvals:
        with args.approved.open('a', encoding='utf-8', newline='\n') as out:
            out.writelines(f'{p}\t{h}\n' for p, h in new_approvals)
    for asset, file in hosted.items():
        if not (assets / asset).exists():
            shutil.copyfile(file, assets / asset)

    paths = {row['path'] for row in rows}
    for pack in ('lite',):   # one modpack: releases ship Lite only
        name = f'manifest-{pack}.json'
        manifest = json.loads((args.dist / name).read_text(encoding='utf-8-sig'))
        # The builder's own config rows are replaced by the export; mods stay as the builder and own_jars.py made them.
        dropped = [r for r in manifest['files'] if not r['path'].startswith('mods/')]
        for row in dropped:
            stale = args.dist / 'sync-assets' / args.version / (row['sha256'] + extension(row['path']))
            if row['source'] == 'github' and stale.exists() and stale.name not in hosted:
                stale.unlink()
        manifest['files'] = [r for r in manifest['files'] if r['path'].startswith('mods/')] + rows
        manifest['managed'] = list(OWNED) + sorted(p for p in paths if not p.startswith(OWNED))
        body = json.dumps(manifest, indent=2, ensure_ascii=False).encode('utf-8')
        (args.dist / name).write_bytes(body)
        (args.dist / (name + '.sha256')).write_bytes(f'{hashlib.sha256(body).hexdigest()}  {name}\n'.encode('ascii'))

    counts = {}
    for row in rows:
        top = row['path'].split('/')[0] if '/' in row['path'] else row['path']
        counts[top] = counts.get(top, 0) + 1
    print(json.dumps({'files': len(rows), 'per_folder': counts, 'hosted_assets': len(hosted),
                      'sources': {s: sum(1 for r in rows if r['source'] == s) for s in sorted({r['source'] for r in rows})},
                      'newly_approved': [p for p, _ in new_approvals], 'refused_by_launcher_policy': refused}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
