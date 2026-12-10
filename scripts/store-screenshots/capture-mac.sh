#!/usr/bin/env bash
# App Store screenshots of the Mac app (Mac Catalyst) on the runner itself (README "App Store screenshots").
#
# Expects a StudyAtrium server in demo mode at SERVER_URL whose TLS certificate chains to CA_CERT, seeded in
# LANGUAGE and for the time STATUS_TIME (demo-server.sh), and the Mac app built with -p:StoreScreenshots=true and
# signed ad hoc (build-mac.sh) at APP_PATH. There is no simulator: the app is started as a normal Mac app, once per
# screen, with the same screenshot arguments as on iOS (system and app language, --store-screenshots, --route,
# --clock) plus --window, which sets the size of its window. The app writes the same status file into its sandbox
# container once the page is signed in, on the right route and done loading; only then is its window captured.
#
# The window: the Mac App Store wants 16:10 images of 2880x1800 (also accepted: 2560x1600, 1440x900, 1280x800).
# The whole window, title bar included, is made 1440x900 Mac points; on a Retina display that is 2880x1800 pixels.
# The app is drawn at 77 % on a Mac (Mac Catalyst scaling) and the title bar is no part of the window's content,
# so the first launch measures both and the launches that follow use the corrected content size (calibrate_window).
# The window is captured by its id (`screencapture -l`, no shadow) with mac-window.swift's help. On a display
# without 2x backing the image would only be 1440x900 pixels; it is kept at that accepted size instead of being
# scaled up, because scaled-up text is not what a store listing should show.
#
# The demo server's CA is trusted in the Mac's keychain for the run (the app's transport security stays untouched)
# and removed at the end. Appearance: the app follows the system, so dark is set as the Mac's interface style for
# the run (and passed to the process as -AppleInterfaceStyle), light is the Mac's own default.
#
# Output: OUT_DIR/mac/<nn>-<screen>.png, plus OUT_DIR/logs/ with the app's console output.
# Environment: APP_PATH, SERVER_URL, CA_CERT, OUT_DIR (required), LANGUAGE (de|en, default de),
# APPEARANCE (dark|light, default dark).
set -euo pipefail

: "${APP_PATH:?Mac Catalyst .app bundle}" "${SERVER_URL:?server address}" "${CA_CERT:?CA certificate (PEM)}" "${OUT_DIR:?output folder}"
APPEARANCE="${APPEARANCE:-dark}"
LANGUAGE="${LANGUAGE:-de}"
# shellcheck source=lib.sh
source "$(dirname "$0")/lib.sh"
BUNDLE_ID="app.studylife.mobile"
FOLDER="mac"
WINDOW_POINTS_W=1440   # the window in Mac points, title bar included; 16:10
WINDOW_POINTS_H=900
SIZE_TOLERANCE=4       # pixels the window may be off before it is a warning; the image is then resampled to the exact size

# The title bar belongs to the system and takes the Mac's appearance when the process starts, so the user's own
# setting is switched for the run (put back by cleanup); the argument is for the app's web content.
PREVIOUS_STYLE="$(defaults read -g AppleInterfaceStyle 2>/dev/null || true)"
case "$APPEARANCE" in
  dark) APPEARANCE_ARGS=(-AppleInterfaceStyle Dark); defaults write -g AppleInterfaceStyle -string Dark ;;
  light) APPEARANCE_ARGS=(); defaults delete -g AppleInterfaceStyle >/dev/null 2>&1 || true ;;
  *) echo "::error::APPEARANCE must be dark or light, not '$APPEARANCE'"; exit 1 ;;
esac

CONTAINER="$HOME/Library/Containers/$BUNDLE_ID"
HELPER="$OUT_DIR/logs/mac-window"
failures=0

app_pids() { pgrep -f "$APP_PATH/Contents/MacOS/" || true; }

stop_app() {
  local pids waited=0
  pids="$(app_pids)"
  [ -z "$pids" ] && return 0
  # shellcheck disable=SC2086
  kill $pids 2>/dev/null || true
  while [ -n "$(app_pids)" ] && [ "$waited" -lt 20 ]; do sleep 0.5; waited=$((waited + 1)); done
  # shellcheck disable=SC2046
  [ -z "$(app_pids)" ] || kill -9 $(app_pids) 2>/dev/null || true
}

read_status() { [ ! -d "$CONTAINER" ] || find "$CONTAINER" -name "$STATUS_FILE" -exec cat {} \; 2>/dev/null | head -n 1; }
clear_status() { [ ! -d "$CONTAINER" ] || find "$CONTAINER" -name "$STATUS_FILE" -delete 2>/dev/null || true; }

trust_ca() {
  if sudo -n true >/dev/null 2>&1; then
    sudo -n security add-trusted-cert -d -r trustRoot -k /Library/Keychains/System.keychain "$CA_CERT"
  else
    security add-trusted-cert -r trustRoot -k "$HOME/Library/Keychains/login.keychain-db" "$CA_CERT"
  fi
}

# Runs a command for at most <seconds>: security(1) can wait for an authorisation dialog nobody can answer on a runner
# (the removal of a trust setting did, and held the job for its whole timeout).
bounded() {
  local seconds="$1" pid waited=0
  shift
  "$@" >/dev/null 2>&1 &
  pid=$!
  while kill -0 "$pid" 2>/dev/null && [ "$waited" -lt "$seconds" ]; do sleep 1; waited=$((waited + 1)); done
  if kill -0 "$pid" 2>/dev/null; then
    kill -9 "$pid" 2>/dev/null || true
    log "cleanup: '$*' did not finish within ${seconds} s, left as it is"
  fi
  wait "$pid" 2>/dev/null || true
}

cleanup() {
  stop_app
  if [ -n "$PREVIOUS_STYLE" ]; then
    defaults write -g AppleInterfaceStyle -string "$PREVIOUS_STYLE"
  else
    defaults delete -g AppleInterfaceStyle >/dev/null 2>&1 || true
  fi
  if sudo -n true >/dev/null 2>&1; then
    bounded 20 sudo -n security remove-trusted-cert -d "$CA_CERT"
    bounded 20 sudo -n security delete-certificate -c "StudyAtrium store screenshots throwaway CA" /Library/Keychains/System.keychain
  else
    bounded 20 security remove-trusted-cert "$CA_CERT"
  fi
  log "cleanup done"
}

# Starts the app (a new instance, through Launch Services like a double click) for one route with a window of the
# given content size ("WIDTHxHEIGHT" in UIKit points, --window) and sets APP_PID. The console output of the
# app goes to the log file.
launch_app() {
  local route="$1" scene="$2" log_file="$3" waited=0
  stop_app
  clear_status
  : > "$log_file"
  open -n -a "$APP_PATH" --stdout "$log_file" --stderr "$log_file" --args \
    "${LANGUAGE_ARGS[@]}" "${APPEARANCE_ARGS[@]}" \
    --store-screenshots "$SERVER_URL" --route "$route" --clock "$STATUS_TIME" --window "$scene"
  while [ -z "$(app_pids)" ] && [ "$waited" -lt 60 ]; do sleep 0.5; waited=$((waited + 1)); done
  APP_PID="$(app_pids | head -n 1)"
  [ -n "$APP_PID" ] || { echo "::error::the Mac app did not start ($log_file)"; return 1; }
}

# The window's "<id> <x> <y> <width> <height>" (Mac points), or nothing when it never showed.
window_of_app() { "$HELPER" window "$APP_PID" 60 || true; }

# Measures how the window relates to the content size the app is given and sets SCENE_WIDTH x SCENE_HEIGHT so that
# the whole window comes out WINDOW_POINTS_W x WINDOW_POINTS_H: the first launch asks for a content size that is
# a guess (77 % scaling, no title bar), reads the window it got and works out the real scale and title bar height.
calibrate_window() {
  local guess_w guess_h window w h
  guess_w=$(( WINDOW_POINTS_W * 100 / 77 ))
  guess_h=$(( WINDOW_POINTS_H * 100 / 77 ))
  launch_app "/" "${guess_w}x${guess_h}" "$OUT_DIR/logs/$FOLDER-calibration.log" || return 1
  window="$(window_of_app)"
  stop_app
  [ -n "$window" ] || { echo "::error::no Mac window to measure (see logs/$FOLDER-calibration.log)"; return 1; }
  read -r _ _ _ w h <<<"$window"
  log "calibration: asked for ${guess_w}x${guess_h}, the window is ${w}x${h} Mac points"
  read -r SCENE_WIDTH SCENE_HEIGHT <<<"$(awk -v gw="$guess_w" -v gh="$guess_h" -v w="$w" -v h="$h" \
    -v tw="$WINDOW_POINTS_W" -v th="$WINDOW_POINTS_H" 'BEGIN {
      scale = w / gw; chrome = h - gh * scale
      printf "%d %d\n", tw / scale + 0.5, (th - chrome) / scale + 0.5 }')"
  log "content size for a ${WINDOW_POINTS_W}x${WINDOW_POINTS_H} window: ${SCENE_WIDTH}x${SCENE_HEIGHT}"
}

mkdir -p "$OUT_DIR/logs" "$OUT_DIR/$FOLDER"
xcrun swiftc -O -o "$HELPER" "$(dirname "$0")/mac-window.swift"

display_facts="$("$HELPER" display)"
backing="${display_facts#backing=}"; backing="${backing%% *}"
EXPECTED_W=$(( WINDOW_POINTS_W * backing ))
EXPECTED_H=$(( WINDOW_POINTS_H * backing ))
log "language: $LANGUAGE ($APPLE_LOCALE), appearance: $APPEARANCE; display: $display_facts"
[ "$backing" = 2 ] || echo "::warning::the display has no 2x backing, the Mac screenshots are ${EXPECTED_W}x${EXPECTED_H} (accepted, but not the preferred 2880x1800)"

screens_init
trap cleanup EXIT
log "trusting the demo CA"
trust_ca
calibrate_window || exit 1

for screen in "${SCREENS[@]}"; do
  read -r shot route <<<"$screen"
  # A second start when the first did not report ready: the very first start can end on the sign-in page, see capture.sh.
  for attempt in 1 2; do
    launch_app "$route" "${SCENE_WIDTH}x${SCENE_HEIGHT}" "$OUT_DIR/logs/$FOLDER-$shot-$attempt.log" || { status="no-status"; break; }
    status="$(wait_for_app_status read_status)"
    case "$status" in
      ready*) break ;;
    esac
    if [ "$attempt" = 1 ]; then log "$FOLDER/$shot: $status, starting the app again"; fi
  done
  case "$status" in
    ready*) ;;
    timeout*) echo "::warning::$FOLDER/$shot: the page did not settle within the app's timeout ($status); captured anyway, check it" ;;
    *)
      echo "::error::$FOLDER/$shot: the app never reported a status (see logs/$FOLDER-$shot-*.log)"
      failures=$((failures + 1))
      continue
      ;;
  esac
  # Let the last transition (page fade, chart animation) finish.
  sleep 2
  window="$(window_of_app)"
  if [ -z "$window" ]; then
    echo "::error::$FOLDER/$shot: no window to capture"
    failures=$((failures + 1))
    continue
  fi
  read -r window_id _ _ w h <<<"$window"
  file="$OUT_DIR/$FOLDER/$shot.png"
  screencapture -o -x -l "$window_id" "$file"
  size="$(check_size "$file" "${EXPECTED_W}x${EXPECTED_H}" 2>/dev/null)"
  if [ "$size" != "${EXPECTED_W}x${EXPECTED_H}" ]; then
    pw="${size%x*}"; ph="${size#*x}"
    if [ "$pw" -ge $((EXPECTED_W - SIZE_TOLERANCE * backing)) ] && [ "$pw" -le $((EXPECTED_W + SIZE_TOLERANCE * backing)) ] \
      && [ "$ph" -ge $((EXPECTED_H - SIZE_TOLERANCE * backing)) ] && [ "$ph" -le $((EXPECTED_H + SIZE_TOLERANCE * backing)) ]; then
      sips -z "$EXPECTED_H" "$EXPECTED_W" "$file" >/dev/null
      log "$FOLDER/$shot: window was ${w}x${h} points ($size px), resampled to ${EXPECTED_W}x${EXPECTED_H}"
    else
      echo "::error::$FOLDER/$shot: the window is ${w}x${h} points ($size px), far from ${EXPECTED_W}x${EXPECTED_H}"
      failures=$((failures + 1))
    fi
  fi
  log "$FOLDER/$shot.png ($(check_size "$file" "${EXPECTED_W}x${EXPECTED_H}"), $status)"
  stop_app
done

shopt -s nullglob
shots=("$OUT_DIR/$FOLDER"/[0-9][0-9]-*.png)
shopt -u nullglob
log "removing the alpha channel"
if [ "${#shots[@]}" -gt 0 ]; then
  flatten_shots "$APPEARANCE" "${shots[@]}" || failures=$((failures + $?))
fi

if [ "$failures" -gt 0 ]; then
  echo "::error::$failures Mac screenshot(s) failed"
  exit 1
fi
