#!/usr/bin/env bash
# Publish only verified GitHub Actions assets for a specific commit. Build first; never rebuild here.
set -euo pipefail

[[ "${GITHUB_REPOSITORY:-}" == Janicxz/TomoHaven && "${GITHUB_REF:-}" == refs/heads/main ]]
[[ "${GITHUB_SHA:-}" =~ ^[0-9a-f]{40}$ && "${RELEASE_VERSION:-}" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]]
[[ "${RELEASE_BUILD_ID:-}" == "$GITHUB_RUN_NUMBER.$GITHUB_RUN_ATTEMPT" && "$RELEASE_BUILD_ID" =~ ^[0-9]+\.[0-9]+$ ]]
[[ $(git rev-parse HEAD) == "$GITHUB_SHA" && $(<VERSION) == "$RELEASE_VERSION" ]]

case "$GITHUB_EVENT_NAME:$RELEASE_CHANNEL" in
  push:Preview)
    tag="preview-build-$GITHUB_RUN_NUMBER"
    title="TomoHaven $RELEASE_VERSION • Preview build $GITHUB_RUN_NUMBER"
    options=(--prerelease --latest=false)
    ;;
  workflow_dispatch:Stable)
    tag="v$RELEASE_VERSION"
    title="TomoHaven $tag"
    options=()
    ;;
  *) echo 'Refusing to publish outside a main push or explicit stable release dispatch.' >&2; exit 1 ;;
esac
repo=$GITHUB_REPOSITORY

cd -- "${1:?A verified artifact directory is required}"
source_archive="TomoHaven-source-$GITHUB_SHA.zip"
portable="TomoHaven-win-x64-$GITHUB_SHA.zip"
payload=("$portable" "$source_archive" TomoHaven-Windows-Setup.exe Stock-Cat.minion Sentient-Toaster.minion BUILD.txt)
manifest=SHA256SUMS.txt

# Compare the entire manifest with an exact inventory before allowing sha256sum to read paths from it.
cmp <(printf '%s\n' "${payload[@]}" | LC_ALL=C sort) <(sed -nE 's/^[0-9a-f]{64}  ([A-Za-z0-9._-]+)$/\1/p' "$manifest" | LC_ALL=C sort)
[[ $(wc -l < "$manifest") -eq ${#payload[@]} ]]
sha256sum --strict --check "$manifest"
cmp BUILD.txt <(printf 'Version: %s\nChannel: %s\nBuild: %s\nCommit: %s\n' "$RELEASE_VERSION" "$RELEASE_CHANNEL" "$RELEASE_BUILD_ID" "$GITHUB_SHA") ||
  { echo 'Build metadata does not match the requested release.' >&2; exit 1; }
unzip -p "$portable" BUILD.txt | cmp BUILD.txt - ||
  { echo 'The portable app contains different build metadata.' >&2; exit 1; }
# git archive on a Windows runner may apply CRLF conversion to text.
unzip -p "$source_archive" VERSION | sed 's/\r$//' | cmp <(printf '%s\n' "$RELEASE_VERSION") - ||
  { echo 'The source archive has a different product version.' >&2; exit 1; }

# Never overwrite a release, its binaries, or a previously bound tag on a rerun.
if gh release view "$tag" --repo "$repo" >/dev/null 2>&1 ||
   gh api "repos/$repo/git/ref/tags/$tag" >/dev/null 2>&1; then
  echo "Release or tag already exists: $tag. Existing assets were not changed." >&2
  exit 1
fi

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
kind='Automated, unsigned main preview. Not a stable release.'
if [[ "$RELEASE_CHANNEL" == Stable ]]; then
  kind='Manual release draft. Review the real-PC checklist and finish release notes before publishing.'
fi
cat > "$scratch/notes" <<NOTES
$kind

- Version: \`$RELEASE_VERSION\`
- Build: \`$RELEASE_BUILD_ID\`
- Commit: [$GITHUB_SHA](https://github.com/$repo/commit/$GITHUB_SHA)
- [Windows CI run](https://github.com/$repo/actions/runs/$GITHUB_RUN_ID)
- Windows 11 x64 and the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) are required. The installer does not install the runtime.
- Download the installer or portable ZIP. \`SHA256SUMS.txt\` verifies the downloads, including the matching source archive.
NOTES
gh release create "$tag" "${payload[@]}" "$manifest" --repo "$repo" --target "$GITHUB_SHA" \
  --draft --title "$title" --notes-file "$scratch/notes" "${options[@]}"
gh release view "$tag" --repo "$repo" --json isDraft,isPrerelease,targetCommitish \
  --jq '[.isDraft,.isPrerelease,.targetCommitish] | @tsv' > "$scratch/draft"
expected_prerelease=false
if [[ "$RELEASE_CHANNEL" == Preview ]]; then expected_prerelease=true; fi
cmp "$scratch/draft" <(printf 'true\t%s\t%s\n' "$expected_prerelease" "$GITHUB_SHA")

mkdir "$scratch/download"
gh release download "$tag" --repo "$repo" --dir "$scratch/download" --pattern '*'
cmp "$manifest" "$scratch/download/$manifest"
(cd "$scratch/download"; sha256sum --strict --check "$manifest")
if [[ "$RELEASE_CHANNEL" == Preview ]]; then
  gh release edit "$tag" --repo "$repo" --draft=false --prerelease --latest=false
  gh release view "$tag" --repo "$repo" --json isDraft,isPrerelease \
    --jq '[.isDraft,.isPrerelease] | @tsv' | cmp <(printf 'false\ttrue\n') -
  gh api "repos/$repo/git/ref/tags/$tag" --jq .object.sha | cmp <(printf '%s\n' "$GITHUB_SHA") -
fi
