#!/bin/bash
# Builds the complete iOS app (the .NET app plus the Xcode-built widget, share, notification
# service, App Intents and Apple Watch bundles) and signs it inside out, either for TestFlight or
# ad hoc as a pull-request test.
# The Mac pipeline for direct device installs (build-ios-ipa.sh + sign-and-install.sh) stays
# as it is; this script reuses build-ios-ipa.sh and the same xcodegen project.
#
# Run from the repo root with ./studylife checked out, the csproj reduced to the single
# net10.0-ios target and XcodeGen installed (see test-ios in ci-cd.yml and testflight-ios in
# apple-testflight.yml).
#
# Environment:
#   SIGN_MODE        app-store (TestFlight) or adhoc (pull requests, nothing secret needed)
#   APP_VERSION      x.y.z -> CFBundleShortVersionString
#   BUILD_NUMBER     CFBundleVersion, optional: major*10000+minor*100+patch, like Android
#   IPA_OUTPUT       output path (default StudyAtrium-ios.ipa)
#   XCODEGEN         xcodegen binary (default ~/tools/xcodegen/bin/xcodegen)
#   app-store only, from scripts/apple/keychain.sh setup:
#   APPLE_TEAM_ID, SIGNING_KEYCHAIN, DISTRIBUTION_IDENTITY, PROFILE_DIR
set -euo pipefail
cd "$(dirname "$0")/../.."
ROOT="$PWD"

fail() { echo "::error::$*" >&2; exit 1; }

SIGN_MODE="${SIGN_MODE:?SIGN_MODE is app-store or adhoc}"
APP_VERSION="${APP_VERSION:?APP_VERSION is not set}"
BUILD_NUMBER="${BUILD_NUMBER:-$(bash scripts/build-android-apk.sh version-code "$APP_VERSION")}"
IPA_OUTPUT="${IPA_OUTPUT:-StudyAtrium-ios.ipa}"
XCODEGEN="${XCODEGEN:-$HOME/tools/xcodegen/bin/xcodegen}"
SIGNING="python3 $ROOT/scripts/apple/signing.py"
APP_ID="app.studylife.mobile"

case "$SIGN_MODE" in
  app-store)
    : "${APPLE_TEAM_ID:?}" "${SIGNING_KEYCHAIN:?}" "${DISTRIBUTION_IDENTITY:?}" "${PROFILE_DIR:?}"
    IDENTITY="$DISTRIBUTION_IDENTITY"
    KEYCHAIN_ARGS="--keychain $SIGNING_KEYCHAIN"
    TEAM="$APPLE_TEAM_ID"
    ;;
  adhoc)
    IDENTITY="-"
    KEYCHAIN_ARGS=""
    TEAM=""
    ;;
  *) fail "SIGN_MODE must be app-store or adhoc, not '$SIGN_MODE'" ;;
esac
echo "iOS build: version $APP_VERSION, build $BUILD_NUMBER, signing $SIGN_MODE"

# --- 1. .NET app (Live Activity bridge, AppIntents metadata) as an unsigned IPA ---
IOS_PUBLISH_EXTRA_ARGS="-p:ApplicationDisplayVersion=$APP_VERSION -p:ApplicationVersion=$BUILD_NUMBER" \
  bash scripts/build-ios-ipa.sh
IPA="src/StudyLife.App/bin/Release/net10.0-ios/ios-arm64/publish/StudyLife.App.ipa"
[ -f "$IPA" ] || fail "build-ios-ipa.sh produced no $IPA"

# --- 2. Widget, share and watch bundles with Xcode (same project as sign-and-install.sh) ---
(cd native/ios-signing \
  && "$XCODEGEN" generate > /dev/null \
  && xcodebuild -project StudyLifeShell.xcodeproj -scheme StudyLifeShell -configuration Release \
      -destination "generic/platform=iOS" -derivedDataPath build \
      MARKETING_VERSION="$APP_VERSION" CURRENT_PROJECT_VERSION="$BUILD_NUMBER" \
      DEVELOPMENT_TEAM="$TEAM" CODE_SIGNING_ALLOWED=NO build -quiet)
SHELL_APP="native/ios-signing/build/Build/Products/Release-iphoneos/StudyLifeShell.app"
[ -d "$SHELL_APP/PlugIns" ] || fail "xcodebuild produced no app extensions"
[ -d "$SHELL_APP/Watch" ] || fail "xcodebuild produced no Watch app"
# App Intents extension (ExtensionKit, so under Extensions/, not PlugIns/): answers the read-only
# Siri queries with the app closed. Without it Siri fails on a cold start, so no build ships
# without it. Its Metadata.appintents is what tells iOS which intents it can run.
INTENTS_APPEX="$SHELL_APP/Extensions/StudyLifeIntentsShell.appex"
[ -d "$INTENTS_APPEX" ] || fail "xcodebuild produced no App Intents extension ($INTENTS_APPEX)"
[ -d "$INTENTS_APPEX/Metadata.appintents" ] \
  || fail "the App Intents extension has no Metadata.appintents - Siri could not run its intents"
[ "$(plutil -extract EXAppExtensionAttributes.EXExtensionPointIdentifier raw -o - "$INTENTS_APPEX/Info.plist")" \
  = com.apple.appintents-extension ] || fail "StudyLifeIntentsShell.appex is not an App Intents extension"
# The Siri phrases of every language besides English, which is inline in the provider (native/ios-intents/<lang>.lproj): they
# must sit in the bundle that owns the App Shortcuts.
for lang in da de es fi fr it nl pt ru sv zh-Hans; do
  [ -f "$INTENTS_APPEX/$lang.lproj/AppShortcuts.strings" ] \
    || fail "StudyLifeIntentsShell.appex has no $lang.lproj/AppShortcuts.strings - Siri would not know its phrases"
done
# Notification service extension (a plain app extension, so under PlugIns/): a pass-through today,
# shipped so a later change can decrypt notification content on the device. Its App Store profile
# is a required secret, so the bundle has to be in every build that profile is installed for.
PUSH_APPEX="$SHELL_APP/PlugIns/StudyLifePushShell.appex"
[ -d "$PUSH_APPEX" ] || fail "xcodebuild produced no notification service extension ($PUSH_APPEX)"
[ "$(plutil -extract NSExtension.NSExtensionPointIdentifier raw -o - "$PUSH_APPEX/Info.plist")" \
  = com.apple.usernotifications.service ] || fail "StudyLifePushShell.appex is not a notification service extension"
echo "Notification service extension built: PlugIns/StudyLifePushShell.appex ($(plutil -extract CFBundleIdentifier raw -o - "$PUSH_APPEX/Info.plist"), principal class $(plutil -extract NSExtension.NSExtensionPrincipalClass raw -o - "$PUSH_APPEX/Info.plist"))"

# App Store Connect rejects a watch app without the launcher, notification and Short Look
# icons (error 90394, e.g. "missing icon with name pattern '*98x98@2x.png' (Short Look 42mm)").
# actool compiles a watch app's icons into Assets.car (no loose PNGs in the bundle) and only
# for Contents.json entries with a valid role/size/subtype; a wrong subtype is merely an
# "unassigned child" warning. So read the compiled catalog with assetutil and require the
# pixel sizes below; fail here instead of after the upload.
check_watch_icons() {
  local watch_app="$1" info
  info="$(mktemp)"
  echo "Watch app $watch_app: CFBundleIconName=$(plutil -extract CFBundleIconName raw -o - "$watch_app/Info.plist" 2>/dev/null || echo '<none>')"
  [ -f "$watch_app/Assets.car" ] || fail "watch app has no Assets.car (actool did not run for the watch target)"
  xcrun assetutil --info "$watch_app/Assets.car" > "$info" || fail "assetutil could not read $watch_app/Assets.car"
  python3 - "$info" "$watch_app" <<'PY' || fail "watch app icons incomplete (native/ios-signing/WatchShell/Assets.xcassets/AppIcon.appiconset)"
import glob, json, os, re, sys
entries = json.load(open(sys.argv[1]))
icons = set()
for e in entries if isinstance(entries, list) else []:
    if isinstance(e, dict) and e.get("Name") == "AppIcon" and e.get("PixelWidth"):
        icons.add(int(e["PixelWidth"]))
# Loose PNGs count as well (older toolchains copy them next to the catalog).
for f in glob.glob(os.path.join(sys.argv[2], "*.png")):
    m = re.search(r"(\d+(?:\.\d+)?)x\1@(\d)x\.png$", f)
    if m:
        icons.add(round(float(m.group(1)) * int(m.group(2))))
print("AppIcon pixel sizes in the watch app:", sorted(icons) or "none")
required = {  # pixels: what App Store Connect names in 90394
    48: "Notification Center 38mm (24x24@2x)", 55: "Notification Center 42mm (27.5x27.5@2x)",
    80: "Home Screen 38mm (40x40@2x)", 88: "Home Screen 40mm (44x44@2x)",
    100: "Home Screen 44mm (50x50@2x)", 172: "Short Look 38mm (86x86@2x)",
    196: "Short Look 42mm (98x98@2x)", 216: "Short Look 44mm (108x108@2x)",
}
missing = [name for px, name in sorted(required.items()) if px not in icons]
if missing:
    print("::error::watch app lacks app icons: " + ", ".join(missing))
    sys.exit(1)
PY
  rm -f "$info"
}
for w in "$SHELL_APP"/Watch/*.app; do check_watch_icons "$w"; done

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
unzip -q "$IPA" -d "$WORK"
APP="$WORK/Payload/StudyLife.App.app"
rm -rf "$APP/PlugIns" "$APP/Extensions" "$APP/Watch"
cp -R "$SHELL_APP/PlugIns" "$APP/PlugIns"
cp -R "$SHELL_APP/Extensions" "$APP/Extensions"
cp -R "$SHELL_APP/Watch" "$APP/Watch"

# The launch screen follows the system appearance (UILaunchScreen in Info.plist, Resources/Launch.xcassets).
# The system resolves the named colour and image from Assets.car when it draws the launch snapshot, so the
# Info.plist must name them, Assets.car must hold both in a light and a dark appearance (two scales for the
# mark), and there must be no launch storyboard: ibtool bakes the light colour of a storyboard into
# LaunchScreen.storyboardc as a static fallback, which showed as a light frame in dark mode.
[ "$(plutil -extract UILaunchScreen.UIColorName raw -o - "$APP/Info.plist")" = LaunchBackground ] \
  || fail "the app's Info.plist UILaunchScreen does not name the colour LaunchBackground"
[ "$(plutil -extract UILaunchScreen.UIImageName raw -o - "$APP/Info.plist")" = LaunchLogo ] \
  || fail "the app's Info.plist UILaunchScreen does not name the image LaunchLogo"
if plutil -extract UILaunchStoryboardName raw -o - "$APP/Info.plist" >/dev/null 2>&1; then
  fail "the app's Info.plist still names a launch storyboard (UILaunchStoryboardName) next to UILaunchScreen"
fi
[ -z "$(find "$APP" -maxdepth 1 -name 'LaunchScreen.storyboard*')" ] \
  || fail "the app bundle carries a LaunchScreen storyboard - the launch screen is the UILaunchScreen dictionary"
[ -f "$APP/Assets.car" ] || fail "the app bundle has no Assets.car (the launch screen's colour and mark)"
xcrun assetutil --info "$APP/Assets.car" > "$WORK/assets.json" || fail "assetutil could not read the app's Assets.car"
python3 - "$WORK/assets.json" <<'PY' || fail "Assets.car lacks the launch screen's LaunchBackground or LaunchLogo in a light and a dark appearance"
import json, sys
entries = [e for e in json.load(open(sys.argv[1])) if isinstance(e, dict) and e.get("Name") in ("LaunchBackground", "LaunchLogo")]
for e in entries:
    print("Assets.car:", e.get("Name"), e.get("AssetType"), e.get("Appearance", "(any)"), "scale", e.get("Scale"))
for name in ("LaunchBackground", "LaunchLogo"):
    dark = [e for e in entries if e["Name"] == name and "dark" in str(e.get("Appearance", "")).lower()]
    light = [e for e in entries if e["Name"] == name and "dark" not in str(e.get("Appearance", "")).lower()]
    if not dark or not light:
        sys.exit(1)
    if name == "LaunchLogo" and (len({e.get("Scale") for e in dark}) < 2 or len({e.get("Scale") for e in light}) < 2):
        sys.exit(1)
PY
echo "Launch screen: UILaunchScreen names LaunchBackground and LaunchLogo, both (light and dark) are in Assets.car, no storyboard"

# With the app closed, iOS launches the App Intents extension for an App Shortcut and asks it for its
# shortcuts. So iOS must register it as an extension (CFBundlePackageType XPC!, missing in 1.14.0),
# the extension must own all four shortcuts and their intents, and the app must declare none of them.
# "Open focus timer" hands over to StudyLifeOpenFocusInAppIntent, which both must declare: the system
# runs it in the app (openAppWhenRun). Checked on the assembled bundle, where both metadata sets meet.
if [ -n "$(find "$APP" -maxdepth 2 -name AppShortcuts.strings)" ]; then
  fail "the app bundle carries AppShortcuts.strings - the phrases belong to the App Intents extension"
fi
python3 "$ROOT/scripts/apple/intents_bundle.py" check "$APP" --extension StudyLifeIntentsShell.appex \
  --shortcut StudyLifeOpenFocusShortcutIntent --shortcut StudyLifeStreakQueryIntent \
  --shortcut StudyLifeTodayQueryIntent --shortcut StudyLifeWeekQueryIntent \
  --hand-over StudyLifeOpenFocusInAppIntent \
  || fail "Siri could not run the App Shortcuts with the app closed (see the error above)"

# The privacy manifest and the localised purpose strings must have reached the app bundle
# (App Store Connect ITMS-91053, crash on a protected API without a purpose string). The sources
# are checked by scripts/privacy/check.py in CI; this checks the finished bundle. The extensions
# ship no manifest because their code uses no required reason API (scripts/privacy/policy.toml).
python3 "$ROOT/scripts/privacy/check.py" --bundle ios "$APP/Info.plist" "$APP" \
  || fail "the privacy manifest or the purpose strings are missing from the app bundle"

# --- 3. One version everywhere: App Store Connect rejects embedded bundles whose
# CFBundleVersion/CFBundleShortVersionString differ from the app's. ---
set_versions() {
  plutil -replace CFBundleShortVersionString -string "$APP_VERSION" "$1/Info.plist"
  plutil -replace CFBundleVersion -string "$BUILD_NUMBER" "$1/Info.plist"
}
bundles_inside_out() {
  # deepest first: watch extensions, watch app, phone extensions (PlugIns/ and ExtensionKit's Extensions/)
  find "$APP/Watch" -name "*.appex" -type d -prune
  find "$APP/Watch" -maxdepth 1 -name "*.app" -type d
  find "$APP/PlugIns" -maxdepth 1 -name "*.appex" -type d
  find "$APP/Extensions" -maxdepth 1 -name "*.appex" -type d
}
for b in $(bundles_inside_out) "$APP"; do set_versions "$b"; done
if [ "$SIGN_MODE" = app-store ]; then
  # Export compliance (owner decision 2026-12-01; the owner's assessment, not legal advice): only
  # standard algorithms from Apple's system libraries (TLS, hashing, AES-GCM via CryptoKit / the
  # platform crypto library) protecting the user's own data (notification content), nothing
  # proprietary -> false; saves the export-compliance question on every TestFlight build. Also in
  # Platforms/iOS/Info.plist; enforced here for the bundles.
  plutil -replace ITSAppUsesNonExemptEncryption -bool NO "$APP/Info.plist"
fi

declared_for() {
  case "$1" in
    "$APP_ID") echo "$ROOT/scripts/apple/entitlements/ios-app.plist" ;;
    "$APP_ID.widgets" | "$APP_ID.share" | "$APP_ID.push" | "$APP_ID.intents" | "$APP_ID.watchkitapp" | "$APP_ID.watchkitapp.widgets")
      echo "$ROOT/scripts/apple/entitlements/ios-extension.plist" ;;
    *) fail "no entitlements declared for bundle $1 (scripts/apple/entitlements)" ;;
  esac
}

# --- 4. Sign inside out ---
sign_bundle() {
  local bundle="$1" id ents="$WORK/ents-$RANDOM.plist" profile=""
  id="$(plutil -extract CFBundleIdentifier raw -o - "$bundle/Info.plist")"
  if [ "$SIGN_MODE" = app-store ]; then
    profile="$($SIGNING find-profile "$PROFILE_DIR" --bundle-id "$id" --team "$TEAM")" || exit 1
    $SIGNING check-profile "$profile" --bundle-id "$id" --team "$TEAM" --kind app-store --platform ios
    cp "$profile" "$bundle/embedded.mobileprovision"
    $SIGNING entitlements --declared "$(declared_for "$id")" --profile "$profile" --out "$ents"
  else
    $SIGNING entitlements --declared "$(declared_for "$id")" --out "$ents"
  fi
  # Nested dylibs/frameworks first (the .NET app may carry some; Xcode bundles usually none).
  if [ -d "$bundle/Frameworks" ]; then
    find "$bundle/Frameworks" -maxdepth 1 \( -name "*.dylib" -o -name "*.framework" \) | while read -r f; do
      # shellcheck disable=SC2086
      codesign -f -s "$IDENTITY" $KEYCHAIN_ARGS "$f"
    done
  fi
  # shellcheck disable=SC2086
  codesign -f -s "$IDENTITY" $KEYCHAIN_ARGS --entitlements "$ents" "$bundle"
  echo "Signed $id"
}
for b in $(bundles_inside_out); do sign_bundle "$b"; done


# What sits next to the executable (assemblies left out), for the log of a failing codesign.
echo "App bundle root: $(ls "$APP" | grep -v '\.dll$' | tr '\n' ' ')"
echo "App bundle Resources and Platforms: $(cd "$APP" && find Resources Platforms -maxdepth 3 2> /dev/null | tr '\n' ' ')"
sign_bundle "$APP"

codesign --verify --deep --strict --verbose=2 "$APP"
if [ "$SIGN_MODE" = app-store ]; then
  codesign -d --entitlements - --xml "$APP" > "$WORK/final-ents.plist" 2>/dev/null
  plutil -extract get-task-allow raw -o - "$WORK/final-ents.plist" | grep -qx false \
    || fail "the app is signed with get-task-allow - not an App Store signature"
fi

rm -f "$ROOT/$IPA_OUTPUT"
(cd "$WORK" && zip -qry "$ROOT/$IPA_OUTPUT" Payload)
echo "IPA: $IPA_OUTPUT ($(du -h "$ROOT/$IPA_OUTPUT" | cut -f1))"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    echo "### iOS ($SIGN_MODE)"
    echo ""
    echo "| | |"
    echo "| --- | --- |"
    echo "| CFBundleShortVersionString | \`$APP_VERSION\` |"
    echo "| CFBundleVersion | \`$BUILD_NUMBER\` |"
    echo "| Bundles | $(bundles_inside_out | wc -l | tr -d ' ') embedded + app |"
    echo "| IPA SHA-256 | \`$(shasum -a 256 "$ROOT/$IPA_OUTPUT" | cut -d' ' -f1)\` |"
  } >> "$GITHUB_STEP_SUMMARY"
fi
