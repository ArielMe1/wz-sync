import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from attach_draft import (Asset, Draft, GitHub, ReleaseError, attach, launcher_inputs, signed_copy_main,
                          signing_fields, verify_signed_copy)


TAG = "2026.11.18-fixture"
COMMIT = "a" * 40
EXE = "WzSync.App.exe"
SIDECAR = EXE + ".sha256"
MANIFESTS = (
    "manifest-lite.json",
    "manifest-lite.json.sha256",
)
EXE_BYTES = b"synthetic executable bytes for workflow tests"
EXE_HASH = hashlib.sha256(EXE_BYTES).hexdigest()
SIDE_BYTES = f"{EXE_HASH}  {EXE}\n".encode("ascii")


def synthetic_pe(wide=True, body=b"single-file bundle payload"):
    """A minimal PE header (16 data directories) followed by an odd-length body, so signing must pad."""
    header = 0x80
    optional = header + 24
    data = bytearray(optional + (240 if wide else 224))
    data[:2] = b"MZ"
    data[60:64] = header.to_bytes(4, "little")
    data[header:header + 4] = b"PE\0\0"
    data[optional:optional + 2] = (0x20B if wide else 0x10B).to_bytes(2, "little")
    count = optional + (108 if wide else 92)
    data[count:count + 4] = (16).to_bytes(4, "little")
    return bytes(data) + body


def authenticode(pe, blob=b"PKCS#7 signed data from SignPath"):
    """What an Authenticode signer does: new PE checksum, zero padding to 8 bytes, certificate table at the end."""
    checksum, entry = signing_fields(pe)
    data = bytearray(pe + bytes(-len(pe) % 8))
    data[checksum:checksum + 4] = (0x5A17).to_bytes(4, "little")
    data[entry:entry + 8] = len(data).to_bytes(4, "little") + len(blob).to_bytes(4, "little")
    return bytes(data + blob)


UNSIGNED_PE = synthetic_pe()
SIGNED_PE = authenticode(UNSIGNED_PE)


def launcher_directory(parent, name, data):
    directory = parent / name
    directory.mkdir()
    digest = hashlib.sha256(data).hexdigest()
    (directory / EXE).write_bytes(data)
    (directory / SIDECAR).write_bytes(f"{digest}  {EXE}\n".encode("ascii"))
    return directory, digest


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
        (self.directory / EXE).write_bytes(EXE_BYTES)
        (self.directory / SIDECAR).write_bytes(SIDE_BYTES)
        self.github = FakeGitHub()
        self.validated = False

    def validate(self, bundle, tag):
        self.assertEqual(tag, TAG)
        self.assertEqual(set(path.name for path in bundle.iterdir()), set(MANIFESTS))
        self.validated = True

    def run_attach(self, declared_hash=EXE_HASH):
        attach(self.github, self.directory, TAG, COMMIT, declared_hash, self.validate)

    def test_appends_both_outputs_after_validating_the_bundle(self):
        self.run_attach()
        self.assertTrue(self.validated)
        self.assertEqual(self.github.uploaded, [EXE, SIDECAR])
        self.assertGreaterEqual(self.github.initial_reads, 3)

    def test_preserves_matching_output_and_appends_only_the_missing_file(self):
        self.github.assets.append(Asset(50, EXE, len(EXE_BYTES)))
        self.github.payloads[EXE] = EXE_BYTES
        self.run_attach()
        self.assertEqual(self.github.uploaded, [SIDECAR])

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
                    self.run_attach("b" * 64 if reason == "digest" else EXE_HASH)
                self.assertEqual(self.github.downloaded, [])
                self.assertEqual(self.github.uploaded, [])


class SignedDraftTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="wz-sync-signed-fixture-")
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.github = FakeGitHub()

    def run_attach(self, unsigned=UNSIGNED_PE, signed=SIGNED_PE, signed_hash=None):
        unsigned_dir, unsigned_hash = launcher_directory(self.root, "unsigned", unsigned)
        signed_dir, actual_hash = launcher_directory(self.root, "signed", signed)
        attach(self.github, unsigned_dir, TAG, COMMIT, unsigned_hash, lambda bundle, tag: None,
               (signed_dir, signed_hash or actual_hash))

    def test_attaches_the_signed_copy_instead_of_the_unsigned_build(self):
        self.run_attach()
        self.assertEqual(self.github.uploaded, [EXE, SIDECAR])
        self.assertEqual(self.github.payloads[EXE], SIGNED_PE)
        self.assertEqual(self.github.payloads[SIDECAR],
                         f"{hashlib.sha256(SIGNED_PE).hexdigest()}  {EXE}\n".encode("ascii"))

    def test_an_unsigned_launcher_already_on_the_draft_blocks_the_signed_one(self):
        self.github.assets.append(Asset(50, EXE, len(UNSIGNED_PE)))
        self.github.payloads[EXE] = UNSIGNED_PE
        with self.assertRaises(ReleaseError):
            self.run_attach()
        self.assertEqual(self.github.uploaded, [])

    def test_signed_copy_must_be_the_verified_build_plus_only_a_signature(self):
        def changed(data, offset, value=b"!"):
            return data[:offset] + value + data[offset + len(value):]

        body = len(UNSIGNED_PE) - 3
        padding = len(UNSIGNED_PE) + 1
        cases = {
            "changed body": (UNSIGNED_PE, changed(SIGNED_PE, body)),
            "changed header": (UNSIGNED_PE, changed(SIGNED_PE, 0x80 + 24 + 2)),
            "non-zero padding": (UNSIGNED_PE, changed(SIGNED_PE, padding)),
            "data after the signature": (UNSIGNED_PE, SIGNED_PE + bytes(8)),
            "no signature": (UNSIGNED_PE, changed(UNSIGNED_PE, body)),
            "build already signed": (SIGNED_PE, authenticode(SIGNED_PE[:len(UNSIGNED_PE)])),
            "not an executable": (EXE_BYTES, SIGNED_PE),
        }
        for reason, (unsigned, signed) in cases.items():
            with self.subTest(reason=reason):
                self.setUp()
                with self.assertRaises(ReleaseError):
                    self.run_attach(unsigned, signed)
                self.assertEqual(self.github.downloaded, [])
                self.assertEqual(self.github.uploaded, [])

    def test_signed_checksum_must_match_the_signed_file(self):
        with self.assertRaises(ReleaseError):
            self.run_attach(signed_hash="c" * 64)
        self.assertEqual(self.github.uploaded, [])

    def test_accepts_32_bit_and_64_bit_headers(self):
        for wide in (True, False):
            with self.subTest(wide=wide):
                unsigned = self.root / f"unsigned-{wide}.exe"
                signed = self.root / f"signed-{wide}.exe"
                unsigned.write_bytes(synthetic_pe(wide))
                signed.write_bytes(authenticode(synthetic_pe(wide)))
                verify_signed_copy(unsigned, signed)

    def test_reuse_check_answers_with_an_exit_code(self):
        unsigned = self.root / "unsigned.exe"
        unsigned.write_bytes(UNSIGNED_PE)
        same, other = self.root / "same.exe", self.root / "other.exe"
        same.write_bytes(SIGNED_PE)
        other.write_bytes(authenticode(synthetic_pe(body=b"a different launcher build")))
        with patch("sys.stderr"):
            self.assertEqual(signed_copy_main(unsigned, same), 0)
            self.assertEqual(signed_copy_main(unsigned, other), 1)
            self.assertEqual(signed_copy_main(unsigned, unsigned), 1)
            self.assertEqual(signed_copy_main(unsigned, self.root / "missing.exe"), 1)

    def test_the_signing_switch_alone_picks_the_signed_inputs(self):
        env = {"LAUNCHER_DIRECTORY": "unsigned", "EXPECTED_EXE_SHA256": "a" * 64,
               "SIGNED_LAUNCHER_DIRECTORY": "signed", "SIGNED_EXE_SHA256": "b" * 64}
        for switch in (None, "false", ""):
            with self.subTest(switch=switch):
                current = env if switch is None else dict(env, SIGNING_REQUIRED=switch)
                self.assertEqual(launcher_inputs(current), (Path("unsigned"), "a" * 64, None))
        self.assertEqual(launcher_inputs(dict(env, SIGNING_REQUIRED="true")),
                         (Path("unsigned"), "a" * 64, (Path("signed"), "b" * 64)))
        with self.assertRaises(KeyError):
            launcher_inputs({"SIGNING_REQUIRED": "true", "LAUNCHER_DIRECTORY": "unsigned",
                             "EXPECTED_EXE_SHA256": "a" * 64})


if __name__ == "__main__":
    unittest.main()
