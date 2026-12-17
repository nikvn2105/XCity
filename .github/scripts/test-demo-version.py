"""Regression tests for release version inputs and IPA metadata checks."""
import os
from pathlib import Path
import plistlib
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / ".github" / "scripts"


class DemoVersionTests(unittest.TestCase):
    def resolve_version(self, ref_type, ref_name):
        with TemporaryDirectory() as folder:
            output = Path(folder) / "outputs"
            result = subprocess.run(
                ["bash", SCRIPTS / "demo-version.sh"],
                cwd=ROOT,
                env={**os.environ, "GITHUB_REF_TYPE": ref_type, "GITHUB_REF_NAME": ref_name,
                     "GITHUB_OUTPUT": str(output), "GITHUB_SHA": "abcdef0123456789"},
                text=True, capture_output=True,
            )
            values = dict(line.split("=", 1) for line in output.read_text().splitlines()) if output.exists() else {}
            return result, values

    def test_release_tags_supply_unity_version_and_existing_android_code(self):
        for tag, version, code in (
            ("v2.1.5", "2.1.5", "201005"),
            ("v2.1.5demo", "2.1.5", "201005"),
            ("v0.1.0-demo.42", "0.1.0", "42"),
        ):
            with self.subTest(tag=tag):
                result, values = self.resolve_version("tag", tag)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(values, {"versioning": "Custom", "version": version, "code": code,
                                          "package_label": tag})

    def test_branch_keeps_project_versioning_even_if_named_like_a_tag(self):
        settings = (ROOT / "ProjectSettings" / "ProjectSettings.asset").read_text()
        project_version = next(line.split(":", 1)[1].strip() for line in settings.splitlines()
                               if line.lstrip().startswith("bundleVersion:"))
        code = next(line.split(":", 1)[1].strip() for line in settings.splitlines()
                    if line.lstrip().startswith("AndroidBundleVersionCode:"))
        result, values = self.resolve_version("branch", "v2.1.5demo")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(values, {"versioning": "None", "version": "", "code": code,
                                  "package_label": f"v{project_version}-abcdef0"})

    def test_invalid_tag_is_rejected(self):
        result, values = self.resolve_version("tag", "v2.1.5rc1")
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(values, {})

    def test_ipa_check_rejects_old_application_version(self):
        with TemporaryDirectory() as folder:
            ipa = Path(folder) / "XCity.ipa"
            with ZipFile(ipa, "w") as archive:
                archive.writestr("Payload/XCity.app/Info.plist",
                                 plistlib.dumps({"CFBundleShortVersionString": "0.1.0"}))
                archive.writestr("Payload/XCity.app/Data/Metadata/global-metadata.dat", b"fixture")
            for expected, succeeds in (("0.1.0", True), ("2.1.5", False), ("", True)):
                with self.subTest(expected=expected):
                    result = subprocess.run(
                        [sys.executable, SCRIPTS / "verify-mobile-package.py", ipa, "--ios-version", expected],
                        text=True, capture_output=True,
                    )
                    self.assertEqual(result.returncode == 0, succeeds, result.stderr)
                    if not succeeds:
                        self.assertIn("CFBundleShortVersionString", result.stderr)


if __name__ == "__main__":
    unittest.main()
