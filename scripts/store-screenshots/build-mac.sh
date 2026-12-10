#!/usr/bin/env bash
# Builds the Mac Catalyst app for the store screenshots (README "App Store screenshots").
#
# Same build as the release (scripts/apple/release-maccatalyst.sh step 1: universal Release publish, unsigned),
# made with -p:StoreScreenshots=true, which compiles the screenshot mode in (StoreScreenshotSession). The bundle is
# then signed ad hoc with the real entitlements (App Sandbox, network client), so it runs like the shipped app
# (its data lives in the sandbox container) - no team, no profile, no secret. Run from the repository root with the
# csproj reduced to the net10.0-maccatalyst target. Prints the .app path.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
OUT_DIR="src/StudyLife.App/bin/Release/net10.0-maccatalyst"

dotnet publish src/StudyLife.App/StudyLife.App.csproj -c Release \
  -p:StoreScreenshots=true -p:EnableCodeSigning=false -p:CreatePackage=false >&2
app="$(find "$OUT_DIR" -mindepth 1 -maxdepth 1 -name '*.app' -type d | head -n 1)"
[ -n "$app" ] || { echo "::error::dotnet publish produced no .app directly in $OUT_DIR" >&2; exit 1; }
codesign --force --deep -s - --entitlements src/StudyLife.App/Platforms/MacCatalyst/Entitlements.plist "$app" >&2
codesign --verify --deep --strict "$app" >&2
echo "$ROOT/$app"
