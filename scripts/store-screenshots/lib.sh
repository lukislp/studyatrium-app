#!/usr/bin/env bash
# What the store screenshot scripts share (README "App Store screenshots"): capture.sh (iPhone, iPad, Watch in the
# Simulator) and capture-mac.sh (Mac). Sourced, not run. The caller sets -euo pipefail and, before sourcing,
# LANGUAGE (de|en, default de), SERVER_URL and CA_CERT.
#
# Provides: log, check_size, demo_note_id, the language variables (APPLE_LANGUAGE, APPLE_LOCALE, NOTE_TITLE,
# LANGUAGE_ARGS), STATUS_FILE, wait_for_app_status, STATUS_WAIT_SECONDS, STATUS_TIME, the SCREENS list (screens_init), and
# flatten_shots (alpha removal, run last).
LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

LANGUAGE="${LANGUAGE:-de}"
STATUS_FILE="store-screenshot-status.txt"                   # StoreScreenshotSession.StatusFileName
STATUS_WAIT_SECONDS=180                                     # above the app's own 120 s readiness timeout
# The time of the app's clock (--clock) and of the simulators' status bars, so every "now" in a screenshot agrees.
STATUS_TIME="09:41"

case "$LANGUAGE" in
  de) APPLE_LANGUAGE="de"; APPLE_LOCALE="de_DE"; NOTE_TITLE="Merkzettel Eigenwerte" ;;
  en) APPLE_LANGUAGE="en"; APPLE_LOCALE="en_US"; NOTE_TITLE="Eigenvalues cheat sheet" ;;
  *) echo "::error::LANGUAGE must be de or en, not '$LANGUAGE'"; exit 1 ;;
esac
LANGUAGE_ARGS=(-AppleLanguages "($APPLE_LANGUAGE)" -AppleLocale "$APPLE_LOCALE")

log() { echo "[store-screenshots] $*"; }

check_size() {
  local file="$1" expected="$2" size
  size="$(sips -g pixelWidth -g pixelHeight "$file" | awk '/pixelWidth/ {w=$2} /pixelHeight/ {h=$2} END {print w "x" h}')"
  [ "$size" = "$expected" ] || echo "::warning::$file is $size, App Store Connect expects $expected for this display size" >&2
  echo "$size"
}

# Waits for the status file the app writes once the page is signed in, on the right route and done loading
# (StoreScreenshotSession). <reader> is a function that prints the file's content, if there is one, for <argument>
# (a simulator, or nothing on the Mac). Prints "ready ...", "timeout ..." or "no-status".
wait_for_app_status() {
  local reader="$1" argument="${2:-}" waited=0 status
  while [ "$waited" -lt "$STATUS_WAIT_SECONDS" ]; do
    status="$("$reader" "$argument")"
    if [ -n "$status" ]; then
      echo "$status"
      return 0
    fi
    sleep 2
    waited=$((waited + 2))
  done
  echo "no-status"
}

# The id of the demo note shown on the notes screenshot, asked from the demo server (the ids change with every
# reseed). Signs in through the demo login the app itself uses; nothing else is involved. Empty when not found.
demo_note_id() {
  python3 - "$SERVER_URL" "$CA_CERT" "$NOTE_TITLE" <<'PY'
import json, ssl, sys, urllib.request
server, ca, title = sys.argv[1].rstrip("/"), sys.argv[2], sys.argv[3]
context = ssl.create_default_context(cafile=ca)
def call(path, method="GET", token=None):
    request = urllib.request.Request(server + path, method=method, data=b"" if method == "POST" else None)
    if token:
        request.add_header("X-Session-Token", token)
    with urllib.request.urlopen(request, context=context, timeout=30) as response:
        return json.load(response)
try:
    token = call("/api/auth/demo-login", "POST")["token"]
    print(next((n["id"] for n in call("/api/notes", token=token) if n.get("title") == title), ""))
except Exception as error:
    print(f"demo note lookup failed: {error}", file=sys.stderr)
    print("")
PY
}

# Fills SCREENS with "<name> <route>" per screen; the route is what the app's router knows (StudyLife.Client/Pages).
# The notes screen opens the demo note next to the list (its id is looked up on the server).
screens_init() {
  local note_id notes_route
  note_id="$(demo_note_id)"
  if [ -n "$note_id" ]; then
    notes_route="/notes?note=$note_id"
  else
    echo "::warning::the demo note '$NOTE_TITLE' was not found; the notes screenshot shows the list only"
    notes_route="/notes"
  fi
  SCREENS=(
    "01-dashboard /"
    "02-calendar /calendar"
    "03-focus /focus"
    "04-notes $notes_route"
    "05-statistics /auswertung"
  )
}

# App Store Connect rejects screenshots with an alpha channel, and the system tools write RGBA PNGs.
# flatten-png.swift redraws every image onto an opaque background (black for dark, white for light; the captures
# are opaque anyway) and writes it back as RGB. sips then confirms that no image has an alpha channel left.
# Arguments: appearance, files. Prints the failures to stderr and returns how many images failed.
flatten_shots() {
  local appearance="$1" failed=0 file
  shift
  xcrun swift "$LIB_DIR/flatten-png.swift" "$appearance" "$@" \
    || { echo "::error::could not remove the alpha channel from the screenshots"; failed=$((failed + 1)); }
  for file in "$@"; do
    if sips -g hasAlpha "$file" | grep -q 'hasAlpha: yes'; then
      echo "::error::$file still has an alpha channel"
      failed=$((failed + 1))
    fi
  done
  log "$# screenshot(s) flattened to RGB without alpha"
  return "$failed"
}
