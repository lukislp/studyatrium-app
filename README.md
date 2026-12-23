# StudyAtrium App (iOS / Android / Mac / Windows)

> Formerly StudyLife. The product is now called StudyAtrium; repository and bundle identifiers keep the old name for compatibility. Release assets are named `StudyAtrium-*` from the first release after the rename; older releases keep the `StudyLife-*` names.

[![CI/CD](https://github.com/lukislp/studyatrium-app/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/lukislp/studyatrium-app/actions/workflows/ci-cd.yml) [![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/lukislp/studyatrium-app/badge)](https://scorecard.dev/viewer/?uri=github.com/lukislp/studyatrium-app) [![CodeQL](https://github.com/lukislp/studyatrium-app/actions/workflows/github-code-scanning/codeql/badge.svg)](https://github.com/lukislp/studyatrium-app/security/code-scanning)
[![Release](https://img.shields.io/github/v/release/lukislp/studyatrium-app)](https://github.com/lukislp/studyatrium-app/releases)
[![License: AGPL-3.0](https://img.shields.io/github/license/lukislp/studyatrium-app)](LICENSE)
[![.NET MAUI](https://img.shields.io/badge/.NET_MAUI-10.0-512BD4)](https://dotnet.microsoft.com/apps/maui)

[<img src="docs/app-store-badges/download-on-the-app-store-en-us.svg" alt="Download on the App Store" height="40">](https://apps.apple.com/app/id6825451536)  
**StudyAtrium is on the [App Store](https://apps.apple.com/app/id6825451536)** - free for iPhone, iPad, Mac and Apple Watch (more apps by the same developer: [developer page](https://apps.apple.com/developer/id6825451538)). The app connects to your own StudyAtrium server; this repository is its source. Building it yourself or installing a TestFlight build is described below.

Native app shell for [StudyAtrium](https://github.com/lukislp/studyatrium) built on **.NET MAUI Blazor Hybrid**.
The entire frontend (Razor components, CSS, JS interop, all 27 languages) comes **directly
from the studylife repo via a project reference** — no copy, so the app UI is always
automatically identical to the web/PWA UI. The app talks to the same REST API as the
browser client.

https://github.com/user-attachments/assets/7c1e1ed2-c481-4aac-b32d-632c12f3846d

```
repos/
├── studylife/                  github.com/lukislp/studyatrium (Server, Client, Shared)
└── studyatrium-app/             this repo (github.com/lukislp/studyatrium-app)
    └── src/StudyLife.App/      MAUI Blazor Hybrid (references ../../studylife/src/StudyLife.Client)
```

**Important:** Both repos must be checked out side by side, in the same parent directory, and
the server repo must sit in a folder named `studylife`
(`git clone https://github.com/lukislp/studyatrium studylife`) — the project reference is
relative. The name of this repo's folder does not matter.

![StudyAtrium mobile dashboard, showing the same shared UI this app's Blazor Hybrid shell renders natively](docs/screenshot.png)

*Captured from the live demo in a phone-sized viewport — this app's native shell renders the
exact same `StudyLife.Client` UI shown here, project-referenced rather than copied (see above).*

## Which StudyAtrium the app bundles (the pin)

The app bundles the shared client of `lukislp/studyatrium` at build time, so a released app version
must always contain the same client. [`studylife.version`](studylife.version) names the
`lukislp/studyatrium` release (a tag such as `v3.33.2`) that every CI job, every release build and
the Apple TestFlight workflow check out into `./studylife`, through the local action
[`.github/actions/checkout-studylife`](.github/actions/checkout-studylife/action.yml). Rebuilding
an old app tag therefore reproduces its client, and a new StudyAtrium release only reaches the app
through a pull request that raises the pin.

That pull request is opened by Renovate ([`renovate.json`](renovate.json): a regex manager on
`studylife.version` with the `github-releases` datasource for `lukislp/studyatrium`). Its title is
`fix(deps): bump studylife to vX.Y.Z`; a `fix` is a patch bump in the release policy
(`.github/lktec-bot.yml`), so the next release the owner starts (see
[Releasing](#releasing-maintainers)) ships it as a new app patch version. To raise the pin by
hand, change the tag in `studylife.version` and use the same commit type.

A tag can be moved, so the action does not trust it alone: after the checkout it downloads the
release's `server.zip`, verifies its build provenance with `gh attestation verify` (signed by
studylife's own `ci-cd.yml` on `main`) and stops the job unless the commit named there is the
commit the tag points to. The file itself stays a bare tag, because Renovate and lktec-bot read and
raise it in that form. Jobs that use the action need `api.github.com`,
`release-assets.githubusercontent.com` and `tuf-repo-cdn.sigstore.dev` in their Harden Runner
list.

The MAUI workloads are pinned to one workload set (10.0.404, in [`.github/actions/install-maui-workload`](.github/actions/install-maui-workload/action.yml)) in every job, so a commit always builds against the same platform packs.
Its iOS and Mac Catalyst packs need Xcode 27.2, which the Apple jobs (runner label `xcode-27`) select in the local action [`.github/actions/select-xcode`](.github/actions/select-xcode/action.yml); raise both together.
[`.github/actions/setup-maui`](.github/actions/setup-maui/action.yml) installs the workload and reduces the app project to one target framework per job. The unit tests (`StudyLife.App.Core.Tests`) restore in locked mode from their
`packages.lock.json`. The app project has no lock file: its restore graph contains the pinned
studylife client, whose packages change with every pin bump (Renovate does not regenerate lock
files), and CI narrows its target frameworks per job.

The cross-repo test is deliberately the other way round: a pull request in `lukislp/studyatrium`
builds its own tree and does not depend on this repository. To build the app against a local
StudyAtrium checkout (for example one with unreleased changes), keep both repositories side by
side as described above and check out whatever you need in `../studylife`; the pin only governs
CI and releases, never a local build.

## What the app can do beyond the iOS PWA

| Feature | PWA (iOS) | Native App |
|---|---|---|
| Home screen quick actions ("Start Focus", "New Note", "Calendar") | ✗ (manifest shortcuts are ignored) | ✓ (long-press the icon, iOS + Android) |
| Timer/session notifications | only with the PWA installed + Web Push | ✓ native local notifications (even in the foreground) |
| App icon badge | limited | ✓ (iOS/Mac) |
| Screen stays on during focus timer (wake lock) | ✗ in WKWebView | ✓ native (`KeepScreenOn`) |
| Passkey login | ✓ (Safari) | ✓ via system browser sheet (see below) |
| Username + password sign-in (when the server allows it) | ✓ | ✓ directly in the app, no browser sheet (see below) |
| Lock screen / Dynamic Island focus timer (Live Activity) | ✗ | ✓ (iOS; local updates on any tier, remote push updates while the app is fully closed need paid signing - see below) |
| Focus timer in the notification shade (ongoing notification, Live Update on Android 16) | ✗ | ✓ (Android; counts the phase down, Pause/Resume and Reset, switches phases on its own - see [Android focus timer notification](#android-focus-timer-notification)) |
| Siri/Shortcuts "Open Focus" | ✗ | ✓ (iOS 18 and later, navigates straight to the focus page, also with the app closed; on iOS 16.2 and 17 Siri asks you to open the app) |
| Siri/Shortcuts streak, today, this week | ✗ | ✓ (iOS, answered from the widget snapshot, also with the app closed; see [Siri and Shortcuts](#siri-and-shortcuts)) |
| Home screen widgets: study progress (today's study time, streak, next session; small and medium) and course progress (ECTS, most-studied courses; medium and large) | ✗ | ✓ (iOS/Android; on Android the same four picker entries, resizable, the layout follows the size) |
| Share sheet → new note | ✗ | ✓ (share any text from another app directly into a StudyAtrium note) |
| Study readiness score + sleep consistency (Dashboard) | ✗ | ✓ (iOS, via Apple HealthKit - Heart Rate Variability + Sleep Analysis, read-only, on-device only) |
| Movement-break reminder (Focus Timer) | ✗ | ✓ (iOS, via Apple HealthKit step count, read-only) |
| Cardio fitness (VO2max) trend (Evaluation) | ✗ | ✓ (iOS, via Apple HealthKit, read-only - populated from Apple Watch outdoor walk/run workouts) |

## First launch

StudyAtrium is self-hosted, and the first screen says so: there is no central service, so the
app needs the address of your own server or of the one your school, university or organisation
runs (a link leads to the setup guide). The address (e.g. `https://studyatrium.example.com`, the
`https://` may be left out) is checked in plain words: nothing typed, not an address, no
answer from the server, or an answer that does not look like a StudyAtrium server (the app asks
`GET api/instance`, which every current server answers with an installation id and a version).
After a warning, a second tap on "Use anyway" saves the address regardless, for a server that
is down for a moment or is older than that endpoint. A server whose TLS certificate this device
does not trust (a private certificate authority, a self-signed certificate, a name that is not
on the certificate) gets its own message: install the certificate authority's profile on the
device or use the server's public address. There is no "use anyway" for it and the app never
relaxes certificate validation; every request would fail the same way. The address is stored in
the native app preferences. The rules live in `StudyLife.App.Core` (`ServerAddress`,
`ServerChecker`, `ConnectionFailure`, `ServerEntry`).

### Changing the server

**Setup, "Server"** shows the host the app is connected to with **Change server**; the
sign-in screen shows the same switch while signed out, so a mistyped address is no dead end.
That bar is rendered by the app shell itself (`AppRoot`), not by the shared sign-in page, because
it has to work without a working server; `SignInServerStatus` decides it in one place: signed out
with a saved address it is always there. The shell asks the saved server once (`api/instance`)
and names a problem next to the button: not reachable, certificate not trusted, not a StudyAtrium
server. When the server pinned its passkey domain (`Fido2:ServerDomain`, reported by
`api/instance`) and the saved address lies outside it (an internal name such as
`studylife.home.lan` for a server whose passkeys belong to its public domain), the bar says that
passkeys only work under that domain and offers **Use this address**, which runs the same
hand-over and switches to the public address.
The bar sits over the bottom of the sign-in page but takes its space, it does not cover the page:
it is a `HostBottomBar` (`Components/HostBottomBar.razor`), which measures what it covers with
`js/host-inset.js` (again when it wraps at a larger Dynamic Type size or the device turns) and
publishes it as `--host-inset-bottom` on `<html>`; the shared public pages end above that strip
(studylife `docs/ARCHITECTURE.md`, "Contract for a host"), so the privacy policy, imprint and
accessibility statement scroll to above the bar. Needs the StudyAtrium release with that contract
in `studylife.version`; with an older client the bar still works and covers the footer as before.
After a confirmation, one hand-over runs (`ServerHandOver`), in this order: unregister this
device's push token on the old server, sign out on the old server (both with a five second
limit, skipped silently when the server is unreachable; on iOS the sign-out also asks the old
server to delete its copy of the push relay ticket and content key, see "Push relay
registration"), drop the session and the offline caches, wipe the widget, Apple Watch and
Spotlight copies and the relay's content key, ticket and hand-over marker
(`NativeLocalCopies.WipeAsync`, the same function the account deletion uses), forget the address. A step that fails never stops
the next one. The app then restarts at the first-start screen. The account and its data on
the old server are untouched.

### Apple Health

The app never asks for Health access at start-up. Setup shows **Connect Apple Health**
(on iOS, where HealthKit exists); only that tap shows the system prompt, once. The state
comes from the system once the user has tapped Connect (`HealthAccessCoordinator`): connected, or declined, where Setup explains where to turn it on
in the Health app instead of asking again. Until the user has tapped Connect (an app-side opt-in, cleared on sign-out; `HealthGate`), no HealthKit query runs and no Mindful Minutes are written, and no health telemetry is recorded. Until access is granted, finished focus rounds are
not written to Health and the readiness tiles stay hidden.

The dialog and the rest of the app use the **language the system sets for the app** (see
"Language" below).

## Passkey login (how it works)

WebAuthn doesn't exist in native WebViews (WKWebView/Android WebView). The app therefore
opens the server's **actual** login page in a system browser sheet when logging
in/registering/linking a device (iOS: `ASWebAuthenticationSession`, Android: Custom
Tabs) — passkeys work fully there (Face ID, iCloud Keychain, Google Password Manager).
After completion, the page hands the sign-in back as a short-lived, single-use code in a
`studylife://auth?code=…&state=…` redirect (Windows: the loopback listener). The app opens the
page with a PKCE challenge and a random state (`AppSignInRequest` in `StudyLife.App.Core`), accepts
the redirect only when it carries that state, and redeems the code with its verifier at
`/api/auth/exchange`. A raw token in the redirect is never accepted, so another app firing
`studylife://auth` or a web page hitting the loopback port cannot sign the app into a different
account. Needs a server whose sign-in pages echo the state (lukislp/studyatrium PR #541 or later).

No associated-domains entitlement needed ⇒ **works with a free Apple account**.

Known limitation: "Add an additional passkey on THIS device" from Settings
(register/begin-additional) needs WebAuthn in the WebView and doesn't work in the app —
use the device-link flow (`/link`) instead, which works fully. Releasing/managing
passkeys in Settings works normally (plain HTTP).

## Username and password (how it works)

Servers from the password sign-in release on offer a username and password next to passkeys
(operator switch `PasswordSignIn__Enabled`, on by default; passkeys stay the recommended way).
The sign-in, registration and Settings screens are the shared `StudyLife.Client` pages, so the
app gets them without any code of its own:

- Password sign-in and registration run **inside the app's web view** - no WebAuthn is
  involved, so no system browser sheet opens. The server answers with the same session token a
  passkey sign-in returns, and the app keeps only that token (`SessionTokenStore`), exactly as
  after a passkey sign-in. The app never stores the password itself.
- The fields carry `autocomplete="username"` / `"current-password"` / `"new-password"`, so the
  system password managers can fill them: on iOS the Passwords key in the QuickType bar fills
  from iCloud Keychain, on Android the Autofill service (e.g. Google Password Manager) works in
  the web view. Offering to **save** a new password into iCloud Keychain from inside the app
  needs the associated-domains entitlement (`webcredentials:`) with an AASA file Apple's CDN can
  read - the same reason the in-app passkey dialog is off (see "Native in-app passkey dialog" under "iOS — the production path"), so on a
  self-hosted, internal-only server iOS fills existing entries but does not offer to save.
- On a server with password sign-in switched off the app shows the passkey screens exactly as
  before.

## Installing on Android

Every [release](https://github.com/lukislp/studyatrium-app/releases/latest) attaches
`StudyAtrium-android.apk`, signed with the project's release key. Its versionName is the
release version and its versionCode is derived from it (see
[Release signing](#android-release-signing-maintainers)), so each newer release installs as
an update over the previous one and keeps the app's data.

1. Download `StudyAtrium-android.apk` from the latest release.
2. Optionally verify it (next section).
3. Open it on the phone and allow installing from this source when Android asks.

To update, install the APK of a newer release the same way.

The app is excluded from Android backup and device-to-device transfer (`allowBackup="false"`
plus `Resources/xml/data_extraction_rules.xml`): its web view holds the session token, and a
restored copy on another phone would carry a live sign-in along. On a new phone, install the app
and sign in again; your data lives on the StudyAtrium server.

> **One-time step for builds up to v1.8.28.** Those releases were debug-signed with a key
> that changed on every build and all had versionCode 1, so Android refuses to update them
> ("App not installed"). Uninstall that build once, then install the current release.
> Uninstalling deletes the app's local data on the phone (server address, sign-in, local
> settings); everything stored on your StudyAtrium server stays. From then on every update
> installs in place.

### Verifying the download

Each asset has a keyless Sigstore signature bundle (`<asset>.sigstore.json`) and the release
carries a build provenance attestation (`provenance.intoto.jsonl`), both minted by this
repository's release workflow (`release.yml`) on `main`. Releases up to the one before that
workflow existed were signed by `ci-cd.yml`, and a notarized `StudyAtrium-macos.zip` added to such
a release later (see "Apple release signing" below) is signed by the TestFlight workflow and has
its own `StudyAtrium-macos.zip.intoto.jsonl`; the regular expression below accepts all three
workflows. The repository was called `lukislp/studylife-app` until 2026-12-09, and the
certificates name the repository as it was called at signing time: the regular expression
accepts both names, and for a release up to v1.23.1 `gh attestation verify` needs
`--repo lukislp/studylife-app`:

```bash
gh release download --repo lukislp/studyatrium-app --pattern 'StudyAtrium-android.apk*'
cosign verify-blob --bundle StudyAtrium-android.apk.sigstore.json \
  --certificate-identity-regexp '^https://github.com/lukislp/(studylife|studyatrium)-app/\.github/workflows/(release|ci-cd|apple-testflight)\.yml@refs/heads/main$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com StudyAtrium-android.apk
gh attestation verify StudyAtrium-android.apk --repo lukislp/studyatrium-app
sha256sum StudyAtrium-android.apk
```

The release run's job summary ("Android APK (release)") lists the APK's SHA-256 and the
SHA-256 fingerprint of the signing certificate. The certificate is the same for every
release; check it with either of:

```bash
apksigner verify --print-certs StudyAtrium-android.apk   # Android SDK build-tools
keytool -printcert -jarfile StudyAtrium-android.apk      # any JDK
```

A different fingerprint than the previous release means the APK was not signed with the
project's key - do not install it.

## Building

Prerequisite: .NET 10 SDK + MAUI workloads (`dotnet workload restore` in the project
folder).

### Android (directly on Windows)

```powershell
cd src/StudyLife.App
dotnet publish -f net10.0-android -c Release
# APK: bin/Release/net10.0-android/publish/app.studylife.mobile-Signed.apk
```

A local build is signed with your machine's Android debug key: fine for sideloading onto your
own device, but it cannot update a release install (and a release cannot update it), because
Android only accepts an update signed with the same certificate.

### Releasing (maintainers)

A push to `main` releases nothing: `ci-cd.yml` only tests. A release is made by one workflow,
started by hand, and only from a commit whose CI is green and whose TestFlight upload went
through:

1. Wait until CI is green on the head of `main`.
2. Actions -> **Release** -> "Run workflow" (branch `main`) -> "Run workflow".
3. Approve the two deployments of the environment `release` in the run ("Review deployments"
   -> select both -> "Approve and deploy"). They appear once the Android, Mac and Windows
   builds are done.

The run releases exactly the commit it was started on, even if `main` moves on meanwhile:

| Job | What it does |
| --- | --- |
| `gate` | fails unless every `test-*` job of `ci-cd.yml` succeeded for this commit; it does not re-run any test |
| `version` | dry run of the lktec-bot release module (`.github/lktec-bot.yml`): the version the Conventional Commits since the last release give this commit; nothing releasable ends the run cleanly, with no build and no upload |
| `guard` | fails when minor or patch is above 99 (build number formula, `scripts/build-android-apk.sh version-code`) |
| `build-android`, `build-macos`, `build-windows` | the release-signed APK, the ad-hoc signed Mac ZIP and the Windows ZIP, at that version |
| `apple` | `apple-testflight.yml` as a called workflow: iPhone + Mac build and TestFlight upload, after the owner's approval (see "Apple release signing") |
| `release` | only when all of the above succeeded: lktec-bot creates the tag and the GitHub release at exactly that commit |
| `release-assets` | attaches the builds, a Sigstore signature per asset and the build provenance to the release |
| `release-check` | fails loudly with version and commit when TestFlight has the build but no release was made |

If a build fails, nothing is uploaded and no tag exists: fix it and start **Release** again.

Only `feat`, `fix`, `perf`, `revert` and breaking commits make a release (`rules: []`, the defaults). A pull request that only raises the client pin (`studylife.version`) therefore uses `fix(deps): pin studylife vX.Y.Z`, not `chore(deps)`: the pin ships the client's fixes to users, and a `chore` commit alone ends the **Release** run with "Nothing to release".
If the run fails after the TestFlight upload (`release-check`), App Store Connect already has
that build number: use "Re-run failed jobs" on the same run instead of starting a new one. The
tag and the release exist only for versions that are in TestFlight.

The version must keep minor and patch below 100; to go beyond that, widen the formula in
`scripts/build-android-apk.sh` first (never lower a build number that already shipped).

### Android release signing (maintainers)

Pull requests build and sign a test APK with a throwaway key generated on the runner
(artifact `android-test-apk`), which exercises the release path without any secret. Releases
are built by the `build-android` job of `.github/workflows/release.yml` (see
[Releasing](#releasing-maintainers)) with `scripts/build-android-apk.sh` after the dry run of
the lktec-bot release module has determined the version:

- versionName = the release version, e.g. `1.8.29`
- versionCode = `major * 10000 + minor * 100 + patch` (1.8.29 -> 10829). Monotonic while minor
  and patch stay below 100; the script rejects anything else instead of producing a lower
  code. Android's limit (2100000000) leaves room up to major 209999. Builds up to v1.8.28 all
  had versionCode 1.

The job reads four repository secrets and fails - and with it the whole release - when one of
the first three is missing; a debug-signed APK is never published:

| Secret | Content |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | the keystore file, base64 encoded |
| `ANDROID_KEYSTORE_PASSWORD` | keystore password |
| `ANDROID_KEY_ALIAS` | alias of the key inside the keystore |
| `ANDROID_KEY_PASSWORD` | optional, key password; defaults to the keystore password |

Creating the key once (any JDK's `keytool`; PKCS12 keystores use the store password for the
key as well, so `ANDROID_KEY_PASSWORD` stays unset):

```bash
keytool -genkeypair -v -keystore studylife-release.jks -storetype PKCS12 \
  -alias studylife -keyalg RSA -keysize 4096 -validity 10000 \
  -dname "CN=StudyLife"
keytool -list -v -keystore studylife-release.jks -alias studylife | grep SHA256   # fingerprint

base64 -w0 studylife-release.jks | gh secret set ANDROID_KEYSTORE_BASE64 --repo lukislp/studyatrium-app
gh secret set ANDROID_KEYSTORE_PASSWORD --repo lukislp/studyatrium-app   # prompts for the value
gh secret set ANDROID_KEY_ALIAS --repo lukislp/studyatrium-app --body studylife
```

Keep the keystore file and its password backed up outside GitHub (a secret cannot be read
back). Losing the key means no release can ever update existing installs again - every user
would have to uninstall once more. `-validity 10000` (about 27 years) keeps the certificate
valid for the app's lifetime.

The job summary of each release run lists the signer certificate's SHA-256; it must match the
fingerprint printed above.

### iOS — the production path (own signing pipeline on the Mac)

> **Why not Sideloadly?** Its signer doesn't set the `CS_EXECSEG_MAIN_BINARY` flag on
> app extensions — AMFI then kills the Live Activity extension immediately ("has
> entitlements but is not a main binary", verified via the kernel log). The custom
> pipeline uses Apple's original `codesign` + `devicectl` and doesn't have this problem.

**One-time setup** (Mac with Xcode + .NET 10 SDK + `dotnet workload restore`):
1. Add the Apple ID in Xcode (Xcode → Settings → Accounts) — a free account works too.
2. Connect the iPhone once via USB to the Mac ("Trust"), enable Developer Mode on the
   iPhone.
3. `bash scripts/provision.sh` — creates a headless certificate + profiles (App and
   widget extension, via the xcodegen project in `native/ios-signing`) and registers the
   device.
4. Store the Mac login password for headless keychain access (stays local):
   `printf '%s' 'PASSWORD' > ~/.studylife-sign-pass && chmod 600 ~/.studylife-sign-pass`

**Building + installing** (from then on at any time, even entirely via SSH from the PC):
```bash
bash scripts/build-ios-ipa.sh      # .NET publish + swiftc bridge + Xcode widget extension
bash scripts/sign-and-install.sh   # Apple codesign (inside-out) + devicectl install (USB/Wi-Fi)
```
**7-day rule (free account):** simply run `sign-and-install.sh` again — or use the
launchd auto-renewal job (see `scripts/install-renewal-agent.sh`), so it happens by
itself over Wi-Fi and the signature never expires. Data/login is always preserved.

**Paid developer account:** normal signing/TestFlight/App Store. Two features detect the
paid entitlement themselves at runtime (`AppleSigningInfo`) — free-signed builds
automatically fall back, no switch to forget and no separate code paths to maintain:

- **Live Activity remote push** (lock screen countdown keeps updating through phase
  changes even while the app is fully terminated, via APNs) activates automatically once
  built with a paid, push-capable provisioning profile (`AppleSigningInfo.HasPushEntitlement`)
  or installed from TestFlight/the App Store (Apple strips `embedded.mobileprovision` there;
  those builds are always signed with `aps-environment`, `scripts/apple/entitlements/ios-app.plist`)
  and the server has an APNs key configured (`Apns__*`, see the main app repo's
  [`docs/ARCHITECTURE.md`](https://github.com/lukislp/studyatrium/blob/main/docs/ARCHITECTURE.md)). Live Activities themselves (the lock screen card while the
  app is open/backgrounded) work on **any** signing tier — only the remote-push keep-alive
  needs paid signing.
- **Native in-app passkey dialog** (Face ID directly in the app, without a browser sheet)
  is implemented (`AppleInAppPasskeys`, gated on `AppleSigningInfo.HasAssociatedDomains`)
  but **deliberately hardcoded off** (`NativeAppAuth.SupportsInAppPasskeys => false`)
  regardless of signing tier: since iOS 14, `swcd` only ever loads the
  `apple-app-site-association` file via Apple's own CDN, which in turn needs the domain
  to be crawlable from the public internet — this server is deliberately internal-only, so
  the CDN can never verify it and the native dialog fails deterministically
  (`ASAuthorizationError code=1004`). The system-browser flow (`AuthenticateAsync`) stays
  the only passkey path unless the server ever becomes publicly reachable, at which point
  flipping `SupportsInAppPasskeys` back to `AppleSigningInfo.HasAssociatedDomains` is the
  only change needed.

### Mac (Catalyst) / Windows

```bash
dotnet build -f net10.0-maccatalyst -c Release    # on the Mac
dotnet build -f net10.0-windows10.0.19041.0       # on Windows (dev/test target)
```

### Apple release signing (maintainers)

Every release goes through TestFlight: the **Release** workflow (see
[Releasing](#releasing-maintainers)) builds the iPhone app (with its Apple Watch app) and the
Mac app, uploads them to **TestFlight** (internal testers only, no Beta App Review) after the
owner approved the environment `release`, and only then creates the tag and the GitHub release
with the Android APK, the Windows ZIP and the Mac ZIP. A push to `main` releases nothing. The
separate workflow **Apple TestFlight** (`.github/workflows/apple-testflight.yml`) is the
building block the release calls, and can also be started by hand for an existing release
(upload the same tag again, or only produce the notarized ZIP, see below). The local Mac
pipeline above (direct device installs) is unchanged.

| Job | Workflow, trigger | What it does |
| --- | --- | --- |
| `test-ios` | `ci-cd.yml`, every PR and push | builds the full iOS bundle (`scripts/apple/release-ios.sh`) and signs it ad hoc |
| `test-maccatalyst` | `ci-cd.yml`, every PR and push | builds the Mac app, signs both variants ad hoc with their real entitlements, launch-checks them (`scripts/apple/release-maccatalyst.sh`) |
| `build-macos` | `release.yml`, release run | the same build with the release version, ad hoc signed (hardened runtime): `StudyAtrium-macos.zip` for the GitHub release |
| `apple` | `release.yml`, release run | calls `apple-testflight.yml` with the commit and version being released (the three jobs below, `resolve` accepts them without a tag) |
| `resolve` | `apple-testflight.yml` | called by the release: takes commit and version as given. Started by hand: checks the chosen tag (form `vX.Y.Z`, has a GitHub release, its commit is on `main`) and resolves it to that commit |
| `testflight-ios` | `apple-testflight.yml`, approval | App Store signature, upload of `StudyAtrium-ios.ipa` to TestFlight (skipped with `macos_zip_only`) |
| `testflight-macos` | `apple-testflight.yml`, approval | App Sandbox + Mac App Store profile + installer signature, upload of `StudyAtrium-macos.pkg` to TestFlight; with the Developer ID secrets also a notarized `StudyAtrium-macos.zip` |
| `publish-notarized-zip` | `apple-testflight.yml`, started by hand, after `testflight-macos` | only with a notarized ZIP: signs it (Sigstore), attests its provenance and replaces the release's ZIP (a release run attaches the notarized ZIP itself, instead of the ad-hoc one) |

**Shipping a TestFlight build.** Normally: start **Release** (see [Releasing](#releasing-maintainers))
and approve the two deployments of the environment `release` in the run ("Review deployments" ->
select both -> "Approve and deploy"). To upload an existing release again (for example after a
rejected build): Actions -> "Apple TestFlight" -> "Run workflow" (branch `main`) -> enter the release
tag, e.g. `v1.8.30`, or leave it empty for the latest release, and `rebuild` 1-99 (App Store Connect
does not take a build number twice) -> "Run workflow", then approve the deployments. The jobs check
out exactly the released commit (the sibling `lukislp/studyatrium` checkout is the release pinned
in that tag's `studylife.version`) and use no caches. After Apple's processing (usually minutes,
sometimes an hour) the builds show up in App Store Connect -> TestFlight.

**What App Store Connect checks that this repository answers.** An upload is rejected
(ITMS-91053) when a bundle uses a required reason API without declaring it in its privacy
manifest; the manifest, the purpose strings and the reasoning are in
[Privacy and permissions](#privacy-and-permissions), and `test-ios`/`test-maccatalyst` fail
when the finished bundle lacks either. The App Privacy questionnaire is answered in App Store
Connect by the owner; the expected answer and its caveats are in the same section. Export
compliance needs no answer (`ITSAppUsesNonExemptEncryption` is false in both Info.plists; the
reasoning is under "Versions" below).

The TestFlight jobs use the GitHub Environment **`release`** (required reviewer: the owner,
deployment branches: `main` only). Its secrets never reach pull requests or other jobs, and
nothing runs with them before the owner approves. A missing TestFlight secret fails that job;
nothing unsigned is uploaded.

**The Mac release ZIP.** Without the optional Developer ID secrets a release carries the ad-hoc
signed `StudyAtrium-macos.zip` (Gatekeeper asks once: right-click "Open", or `xattr -cr`). With
them, the TestFlight part of the release run also builds a Developer ID signed, notarized and
stapled ZIP and `release-assets` attaches that one instead (signed and attested like the other
assets by `release.yml`). For an older release, a manual run of "Apple TestFlight" does the
same afterwards: `publish-notarized-zip` uploads it over the ZIP of that release together with a new
`StudyAtrium-macos.zip.sigstore.json` (signer: `apple-testflight.yml` on `main`) and
`StudyAtrium-macos.zip.intoto.jsonl` (its build provenance). The release's
`provenance.intoto.jsonl` still lists the digest of the replaced ad-hoc ZIP; it stays valid for
the other assets, and `gh attestation verify StudyAtrium-macos.zip --repo lukislp/studyatrium-app`
finds the new attestation. Without the Developer ID secrets the run leaves the release
untouched (notice in the run).

*Only the notarized ZIP.* For a release that is already in TestFlight (or when only the Mac
download matters), start "Apple TestFlight" with **`macos_zip_only`** ticked: `testflight-ios`
is skipped, `testflight-macos` builds and signs the Mac app as usual but uploads nothing to
TestFlight (so no `rebuild` is needed), and `publish-notarized-zip` replaces the release's ZIP.
Approve the one `release` deployment. In this mode the Developer ID secrets are mandatory: the
job fails at "Apple signing secrets configured?" with the names of the missing secrets
instead of quietly falling back to the ad-hoc ZIP. The TestFlight secrets of `testflight-macos`
are still needed, because the same script also builds the `.pkg`.

*What the job checks before publishing.* `scripts/apple/release-maccatalyst.sh` signs the
app inside out with the Developer ID Application identity, hardened runtime and secure
timestamp (entitlements: `scripts/apple/entitlements/maccatalyst-developer-id.plist`),
submits it with `xcrun notarytool submit --wait` (authenticated with the App Store Connect API
key `ASC_API_KEY_*`; on rejection the notary log is printed), staples the ticket and then
runs `codesign --verify --deep --strict`, `xcrun stapler validate` and
`spctl -a -vvv -t exec` (must report `source=Notarized Developer ID`), launches the app once,
zips it with `ditto -c -k --sequesterRsrc --keepParent`, unpacks that ZIP again and repeats the
three checks on the unpacked app. Its SHA-256 is in the job summary of both jobs.

No Developer ID provisioning profile is needed: the Mac app uses no capability that requires
one (push, App Groups, HealthKit, Associated Domains and the widget/share/notification service/App Intents/watch extensions
exist on iOS only; the Mac build is a single bundle).

*Verifying the notarized ZIP on a Mac:*

```bash
gh release download v1.8.46 --repo lukislp/studyatrium-app --pattern 'StudyAtrium-macos.zip*'
cosign verify-blob --bundle StudyAtrium-macos.zip.sigstore.json \
  --certificate-identity-regexp '^https://github.com/lukislp/(studylife|studyatrium)-app/\.github/workflows/apple-testflight\.yml@refs/heads/main$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com StudyAtrium-macos.zip
gh attestation verify StudyAtrium-macos.zip --repo lukislp/studylife-app   # lukislp/studyatrium-app for releases after v1.23.1
shasum -a 256 StudyAtrium-macos.zip                  # matches the job summary
mkdir unpacked && ditto -x -k StudyAtrium-macos.zip unpacked
APP="$(find unpacked -maxdepth 1 -name '*.app' | head -1)"
codesign --verify --deep --strict --verbose=2 "$APP"
codesign -dvv "$APP" 2>&1 | grep -E '^(Authority|TeamIdentifier)='   # Developer ID Application: ..., team ID
xcrun stapler validate "$APP"                      # "The validate action worked!"
spctl -a -vvv -t exec "$APP"                       # "accepted", "source=Notarized Developer ID"
```

(Use the tag you want to check.) Opening the app by double-click must then work without any
Gatekeeper warning, also offline (stapled ticket).

*Rotating the Developer ID certificate.* Developer ID Application certificates are valid for
several years (the expiry date is shown in Certificates, Identifiers & Profiles); renew it
before it expires or right away if its key may have leaked. Create a new certificate signing
request (Keychain Access or `openssl req -new -newkey rsa:2048 -nodes`), create a new
**Developer ID Application** certificate from it in the portal (Account Holder role), export
certificate + private key as `.p12` (legacy encryption, see below), and replace
`APPLE_DEVELOPER_ID_P12_BASE64` (`base64 -i developer-id.p12 | tr -d '\n'`) and
`APPLE_DEVELOPER_ID_P12_PASSWORD` in the environment `release`. Then run the workflow with
`macos_zip_only` for the latest release to prove the new certificate. Already published ZIPs
stay valid after the old certificate expires (the signature has a secure timestamp and the
notarization ticket stays); only on a suspected key leak revoke the old certificate, which
makes Gatekeeper reject everything signed with it, then republish the ZIPs that are still
offered with a `macos_zip_only` run per release. Nothing else (profiles, API key) depends on
this certificate.

Versions: `CFBundleShortVersionString` is the release version, `CFBundleVersion` uses the
Android versionCode formula (`major * 10000 + minor * 100 + patch`, 1.8.30 -> 10830), set on
the app and on every embedded bundle (App Store Connect rejects mismatches). Every release
therefore has a new, higher build number. `ITSAppUsesNonExemptEncryption` is `false`, so builds
need no export-compliance answer. The reasoning (owner decision 2026-12-01): the app uses only
standard encryption algorithms provided by Apple's system libraries (TLS, hashing, and AES-GCM via
CryptoKit / the platform crypto library) to protect the user's own data (notification content); no
proprietary or non-standard encryption. Concretely: HTTPS through the system, SHA-256 digests, the
random content key of the push relay (`RandomNumberGenerator`, kept in the keychain), App Attest
(Apple's DeviceCheck), and the notification service extension's AES-256-GCM decryption with
CryptoKit. **This is the owner's assessment, not legal advice.** It is stated in the comments next to
the key in `Platforms/iOS/Info.plist` and `Platforms/MacCatalyst/Info.plist` and in
`scripts/apple/release-ios.sh` and `release-maccatalyst.sh`, which set the value for the uploaded
bundles; change all of them together.

**Bundle identifiers and capabilities** (Certificates, Identifiers & Profiles -> Identifiers;
the App Group is `group.app.studylife.mobile`):

| Bundle ID | Bundle | Capabilities |
| --- | --- | --- |
| `app.studylife.mobile` | iOS app, also the Mac Catalyst app (same ID, one App Store Connect record with iOS and macOS) | App Groups, Push Notifications, HealthKit, App Attest (signed into the iOS app only; the Mac needs none) |
| `app.studylife.mobile.widgets` | widgets / Live Activity extension | App Groups |
| `app.studylife.mobile.share` | share extension | App Groups |
| `app.studylife.mobile.push` | notification service extension (decrypts the content of alerts sent through the push relay), on iOS and, with its own Mac Catalyst App Store profile, in the Mac App Store app | App Groups |
| `app.studylife.mobile.intents` | App Intents extension (all Siri App Shortcuts, also with the app closed) | App Groups |
| `app.studylife.mobile.watchkitapp` | Apple Watch app | App Groups |
| `app.studylife.mobile.watchkitapp.widgets` | watch complications | App Groups |

Associated Domains is not needed: the in-app passkey dialog is switched off (see "Paid
developer account" above), so release builds do not carry that entitlement. The entitlements
each bundle is signed with are in `scripts/apple/entitlements/` and
`src/StudyLife.App/Platforms/MacCatalyst/Entitlements.plist`; `scripts/apple/signing.py`
adds the identity keys from the profile and fails with the missing capability's name if a
profile does not grant a declared entitlement.

App Attest: the iOS app is signed with `com.apple.developer.devicecheck.appattest-environment` =
`production` (`scripts/apple/entitlements/ios-app.plist`), so its App Store profile must come from
an App ID with the App Attest capability; a profile without it fails the `testflight-ios` job at
"does not grant: com.apple.developer.devicecheck.appattest-environment". The profile lists the
environments it allows and the signature names one: `signing.py` accepts the declared value when it
is the profile's value or one of its values, and signs the declared value. No extension declares the
key, and neither does the Mac app (the capability is on the shared App ID, but Apple offers no App
Attest to a Mac Catalyst app). Device builds from the Mac declare the same value in
`native/ios-signing/project.yml`; `scripts/sign-and-install.sh` writes `production` into the
entitlements it takes from the development profile, because the push relay accepts production
attestations only and a development-signed build would otherwise attest in Apple's sandbox.
`scripts/apple/test_signing.py` checks all of this. The push relay registration uses it (see
"Push relay adapters" and "Push relay registration" under "Architecture notes"), whenever the
user's server offers the relay (by default; owner decision 2026-12-01).

**Certificates and profiles:**

| Item | Used for | Valid |
| --- | --- | --- |
| Apple Distribution certificate | iOS app + bundles, Mac TestFlight app | 1 year |
| Mac Installer Distribution certificate (common name "3rd Party Mac Developer Installer") | the TestFlight `.pkg` | 1 year |
| Developer ID Application certificate (optional; required for `macos_zip_only`) | notarized `StudyAtrium-macos.zip` | several years (see the portal) |
| App Store profiles (iOS) for the seven bundle IDs above | iOS | 1 year, or until the certificate is revoked |
| Mac Catalyst App Store profile for `app.studylife.mobile` (with Push Notifications and the App Group for relay push) | Mac TestFlight | 1 year |
| Mac Catalyst App Store profile for `app.studylife.mobile.push` (App Group) | Mac TestFlight: the notification service extension | 1 year |
| App Store Connect API key, role **Developer** (team key) | TestFlight upload (`altool`) and notarization (`notarytool`) | until revoked |

Export each certificate with its private key as `.p12`. macOS only imports the legacy
encryption: from OpenSSL 3 use `openssl pkcs12 -export -legacy ...` (Keychain Access exports
are fine). `scripts/apple/keychain.sh` imports them into a temporary keychain together with
Apple's intermediate certificates (downloaded, SHA-256 pinned) and deletes the keychain and
every decoded file at the end of the job.

**Secrets of the `release` environment** (all base64 values are single-line base64 of the
file):

| Secret | Content | Needed by |
| --- | --- | --- |
| `APPLE_TEAM_ID` | 10-character team ID | both |
| `APPLE_DISTRIBUTION_P12_BASE64` / `APPLE_DISTRIBUTION_P12_PASSWORD` | Apple Distribution `.p12` and its password | both |
| `APPLE_MAC_INSTALLER_P12_BASE64` / `APPLE_MAC_INSTALLER_P12_PASSWORD` | Mac Installer Distribution `.p12` | `testflight-macos` |
| `APPLE_DEVELOPER_ID_P12_BASE64` / `APPLE_DEVELOPER_ID_P12_PASSWORD` | Developer ID Application `.p12` (optional, both or neither; required with `macos_zip_only`) | `testflight-macos` |
| `APPLE_PROFILE_IOS_BASE64` | profile for `app.studylife.mobile` (iOS App Store) | `testflight-ios` |
| `APPLE_PROFILE_IOS_WIDGETS_BASE64` | profile for `app.studylife.mobile.widgets` | `testflight-ios` |
| `APPLE_PROFILE_IOS_SHARE_BASE64` | profile for `app.studylife.mobile.share` | `testflight-ios` |
| `APPLE_PROFILE_IOS_PUSH_BASE64` | profile for `app.studylife.mobile.push` (notification service extension) | `testflight-ios` |
| `APPLE_PROFILE_IOS_INTENTS_BASE64` | profile for `app.studylife.mobile.intents` (App Intents extension) | `testflight-ios` |
| `APPLE_PROFILE_WATCH_BASE64` | profile for `app.studylife.mobile.watchkitapp` | `testflight-ios` |
| `APPLE_PROFILE_WATCH_WIDGETS_BASE64` | profile for `app.studylife.mobile.watchkitapp.widgets` | `testflight-ios` |
| `APPLE_PROFILE_MAC_BASE64` | Mac Catalyst App Store profile for `app.studylife.mobile` | `testflight-macos` |
| `APPLE_PROFILE_MAC_PUSH_BASE64` | Mac Catalyst App Store profile for `app.studylife.mobile.push`; the Mac release fails by name without it (push entitlements never ship without the extension) | `testflight-macos` |
| `ASC_API_KEY_P8_BASE64` | App Store Connect API key (`AuthKey_<id>.p8`) | both |
| `ASC_API_KEY_ID` / `ASC_API_ISSUER_ID` | key ID and issuer ID of that key | both |

The jobs check each profile before signing (team, bundle ID, platform, App Store type,
expiry; a warning 30 days before it expires), so a wrong or expired file fails with a
readable message instead of an App Store Connect rejection.

**Mac sandbox.** The TestFlight Mac build runs in the App Sandbox with network client access,
read access to files the user picks (`<InputFile>`: backup restore, ICS import) and printing.
Voice dictation is not wired up on Mac Catalyst, so no microphone entitlement. The Developer ID
build is not sandboxed (hardened runtime, `com.apple.security.cs.allow-jit` for the .NET
runtime). The two Mac builds store their settings in different places (sandbox container vs.
`~/Library`), so switching between them starts with a fresh server URL and sign-in.

**Network egress.** The TestFlight jobs run Harden-Runner in block mode with Apple's upload,
notary, timestamp and certificate hosts allowed. If Apple moves an upload host and a release
job fails on a blocked domain ("Post Harden Runner" lists it), set the repository variable
`APPLE_RELEASE_EGRESS_POLICY` to `audit`, re-run the failed job, add the host to the list in
`apple-testflight.yml` and delete the variable again. A blocked upload host does not fail fast:
`altool` keeps retrying without output, so `upload-testflight.sh` stops it after 30 minutes
(`UPLOAD_TIMEOUT_SECONDS`) with an error pointing here (run it with `ALTOOL_VERBOSE=1` for
altool's own log).

**Re-runs.** TestFlight accepts each build number only once. If one TestFlight job succeeded and
the other failed, use "Re-run failed jobs". To upload a tag that already reached TestFlight
again (e.g. after renewing a profile), start the workflow with the input `rebuild` set to `1`
(then `2`, ...): the build number becomes `10830.1`, a new, higher build of the same version
(`CFBundleVersion` allows up to three dot-separated integers). Without it the second upload
fails at the end of the job with App Store Connect's duplicate-build error, and the job log
points to `rebuild`.

**Renewals.** Apple Distribution and Mac Installer certificates expire after a year; create new
ones, regenerate all seven profiles (a profile is bound to its certificate), and replace the
`.p12`, password and profile secrets. Profiles alone also expire yearly - regenerate and
replace them. The Developer ID certificate lives longer and needs no profile (see "Rotating
the Developer ID certificate" above). The API key stays valid until it is revoked.

## App Store screenshots

The workflow `.github/workflows/store-screenshots.yml` takes the App Store screenshots of the
iOS app, its Apple Watch app and the Mac app on GitHub macOS runners, one job per language and
platform group. It runs on demand only and needs no secret:

```bash
gh workflow run store-screenshots.yml --ref main                  # German and English, dark (default)
gh workflow run store-screenshots.yml --ref main -f languages=en -f appearance=light
gh workflow run store-screenshots.yml --ref main -f targets=mac    # only the Mac app (all, ios or mac)
gh run download <run id> --pattern 'store-screenshots-*'          # or the run page, "Artifacts"
```

The images are run artifacts (kept 14 days) and are never committed. `<lang>` is `de` or `en`:

| Artifact | Simulator | Size (App Store Connect display size) |
| --- | --- | --- |
| `store-screenshots-<lang>-iphone-6.9` | iPhone 17 Pro Max (16 Pro Max if the Xcode has no 17) | 1320 x 2868, iPhone 6.9" |
| `store-screenshots-<lang>-ipad-13` | iPad Pro 13-inch (M5, else M4) | 2064 x 2752, iPad 13" |
| `store-screenshots-<lang>-watch-46mm` | Apple Watch Series 11 (46mm, else Series 10) | 416 x 496, Apple Watch |
| `store-screenshots-<lang>-mac` | the Mac app itself (Mac Catalyst), no simulator | 2880 x 1800, Mac, 16:10 |

The phone and tablet artifacts hold one PNG per screen: `01-dashboard`, `02-calendar` (the day
view on the iPhone and the week view on the iPad, as the app chooses by width), `03-focus` (focus
timer), `04-notes` (on the iPad with the demo note "Merkzettel Eigenwerte" / "Eigenvalues cheat
sheet" open next to the list; the iPhone shows the list, because it stacks the note below it) and
`05-statistics`. The Watch artifact holds `01-today`, the Watch app's main screen. Every image
is in the job's language (UI, system locale including the iPad status bar date, and the demo
data), has a clean status bar (09:41, full battery, full signal; not on the Watch, see below) and
shows the app at that same 09:41: the calendar's now line, the countdowns, "done"/"upcoming" and the iPad sidebar clock all
read the pinned time. The "DEMO" marker the demo server makes the client show in the sidebar is
hidden. `store-screenshots-<lang>-logs` has the app's console output per screen, the snapshot
handed to the Watch and the server log. A screen that did not report ready within two minutes is
started once more (the very first start can end on the sign-in page, see `capture.sh`); if it
still does not settle, it is captured anyway with a warning in the run summary. A size that does
not match the display size is a warning too.

How it works:

- **Only demo data.** The job builds the server of the pinned release (`studylife.version`, the
  same tag the app bundles, verified against the release's signed provenance) and starts it on
  the runner in demo mode (`DEMO_MODE` plus its confirmation, see `DemoModeGuard` in the studylife
  repository) with a new SQLite database. `Demo__Language` picks German or English demo data and
  `Demo__Clock=09:41` seeds the dataset for 09:41 of the run's day (studylife docs/ARCHITECTURE.md,
  "Demo dataset options"), so today has a session done in the morning and one planned for the
  afternoon whenever the run happens. The demo login signs the app in as the demo student. No
  account, password or real data is involved. The release's `server.zip` is not used because it
  is built for linux-x64 (its SQLite library does not load on macOS, and containers do not run on
  the macOS runner). `scripts/store-screenshots/demo-server.sh` does this part.
- **Normal transport security.** The server speaks https with a certificate from a throwaway CA
  made in the job (valid seven days); `scripts/store-screenshots/capture.sh` trusts that CA
  inside each simulator (`simctl keychain add-root-cert`). The app's App Transport Security
  settings are not touched, in this build or any other.
- **Screenshot mode, screenshot builds only.** The app is built for the simulator (and, for the
  Mac, as the Mac Catalyst app) with `-p:StoreScreenshots=true`, which compiles in the screenshot
  mode (`Services/StoreScreenshotSession.cs`); no other build contains it, and even this build
  only acts on it in the iOS Simulator or, on the Mac, when it is started with
  `--store-screenshots`. The capture script launches the app once per screen with
  `--store-screenshots <server> --route <route> --clock 09:41` and the job's `-AppleLanguages` /
  `-AppleLocale`. The app takes the server from the arguments, registers a `TimeProvider` pinned
  to the `--clock` time on today's date (`PinnedTimeProvider`; the shared client reads every "now"
  from it), lets the demo login sign it in, opens the route, hides the sidebar's "DEMO" marker (an
  inline style on that one element; the server's demo mode is unchanged), writes the widget/Watch
  snapshot of that moment and then a status file into its data container once the page is ready;
  the script waits for that file and captures the screen with `simctl io screenshot`. The
  decisions (which arguments are accepted: https to any host or plain http to this machine only,
  plain in-app routes with at most a simple `name=value` query such as `/notes?note=3`, a 24-hour
  `HH:mm` clock only; when the page counts as ready: signed in, on the route's path and no loading
  placeholder for three looks half a second apart; the pinned clock) are `StoreScreenshotLaunch`,
  `StoreScreenshotReadiness` and `PinnedTimeProvider` in `StudyLife.App.Core`, with unit tests. The
  notes route carries the id of the demo note, which the script asks the demo server for (the ids
  change with every reseed).
- **iPad without the window handle.** iPadOS 26 starts new simulators in "Windowed Apps"
  multitasking, which draws a resize handle (a small grey arc) into the bottom right corner of the
  app. The script switches the iPad simulators to "Full Screen Apps" (two SpringBoard defaults)
  before their restart.
- **Apple Watch.** `scripts/store-screenshots/build-watch.sh` builds the Watch app target of the
  XcodeGen project (`native/ios-signing/project.yml`) for the watchOS Simulator, signed ad hoc (no
  team, no profile). The Watch app has no server connection of its own; on a device it shows the
  snapshot the phone sends it. The phone app writes that snapshot during the dashboard screenshot
  (`HomeWidgetSnapshot.BuildAsync`, the same bytes `WatchBridge` sends to a paired Watch), and the
  script copies it into the Watch simulator's App Group container before launching the Watch app.
  watchOS simulators refuse status bar overrides (`simctl status_bar`: "not supported"), so the
  script holds the runner's own clock (`sudo date`, UTC, reset every second) at 09:41 on the
  snapshot's own day (its `day` field, so a run that passes midnight UTC before the Watch shot does
  not make the Watch zero "today")
  from before the Watch simulator restarts until after its screenshot (the simulator only picks the host time
  up when it boots), so the Watch shows 09:41 in its status bar and works out its "next session" for that
  time like the phone does; afterwards the real time is put back. `--store-screenshots`
  (simulator builds only) skips the notification permission request, which would cover the
  screen and cannot be answered beforehand, and ends the screen after the week row so that no
  line (current/next session, recent sessions, statistics) is cut by the screen edge.
- **Calendar.** The day view opens scrolled towards the current time, which cuts the first session
  (07:30) off at the top on the phone. The screenshot mode scrolls the grid back to 06:30
  (`storeScreenshotRevealMorning` in `native-bridge.js`) on every look of the calendar route; a view that
  already starts earlier (the iPad week view) is left alone.
- **Focus.** Without a running timer or a session in progress the shared client's focus page picks
  a timer mode at random. For the focus route the screenshot mode taps "Classic 25/5" /
  "Klassisch 25/5" in the page's own mode switcher once it is shown (`StoreScreenshotPlan.TimerModeStyle`,
  `storeScreenshotSelectTimerMode` in `native-bridge.js`; the timer is not started and nothing is
  sent to the server), so every device and language shows 25:00 of the same mode with its
  localized name.
- **Mac.** The second job per language (`screenshots-mac`, after the iOS job: same runner, same
  demo server port) builds the Mac Catalyst app like the release does (`build-mac.sh`: universal
  `dotnet publish` with `-p:StoreScreenshots=true`, then signed ad hoc with the real entitlements,
  App Sandbox included) and `scripts/store-screenshots/capture-mac.sh` starts it once per screen
  (`open -n -a`, with the same `-AppleLanguages`/`-AppleLocale` and `--store-screenshots`,
  `--route`, `--clock` arguments as on iOS) and waits for the same status file, which the app writes
  into its sandbox container. The window is put into the job's appearance by the `--appearance dark|light` argument
  (`UIWindow.OverrideUserInterfaceStyle`, so the title bar and the web content follow it whatever the
  runner's own setting is). The demo server's throwaway CA is trusted in the runner's keychain for
  the run and removed again afterwards. The screenshots are 16:10, 2880 x 1800 px: the whole
  window, title bar included, is 1440 x 900 Mac points, captured by window id without shadow
  (`screencapture -o -l`; `mac-window.swift` finds the id). The app is drawn at 77 % on a Mac and
  the title bar is not part of the content size the app can set (`--window`, applied through the
  scene's size restrictions in `MacStoreScreenshotWindow`), so the first launch measures both and
  the launches after it ask for the corrected size. A display without 2x backing would give
  1440 x 900 px (also accepted), which is reported as a warning and not scaled up. The window's
  rounded corners are filled with the background by the alpha removal. `lib.sh` holds what both
  capture scripts share (language, screen list, status wait, alpha removal).
- **No alpha channel.** App Store Connect rejects screenshots with alpha, and `simctl` writes RGBA
  PNGs. At the end `scripts/store-screenshots/flatten-png.swift` redraws every image onto an opaque
  background and writes it back as RGB; the script then checks each one with `sips -g hasAlpha`
  and fails the job if any alpha is left.

Limits: the iOS simulator build is the plain .NET app, without the native shell
(`scripts/apple/release-ios.sh`). The home screen widgets, the Live Activity on the lock screen
and in the Dynamic Island, the lock screen itself and the share extension are not in it and have
to be captured by hand on a device. More screens are a change to `SCREENS`, another language to
the `case` in `scripts/store-screenshots/capture.sh` and the workflow's `languages` input.

## Architecture notes

- `src/StudyLife.App.Core` — plain net10.0 library with the decisions that need no device
  (server address rules, `GET api/instance` check, TLS trust failures, the sign-in bar, the
  hand-over order, when Health access is asked for); unit-tested in `tests/StudyLife.App.Core.Tests` (CI job `test-unit`,
  `dotnet test tests/StudyLife.App.Core.Tests`). The MAUI app implements its small interfaces
  (`AppHandOverSteps`, `NativeHealthData`).
- `src/StudyLife.App.Core/Relay` — the device-independent part of registering this device with
  the push relay ([`lukislp/push-relay`](https://github.com/lukislp/push-relay), contract
  `relay.v1`): strict base64url and JSON reading, the registration document as exact bytes, the
  hash the device attests, the register wrapper, reading the relay's answers, opening encrypted
  alert content, and the use case `DeviceRegistration` (first registration, renewal at app start
  and at the ticket's half-life, a new attestation once a ticket can no longer be renewed, a new
  registration in the same run after a refused assertion) over ports for attestation, the secure
  store and the transport, and `DeviceDeparture`, which deletes the content key and the ticket when
  the device leaves a server (it makes no network call). A `200` is read per endpoint, as the
  contract's table says. The relay's host is a constructor
  input of `RelayEndpoint`, compiled into the app; a server only names its `server_id`.
  `RelayEnrollment` (register and hand over, behind the server's signal) and `RelayLeaving` (leave a
  server) put it to use on iOS; see "Push relay registration" below. The tests run against a pinned copy of the contract's vectors
  (`tests/StudyLife.App.Core.Tests/Relay/Vectors`, Apache-2.0; `SOURCE.json` names the commit
  and the SHA-256 of every file, and a test fails when a file differs).
- Signed-out server check (`AppRoot`, `Services/AppConnectivitySignal.cs`, `SignInServerProbe`, `SignInServerStatus` and `ServerRecheckPolicy` in `StudyLife.App.Core`): the device's own reachability comes first. When MAUI reports `NetworkAccess.None` (Wi-Fi, LAN and mobile data all off), the bar says so at once and the server is not asked (the question cannot succeed); retries pause until the network returns, then the check runs at once. With any network (also `ConstrainedInternet`: a captive portal, a LAN that may not reach the server) the server check is the source of truth. The bar keeps re-checking an unreachable server (backoff 2 s, 5 s, 10 s, 30 s, then every 60 s, via the shared `Reasker`) and checks again at once when MAUI reports a connectivity change (`Connectivity.ConnectivityChanged`; `ConnectivityWatch` maps it and drops repeated reports of the same state) or the app resumes. The check never takes its answer from a cache: `api/instance` is sent with `Cache-Control: private, max-age=60`, and on Apple platforms NSUrlSession's shared URL cache used to answer it with Wi-Fi off (so the bar never said "cannot be reached"); the request now says `no-cache, no-store` and the Apple handler runs with `DisableCaching` (`Services/ServerCheckHandler.cs`). A check that fails unexpectedly counts as unreachable, so the bar never stays silently without a notice. A wrong certificate or a server that is not StudyAtrium is not polled, only re-checked on those events. One check at a time, stops once signed in and on dispose, paused while the app is in the background (`IConnectivitySignal.CanAsk` from `App.InForeground`, for the bar and the shared form alike), continuing on resume. When the server turns reachable the shell raises the same `IConnectivitySignal`, so the shared sign-in page (password form) re-asks too. Needs the StudyAtrium release that introduced `IConnectivitySignal` and `Reasker` in `studylife.version`.
- `Components/AppRoot.razor` — root: first-launch dialog → boot sequence (session token,
  UI language from the system setting for the app via `UiLanguageStartup`, before the dialog texts load) like in
  `StudyLife.Client/Program.cs` → renders
  `StudyLife.Client.App`. Also consumes quick-action routes (`DeepLinkService`).
- Scene life cycle and entry points (iOS, Mac Catalyst). Apps built with the iOS/macOS 27 SDK must
  use UIKit's scene life cycle or they are terminated at launch (the .NET SDK refuses such a build,
  MT7199; Apple
  [TN3187](https://developer.apple.com/documentation/technotes/tn3187-migrating-to-the-uikit-scene-based-life-cycle)).
  Both `Info.plist` files declare `UIApplicationSceneManifest` with MAUI's configuration and the
  app's `SceneDelegate` (`Platforms/<platform>/SceneDelegate.cs`, a `MauiUISceneDelegate`), one window.
  UIKit then delivers opened URLs (`.ics` files, `studylife://shortcut/…` widget links), Spotlight
  hits and quick actions to the scene, not to the app delegate: on a cold start in the connection
  options, while running through the scene callbacks. The iOS `SceneDelegate` hands both paths to
  `Platforms/iOS/AppEntryHandler.cs`, which only unpacks UIKit's types; what happens is decided by
  `AppEntryRouter` in `StudyLife.App.Core` (unit-tested), and anything that is not the app's
  (`studylife://auth`, the sign-in return) goes on to MAUI. The app delegate keeps app-wide work:
  `FinishedLaunching` (background task, notification delegate, the Siri hand-over), APNs
  registration. The share inbox is drained on the scene's foreground event (`MauiProgram`). The Mac
  app has none of these entry points, so its `SceneDelegate` adds nothing.
  Where a tap leads: the Today widget (small and lock screen families) and both Live Activities
  (card and Dynamic Island, outside their buttons) open the focus page (`studylife://shortcut/focus`),
  the course progress widget opens the course list (`studylife://shortcut/courses` → `/setup`); the
  medium Today card keeps the plain app launch plus its focus button. A Spotlight note opens that note
  (`/notes?note=<id>`, only a plain positive number passes), a Spotlight course the course list. The
  links live in one place, `WidgetLink` in `StudyTodayWidget.swift`. A tap on a remote notification
  (the notification itself, not dismiss or an action) opens the page its `dest` names (`focus`, `calendar`,
  `courses`, `stats`; see "Notification service extension"): the app delegate reads `dest` from the
  notification's user info and `AppEntryRouter.FromNotificationTap` decides, with the same allowlist as the
  other entry points. A notification without a known `dest` (older servers, local notifications such as the
  focus timer) only opens the app.
- `wwwroot/index.html` — the app's host page. It carries its own Content-Security-Policy
  meta tag (the server's CSP header never reaches the bundled page; each directive is
  explained in the comment above it) and loads no inline script, so injected markup cannot
  run script. `scripts/check-native-parity.sh` fails CI if the CSP goes missing, if
  script-src gets loosened, or if an inline script or handler comes back.
- `wwwroot/js/native-interop.js` — 1:1 copy of the client `js/interop.js` functions;
  `wwwroot/js/native-bridge.js` redirects Wake Lock/Notifications/Badge/Print/Vibration to
  `Services/NativeBridge.cs` (JSInvokable). Function names/signatures unchanged ⇒ client
  services notice no difference.
- Web Push stays PWA-only (`subscribePush` returns `null` in the app); the app uses local
  notifications instead. `window.print()` is a no-op in the WebView (as it has always
  been in installed PWAs).
- Additive changes in the studylife repo: `INativeAppAuth` (+ no-op registration in
  `Program.cs`) and `?app=1` branches in `Login/Register/Link.razor`. Nothing changes in
  the browser client.
- `Services/TimerLiveActivity.cs` — facade over the Swift bridge (`native/ios-liveactivity`);
  `TimerLiveActivityCoordinator` additionally registers the ActivityKit push token with the
  server (`PUT /api/timerstate/liveactivity-token`, removed again with `DELETE` when the activity ends and before sign-out) so the worker can push phase transitions
  via APNs while the app is terminated (paid signing only, see above). The server keeps one timer
  and one token per device (sign-in session) and pushes each device only its own timer; every
  sign-out ends the card (see "What stays on the device after sign-out").
- `Services/HomeWidgetSnapshot.cs` — writes a JSON snapshot to the shared App Group
  container for the home screen widget (`native/ios-liveactivity/Widget/StudyTodayWidget.swift`);
  the widget itself makes no network calls, it only ever shows the state as of the last
  app contact.
- `Services/SharedNoteIntake.cs` — drains text handed in via the OS share sheet (Android
  `ACTION_SEND` intent, iOS share extension via an App Group inbox file) into a new note.
  Any Android app can send `ACTION_SEND` to the app directly, so on Android nothing is queued
  before the user confirmed it (`Platforms/Android/SharedTextConfirmation.cs`: a dialog with the
  beginning of the text under the app's name and the system's own OK/Cancel). Both paths are
  bounded (`IntakeLimits` in `StudyLife.App.Core`, mirrored in the share extension): one shared
  text is cut after 20,000 characters, at most 20 wait for the app, and an opened `.ics` file
  larger than the calendar page's own 5 MB upload limit is ignored.
  On iOS the share extension (`native/ios-share`) asks the same question itself: an alert with the
  beginning of the text ("Save as note?", Save / Cancel, English keys with all 27 languages in its
  own `Localizable.xcstrings`); only Save writes the inbox file.
- `Services/HealthBridge.cs` — facade over the Swift Apple HealthKit bridge
  (`native/ios-liveactivity/HealthBridge.swift`); backs the studylife repo's
  `INativeHealthData` (HRV, sleep onset, step count, cardio fitness/VO2max) - read-only, one
  combined authorization prompt shown when the user taps "Connect Apple Health" in Setup (never
  at startup), data never leaves the device.
- `Services/NativeFileDownloadService.cs` — backs the studylife repo's `IFileDownloadService`,
  which every download of the client uses (backup and JSON export, the export before deleting an
  account, recovery codes). The WebView cannot run the browser's blob download (iOS cancels the
  `blob:` navigation silently), so the file goes to the cache (`StudyLife.App.Core/ExportFiles.cs`,
  previous export removed first) and the system share sheet opens (iOS/Mac Catalyst: presented from
  the WebView's window, anchored to its middle; Android: MAUI Share). Windows shows the "Save as"
  dialog. A sheet that cannot be shown throws, so the client shows its error text.
- `Services/NativeTelemetry.cs` + `Services/TelemetryBridge.cs` — back the studylife repo's
  `INativeTelemetry`/`IClientPlatform` (see "Telemetry (native)" below).

### Live Activity buttons

The focus timer's lock screen card and its expanded Dynamic Island (not the compact and minimal
views) carry two buttons, iOS 17+: pause/resume (`StudyLifeTimerToggleIntent`) and Reset
(`StudyLifeTimerResetIntent`, both in `native/ios-liveactivity/TimerControlIntent.swift`). There is no
separate "end": Reset is the end. Both are `LiveActivityIntent`s, so `perform()` runs in the app process
(iOS launches the app in the background if needed) and goes through the intent hub and a registered C
callback into the .NET `TimerLiveActivityCoordinator`. Reset calls the same `TimerService.Reset()` as the
Reset button on the focus page, which acts on this device's timer only (the server keeps timers per
device session); its idle tick ends the card and deletes the push token.

If the app was swiped away, iOS starts it in the background only for the button press and the press is
buffered until .NET has registered the handler, exactly like the pause button. The timer lives in the
app process, so no timer is loaded then: Reset ends the card and deletes the server-side push token
directly, and no push brings the card back. Pause/resume does nothing in that state.

### Android focus timer notification

The Android counterpart of the Live Activity. The port is `ITimerLiveCard` in `src/StudyLife.App.Core/TimerCard.cs`;
`TimerLiveActivityCoordinator` (`Services/TimerLiveActivity.cs`) maps the timer's ticks onto it through
`LiveActivityPlan` and knows no platform. `TimerLiveCards.ForThisDevice` picks the adapter: `LiveActivityTimerCard`
(the Swift bridge, a no-op where there is none) or `Platforms/Android/NotificationTimerCard.cs`.

- **What it shows:** the timer's name, the phase (Focus, Break, Paused), "Round x of y" and the phase end as a time
  of day; the system chronometer counts the phase down (it keeps counting while Android freezes the app). While
  paused it shows the frozen remainder. TalkBack hears name, phase, round and the minutes left in words (the
  ticker). The words are the Live Activity's (`scripts/apple/test_android_languages.py`).
- **Buttons:** Pause/Resume and Reset, as on the Live Activity. They are broadcasts to `TimerCardReceiver` in the app
  process, which raises the port's events; the coordinator calls `TimerService.Pause/Start/Reset` like the focus
  page. If the app was swiped away there is no timer in the process: Reset ends the card, and Pause/Resume redraws
  it without that button (on iOS the button does nothing in that state).
- **Phase ends without the app:** an alarm at each phase end (`TimerPhaseAlarm.cs`) wakes the receiver, which works the
  next phase out of the stored state (`TimerCardSchedule`, the same steps as the timer: focus, break, next round,
  finished) and draws it, or ends the card when the timer has finished. The alarm is exact when the app may set
  exact alarms (Android 12 and 13 by default, from 14 when the user allows "Alarms and reminders"); otherwise
  Android may deliver it minutes late, and the notification times out at the phase end, so it never counts below
  zero: it is then gone until the alarm draws the next phase or the app is opened.
- **Android 16:** the notification asks to be promoted to a Live Update (`POST_PROMOTED_NOTIFICATIONS`): status bar
  chip with the countdown, the rounds as a segmented progress bar (`Notification.ProgressStyle`, filled up to the
  last update). Older versions show the same as a normal ongoing notification.
- **Silent and allowed:** its own low-importance channel (no sound, no vibration, alerted once). It appears only while
  notifications are allowed (the `POST_NOTIFICATIONS` permission the app asks for its reminders) and the channel is on.
- **Ends** when the timer is reset, finishes or the mode changes, and on sign-out (`NativeLocalCopies`).
- **The home screen widget** uses the same schedule: the snapshot carries the round and the phase lengths, an alarm
  at the phase end redraws it, and without exact alarms it shows the phase end as a time of day instead of a
  chronometer.
- **Not covered:** a pause or reset on another device (watch, phone, browser) does not reach this notification until
  this app runs again; there is no remote push on Android (no FCM).

### Android widgets and the upcoming session card

Android offers the widgets iOS has, from the same snapshot (`HomeWidgetSnapshot`, no server call of its own):

| iOS | Android |
| --- | --- |
| `StudyTodayWidget`, systemSmall and systemMedium (`StudyLifeToday`) | `StudyTodayWidgetProvider`: 2x2 cells (`widget_study_today`) and 4x2 cells (`widget_study_today_medium`, with the "Start focus" button, week, streak and the running or next session) |
| `CourseProgressWidget`, systemMedium and systemLarge (`StudyLifeCourses`) | `CourseProgressWidgetProvider` (`widget_course_progress`): ECTS bar and two courses (4x2) or four (4x4) |
| Live Activity "next session" (`UpcomingSessionActivity`) | `NotificationUpcomingSessionCard`: an ongoing silent notification with the countdown |

- **Sizes:** from Android 12 the provider hands the launcher both layouts as a `RemoteViews` size map; before that it
  picks by the widget's width (Today) or height (courses). Which rows a size shows (and that a large system font drops
  the secondary rows, like an accessibility Dynamic Type size on iOS) is `TodayWidgetPlan` / `CourseWidgetPlan` in
  `src/StudyLife.App.Core/HomeWidgetPlan.cs`, unit tested.
- **Upcoming session:** the port is `IUpcomingSessionCard` and `UpcomingSessionCoordinator` applies `UpcomingSessionPlan`
  (`src/StudyLife.App.Core/UpcomingSessionCard.cs`): shown 15 minutes before a planned session (the lead the iOS Live
  Activity uses, `HomeWidgetSnapshot.UpcomingActivityLeadMinutes`; a test keeps them equal), not while a focus timer runs,
  gone at the start or when the session is cancelled or moved. iOS can only start its card while the app is awake; on
  Android an alarm (`TimerPhaseAlarm`, target `Upcoming`) shows it at the lead from what the card stored, also after
  the app was swiped away. It is lost on a reboot until the app is opened. The iOS bridge call in `HomeWidgetSnapshot` is
  not touched.
- **Accessibility:** each widget is one element with one spoken sentence; the "Start focus" button is the one control of its
  own (48 dp). Text is in sp and wraps, colours are the card's tokens, nothing is conveyed by colour alone. The texts are the iOS
  catalog's, in the 27 languages (`widget_strings.xml`, `scripts/apple/test_widget_languages.py`).
- **Light and dark:** the widgets follow the system's dark mode. Every widget colour is one light/dark pair
  (`values/colors.xml` light, `values-night/colors.xml` dark) with the same values as the iOS widgets
  (`StudyColorValue`): the app's light page and text colours in light mode, its dark card in dark mode. The focus timer
  notification's progress segments have their own pair (`timer_card_*`), independent of the widget's.
  `scripts/apple/test_android_widget_accessibility.py` checks 4.5:1 for every widget text and 3:1 for the bar and the
  notification segments, in both appearances, and that the Android values equal the iOS ones.

### Accessibility of the Live Activity, widgets and watch

`native/shared/AccessiblePresentation.swift` is the one file for how the Live Activity, the home and lock
screen widgets, the watch app and the complications present themselves to assistive technology; it is
compiled into those targets (`native/ios-signing/project.yml`) and its pure parts run in `swift test
--package-path native/shared`. The views only call it:

- `StudyPalette`: every colour is one named light/dark pair (`StudyColorValue`, the light values are the app's
  light theme, the dark ones its dark theme), resolved for the system appearance, so the home screen widgets are
  light in light mode and dark in dark mode. Muted text at 6.4:1 (light) and 5.8:1 (dark), an Increase Contrast
  variant (9:1 or more) and one for the tinted, clear and vibrant widget modes (`widgetRenderingMode`,
  `studyAccentable()`). The Live Activity card, the Dynamic Island and StandBy keep the dark palette
  (`studyPalette(fixed: .dark)`): their background is not the widget's. `scripts/apple/test_widget_appearance.py`
  checks WCAG 2.2 AA (4.5:1 text, 3:1 the progress bar) for every text/background pair in both appearances.
- `GlyphLabel` / `decorativeGlyph()`: glyphs and emoji (the star, the cup, the play and arrow marks) live in
  the views and are hidden from VoiceOver; the localised strings carry words only.
- `labeledIconButton`: icon-only controls (pause/resume, reset, the watch mode list) are a
  `Label(title, systemImage:)` shown as its icon, spoken as "Pause timer" / "Resume timer", 44 pt to hit.
  The watch's emoji rating has names and input labels.
- `scaledFont`: Dynamic Type for the large numerals; they shrink before they clip, and the home screen
  cards drop their secondary rows at the accessibility sizes.
- `statRowAccessibility` (one spoken element per row), `labeledProgress` (every progress indicator has a
  name; the week ring is no longer an unlabelled gauge) and `SpokenDuration` ("2 hours, 5 minutes", from
  `DateComponentsFormatter`, in the app language) instead of "2:05 h".
- The watch announces a phase change through `postAccessibilityAnnouncement` next to the haptic.

`scripts/apple/test_accessible_presentation.py` pins all of it: the file is in the three targets, no fixed
font size, colour value or unhidden glyph in a view, no glyph in a catalog, the buttons are labelled.

### Siri and Shortcuts

Four App Shortcuts, registered without any setup in the Shortcuts app (phrases in eleven Siri languages: English written inline, the other ten in phrase files): open the focus timer, and ask for the study streak, today's
and this week's study time. All four belong to the App Intents extension `app.studylife.mobile.intents`
(`native/ios-intents`), which runs them with the app closed.

| Shortcut | Intent (`native/ios-intents`) | What it needs | iOS |
| --- | --- | --- | --- |
| Open focus timer | `StudyLifeOpenFocusShortcutIntent` (`OpenFocusShortcutIntent.swift`) | iOS 18 and later: hands over to `StudyLifeOpenFocusInAppIntent` (`native/shared/Sources/OpenInAppIntents`), which the system runs in the app with the app in the foreground; it passes `focus` to .NET, `AppNavigationRequest` routes it to `/focus`. The timer does not start. Before iOS 18: Siri only says to open the app | 16.2 and later (the page itself from 18) |
| Streak, today, this week | `StudyLifeStreakQueryIntent`, `StudyLifeTodayQueryIntent`, `StudyLifeWeekQueryIntent` (`StudyStatsQueryIntents.swift`) | read-only answers from the study snapshot in the App Group; no .NET | 16.2 and later |

- **Why the extension owns them.** When Siri runs an App Shortcut while the app is not running, iOS
  launches the App Intents extension and asks it for its App Shortcuts. While the provider was in
  the app only, the device log showed `linkd: Launching process … extension<app.studylife.mobile.intents>`,
  then `Attempted to fetch Auto Shortcuts, but couldn't find the AppShortcutsProvider`, and Siri answered
  "App-Kurzbefehl kann nicht ausgeführt werden" (2026-12-02; it worked only while the app was still
  running). Launching the app instead is no option: the .NET MAUI startup takes longer than Siri waits
  (device test 2026-11-29). Apple, WWDC23 "Explore enhancements to App Intents"
  (https://developer.apple.com/videos/play/wwdc2023/10103/): "Previously, you had to define your App
  Shortcuts entirely in your main app bundle. This would mean that your app is always launched in the
  background when an App Shortcut is run. Now you can define your App Shortcuts in an App Intents
  extension." The App Shortcuts documentation
  (https://developer.apple.com/documentation/appintents/app-shortcuts): "Define your shortcuts in the
  same place you define the app intents that those shortcuts use."
- **One owner per intent.** The provider (`StudyLifeAppShortcuts.swift`), the four intents, the
  phrases (`<language>.lproj/AppShortcuts.strings`) and the texts (`Localizable.xcstrings`) are in
  `native/ios-intents`, which `project.yml` compiles into `StudyLifeIntentsShell` as a whole folder.
  None of them is in the app: `native/ios-liveactivity/build.sh` and the `appintentsmetadataprocessor`
  file list in `scripts/build-ios-ipa.sh` hold only the Live Activity buttons (`TimerControlIntent.swift`,
  which run in the app) and the hand-over intent below. The app's former `StudyLifeOpenFocusIntent`
  (an App Shortcut of the app) is gone.
- **Open focus timer: the hand-over to the app.** An extension cannot open its app: `openAppWhenRun`
  fails there, and `OpenURLIntent` opens universal links, which a self-hosted app does not have. With
  `OpenURLIntent(studylife://shortcut/focus)` Siri failed with "The provided URL scheme studylife is
  unsupported, launch is prohibited" (device test round 21, iOS 27, app 1.17.0). So the shortcut returns
  `.result(opensIntent: StudyLifeOpenFocusInAppIntent(), dialog:)`. That intent
  (`native/shared/Sources/OpenInAppIntents/OpenInAppIntents.swift`, `openAppWhenRun`, not discoverable, not
  an App Shortcut) is compiled into both the extension (`project.yml`) and the app (`build.sh`, and the
  `appintentsmetadataprocessor` list in `build-ios-ipa.sh`), Apple's pattern for an intent that opens the
  app from an extension (as for control widgets); the extension only constructs it, the system runs it in
  the app, cold start included. Its `perform()` hands the destination `focus` to `StudyLifeNavigationHub`,
  which keeps it until .NET registers (`slla_set_navigation_handler`, `Services/NativeNavigation.cs`, from
  `AppDelegate.FinishedLaunching`); `DeepLinkService` keeps the route until Blazor is ready. Which route a
  destination leads to is decided in one place for Siri, widget links, quick actions and Android launcher
  shortcuts: `src/StudyLife.App.Core/AppNavigationRequest.cs` (unit-tested). The hub's buffering is tested
  with `swift test --package-path native/shared`; `intents_bundle.py --hand-over` checks on the assembled
  bundle that both declare the intent. The three queries are not affected: they still answer from the
  extension without the app.
- **Open focus timer: why `perform()` declares `OpensIntent`.** `perform()` returns
  `some IntentResult & ProvidesDialog & OpensIntent`. With `ProvidesDialog` alone the system speaks the
  dialog and silently ignores the intent passed to `.result(opensIntent:dialog:)`: "Open focus"
  answered and the app stayed closed (device test 2026-12-02, iOS 27).
- **Open focus timer on older systems.** The SDK has no `.result(opensIntent:dialog:)` below iOS 18.2 (`.result(opensIntent:)` without a dialog exists, but
  its result is no `ProvidesDialog`; CI 2026-12-02: "only available in iOS 18.2 or newer"). The provider
  list stays static (an `if #available` in it does not build with this SDK and is reported to crash or
  lose phrases), so the shortcut is registered everywhere and the intent checks the version itself
  (SE-0360, both branches conform to all three protocols): on iOS 18 and later it opens the focus page;
  on iOS 16.2 and 17 it returns a dialog-only result (`FocusHintResult`) and Siri answers "Open
  StudyAtrium to start the focus timer." without opening the app. That branch cannot be device-tested.
  The app and the extension keep their minimum versions.
- **Phrases and languages.** The phrases written in `StudyLifeAppShortcuts.swift` are the English ones
  (the development language of the bundle). Every other language, German included, is
  `<language>.lproj/AppShortcuts.strings` whose keys are exactly those English phrases
  (`\(.applicationName)` is `${applicationName}` there). A key that is no inline phrase matches nothing;
  the provider used to carry German phrases inline as well, which no file translated, so a device set to
  French still listed those German phrases next to the French ones.
  `scripts/apple/test_native_languages.py` fails on a key that is no inline phrase and on an inline phrase
  that a language file lacks. Which language the phrases are shown and understood in is
  chosen by the system for App Shortcuts, expected to follow the Siri language (Settings > Siri >
  Language) rather than the device language; to be confirmed on a device.
- **Data.** The queries read `widget-snapshot.json` from `group.app.studylife.mobile` with the one
  snapshot reader the widgets use too (`native/shared/Sources/StudySnapshot/StudySnapshotStore.swift`,
  day and week rollover included). The app writes it on every app contact (`Services/HomeWidgetSnapshot.cs`;
  the location and the four counters are `src/StudyLife.App.Core/StudySnapshotContract.cs`). Both sides
  are tested against `tests/StudyLife.App.Core.Tests/Fixtures/widget-snapshot.json`: the C# writer in
  `test-unit`, the Swift reader with `swift test --package-path native/shared` in `test-swift`. The
  extension never makes a network call, so the answer is as of the last app contact. Without a snapshot
  it asks the user to open StudyAtrium once.
- **Build and release.** The extension is an ExtensionKit extension, so Xcode embeds it under
  `StudyLife.App.app/Extensions/` (not `PlugIns/`). `scripts/apple/release-ios.sh` copies it into the
  IPA, fails if it is missing, has no `Metadata.appintents`, is not an App Intents extension or lacks
  a phrase file, fails if the app bundle carries `AppShortcuts.strings`, and signs it with the App Group
  entitlement (`scripts/apple/entitlements/ios-extension.plist`). iOS only: the Mac Catalyst app ships
  no extensions. `scripts/apple/test_intents_extension.py` (CI) checks the wiring.
- **Registration and ownership check.** iOS only treats the bundle as an extension with
  `CFBundlePackageType` `XPC!` in its `Info.plist`. XcodeGen writes no package type for an
  `extensionkit-extension` target, so `project.yml` sets it from Xcode's `PRODUCT_BUNDLE_PACKAGE_TYPE`
  (1.14.0 shipped without it). `scripts/apple/intents_bundle.py` checks the assembled bundle in
  `release-ios.sh`: every embedded extension declares `XPC!`; the extension's metadata lists the four App
  Shortcuts and each names one of its own intents; the app's metadata lists no App Shortcut; and no intent
  is declared by both the app and the extension.
- **Checking it on a device.** Open the app once, swipe it away, ask Siri "Wie ist meine Lernserie in
  StudyAtrium". In Console (device selected), `linkd` must launch `extension<app.studylife.mobile.intents>`
  without "couldn't find the AppShortcutsProvider", and `runningboardd` must not launch `app.studylife.mobile`.
  Then swipe it away again and say "Öffne Fokus in StudyAtrium": the app must open on the focus page with the
  timer not running (and again with the app in the background).

### Push relay adapters

The iOS implementations of the four ports of `src/StudyLife.App.Core/Relay` live in
`src/StudyLife.App/Services/`, each file compiled for iOS only (`#if IOS`): Android, Windows and
the Mac get nothing.

| Port | Adapter | Built on |
| --- | --- | --- |
| `IDeviceAttestation` | `AppAttestDeviceAttestation` (`AppAttestDeviceAttestation.cs`) | Apple App Attest: `DCAppAttestService` (`generateKey`, `attestKey`, `generateAssertion`). The hash the Core hands in is the `clientDataHash` as it is; the key identifier is the key handle. |
| `IRelayContentKeyStore` | `KeychainContentKeyStore` (`RelayKeychain.cs`) | Keychain (`SecItem*`), the item the notification service extension reads |
| `IRelayRegistrationStore` | `KeychainRegistrationStore` (`RelayKeychain.cs`) | Keychain, an item only the app reads |
| `IRelayTransport` | `RelayTransport` (`RelayTransport.cs`) | its own typed `HttpClient` on an `NSUrlSessionHandler` (ephemeral session, no cache, no cookies, no redirects); never the client bound to the user's server |

The adapters are thin. Every decision that needs no Apple API is in the Core with unit tests: the
bytes of both keychain values (`ContentKeyItem`, `RegistrationStateItem`), what a keychain status
means (`SecureStoreStatus`), what an App Attest error means (`AppAttestRules`, table below), and the
whole request (`RelayHttp`: only the compiled-in host over https, `Content-Type: application/json`,
15 seconds for the exchange, the answer read up to the Core's cap and not past it). The adapters
themselves are compiled by the platform jobs and not unit tested, like every platform service here.

**The relay is compiled in** (`RelayProfile` in the Core): host `push.studyatrium.app`, app id
`studyatrium`. Both must equal the relay's profile (`profiles/studyatrium.json` in
`lukislp/push-relay`). No server and no answer can name another relay; `RelayTransport` refuses any
address on another host.

**Storage contract** (the Swift extension uses the same values; `RelayStorageContract` in the Core):

| | Content key | Registration |
| --- | --- | --- |
| Keychain class | generic password | generic password |
| Service | `app.studylife.mobile.relay` | `app.studylife.mobile.relay` |
| Account | `content-key` | `registration` |
| Access group | `group.app.studylife.mobile` (the App Group, shared with the notification service extension) | the app's default group (no extension reads it) |
| Accessibility | after first unlock, this device only | after first unlock, this device only |
| Synchronizable | no | no |
| Value | `0x01`, one byte N (1 to 32), N bytes key id (ASCII), 32 bytes key | one JSON object, format version 1 (documented at `RegistrationStateItem`): ticket, expiry, when it was obtained, device reference, key handle, server id, push token, environment, types |
| Read by | the app and the extension | the app |

Exactly one item per account: saving replaces it, clearing deletes it. A stored value of any other
form reads as "nothing stored". A keychain that cannot be read (before the first unlock, for
example) is never read as "nothing stored": the store fails and the use case reports "storage, try
again", so the device does not register a second time over a ticket it still holds.
`tests/StudyLife.App.Core.Tests/Relay/Fixtures/content-key-item.json` holds valid and invalid values
of the content key item for both sides to test against.

**App Attest errors** (`AppAttestRules.StatusOf`):

| Error (`DCError`) | On | Status |
| --- | --- | --- |
| `featureUnsupported` | any call | `NotSupported` |
| `invalidKey` | an assertion | `KeyLost` (the key is gone, for example after a restore to another device: the device attests a new one) |
| `invalidKey` | `generateKey`, `attestKey` | `TryLater` (the next attempt makes a new key anyway) |
| `serverUnavailable`, `unknownSystemFailure`, `invalidInput` | any call | `TryLater` |
| an unknown code, an error of another framework | any call | `TryLater` |

A simulator, a build without the App Attest entitlement and a device whose service says "not
supported" do not register at all (`IsSupported`).

**Composition.** `RelayRegistrationServices.AddRelayRegistration` (called from `MauiProgram` for
iOS) registers the compiled-in `RelayEndpoint`, the four adapters, `DeviceRegistration`,
`DeviceDeparture`, and the wiring of the next section: `RelayEnrollment` with its adapters to the
user's server (`Services/RelayServerAdapters.cs`), `RelayLeaving`, `RelayRuns` and the marker store.
Every registration is lazy: nothing is constructed, and the keychain is not touched, before
`NativePush`, the local wipe or the sign-out chain asks.

Not verified on a device: none of the adapters has run. In particular the App Group as keychain
access group without a `keychain-access-groups` entitlement (Apple's documentation says an app group
can serve as one), that the extension reads what the app wrote, the App Attest calls and their error
codes, and the handler's behaviour on a real network.

### Push relay registration

**On the Mac** the app registers as relay platform `macos`: the same flow, without Live Activities, with the model name
(`DeviceLabel`) instead of the personal computer name on the server's device list, and with a fresh attested key when
macOS 27.2.1 can no longer sign with the key of an earlier boot (`unknownSystemFailure` on an assertion, at most once per
run, the old ticket stays until the new one is stored). The App Store build adds
`com.apple.developer.aps-environment` and the App Group (`scripts/apple/entitlements/maccatalyst-push.plist`, only in
`SIGN_MODE=app-store`: both need a profile, and an ad-hoc build with them would not launch); `signing.py
check-push-bundle` fails the release when they are there without the notification service extension.

The iOS app and the Mac App Store app (Mac Catalyst, relay platform `macos`) register their device with the push relay for the user's server, **when that server asks
for it**, and hand the result to the server. The relay is the only way iOS and Mac pushes reach
the device: the app no longer posts its APNs device token to the server (`api/push/subscribe-apns`
is not called any more; proposal 2026-12-01, owner to confirm). The relay is on by default on every
server, so without it (the operator switched it off) the device gets no server pushes; the app's own
local reminders still work.

**When.** `NativePush.RegisterAsync` (called by the shared client's `NotificationService`, at every
signed-in start and when the user turns notifications on) asks iOS for the device token (the relay
registration needs it; nothing is sent to the server with it) and then starts `RelayEnrollment.RunAsync` (`src/StudyLife.App.Core/Relay/RelayEnrollment.cs`) in the
background: not awaited, at most 60 seconds, one run at a time, it never throws and shows nothing.
Every outcome other than success is silent; no telemetry event is sent for it (the README's telemetry
list declares none, so none is added). The gates, each of which ends the run quietly:

| Gate | Where | Otherwise |
| --- | --- | --- |
| iOS or Mac Catalyst with the push entitlement | `NativePush` checks the platform and `AppleSigningInfo.HasPushEntitlement` (`PushEntitlementRules` in the Core): on iOS the profile names `aps-environment` or the build is a store install on a device; on the Mac the running app's own code signature carries `com.apple.developer.aps-environment` (read with `SecTaskCopyValueForEntitlement`; Apple drops `embedded.provisionprofile` from App Store and TestFlight Mac apps, so the profile is only a second source, and a Mac App Store receipt decides if the signature cannot be read; the Developer ID ZIP and an ad-hoc build have none of these) | nothing (Android, Windows, a Mac without the entitlement: the generic "this device" hint) |
| App Attest available | `IDeviceAttestation.IsSupported` (iOS: simulator, a build without the entitlement, a device without App Attest: no; Mac: the service's own flag, no entitlement) | nothing (owner decision 2026-11-30) |
| Mac key policy | `MacKeyPolicy` in the Core: the leaf certificate's extension `1.2.840.113635.100.8.6` is there once and holds Apple's constant (System Integrity Protection on, Full Security); the relay checks it again | nothing, the same hint |
| The server's `GET api/system/capabilities` has a `pushRelay` block with `enabled: true`, `contract: "relay.v1"`, `appId` equal to the compiled-in `studyatrium` and a well-formed `serverId` | `RelayOfferRules` | nothing: a self-hosted server without the block (or an older one) gets exactly the app it got before |
| `types` lists `alert` | `RelayOfferRules` | nothing |
| The process holds an APNs token | `ApnsPushTokenSource` (the token `NativePush.RegisterAsync` just fetched) | nothing |

Then `DeviceRegistration.RunAsync` runs with the server's `serverId`, the token, environment
`production` and the types `alert`, plus `liveactivity` when the server lists it (never
`background`: the app has no handler for it). The Live Activity push tokens keep their own flow
(`PUT`/`DELETE api/timerstate/liveactivity-token`), unchanged. The occasion comes from `RelayRuns`: `SignIn` after the
user signed in in this process (`AppRoot` watches the session store once the stored session is
restored), `AppStart` until the first ticket of the process, `Check` after that.

**Hand-over.** A ticket (new, renewed, or the one the device holds) goes to the server with
`PUT api/push/relay-registration` through the session client, with the device name. Whether the server already holds it is a non-secret marker in the app's
preferences: a SHA-256 digest of server id, ticket, expiry, device reference and content key id
(`RelayHandOverMarker`; nothing secret is stored in a new place). It is set to "pending" before the
request and to "done" after a success; any other state sends the hand-over again at the next run
(relay.v1, section 9). A refusal by the relay pauses the runs of this process, a rate limit pauses
them for the time the relay named; leaving and the next start lift both.

**Leaving** (owner decision 2026-11-30):

| Path | Server copy | Device copy |
| --- | --- | --- |
| Manual sign-out | `DELETE api/push/relay-registration` in the before-sign-out chain (`BeforeSignOutHandler` in `MauiProgram`, after the cleanup of a legacy direct subscription and the Live Activity token, five seconds, best effort), sent when the marker says the server may hold one | `RelayLeaving.LeaveAsync` in `NativeLocalCopies.WipeAsync` (first step): stops a run in progress, deletes the marker, then the content key and the ticket |
| Server switch | the same request: `ServerHandOver` signs out on the old server through the same chain | the same wipe (`ClearSession` and `WipeLocalCopies`) |
| Account deletion | the server deletes the account with its devices' data | the same wipe (`NativeAppAuth.AccountDeletedAsync`) |
| Session the server revoked or expired | no request can succeed any more; the server deletes the copy with the session | the same wipe (the client's logged-out hook) |

The next sign-in then registers from the start: a new attested key and a new content key. An alert
that arrives after leaving cannot be decrypted and shows the fallback text.

**Legacy direct subscription.** Older app versions posted the device token to `api/push/subscribe-apns`.
Nothing creates that row any more, but a server may still hold one from an earlier install. So the
before-sign-out chain and the server hand-over keep their `api/push/unsubscribe-apns` call (`NativePush.
CreateSignOutUnregistration`, `UnregisterAsync`): it deletes such a row and is a no-op on the server when
there is none. Live Activity push tokens are not part of this; they keep their own flow
(`PUT`/`DELETE api/timerstate/liveactivity-token`). `NativePush.GetEndpointHashAsync` (the shared
client's "this device" mark in the device list, a hash of that direct subscription) now answers null,
the documented "no token" answer: the list marks no device, because this device has no row in it.

**Status report.** `NativePush.GetRelayStatusAsync` feeds the shared client's "Connected services"
card (it needs the studylife release that introduced `INativePush.GetRelayStatusAsync`, pinned in
`studylife.version`). It is read-only and never starts a registration. The rules are
`RelayDeviceStatusRules` in the Core: the result of the last run of the process (`RelayRuns.LastResult`)
maps `HandedOver` and `AlreadyHandedOver` to Registered; `HandOverFailed`, `NoToken`, `Busy`,
`Stopped` and no run yet to Pending; `NotRegistered` and `Paused` to Failed; `NotOffered` to
NotOffered; `DeviceNotSupported` and a build without the push entitlement to DeviceNotSupported. With
no run yet, a confirmed marker from an earlier run reads as Registered. For Registered the card shows
the time of the hand-over the server confirmed: it is stored in the preferences key
`relay.handover.confirmed-at` (Unix seconds) next to the marker, written just before the marker is set
to "done", and deleted together with it (sign-out, server switch, account deletion).

**What switches it on.** Nothing in this app: the server decides by announcing the block. Owner
decision 2026-12-01: since studylife v4.0.0 the relay is **on by default** on every
StudyAtrium server, existing installations included after an update; app id and relay address are
built into the server, and its operator can only switch it off (the boolean
`PushRelay__Enabled`, default `true`; see the server's own documentation). The server's direct APNs
way is removed, so the relay is the only delivery path for iOS notifications, available whenever the
user's server has not switched it off. A server whose operator switched it off announces no block: the app registers
nothing with the relay, and that server cannot send notifications to the App Store app through
the publisher (the app's own local reminders still work). A server older than v3.44.0 lists no
`types` and passes no gate either; it sends this device no server pushes.

Not verified on a device: none of this has run on an iPhone (App Attest, the keychain through the App
Group, the relay, the server's endpoints with a real session).

### Notification service extension

The iOS app embeds a notification service extension (`app.studylife.mobile.push`,
`native/ios-push/NotificationService.swift`, target `StudyLifePushShell` in
`native/ios-signing/project.yml`). It decrypts the content of alerts that are sent through the push
relay ([`lukislp/push-relay`](https://github.com/lukislp/push-relay), contract `relay.v1`,
section 9). Such an alert is end-to-end encrypted between the server and the device: the push
carries a neutral, localized fallback text (`push.fallback.title`, `push.fallback.body`) and, next
to `aps`, the two members `e` (the encrypted content) and `kid` (the id of the content key). The
extension reads the device's content key, decrypts `e` and replaces title and body. Whenever that
is not possible, the notification is shown exactly as it arrived, with the fallback text: no `e` or
`kid`, no stored key, a `kid` other than the stored one, a content that does not authenticate or
that the reader refuses, or iOS ending the extension first.

**Nothing is decrypted until a server turns the relay on.** The app writes a content key only after
it registered with the relay for a server that offers it (see "Push relay registration"); until then
the extension finds no key and every notification keeps its text. iOS
starts the extension only for a remote notification whose payload has `"mutable-content": 1` and an
alert, which the server's own pushes do not set.

- **What it does to a notification.** Title and body change, and a valid `dest` is added to the user
  info; sound, badge, thread id, interruption level and the rest of the user info stay. A content with a title and a body replaces both. A content
  without a title keeps the fallback title (the app name). A content without a body shows no body
  (the fallback body would say "you have a new notification" under a title that already says
  which). If that would leave neither title nor body, the fallback stays.
- **The reader is strict.** AES-256-GCM (CryptoKit) with the additional data
  `app_id 0x00 type 0x00 kid`; the app id is the compiled-in `studyatrium` (it must equal the app id
  of the relay profile) and the type is `alert`. The content is authenticated first and parsed
  second. The decoder accepts base64url in its one spelling only, and the JSON reader follows the
  contract's rules (valid UTF-8, no member twice at any depth, no `null`, at most 16 levels, an
  envelope `id`, at least one of `title` and `body`, unknown members ignored). The optional `dest`
  is a destination name (1 to 32 characters of `a-z`, `0-9` and `-`, starting with a letter, never a
  URL); one of another type or syntax is ignored and never refuses the alert. An `e` longer than
  the contract allows is refused before it is decoded. It refuses what the .NET reader in
  `src/StudyLife.App.Core/Relay` refuses.
- **Where a tap leads.** When the content carries a `dest`, the extension copies it into the notification's
  user info under the key `dest` and decides nothing else. When the user taps the notification (the default
  action), the app delegate hands the name to `AppEntryRouter.FromNotificationTap` in
  `src/StudyLife.App.Core`, which maps `focus`, `calendar`, `courses` and `stats` (any name
  `AppNavigationRequest` knows, exact match, no URLs) to a page; `DeepLinkService` buffers the route until the
  web view is ready, so a cold start from a tap works. Opening a page never starts anything on it. Without a
  `dest` (an older server) or with an unknown one the tap only opens the app, as before. There is no remote
  push on Android, so nothing changes there.
- **Where the key comes from.** The app writes the device's current content key into the
  keychain when it registers with the relay; the extension only reads it (`SecItemCopyMatching`, nothing else):

  | Attribute | Value |
  | --- | --- |
  | class | generic password |
  | service | `app.studylife.mobile.relay` |
  | account | `content-key` |
  | access group | `group.app.studylife.mobile` (the App Group both bundles already carry, so no new entitlement) |
  | accessible | `kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly` (readable while the device is locked, never synchronized, never in a backup of another device) |
  | value | `0x01` (format version), one byte N (length of the key id, 1 to 32), N bytes key id (ASCII), 32 bytes key |

  There is exactly one item: a new key replaces the old one. A value of any other form is "no key".
  The key is used only when the `kid` of the push equals the stored key id byte for byte.
- **What it never does.** No network call, no log, no file or `UserDefaults` access, no write to
  the keychain; none of the texts, keys or ids is printed anywhere.
- **Code and tests.** `native/ios-push/Sources/RelayContent` holds everything that needs no device
  (decoder, decryption, reader, the stored key format). It is a Swift package
  (`native/ios-push/Package.swift`) whose tests run in the CI job `test-swift` (`swift test`)
  against the pinned contract vectors in `tests/StudyLife.App.Core.Tests/Relay/Vectors`, and the
  Xcode target compiles the same folder into the extension: one copy of the code.
  `NotificationService.swift` (the extension class) and `ContentKeyStore.swift` (the keychain read)
  need a device and are built by `test-ios`. `scripts/apple/test_push_extension.py` (CI) checks the
  wiring and that the bundle stays inside the limits above.

Not yet tried on a device: reading the keychain item through the App Group, reading it while the
device is locked, and how iOS shows the replaced text.

Pure Swift (no .NET in an extension), embedded under `StudyLife.App.app/PlugIns/`, signed with the
App Group entitlement like the other embedded bundles
(`scripts/apple/entitlements/ios-extension.plist`). `scripts/apple/release-ios.sh` fails if it is
missing or is not a notification service extension. The Mac App Store app embeds the same extension, built
for Mac Catalyst from the same Xcode target (`SUPPORTS_MACCATALYST`) by `scripts/apple/release-maccatalyst.sh`
into `Contents/PlugIns/`, signed first with its own Mac profile and the entitlements of
`maccatalyst-extension.plist` (App Sandbox) and `maccatalyst-group.plist` (App Group, app-store mode only).
The script fails by name when `APPLE_PROFILE_MAC_PUSH_BASE64` is missing, and `signing.py check-push-bundle`
fails any Mac build that has the push entitlements without the extension. The Developer ID ZIP has neither.
Not yet tried on a Mac: that the Catalyst extension builds and loads, that the App Group serves as the
keychain access group on macOS, and that the extension reads what the app wrote.

## Telemetry (native)

This app implements the studylife repo's client telemetry contract
(`docs/ARCHITECTURE.md` there, "Telemetry") via `INativeTelemetry`/`IClientPlatform` -
`Services/NativeTelemetry.cs`, `Services/AppClientPlatform.cs`, `Services/AppLaunchTiming.cs`,
`Services/TelemetryBridge.cs` (+ `native/ios-liveactivity/TelemetryBridge.swift`).

**What is collected, native-only, on top of the web contract's boot/vitals/api/error events:**

- `app_launch` — `webviewReadyMs` (all platforms, Stopwatch from `MauiProgram.CreateMauiApp` to
  the BlazorWebView's first rendered component) and `coldMs`/`warmMs` (iOS only, MetricKit
  averages - never approximated any other way).
- `app_resource` — iOS only, MetricKit's daily peak memory / cumulative CPU time / cellular+wifi
  bytes aggregate.
- `error` with `kind: native_crash | native_hang` — iOS crash/hang diagnostics from MetricKit,
  Android crashes from an `AppDomain.UnhandledException`/`AndroidEnvironment.UnhandledExceptionRaiser`
  handler. Only the exception type, a sanitized stack (frame lines only, capped at 4 KB, no
  message text) and its SHA-256 hash ever leave the device - never the exception message, which
  can contain user content.
- `health_query` - one event per Apple HealthKit read, only after the user tapped "Connect Apple Health"
  (`NativeHealthData.cs`): `kind` (`hrv`/`sleep`/`steps`/`vo2max`), `durationMs` and `result` (`ok` or
  `error`). Nothing derived from Health leaves the device: no authorization state, no "data / no data"
  signal, no count and no health value.
- `push` — `received` (a notification arrived
  while foregrounded, or was tapped) - no push payload content.
- `error` with `kind: dotnet | js` — unexpected failures the app caught itself (a print dialog
  that could not be shown, a Live Activity that did not come up although the device said it
  supports one, an unhandled JavaScript error in the web view): only a short code or the error
  type and a sanitized stack, never a message. At most 5 per code and app run. See
  "Developer diagnostics" below.

**Consent and network egress:** this app never sends anything over the network itself. Every
event above is written to `NativeTelemetry`'s on-device queue (a small JSON file in
`FileSystem.AppDataDirectory`, so events recorded before the WebView/consent decision even exist
- e.g. a cold-start crash - survive a relaunch); the studylife repo's `TelemetryService` drains
that queue on its own flush cycle and is the only thing that ever calls `POST /api/telemetry`,
gated on the same `UserSettings.TelemetryConsent` toggle as the browser client's own telemetry
(off/undecided ⇒ nothing native leaves the device either).

**Nothing is stored without consent:** the queue is also gated on the device. The client tells
the app the decision through `INativeTelemetry.ApplyConsentAsync(granted)` (at start once the
decision is known - undecided counts as `false` - on every change, and with `false` at sign-out).
`NativeTelemetryConsent` (`StudyLife.App.Core`) keeps that flag in Preferences (default `false`), so
the static `NativeTelemetry.Enqueue`, which crash handlers call before the client is up, writes
nothing unless the last decision was `true`. Withdrawing consent deletes `native-telemetry-queue.json`;
the iOS MetricKit queue (`slla-telemetry-metrickit-queue.json`, written by `TelemetryBridge.swift`)
is gated by the same decision, mirrored into the Swift side with `slla_telemetry_set_consent`
(MetricKit reports that arrive before the decision is known are dropped, not queued). Sign-out,
account deletion and a server change go through `NativeLocalCopies.WipeAsync`, which also deletes both
queues and resets the flag to `false`. `ApplyConsentAsync` is a plain public method on
`NativeTelemetry` so the app builds with client releases that do not declare it yet.

### Developer diagnostics

Nothing diagnostic is ever shown to a user of a release build. `Services/DeveloperDiagnostics.cs`
is the single place that decides what happens to a diagnostic; printing (`NativeBridge`), the
Live Activity self-check (`TimerLiveActivity`) and unexpected JavaScript errors (`wwwroot/js/native-interop.js`
-> `NativeBridge.ReportJsError`) all go through it:

| Build | Platform log | Telemetry queue (`error` event) | Red banner + notification | JS error |
|---|---|---|---|---|
| Release / store / CI | yes | yes (sent only after consent, to your own server) | never | the normal Blazor error bar ("An unhandled error has occurred." + Reload), no stack |
| `Debug`, or `-p:DeveloperDiagnostics=true` | yes | yes | yes | developer banner with message and stack instead of the error bar |

"Not supported here" is not a diagnostic: Live Activities are unavailable on Mac Catalyst,
below iOS 16.1 (iPadOS 17 on iPad) and when the user switched them off, and in all of these the timer just
runs without a lock screen card, silently.

To chase a problem on your own phone with a release-configuration build, add
`-p:DeveloperDiagnostics=true` to the build. The platform log of a release build is visible with
`xcrun devicectl device process launch --console ...` or in Console.app (lines start with
`[Diag:`).

**Finding crashes:** native crashes land in Grafana/Loki as `ClientError` log events with
`kind=native_crash` (or `native_hang`), tagged with `platform`/`appVersion`/`stackHash` - query
`{app="studylife-server"} | json | kind="native_crash"` (adjust the Loki label to whatever this
deployment names the server's log stream) and cross-reference `stackHash` to correlate repeat
crashes across sessions without needing the full stack every time.

**Symbolicating an iOS MetricKit stack with `atos`:** MetricKit frames are pre-symbolicated
where Apple already has the symbol (system frameworks), but frames from this app's own binary
need the matching dSYM. `scripts/build-ios-ipa.sh` copies every dSYM produced by a build to
`artifacts/dsym/<git-short-sha>/` (gitignored - these are build outputs, keyed by the exact
commit that produced them). Given a `stack` line like `StudyLife.App + 12345 (0xabcde)` from a
Loki log entry:

```bash
atos -o artifacts/dsym/<sha>/StudyLife.App.app.dSYM/Contents/Resources/DWARF/StudyLife.App \
     -arch arm64 -l <app's load address, if known> 0xabcde
```

Without a known load address, `-l` can be omitted and the raw `offsetIntoBinaryTextSegment`
passed as the address instead - close enough to identify the function/file for triage purposes.

## Privacy and permissions

### Permissions the app asks for

Each prompt has a purpose string in `Platforms/iOS/Info.plist` (German base value) and in all 26
`Platforms/iOS/<language>.lproj/InfoPlist.strings`; Mac Catalyst uses the same translation files
(the csproj bundles them into both targets) and its own `Platforms/MacCatalyst/Info.plist`. A
capability the app does not use has no string.

| Prompt | Key | What uses it |
| --- | --- | --- |
| Microphone | `NSMicrophoneUsageDescription` | Notes dictation: `getUserMedia` + `MediaRecorder` in the web view. The recording goes to the user's own server for transcription. On iOS the web view grants it only to the app's own page in its top frame (`MediaCapturePolicy`); any other origin or an iframe is denied. Android: see below the table. |
| Speech recognition | `NSSpeechRecognitionUsageDescription` | Fallback of the same dictation: the web view's `webkitSpeechRecognition` (Apple's speech recognition), used when recording is not possible. Without the key the first use would crash the app. |
| Local network | `NSLocalNetworkUsageDescription` | Connecting to a StudyAtrium server on the user's LAN (a NAS, a Raspberry Pi, a `.local` name). |
| Health (iOS) | `NSHealthShareUsageDescription`, `NSHealthUpdateUsageDescription` | Readiness score, movement breaks, VO2max; Mindful Minutes. Read on the device only. |

**Android.** The manifest declares `RECORD_AUDIO` (runtime permission) and `MODIFY_AUDIO_SETTINGS`
(install-time, needed by the web view's audio capture) for the same Notes dictation. The web view
denies `getUserMedia` unless the app's `WebChromeClient` grants it: `MicPermissionWebChromeClient`
(`Platforms/Android`) wraps MAUI's own client (its file chooser and new-window handling are forwarded
unchanged) and grants only the microphone resource, only to the app's own page (`https://0.0.0.1`,
`MediaCapturePolicy`); camera and every other resource or origin are denied. Before granting it asks
for `RECORD_AUDIO` (the system prompt on the first dictation); if the user declines, the page gets a
denial and shows its own message. The prompt comes at most once per app run: after a decline the page
immediately tries the browser's speech recognition, which would otherwise ask again right away; the
microphone then comes back through the app's settings or on the next app start. Android 7 (API 24/25) cannot read the current client, so dictation
stays unavailable there.

Notifications and push need no purpose string (runtime prompt). On Mac Catalyst the dictation
needs the entitlement `com.apple.security.device.audio-input` as well, which is in
`Platforms/MacCatalyst/Entitlements.plist` (App Sandbox, TestFlight/Mac App Store) and in
`scripts/apple/entitlements/maccatalyst-developer-id.plist` (hardened runtime, notarized ZIP).
Why Mac gets dictation instead of hiding it: the Notes page of the shared UI always shows the
dictation button and has no switch for native capabilities (it lives in the studylife repository),
so the app cannot take the feature away on one platform; it works through the same web view code
as on iOS, so the Mac build gets the strings and the entitlement. Not yet exercised on a Mac - see
the pull request that added this for what to try.

### Privacy manifest

`Platforms/iOS/Resources/PrivacyInfo.xcprivacy` is the manifest of the app, for iOS and (same
file, the csproj includes it in both targets) Mac Catalyst: no tracking, no tracking domains, no
collected data types, and the required reason APIs the bundle uses:

| Category | Reason | Evidence |
| --- | --- | --- |
| File timestamp | `C617.1` | .NET runtime/BCL baseline ([Microsoft](https://learn.microsoft.com/dotnet/maui/ios/privacy-manifest)); the app's own `File.Exists`/`ReadAllText` in the app container and the App Group inbox |
| System boot time | `35F9.1` | .NET runtime baseline; `Stopwatch` for the launch timing (elapsed time between two events in the app) |
| Disk space | `E174.1` | .NET runtime baseline only; the app never reads free space |
| User defaults | `CA92.1` | MAUI `Preferences` (`ServerUrlStore`, `StreakMilestones`, and on iOS `PreferencesHandOverMarkerStore` with the keys `relay.handover.marker`: a one-way SHA-256 digest that says whether the user's server already holds this device's relay ticket and content key, no secret, and `relay.handover.confirmed-at`: the time of that hand-over) and `NSUserDefaults.StandardUserDefaults` (`AppDelegate`): values only the app reads and writes. The widgets and the Watch app share data through files in the App Group, not through `UserDefaults(suiteName:)`, so there is no `1C8F.1` |

**Why the push relay adds no collected data type** (proposed reading, for the owner to confirm;
Apple, [Privacy manifest files](https://developer.apple.com/documentation/bundleresources/privacy-manifest-files),
uses the definition of the App Privacy details: data is "collected" when it leaves the device in a
way that lets the developer or third-party partners access it for longer than needed to service
the request in real time). On iOS the app sends, by default for every user (since studylife v4.0.0
the relay is on unless the server's operator switched it off), its APNs
device token, the user's server id and an App Attest attestation or assertion to
`push.studyatrium.app`, which the publisher operates, so that the relay can return a ticket for
that server. The relay's own software keeps nothing of it after the request: no request log, nothing on
disk, no per-request state, and its AWS functions may not write logs (claims 1 to 3 of
[`docs/privacy-claims.md`](https://github.com/lukislp/push-relay/blob/main/docs/privacy-claims.md)
in `lukislp/push-relay`, each backed by a test there). Cloudflare, which terminates the TLS
connection in front of the relay, does see the registration request, including the device token and
the App Attest proof, and keeps rate-limit security events and short-lived counters (see "App Store
Connect: App Privacy" below); a security event holds the client IP address, the path and the user
agent, not the token. From the relay the token travels on only
inside the ticket, encrypted with a key only the relay holds, and the ticket goes to the user's server, not to
the developer. The content key goes from the app to the user's server only; the relay never sees
it. So the manifest keeps `NSPrivacyCollectedDataTypes` empty, and the privacy gate (below) still
enforces that. The answer changes if the relay ever starts to keep request data; the register in
`privacy-claims.md` is the place that would show it.

The widget, share, notification service, App Intents and Watch extensions have no manifest: their
Swift code uses no required reason API (Apple's documentation asks for a manifest in each bundle whose own code uses one; system
frameworks and the Swift runtime do not count). The Swift bridge compiled into the app
(`native/ios-liveactivity`) is part of the app bundle and covered by its manifest.
Sources: Apple, [Privacy manifest files](https://developer.apple.com/documentation/bundleresources/privacy-manifest-files)
and [Describing use of required reason API](https://developer.apple.com/documentation/bundleresources/describing-use-of-required-reason-api).

### Privacy gate

`scripts/privacy/check.py` (Python standard library, tests beside it) fails the CI job
`test-privacy` when

- a manifest is not a valid property list, declares tracking, tracking domains or collected data
  types, or uses a category or reason Apple does not define,
- the sources of a bundle use a required reason API its manifest does not declare (the app's
  manifest also has to carry the .NET baseline above), or a bundle without manifest uses one at all,
- a purpose string is missing from an `Info.plist` or from any `InfoPlist.strings`.

[`scripts/privacy/policy.toml`](scripts/privacy/policy.toml) is the one place for the rules: the
categories with their approved reason codes and the API names that put a file into a category,
the bundles with their sources and manifests, and the purpose strings. When the gate reports an
API, add the reason to the manifest (and an entry to the table above) - or, for an extension,
add a `PrivacyInfo.xcprivacy` to its target in `native/ios-signing/project.yml` and set it in the
policy. `python3 scripts/privacy/check.py --inventory` prints which bundle uses what. The Apple
build scripts (`scripts/apple/release-ios.sh`, `release-maccatalyst.sh`, run by `test-ios` and
`test-maccatalyst`) check the finished bundle for the manifest and the localised strings.

### Privacy policy

The app publisher's privacy policy is published on `legal.lktec.org`:
[German](https://legal.lktec.org/studyatrium/) and [English](https://legal.lktec.org/en/studyatrium/).
It says that the operator of a StudyAtrium server is responsible for that server.

- **App Store Connect "Privacy Policy URL"** (guideline 5.1.1(i)): `https://legal.lktec.org/en/studyatrium/`
  (`https://legal.lktec.org/studyatrium/` for a German-language listing; the old `/studylife/` paths forward).
- **In the app** the link belongs in the About section of Setup, which is part of the shared UI in the
  `studylife` repository (`SetupAboutCard`), not in this repository; German UI links the German page,
  every other language the English one.

### App Store Connect: App Privacy

For the app as distributed from this repository the expected answer is **Data Not Collected**
(proposed reading; the owner answers the questionnaire). Apple counts data as collected when it is
transmitted off the device in a way that lets the developer or third-party partners access it for
longer than needed to service the request in real time.

What talks to what:

| From the device to | What | Who keeps it |
| --- | --- | --- |
| The server the user types in on first launch | everything the account holds; the account's push registrations as the app hands them over: no APNs device token (the app does not send it to the server any more), and, when that server offers the push relay, the relay ticket, device reference and content key (`PUT api/push/relay-registration`) with the device name; telemetry only after the user's consent | that server's operator |
| Apple (APNs, App Attest) | the device's registration for push and the App Attest key; pushes reach the device through APNs | Apple, under its own terms |
| The push relay `push.studyatrium.app`, operated by the developer (iOS only; by default for every user, unless the operator of the user's server switched the relay off) | the APNs device token, the server id of the user's server, the wanted push types, an App Attest attestation (first registration) or assertion (renewal), behind Cloudflare and on AWS Lambda | the relay's software: nothing (no request log, nothing on disk, no per-request state, AWS functions may not write logs; `lukislp/push-relay`, `docs/privacy-claims.md`, claims 1 to 3). Cloudflare, the entry point: security events of its rate-limit rule (client IP address, path, user agent) for counted or blocked requests, kept up to 31 days, and short-lived rate-limit counters |

The relay link does not change the answer, although it is the default path for every iOS user,
because it serves the request in real time: the relay
answers with a ticket that holds the token encrypted with a key only the relay holds, and that
ticket is kept by the user's server, not by the developer. Alert content is end-to-end encrypted
between the user's server and the device (the relay never sees the content key); Live Activity
state is not encrypted (the system renders it) and is limited to numbers and booleans by the
relay's profile. Neither the app nor the relay sends anything for analytics, advertising or
tracking: no analytics SDK, no advertising identifier, no tracking. What the providers see (matches section 3.4a of the privacy policy):

- Cloudflare sees the IP address of the sender, the stable key id per device and server, the push type
  and the size, the server id, and the Live Activity push token in clear. At registration it also
  sees the device token and the App Attest proof, because TLS ends there. When a push is sent it
  does not see the alert device token: that is inside the encrypted ticket, so neither Cloudflare nor
  AWS sees it at that point.
- Apple does not see the server id.
- Cloudflare's WAF rate-limit rule produces Security Events (client IP address, path, user agent)
  for counted or blocked requests, kept up to 31 days. Its rate-limit counters are short-lived.
  The relay's software keeps nothing, and its AWS functions may not write logs.

Two limits of that reading: what Cloudflare, AWS and Apple keep beyond this on their side of a
request is not under the developer's control (`privacy-claims.md` names this as open), and the
relay's privacy claims have been tested against local fakes, not yet against the real provider and
cloud services.

The servers the developer operates himself do not change that answer: the public demo is read-only,
signs every visitor into one shared demo account and stores nothing that identifies a visitor, the
review instance is used only by the reviewer account that Apple's App Review signs in with and is not
offered to anyone else (the published privacy policy, section 7.1, gives the reasoning), and the
installation he uses himself has no other users (section 7.2). Where one of these servers has the
relay switched on, it holds the relay ticket and content key of the devices signed in there, that
is, the same people. Should the developer ever run a server for other people, the push token,
ticket and content key on it would be data the developer keeps, and the answer would have to be
revisited. One note on the Marketplace: the
Marketplace browser calls the public GitHub API (`api.github.com`) from the device, which would expose
the device's IP address to GitHub. The Apple builds (iOS and Mac Catalyst) do not show the browser
(`AppStorePolicy.ShowsDeveloperIntegrations` is false there), so they make no such call; it exists
only in the Android and Windows builds.

### App Review sign-in

App Review signs in with a username and password ("Sign-in required" in App Review Information),
which needs a server from the password sign-in release with `PasswordSignIn__Enabled` left on
(the default). Create a dedicated review account on the server the reviewers are pointed to:
Register → "Username and password" (or, as the owner, Setup → Password → "Reset a password" for an
existing test account, then sign in and choose the final password). Enter the server address,
username and password in App Store Connect. A review server operated by the developer holds only
the reviewer account's data and is described in the privacy policy (section 7.1); it does not change the
App Privacy answer above.

### What stays on the device after sign-out

Nothing of the account's content. Every sign-out removes the copies the app keeps outside the web
view (`NativeLocalCopies.WipeAsync`, the one function account deletion and the server switch use
as well): the home screen widget snapshot (iOS App Group container, Android app data) and a
widget refresh, the copy on a paired Apple Watch (replaced by an empty snapshot), the "next
session starts soon" Live Activity, the focus timer's Live Activity (Android: its ongoing timer
notification; `TimerLiveActivity.EndOnThisDevice`) - it showed this device's timer of the session that
ended, and the server stops updating it with the session; while signed out the coordinator does not
show it again even if the local timer keeps running (`LiveActivityPlan`, `signedIn`) - and the Spotlight index entries (notes and courses), the files in the cache's `exports` folder (data export,
recovery codes), text shared into the app that was not yet turned into a note (the queue and the share
extension's inbox file, so it never reaches the next account), the system's URL response cache and the
notifications already delivered (iOS and Mac Catalyst). The
Spotlight entries live in the app's own index under complete file protection (readable only while
the device is unlocked). Right before a manual sign-out the app also tells the server to stop
sending pushes to this device and deletes the Live Activity push token it registered
(`DELETE /api/timerstate/liveactivity-token`; `BeforeSignOutHandler`: the "logged out" hook comes
too late for that, the session is gone by then). Both calls are best effort with a five second
limit, an older server without the token endpoint (404/405) is tolerated silently. The token is
also deleted as soon as the Live Activity ends (timer stopped or finished). This
holds for a manual sign-out, for a session the server declared invalid (expired or revoked), and
for the sign-out that account deletion and the server switch end in: the shared client has a single
"logged out" hook for all of them and `AppRoot` composes the wipe behind it (`SignOutLocalCopies`).
Only the saved server address stays (it belongs to the device, see "Changing the server"), and a
note shared into the app that has not been sent yet waits for the next sign-in instead of being
dropped.

**Push relay (iOS).** When the device registered with the push relay for its server, the same wipe
deletes, as its first step, the relay's content key (keychain, App Group), the ticket with its
registration state (keychain) and the hand-over marker (`relay.handover.marker` in the app's
preferences) (`RelayLeaving.LeaveAsync`, then `DeviceDeparture.LeaveAsync`). Right before a manual
sign-out, and in the sign-out on the old server during a server switch, the app also asks the server
to delete its copies of ticket, device reference and content key
(`DELETE api/push/relay-registration`, the innermost `BeforeSignOutHandler`, five seconds, best
effort), sent only when the marker says the server may hold them. At account deletion the server
deletes them with the account; for a session the server revoked or that expired, the server deletes
them with the session. The relay itself holds nothing to delete. A ticket cannot be revoked before it
expires (30 days), so a server the device left could still trigger a notification until then, but
it cannot produce readable content: the device no longer holds the key, and such an alert shows the
neutral fallback text. Keychain items are not removed by iOS when the app is deleted; the next
start after a reinstall either replaces them with a new registration or deletes them at the next
sign-out.

## Language

The Blazor UI (via the referenced Client project) is fully localized into 27 languages, same
as the web app. **The app has no language picker: its language is the operating system's
language setting for the app.**

- **iPhone, iPad, Mac:** Settings, StudyAtrium, Language (the list comes from
  `CFBundleLocalizations` in `Platforms/iOS/Info.plist` and `Platforms/MacCatalyst/Info.plist`).
  Without a choice there, the app follows the device language. A language the shared client has
  but the app does not declare cannot be chosen at all, so `tests/StudyLife.App.Parity.Tests/LanguageParityTests.cs`
  checks every declaration (both Info.plists, the five targets in `project.yml`, `locales_config.xml`)
  against `SupportedLanguages.Codes` of the pinned studylife release. Simplified Chinese is declared
  as `zh-Hans` (Apple's and Android's code for the written form of the client's `zh` tables; the
  shared matcher maps `zh-Hans`, `zh-Hans-CN` and `zh-CN` to `zh`, Traditional Chinese to none).
- **Android 13 and later:** Settings, Apps, StudyAtrium, Language (declared in
  `Platforms/Android/Resources/xml/locales_config.xml`); older Android versions follow the system
  language.
- **Windows:** the Windows display language.

Where the web app shows its language picker, the app shows a short hint with a button that
opens that setting (`IClientPlatform.LanguageFromSystem`, the one switch for it, implemented in
`AppClientPlatform`). `SystemAppLanguage` reads the setting; the shared rule `UiLanguage.FromSystem`
in the `studylife` repository maps it to one of the 27 languages (English when none matches). On
every start, and when the app returns to the foreground after the setting changed, the app applies
it and, signed in, reports it to the server (the same `ReportLanguageAsync` the web picker uses),
so the server's own texts (push notifications, reports, reminders) follow it. The sign-in, sign-up
and device-link pages the app opens in the system browser get the app's language as `applang`, so
they do not fall back to whatever that browser stored.

Native-only surfaces added by this repo follow the same system setting, but they are localised
separately from the web UI:

- **Widgets, Live Activity, Watch app and watch complications** (`native/`): the Swift code uses
  English text as the key (`Text("Today")`, `String(localized: "Break")`), and one string catalog per
  Xcode target carries the translations: `native/ios-liveactivity/Widget/Localizable.xcstrings`,
  `native/watchos-app/Localizable.xcstrings` and `native/watchos-app/Widgets/Localizable.xcstrings`
  (wired into `native/ios-signing/project.yml`). The home screen widgets (`StudyTodayWidget.swift`)
  are translated into all 27 languages, with the plural variants each language needs ("1 day", "2 days",
  "5 days"); the widget extension declares them in `CFBundleLocalizations` there. The Live Activity (the same
  widget catalog), the Watch app, the watch complications and the Siri answers are translated into all 26
  languages too, and their targets (widget extension, App Intents extension, watch app, watch complications)
  declare the 27 languages in `CFBundleLocalizations` in `project.yml`. The shared words (Focus, Break,
  Today, the streak and the minute and hour abbreviations) are the widgets' wording, so the app, the widgets,
  the Live Activity, the Watch and Siri say the same. The translations are machine-made and not reviewed by
  native speakers. `scripts/apple/test_native_languages.py` checks all of it. Simplified Chinese
  (`zh-Hans`) has its native texts like every other language. `NATIVE_TEXTS_PENDING`
  (`scripts/apple/test_localization.py`) is the empty list a newly declared language goes into until its native
  texts exist: the native surfaces show English for a language in it, and the tests ask for its texts once it is
  removed from that list. The widgets map the client's `zh` table to `zh-Hans` (iOS) and to the resource folder
  `values-b+zh+Hans` (Android).
- **Siri and Shortcuts answers** (App Intents): the Siri shortcuts' titles and answers are in
  `native/ios-intents/Localizable.xcstrings` (the App Intents extension, which owns all four shortcuts).
  The Live Activity buttons are in the widget catalog and, for the app process that runs them, in
  `src/StudyLife.App/Platforms/iOS/<language>.lproj/Localizable.strings` (every language except English,
  which is the key). The spoken durations use the widgets' unit abbreviations and the streak answer puts
  the number last ("..., in days: 5"). Siri's spoken trigger phrases: English
  is written inline in `StudyLifeAppShortcuts` (`native/ios-intents/StudyLifeAppShortcuts.swift`) with
  several wordings per shortcut (open focus, streak, today, this week); the other languages Siri supports
  (German, French, Spanish, Italian, Portuguese, Dutch, Danish, Swedish, Finnish, Russian, Simplified Chinese) have
  `native/ios-intents/<language>.lproj/AppShortcuts.strings` next to the provider, in the same bundle,
  keyed by the English phrase. Every phrase contains
  the app name (`${applicationName}`) exactly once. The other 15 languages are not on Siri's language list, so
  they have no phrase file (their Siri answers and titles are translated all the same).
- **Permission prompts, home-screen shortcuts and the calendar file type name**: the 27
  `Platforms/iOS/<language>.lproj/InfoPlist.strings` files.
- **Push fallback text**: `push.fallback.title` and `push.fallback.body` in every
  `Platforms/iOS/<language>.lproj/Localizable.strings` (English included). They are symbolic keys, not
  English sentences: iOS looks the `title-loc-key` and `loc-key` of an end-to-end encrypted push up in the
  main bundle's `Localizable.strings` and shows that neutral text until a notification extension has
  decrypted the payload, or when decryption fails. They are app-only and not part of any extension catalog.
  The same file carries the announcement of a new Live Activity timer phase, `liveactivity.phase.focus.title`,
  `.focus.body`, `liveactivity.phase.break.title` and `.break.body`. The push relay sends only these keys with
  three numeric arguments, passed as strings to title and body alike: `%1$@` is the round, `%2$@` the total
  number of rounds and `%3$@` the minutes of the phase. The titles use none of them and the bodies each exactly
  once (never `%d`), and the minute is written as an abbreviation so that no plural form is needed.
- `scripts/apple/test_localization.py` (CI) checks that every catalog entry has a German translation
  with matching placeholders, that every localised literal in the Swift sources has an entry, that the
  app's `Localizable.strings` equals the extension catalogs, that no German text is left in the views and
  that both push fallback keys and the four phase keys exist in every declared language, with the three
  positional specifiers in the phase bodies.
  `scripts/apple/test_widget_languages.py` checks that every widget text exists in all 27 languages on
  both platforms (iOS catalog and Android resources), with the plural variants each language needs and
  the same placeholders. `scripts/apple/test_native_languages.py` does the same for the share extension, the
  watch, Siri and the Live Activity, and for the two Spotlight texts of the app's `Localizable.strings`
  (`spotlight.note.untitled`, `spotlight.course.description`, read by `SpotlightIndexer.cs`).
  `scripts/apple/test_android_languages.py` checks `Platforms/Android/Resources/values*/strings.xml`: the app
  shortcuts (`xml/shortcuts.xml`), the focus timer notification (`Platforms/Android/NotificationTimerCard.cs`) and the
  notification channels (`NativeBridge.cs`) exist in all 27 languages with the same names and placeholders, the
  shortcut labels fit a launcher, the C# code keeps no text of its own, and the notification uses the words of
  the Live Activity catalog.

The notifications the shell raises itself (stand-up nudge, streak milestone) use the
`NativeNotificationText` table of the Client project. The Android home screen widget
(`Platforms/Android/StudyTodayWidgetProvider.cs`) takes its texts from
`Platforms/Android/Resources/values*/widget_strings.xml` (all 27 languages, plurals included) and shows
the app's language from the snapshot, like the iOS widgets. The widget translations are machine
translations, kept to the wording of the app's own `i18ntext` tables. To add a language, add its
translation to each catalog entry (Xcode: open the catalog and add the language), a `widget_strings.xml`
for it and its file under `Platforms/iOS/<language>.lproj/Localizable.strings`.

## License

Copyright (C) 2026 Lukas Koerber

[AGPL-3.0](LICENSE) — consistent with the main [StudyAtrium](https://github.com/lukislp/studyatrium)
repo, since this app is built directly on top of its (AGPL-3.0) Client project via a project
reference.

The licence covers the code, not the name, icon or App Store listing; see
[TRADEMARKS.md](TRADEMARKS.md).

Music in the demo video above: "Happy Beats & Business Moves Vol. 12" by Sascha Ende
([ende.app](https://ende.app/en/song/12881-happy-beats-business-moves-vol-12)), licensed under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

### What is in the bundle

- **Own code, AGPL-3.0.** The app's C# and Swift code in this repository and the
  `StudyLife.Client` / `StudyLife.Shared` libraries compiled into it from the
  [studyatrium](https://github.com/lukislp/studyatrium) repository (including its `wwwroot`). All of
  it is copyright Lukas Koerber, the sole copyright holder, under AGPL-3.0.
- **Third-party packages.** NuGet packages (the .NET MAUI and ASP.NET Core Blazor libraries under
  MIT, Markdig under BSD-2-Clause), the .NET/Mono runtime (MIT) and the DM Sans / DM Mono web
  fonts (SIL OFL-1.1). There is no GPL, AGPL or LGPL third-party code in the bundle.
- **One file-level copyleft component.** `Toolbelt.Blazor.I18nText` is MPL-2.0. The licence only
  covers that package's own files, which are used unmodified; its source is at
  <https://github.com/jsakamoto/Toolbelt.Blazor.I18nText/>.

[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) lists every third-party package with its
licence, copyright holder and project and carries the licence texts, with the copyright notices
of the MIT/BSD packages printed above the licence text they belong to. It names no versions and no
years, so dependency updates do not touch it. It is generated and ships
inside the app as the raw asset `THIRD-PARTY-NOTICES.md`.

### Licence gate

`scripts/licences/check.py` resolves the NuGet graph of the iOS and Mac Catalyst targets
(`dotnet restore`), reads each package's licence from its `.nuspec` and compares it with
[`scripts/licences/policy.toml`](scripts/licences/policy.toml), the single place that says which
licences are allowed, which families are denied (GPL, AGPL, LGPL) and which packages are
exceptions, each with a written reason. A licence that cannot be read counts as unknown and
fails. The licence is read from the version actually resolved, so a licence change in an update
is caught. The CI job `test-licences` fails on a violation and on a notices file that is out of
date, which means a package was added or removed or its licence, copyright holder or project URL
changed (never a plain version bump or a new copyright year); then regenerate it with `python3 scripts/licences/check.py --update`. The
`dependency-review` check additionally refuses GPL/AGPL/LGPL dependencies on a pull request.

### App Store distribution

The FSF's position is that GPL/AGPL/LGPL-licensed third-party code cannot be distributed through
the App Store. As things stand, the bundle contains AGPL-3.0 code of a single copyright holder
and no GPL/AGPL/LGPL third-party code, plus the MPL-2.0 component above. This section states
facts only; it grants no additional permission.
