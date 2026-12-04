#!/usr/bin/env bash
# The trimmed web app's check, run on the Mac before each release while GitHub's CI is away (docs/release-0.2.0.md):
#   1. publishes both browser heads trimmed, as CI and the deploy do (the web app, src/Kerf.Swarf.Browser, and the VS Code
#      viewer, src/Kerf.Swarf.Show.Web), and fails on any trim or AOT warning (IL2xxx, IL3xxx): warnings are errors, but
#      a trim warning that reached the build log is said here by name, not only as NETSDK1144;
#   2. publishes the trim probe (Kerf.Swarf.TrimProbe, beside this script) the same way and runs it under Node, so whose
#      fault an exception is (KerfFaults.Whose) is checked as the trimmed build answers it. No test project can run
#      trimmed: xUnit finds its tests by reflection, and dotnet test never trims.
#
#   tools/trim-check/check.sh [--aot] [--threads] [--probe-only]
#
#   --aot         compile ahead of time, as the web app ships (C2); about ten minutes more for the web app.
#   --threads     the multithreaded build (the web app's).
#   --probe-only  skip the two heads: the probe alone, for a change to the classification.
#
# Each of the three starts from a clean obj/ and bin/ of its own (C4: a browser build over one made with other settings
# can fail at start-up), so it deletes theirs. Needs the wasm-tools workload and Node. Writes under $TMPDIR (or /tmp).
# Exits non-zero on any failure.
set -u
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
aot=false
threads=false
heads=true
for arg in "$@"; do
  case "$arg" in
    --aot) aot=true ;;
    --threads) threads=true ;;
    --probe-only) heads=false ;;
    *) echo "unknown option: $arg" >&2; exit 2 ;;
  esac
done

out=$(mktemp -d "${TMPDIR:-/tmp}/swarf-trim-check.XXXXXX")
failed=0

# Publishes a project trimmed; fails on a failed publish or any trim or AOT warning in its log.
publish() {
  local name=$1 project=$2
  local log="$out/$name.log"
  echo "== publishing $project (AOT $aot, threads $threads)"
  # A browser build over an obj/ made with other settings (threads, or AOT) can fail at start-up (C4): each starts clean.
  local dir="$root/$project"
  [ -f "$dir" ] && dir=$(dirname "$dir")
  rm -rf "$dir/obj" "$dir/bin"
  dotnet publish "$root/$project" -c Release -nodeReuse:false -o "$out/$name" \
    -p:RunAOTCompilation=$aot -p:WasmEnableThreads=$threads >"$log" 2>&1
  local code=$?
  # ILLink's and the AOT compiler's codes ("Trim analysis error IL2026", "AOT analysis warning IL3050"), as warnings
  # or as the errors warnings-as-errors makes them.
  local trims
  trims=$(grep -E '(warning|error) IL[23][0-9]{3}' "$log" | sort -u)
  if [ $code -ne 0 ] || [ -n "$trims" ]; then
    echo "FAILED: $project (exit $code); its log: $log"
    [ -n "$trims" ] && echo "$trims"
    grep -E ': error ' "$log" | sort -u | head -20
    failed=1
    return 1
  fi
  echo "ok: $project, with no trim warning"
}

if [ "$heads" = true ]; then
  publish browser src/Kerf.Swarf.Browser
  publish show-web src/Kerf.Swarf.Show.Web
fi

if publish probe tools/trim-check/Kerf.Swarf.TrimProbe.csproj; then
  echo "== running the trim probe under Node"
  probeArgs=()
  [ "$aot" = true ] && probeArgs=(aot)
  node "$here/run.mjs" "$out/probe" "${probeArgs[@]+"${probeArgs[@]}"}"
  code=$?
  if [ $code -ne 0 ]; then
    echo "FAILED: the trim probe (exit $code)"
    failed=1
  fi
fi

if [ $failed -ne 0 ]; then
  echo "trim-check: FAILED (logs in $out)"
  exit 1
fi
echo "trim-check: passed (AOT $aot, threads $threads)"
rm -rf "$out"
