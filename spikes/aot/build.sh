#!/bin/bash
# build.sh <name> <threads true|false> <aot true|false> [extra msbuild args...]
# A clean clone of the spike branch, published in Release, timed; then sizes.
set -u
name=$1; threads=$2; aot=$3; shift 3
S=/private/tmp/claude-501/-Users-jon-source-swarf/6630cf76-3c34-4555-878c-c0347df9ddd5/scratchpad
src=/Users/jon/source/swarf/.claude/worktrees/agent-a710636b780b7ea4b
dir=$S/builds/$name
rm -rf "$dir"
mkdir -p "$S/builds"
git clone -q --branch spike/browser-aot "$src" "$dir"
cd "$dir"
start=$(date +%s)
dotnet publish src/Kerf.Swarf.Browser -c Release -o out -p:WasmEnableThreads=$threads -p:RunAOTCompilation=$aot "$@" > publish.log 2>&1
code=$?
end=$(date +%s)
fw=out/wwwroot/_framework
echo "$name exit=$code seconds=$((end-start))" | tee result.txt
echo "brotli=$(cat $fw/*.br 2>/dev/null | wc -c)" | tee -a result.txt
echo "uncompressed=$(find $fw -type f ! -name '*.br' ! -name '*.gz' -exec cat {} + | wc -c)" | tee -a result.txt
ls -S $fw/*.br | head -8 | while read f; do echo "  $(wc -c < $f) $(basename $f)"; done | tee -a result.txt
grep -E "warning|error" publish.log | grep -v "^\s*$" | sort -u | head -40 > warnings.txt
echo "warnings: $(wc -l < warnings.txt)" | tee -a result.txt
