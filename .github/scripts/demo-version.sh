#!/usr/bin/env bash
set -euo pipefail

settings=ProjectSettings/ProjectSettings.asset
if [[ "${GITHUB_REF_TYPE:-}" == tag ]]; then
  tag="${GITHUB_REF_NAME}"
  if [[ ! "$tag" =~ ^v([0-9]+)\.([0-9]+)\.([0-9]+)(demo|-demo\.([0-9]+))?$ ]]; then
    echo "::error::Use a release tag like v2.0.0" >&2
    exit 1
  fi
  versioning=Custom
  package_label="$tag"
  version="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}.${BASH_REMATCH[3]}"
  if [[ -n "${BASH_REMATCH[5]}" ]]; then
    code="${BASH_REMATCH[5]}"
  else
    code=$(( 10#${BASH_REMATCH[1]} * 100000 + 10#${BASH_REMATCH[2]} * 1000 + 10#${BASH_REMATCH[3]} ))
  fi
else
  project_version="$(awk '$1 == "bundleVersion:" { print $2 }' "$settings")"
  if [[ ! "$project_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "::error::Expected a numeric Unity bundleVersion such as 0.1.0" >&2
    exit 1
  fi
  versioning=None
  package_label="v$project_version-${GITHUB_SHA:0:7}"
  version=
  code="$(awk '$1 == "AndroidBundleVersionCode:" { print $2 }' "$settings")"
fi
[[ "$code" =~ ^[0-9]+$ ]]
printf 'versioning=%s\nversion=%s\ncode=%s\npackage_label=%s\n' \
  "$versioning" "$version" "$code" "$package_label" >> "$GITHUB_OUTPUT"
