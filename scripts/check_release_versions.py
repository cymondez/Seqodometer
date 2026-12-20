#!/usr/bin/env python3
"""Release version consistency checker and two-stage pre-push guard for Seqodometer."""

from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SEMVER_RE = re.compile(r"^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$")
TAG_RE = re.compile(r"^v([0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?)$")
ZERO_SHA = "0" * 40

AUDIT_EXCLUDED_PREFIXES = (
    "docs/release-notes/",
    "scripts/",
    ".agents/",
)
AUDIT_EXCLUDED_FILES = {
    "CHANGELOG.md",
    "website/pnpm-lock.yaml",
}


def run_git(*args: str, check: bool = True) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        ["git", *args],
        cwd=ROOT,
        text=True,
        encoding="utf-8",
        errors="replace",
        capture_output=True,
        check=check,
    )


def read_version() -> tuple[str, list[str]]:
    errors: list[str] = []
    version_path = ROOT / "VERSION"
    if not version_path.exists():
        return "", ["Missing root VERSION file."]

    raw_bytes = version_path.read_bytes()
    if b"\r" in raw_bytes:
        errors.append("VERSION must use LF line endings (found CR).")

    version = raw_bytes.decode("utf-8").strip()
    if not SEMVER_RE.match(version):
        errors.append(f"Invalid SemVer in VERSION: '{version}'.")

    return version, errors


def base_version(version: str) -> str:
    return version.split("-", 1)[0]


def check_consistency(audit: bool = False) -> int:
    version, errors = read_version()
    if not version:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    base = base_version(version)
    is_dev = version.endswith("-dev")

    props_path = ROOT / "Directory.Build.props"
    if not props_path.exists():
        errors.append("Missing Directory.Build.props.")
    else:
        props_text = props_path.read_text(encoding="utf-8")
        if "ReadAllText('$(MSBuildThisFileDirectory)VERSION')" not in props_text:
            errors.append("Directory.Build.props must derive <Version> from root VERSION file.")
        if "<Version>0.1.0</Version>" in props_text:
            errors.append("Directory.Build.props still contains hardcoded <Version>0.1.0</Version>.")

    pkg_json_path = ROOT / "website" / "package.json"
    if not pkg_json_path.exists():
        errors.append("Missing website/package.json.")
    else:
        pkg_data = json.loads(pkg_json_path.read_text(encoding="utf-8"))
        pkg_ver = pkg_data.get("version")
        if pkg_ver != version:
            errors.append(f"website/package.json version '{pkg_ver}' does not match VERSION '{version}'.")

    docusaurus_cfg = ROOT / "website" / "docusaurus.config.ts"
    if not docusaurus_cfg.exists():
        errors.append("Missing website/docusaurus.config.ts.")
    else:
        cfg_text = docusaurus_cfg.read_text(encoding="utf-8")
        if "VERSION" not in cfg_text:
            errors.append("website/docusaurus.config.ts must read version dynamically from root VERSION.")

    release_yml = ROOT / ".github" / "workflows" / "release.yml"
    if not release_yml.exists():
        errors.append("Missing .github/workflows/release.yml.")

    if not is_dev:
        changelog_path = ROOT / "CHANGELOG.md"
        if not changelog_path.exists():
            errors.append("Missing CHANGELOG.md required for non-dev release version.")
        else:
            changelog_text = changelog_path.read_text(encoding="utf-8")
            if f"## [{base}]" not in changelog_text:
                errors.append(f"CHANGELOG.md is missing entry header '## [{base}]'.")

        notes_exact = ROOT / "docs" / "release-notes" / f"{version}.md"
        notes_base = ROOT / "docs" / "release-notes" / f"{base}.md"
        if "-" in version:
            if not notes_exact.exists() and not notes_base.exists():
                errors.append(f"Missing release notes: docs/release-notes/{version}.md (or {base}.md).")
        elif not notes_exact.exists():
            errors.append(f"Missing release notes: docs/release-notes/{version}.md.")

    stale_hits: list[str] = []
    if audit:
        tracked = run_git("ls-files", "-z").stdout.split("\0")
        patterns = [re.compile(r"\b0\.1\.0\b")]
        if not is_dev:
            patterns.append(re.compile(re.escape(f"{base}-dev")))

        for rel in tracked:
            if not rel or rel in AUDIT_EXCLUDED_FILES:
                continue
            if any(rel.startswith(prefix) for prefix in AUDIT_EXCLUDED_PREFIXES):
                continue
            path = ROOT / rel
            if not path.is_file():
                continue
            try:
                content = path.read_text(encoding="utf-8")
            except UnicodeDecodeError:
                continue
            for line_no, line in enumerate(content.splitlines(), start=1):
                if any(pat.search(line) for pat in patterns):
                    stale_hits.append(f"{rel}:{line_no}: {line.strip()}")

        if stale_hits:
            errors.append(
                f"Audit found {len(stale_hits)} stale version reference(s) outside excluded historical files."
            )

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        for hit in stale_hits:
            print(f"  [STALE] {hit}", file=sys.stderr)
        return 1

    mode_label = "audit" if audit else "check"
    print(f"[OK] Release version {mode_label} passed for VERSION={version}.")
    return 0


def verify_tag(tag_name: str, local_only: bool, remote: str | None) -> int:
    version, errors = read_version()
    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    match = TAG_RE.match(tag_name)
    if not match:
        print(f"[ERROR] Invalid SemVer release tag: '{tag_name}'.", file=sys.stderr)
        return 1

    tag_base = base_version(match.group(1))
    ver_base = base_version(version)
    if tag_base != ver_base:
        print(
            f"[ERROR] Tag '{tag_name}' (base {tag_base}) does not match VERSION '{version}' (base {ver_base}).",
            file=sys.stderr,
        )
        return 1

    ref_full = f"refs/tags/{tag_name}"
    obj_type = run_git("cat-file", "-t", ref_full, check=False)
    if obj_type.returncode != 0 or obj_type.stdout.strip() != "tag":
        print(f"[ERROR] Release tag '{tag_name}' must be an annotated tag object.", file=sys.stderr)
        return 1

    target_branch = "main" if local_only or not remote else f"refs/remotes/{remote}/main"
    if remote and not local_only:
        run_git("fetch", "--no-tags", remote, f"+refs/heads/main:refs/remotes/{remote}/main")

    anc = run_git("merge-base", "--is-ancestor", f"{ref_full}^{{commit}}", target_branch, check=False)
    if anc.returncode != 0:
        print(f"[ERROR] Release tag '{tag_name}' does not point to a commit on {target_branch}.", file=sys.stderr)
        return 1

    print(f"[OK] Verified annotated release tag '{tag_name}' on {target_branch} matching VERSION={version}.")
    return 0


def check_prepush(remote: str) -> int:
    raw = sys.stdin.read()
    updates = [line.strip().split() for line in raw.splitlines() if line.strip()]
    if not updates:
        return 0

    pushing_main = any(len(u) == 4 and u[2] == "refs/heads/main" and u[1] != ZERO_SHA for u in updates)
    tag_updates = [u for u in updates if len(u) == 4 and u[2].startswith("refs/tags/")]
    release_tags = [u for u in tag_updates if TAG_RE.match(u[2].removeprefix("refs/tags/"))]

    errors: list[str] = []

    for local_ref, local_sha, remote_ref, remote_sha in release_tags:
        tag_name = remote_ref.removeprefix("refs/tags/")
        if local_sha == ZERO_SHA:
            errors.append(f"Blocked deleting immutable remote release tag '{tag_name}'.")
            continue
        if remote_sha != ZERO_SHA and remote_sha != local_sha:
            errors.append(f"Blocked overwriting/moving immutable remote release tag '{tag_name}'.")
            continue

    active_release_tags = [u for u in release_tags if u[1] != ZERO_SHA]
    if active_release_tags:
        if pushing_main:
            errors.append(
                "Two-stage release violation: do not push 'main' and release tags in the same git push. "
                "Push 'main' first (Stage 1), wait for CI/Docs green, then push tag separately (Stage 2)."
            )
        if len(tag_updates) > 3:
            errors.append(
                "GitHub Actions silently skips tag workflows when more than 3 tags are pushed at once. "
                "Push release tags individually."
            )

        version, ver_errors = read_version()
        errors.extend(ver_errors)
        if version:
            run_git("fetch", "--no-tags", remote, f"+refs/heads/main:refs/remotes/{remote}/main", check=False)
            for local_ref, local_sha, remote_ref, remote_sha in active_release_tags:
                tag_name = remote_ref.removeprefix("refs/tags/")
                match = TAG_RE.match(tag_name)
                if match and base_version(match.group(1)) != base_version(version):
                    errors.append(f"Release tag '{tag_name}' does not match VERSION '{version}'.")

                obj_type = run_git("cat-file", "-t", local_sha, check=False)
                if obj_type.returncode != 0 or obj_type.stdout.strip() != "tag":
                    errors.append(f"Release tag '{tag_name}' must be an annotated tag.")

                anc = run_git(
                    "merge-base", "--is-ancestor", f"{local_sha}^{{commit}}", f"refs/remotes/{remote}/main", check=False
                )
                if anc.returncode != 0:
                    errors.append(
                        f"Release tag '{tag_name}' target commit must already exist on '{remote}/main' before pushing tag."
                    )

    if errors:
        for err in errors:
            print(f"[BLOCKED] {err}", file=sys.stderr)
        return 1

    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Seqodometer release version and tag guard.")
    parser.add_argument("--audit", action="store_true", help="Reverse-scan tracked files for stale version strings.")
    parser.add_argument("--verify-tags", metavar="TAG", help="Verify annotated release tag matches VERSION and main.")
    parser.add_argument("--local", action="store_true", help="Verify tag against local main branch.")
    parser.add_argument("--remote", default="origin", help="Git remote name (default: origin).")
    parser.add_argument("--check-prepush", action="store_true", help="Run git pre-push two-stage release safety checks.")
    args = parser.parse_args()

    if args.check_prepush:
        return check_prepush(args.remote)
    if args.verify_tags:
        return verify_tag(args.verify_tags, local_only=args.local, remote=None if args.local else args.remote)
    return check_consistency(audit=args.audit)


if __name__ == "__main__":
    raise SystemExit(main())
