#!/usr/bin/env bash
# The keys-linux job's checks (start-up design K2, build 6, #421): the Linux
# key store against a real Secret Service, one session per phase, each test
# of SecretServiceJobTests run alone by its full name.
#
#   bash .github/scripts/Test-KeyringOnLinux.sh <phase> <results folder>
#
# Phases:
#   no-bus       DBUS_SESSION_BUS_ADDRESS names a socket where nothing
#                listens, and there is no display to start a bus with:
#                NoSessionBusIsUnreachable.
#   no-provider  a session bus from a configuration with no service folders,
#                so no keyring can be started by name, its socket in a short
#                folder under /tmp: ABusWithoutAProviderIsUnreachable.
#   keyring      a session bus with a throwaway GNOME Keyring, its data
#                folder inside the results folder and its runtime folder (its
#                sockets) a short one under /tmp, unlocked by a password made
#                here, piped in and never printed or kept:
#                TheSecretServiceKeepsAndReturnsTheMasterKey, then
#                ALockedCollectionIsLockedNotNotFound (which locks it).
#
# Each test's results file is read: exactly that test, passed. A filter that
# matches nothing ends with exit code 0, so a renamed test cannot pass here
# unseen. Each outcome is added to <results folder>/summary-lines.md, and the
# script ends with exit code 1, naming the cause, when any test did not pass.
# The tests print what they did (the probe's answer, each answer of the
# keyring, the lengths of secrets, never a secret) in this step's log.
set -euo pipefail

phase="${1:?Usage: Test-KeyringOnLinux.sh no-bus|no-provider|keyring <results folder>}"
out="${2:?Usage: Test-KeyringOnLinux.sh no-bus|no-provider|keyring <results folder>}"
script="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/$(basename "${BASH_SOURCE[0]}")"
project="PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj"
class="PaperRoute.Desktop.Tests.Keys.SecretServiceJobTests"
mkdir -p "$out"

problem() {
  echo "::warning title=Keys on Linux (report-only)::$1"
  echo "- did not work: $1" >> "$out/summary-lines.md"
}

# A folder that will hold Unix sockets, printed with its length. A socket's
# path holds at most 107 characters on Linux, and dbus refuses one over 99
# ("Socket name too long"); the results folder under a runner's workspace is
# already about 80 long. So the sockets go in a short folder made by mktemp,
# and one longer than 80 characters is refused here by name: the sockets
# made in it add at most 16 (/dbus- and ten characters, /keyring/control).
socket_folder() {
  local folder="$1" what="$2"
  echo "$what: $folder (${#folder} characters)"
  if [ "${#folder}" -gt 80 ]; then
    problem "$what, $folder, is ${#folder} characters long, more than 80: a socket in it could pass the limit of a socket's path (99 characters for dbus)."
    return 1
  fi
}

# Runs one test with PAPERROUTE_KEYRING_JOB set to its phase; returns 1 when
# it did not pass.
run_one() {
  local test="$1" job_phase="$2"
  local trx="keys-$job_phase.trx"
  local code=0
  echo "Running $class.$test with PAPERROUTE_KEYRING_JOB=$job_phase"
  # Each keyring call in the test has a limit of two minutes, after which the
  # test fails by name with what it printed. The blame limit is the last
  # resort for anything else that hangs: it stops the test host (no dump),
  # dotnet test still writes the results file, and the next test runs.
  PAPERROUTE_KEYRING_JOB="$job_phase" dotnet test "$project" --configuration Release --no-build \
    --filter "FullyQualifiedName=$class.$test" \
    --blame-hang-timeout 4m --blame-hang-dump-type none \
    --logger "trx;LogFileName=$trx" --logger "console;verbosity=detailed" \
    --results-directory "$out" || code=$?
  local file="$out/$trx"
  if [ ! -f "$file" ]; then
    problem "$test: dotnet test wrote no results file (exit code $code)."
    return 1
  fi
  echo "Results file: $file ($(wc -c < "$file") bytes)"
  local results count outcome
  results="$(grep -o '<UnitTestResult [^>]*>' "$file" || true)"
  count="$(printf '%s\n' "$results" | grep -c 'testName=' || true)"
  if [ "$count" = "0" ] && [ "$code" != "0" ]; then
    problem "$test: the results file holds no result (dotnet test exit code $code): the test host was stopped, probably by the blame limit of 4 minutes after a hang that the test's own limits did not catch; dotnet test's blame lines above name the test that was running."
    return 1
  fi
  if [ "$count" != "1" ]; then
    problem "$test: the results file holds $count results, not 1 (exit code $code). Was the test renamed?"
    return 1
  fi
  if ! printf '%s' "$results" | grep -q "testName=\"$test\""; then
    problem "$test: the one result is for another test."
    return 1
  fi
  outcome="$(printf '%s' "$results" | grep -o 'outcome="[^"]*"' | head -n 1)"
  if [ "$outcome" != 'outcome="Passed"' ]; then
    problem "$test: $outcome (dotnet test exit code $code); what it printed is in this step's log above."
    return 1
  fi
  echo "- passed: $test" >> "$out/summary-lines.md"
  echo "$test passed."
}

case "$phase" in
  no-bus)
    unset DISPLAY WAYLAND_DISPLAY
    nowhere="$out/no-bus-here"
    if [ -e "$nowhere" ]; then
      problem "$nowhere exists, so it cannot stand for a missing bus."
      exit 1
    fi
    export DBUS_SESSION_BUS_ADDRESS="unix:path=$nowhere"
    echo "DBUS_SESSION_BUS_ADDRESS=$DBUS_SESSION_BUS_ADDRESS, where nothing listens; no DISPLAY."
    run_one NoSessionBusIsUnreachable no-bus
    ;;

  no-provider)
    unset DISPLAY WAYLAND_DISPLAY
    busdir="$(mktemp -d /tmp/k2-bus.XXXXXX)"
    socket_folder "$busdir" "The bus's socket folder" || exit 1
    conf="$out/session-without-services.conf"
    # The session bus's own configuration, less its service folders.
    cat > "$conf" <<EOF
<!DOCTYPE busconfig PUBLIC "-//freedesktop//DTD D-Bus Bus Configuration 1.0//EN"
 "http://www.freedesktop.org/standards/dbus/1.0/busconfig.dtd">
<busconfig>
  <type>session</type>
  <listen>unix:dir=$busdir</listen>
  <auth>EXTERNAL</auth>
  <policy context="default">
    <allow send_destination="*" eavesdrop="true"/>
    <allow eavesdrop="true"/>
    <allow own="*"/>
  </policy>
</busconfig>
EOF
    echo "Made $conf: a session bus with no service folders."
    code=0
    dbus-run-session --config-file="$conf" -- bash "$script" no-provider-inside "$out" || code=$?
    rm -rf "$busdir"
    exit "$code"
    ;;

  no-provider-inside)
    echo "Session bus: $DBUS_SESSION_BUS_ADDRESS"
    # gdbus's own failure must not read as "no keyring can be started".
    if ! names="$(gdbus call --session --dest org.freedesktop.DBus --object-path /org/freedesktop/DBus \
        --method org.freedesktop.DBus.ListActivatableNames 2>&1)"; then
      problem "gdbus could not ask the bus which names it can start, so the bus cannot be shown to lack a keyring. gdbus said: $names"
      exit 1
    fi
    echo "Names this bus can start: $names"
    if printf '%s' "$names" | grep -q 'org.freedesktop.secrets'; then
      problem "This bus can start a keyring by name, so it cannot stand for a bus without one."
      exit 1
    fi
    echo "No keyring can be started by name on this bus."
    run_one ABusWithoutAProviderIsUnreachable no-provider
    ;;

  keyring)
    unset DISPLAY WAYLAND_DISPLAY
    mkdir -p "$out/keyring/data"
    runtime="$(mktemp -d /tmp/k2-run.XXXXXX)"
    chmod 700 "$runtime"
    socket_folder "$runtime" "XDG_RUNTIME_DIR, where gnome-keyring makes its sockets" || exit 1
    export XDG_DATA_HOME="$out/keyring/data" XDG_RUNTIME_DIR="$runtime"
    echo "Throwaway keyring folders: XDG_DATA_HOME=$XDG_DATA_HOME, XDG_RUNTIME_DIR=$XDG_RUNTIME_DIR"
    code=0
    dbus-run-session -- bash "$script" keyring-inside "$out" || code=$?
    rm -rf "$runtime"
    exit "$code"
    ;;

  keyring-inside)
    echo "Session bus: $DBUS_SESSION_BUS_ADDRESS"
    # Made here, piped in, never printed or kept: it unlocks only this
    # throwaway keyring, which ends with the step.
    password="$(head -c 24 /dev/urandom | base64 | tr -d '\n')"
    daemon_code=0
    printf '%s' "$password" | gnome-keyring-daemon --unlock --components=secrets > "$out/keyring/daemon.txt" || daemon_code=$?
    unset password
    if [ "$daemon_code" != "0" ]; then
      problem "gnome-keyring-daemon did not start (exit code $daemon_code)."
      echo "It said:"
      cat "$out/keyring/daemon.txt" || true
      exit 1
    fi
    echo "gnome-keyring-daemon started; it said (its folders):"
    cat "$out/keyring/daemon.txt"
    owned=no
    for _ in $(seq 1 40); do
      if gdbus call --session --dest org.freedesktop.DBus --object-path /org/freedesktop/DBus \
          --method org.freedesktop.DBus.NameHasOwner org.freedesktop.secrets | grep -q true; then
        owned=yes
        break
      fi
      sleep 0.25
    done
    if [ "$owned" != yes ]; then
      problem "No Secret Service took its name on the bus within 10 seconds of starting gnome-keyring-daemon."
      exit 1
    fi
    echo "org.freedesktop.secrets has an owner on this bus."
    echo "Keyring files made:"
    ls -lR "$XDG_DATA_HOME" || true
    failed=0
    run_one TheSecretServiceKeepsAndReturnsTheMasterKey keyring || failed=1
    run_one ALockedCollectionIsLockedNotNotFound locked || failed=1
    pkill -f gnome-keyring-daemon || true
    exit "$failed"
    ;;

  *)
    echo "Unknown phase '$phase'. Usage: Test-KeyringOnLinux.sh no-bus|no-provider|keyring <results folder>" >&2
    exit 2
    ;;
esac
