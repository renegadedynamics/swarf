#!/usr/bin/env bash
# Starts a published browser build in headless Chrome and makes it evaluate two examples (guide scenes: the bracket's
# fillets and Booleans, and the constrained link's sketch solver), so a build that can't start or model fails CI rather
# than a tester (wrong must be loud). Used by ci.yml and web.yml for every browser build, interpreted or AOT.
#
#   tools/web/check-start.sh <wwwroot> <multithreaded: true|false>
#
# The multithreaded build sometimes hangs as it starts, in headless Chrome at least (docs/web-app.md, "The hang"): a
# fault of its own, which check-fallback.mjs copes with the same way. So for that build a first failure is a warning,
# loud in the run's annotations, and the check runs once more in a fresh Chrome; a second failure fails it. The
# single-threaded build gets one try.
set -u
root=$1
threads=$2
here=$(dirname "$0")
run() { node "$here/guide-screens.mjs" "$root" "${RUNNER_TEMP:-/tmp}/swarf-started" bracket-finished constrained-link; }

run && exit 0
if [ "$threads" != "true" ]; then
  exit 1
fi
note="The multithreaded build's first start failed; trying again in a fresh Chrome. A hang there is its start-up hang (docs/web-app.md)."
if [ -n "${GITHUB_ACTIONS:-}" ]; then echo "::warning title=Multithreaded start-up::$note"; else echo "warn $note"; fi
run
