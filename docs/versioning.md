# Versioning and releases

`VERSION` is the canonical product version in `MAJOR.MINOR.PATCH` form, without the `v`. The app and installer read the same version. **Settings cog → Info** (also **tray → Info**) shows the product version, channel, CI build ID, and full source commit. Copy those details when filing a bug. For example, two previews might both say `0.1.0` but show different build IDs. The build ID is the workflow run number and attempt, such as `34.1`; it is not part of the product version. A local build without CI metadata is labelled Local and may show an unknown commit.

## When to bump `VERSION`

Change it for an intentional, manually published version, not for individual merges or each preview:

| Change | Bump | Example |
| --- | --- | --- |
| Bug fixes, documentation, performance, or small compatible corrections | Patch | `1.2.3` → `1.2.4` |
| New backward-compatible features or significant compatible improvements | Minor; reset patch | `1.2.3` → `1.3.0` |
| Incompatible changes to documented settings, companion packages, integration contracts, or supported platforms | Major; reset minor and patch | `1.2.3` → `2.0.0` |

Before 1.0, use a minor bump for meaningful features or breaking preview changes and call out migrations in the notes. Reserve `1.0.0` for the first deliberately supported stable release, after the [real-PC and distribution checklist](windows-packaging.md). Use three version components even if you call it “v1.0” in conversation.

## Automatic previews

Every successful Windows workflow on a push to `main` publishes one **prerelease**, `preview-build-N`, attached to that exact commit. PR builds and ordinary manual CI runs only upload Actions artifacts. The release step checks hashes and metadata, uploads to a draft, downloads and verifies every asset, then makes the preview public without marking it Latest. Preview tags and assets are never overwritten by a rerun. When a failed upload leaves a draft, inspect it and remove only the failed draft (and its tag if one was created) before retrying the full workflow. Routine previews are unsigned.

## Manual stable releases

1. Merge the intended changes and any `VERSION` bump through a PR. Verify the green preview for that commit and complete the [release checklist](windows-packaging.md#release-verification).
2. In **Actions → Windows build → Run workflow**, select `main` and enter the exact contents of `VERSION` in **release_version**, for example `1.0.0`. Leaving it blank runs CI without creating a release.
3. Once checks pass, find the draft `v1.0.0` in **Releases**. Verify the target commit, release notes, installer, portable ZIP, matching source and checksums. Add the user-facing changes and any migration notes, then **publish it manually** and mark it Latest if appropriate. The workflow never publishes stable versions by itself.

Don't retag a published version or replace its assets. Ship a new version for corrections.
