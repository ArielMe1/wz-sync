import hashlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from attach_draft import LAUNCHERS, OUTPUTS, Asset, Draft, GitHub, ReleaseError, attach


TAG = "2026.11.18-fixture"
COMMIT = "a" * 40
EXE = "WzSync.App.exe"
SIDECAR = EXE + ".sha256"
LINUX = "WzSync.App-linux-x64"
MAC = "WzSync.App-macos-arm64.zip"
MANIFESTS = (
    "manifest-lite.json",
    "manifest-lite.json.sha256",
)
EXE_BYTES = b"synthetic executable bytes for workflow tests"
EXE_HASH = hashlib.sha256(EXE_BYTES).hexdigest()


def sha(data):
    return hashlib.sha256(data).hexdigest()


def mac_zip(program, extra=()):
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w") as archive:
        archive.writestr("Wars & Zombies Sync.app/Contents/Info.plist", b"<plist/>")
        archive.writestr("Wars & Zombies Sync.app/Contents/MacOS/WzSync.App", program)
        for name in extra:
            archive.writestr(name, program)
    return buffer.getvalue()


# Every launcher the workflow attaches: asset bytes and the exact checksum sidecar.
PROGRAMS = {MAC: b"mac arm64 program", "WzSync.App-macos-x64.zip": b"mac x64 program"}
FILES = {EXE: EXE_BYTES, LINUX: b"synthetic linux program"}
FILES.update({name: mac_zip(program) for name, program in PROGRAMS.items()})
EXPECTED = {name: sha(data) for name, data in FILES.items()}
SIDECARS = {name + ".sha256": (f"{EXPECTED[name]}  {name}\n"
                               + (f"{sha(PROGRAMS[name])}  WzSync.App\n" if name in PROGRAMS else "")).encode("ascii")
            for name in FILES}
SIDE_BYTES = SIDECARS[SIDECAR]


class FakeGitHub:
    def __init__(self):
        self.assets = [Asset(index, name, 1) for index, name in enumerate(MANIFESTS, 1)]
        self.payloads = {asset.name: b"x" for asset in self.assets}
        self.downloaded = []
        self.uploaded = []
        self.draft = True
        self.ref = COMMIT
        self.initial_reads = 0
        self.on_snapshot = lambda: None

    def snapshot(self, tag):
        self.initial_reads += 1
        if tag != TAG or not self.draft:
            raise ReleaseError("Create an approved draft first.")
        self.on_snapshot()
        return Draft(20, tag, tuple(self.assets))

    def tag_commit(self, tag):
        return self.ref

    def download(self, entry, path):
        self.downloaded.append(entry.name)
        with path.open("xb") as file:
            file.write(self.payloads[entry.name])

    def upload(self, draft, path):
        if draft.id != 20 or draft.tag != TAG:
            raise AssertionError("Unexpected draft.")
        if path.name in self.payloads:
            raise AssertionError("An existing release asset was offered for upload.")
        self.uploaded.append(path.name)
        data = path.read_bytes()
        asset = Asset(100 + len(self.uploaded), path.name, len(data))
        self.assets.append(asset)
        self.payloads[path.name] = data
        return asset


class DraftTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="wz-sync-launcher-fixture-")
        self.addCleanup(self.tmp.cleanup)
        self.directory = Path(self.tmp.name)
        for name, data in {**FILES, **SIDECARS}.items():
            (self.directory / name).write_bytes(data)
        self.github = FakeGitHub()
        self.validated = False

    def validate(self, bundle, tag):
        self.assertEqual(tag, TAG)
        self.assertEqual(set(path.name for path in bundle.iterdir()), set(MANIFESTS))
        self.validated = True

    def run_attach(self, declared=None):
        attach(self.github, self.directory, TAG, COMMIT, dict(declared or EXPECTED), self.validate)

    def test_appends_every_launcher_after_validating_the_bundle(self):
        self.run_attach()
        self.assertTrue(self.validated)
        self.assertEqual(self.github.uploaded, list(OUTPUTS))
        self.assertEqual(len(OUTPUTS), 2 * len(LAUNCHERS))
        self.assertEqual(self.github.payloads[MAC + ".sha256"].count(b"\n"), 2)
        self.assertGreaterEqual(self.github.initial_reads, 3)

    def test_preserves_matching_output_and_appends_only_the_missing_files(self):
        self.github.assets.append(Asset(50, EXE, len(EXE_BYTES)))
        self.github.payloads[EXE] = EXE_BYTES
        self.run_attach()
        self.assertEqual(self.github.uploaded, [name for name in OUTPUTS if name != EXE])

    def test_without_a_mac_build_the_release_still_gets_windows_and_linux(self):
        # GitHub had no Mac runner free: the macOS job reported nothing and uploaded nothing.
        for name in PROGRAMS:
            (self.directory / name).unlink()
            (self.directory / (name + ".sha256")).unlink()
        self.run_attach({name: EXPECTED[name] for name in (EXE, LINUX)})
        self.assertEqual(self.github.uploaded, [EXE, SIDECAR, LINUX, LINUX + ".sha256"])

    def test_mac_files_without_their_build_hashes_are_refused(self):
        with self.assertRaises(ReleaseError):
            self.run_attach({name: EXPECTED[name] for name in (EXE, LINUX)})
        self.assertEqual(self.github.uploaded, [])

    def test_every_platform_hash_is_required_and_checked(self):
        for name in FILES:
            with self.subTest(missing=name):
                declared = {key: value for key, value in EXPECTED.items() if key != name}
                with self.assertRaises(ReleaseError):
                    self.run_attach(declared)
            with self.subTest(wrong=name):
                with self.assertRaises(ReleaseError):
                    self.run_attach({**EXPECTED, name: "b" * 64})
        self.assertEqual(self.github.uploaded, [])

    def test_a_missing_or_extra_artifact_file_is_refused(self):
        (self.directory / (LINUX + ".sha256")).unlink()
        with self.assertRaises(ReleaseError):
            self.run_attach()
        (self.directory / (LINUX + ".sha256")).write_bytes(SIDECARS[LINUX + ".sha256"])
        (self.directory / "WzSync.App-TEST.exe").write_bytes(b"x")
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.uploaded, [])

    def test_a_mac_sidecar_must_name_the_program_inside_the_zip(self):
        # One line only, or a second line for a program that is not the one in the zip.
        for sidecar in (f"{EXPECTED[MAC]}  {MAC}\n", f"{EXPECTED[MAC]}  {MAC}\n{'c' * 64}  WzSync.App\n"):
            with self.subTest(sidecar=sidecar):
                (self.directory / (MAC + ".sha256")).write_bytes(sidecar.encode("ascii"))
                with self.assertRaises(ReleaseError):
                    self.run_attach()
        self.assertEqual(self.github.uploaded, [])

    def test_a_mac_zip_with_two_programs_or_none_is_refused(self):
        for data in (mac_zip(b"p", ["Other.app/Contents/MacOS/WzSync.App"]), b"not a zip"):
            with self.subTest(size=len(data)):
                (self.directory / MAC).write_bytes(data)
                with self.assertRaises(ReleaseError):
                    self.run_attach({**EXPECTED, MAC: sha(data)})
        self.assertEqual(self.github.uploaded, [])

    def test_repeat_uses_both_verified_outputs_without_upload(self):
        self.run_attach()
        self.github.uploaded.clear()
        self.run_attach()
        self.assertEqual(self.github.uploaded, [])

    def test_existing_conflict_is_never_overwritten(self):
        data = b"other build"
        self.github.assets.append(Asset(50, EXE, len(data)))
        self.github.payloads[EXE] = data
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.uploaded, [])
        self.assertEqual(self.github.payloads[EXE], data)

    def test_transport_targets_the_verified_numeric_id_and_refuses_published_state(self):
        github = GitHub()
        github.env["GH_TOKEN"] = "fixture"
        draft = Draft(20, TAG, ())
        with patch.object(github, "api", return_value={"id": 20, "tag_name": TAG, "draft": False}):
            with patch("attach_draft.http.client.HTTPSConnection") as connect:
                with self.assertRaises(ReleaseError):
                    github.upload(draft, self.directory / EXE)
                connect.assert_not_called()
        with patch.object(github, "api", return_value={"id": 20, "tag_name": TAG, "draft": True}):
            with patch("attach_draft.http.client.HTTPSConnection") as connect:
                reply = connect.return_value.getresponse.return_value.__enter__.return_value
                reply.status = 201
                reply.read.return_value = json.dumps(
                    {"id": 67, "name": EXE, "size": len(EXE_BYTES), "state": "uploaded"}
                ).encode("utf-8")
                self.assertEqual(github.upload(draft, self.directory / EXE), Asset(67, EXE, len(EXE_BYTES)))
                connect.assert_called_once_with("uploads.github.com", timeout=120)
                method, destination = connect.return_value.request.call_args.args
                self.assertEqual(method, "POST")
                self.assertEqual(destination, "/repos/Flinterino/wz-sync/releases/20/assets?name=" + EXE)

    def test_checks_asset_names_before_downloading(self):
        self.github.assets.append(Asset(51, "../other.zip", 12))
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.downloaded, [])

    def test_a_full_manifest_in_the_draft_is_refused(self):
        # One modpack: releases carry the Lite manifest only.
        self.github.assets.append(Asset(52, "manifest-full.json", 12))
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.downloaded, [])

    def test_changed_draft_inputs_block_the_write(self):
        def replace_manifest():
            if self.github.initial_reads == 2:
                self.github.assets[0] = Asset(60, self.github.assets[0].name, 1)

        self.github.on_snapshot = replace_manifest
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.uploaded, [])

    def test_missing_draft_moved_tag_and_bad_digest_stop_early(self):
        for reason in ("published", "tag", "digest"):
            with self.subTest(reason=reason):
                self.github = FakeGitHub()
                self.github.draft = reason != "published"
                self.github.ref = "b" * 40 if reason == "tag" else COMMIT
                with self.assertRaises(ReleaseError):
                    self.run_attach({**EXPECTED, EXE: "b" * 64} if reason == "digest" else EXPECTED)
                self.assertEqual(self.github.downloaded, [])
                self.assertEqual(self.github.uploaded, [])


if __name__ == "__main__":
    unittest.main()
