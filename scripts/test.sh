#!/usr/bin/env bash
# Builds once, then runs independent test groups side by side.
cd "$(dirname "$0")/.." && DN="${DOTNET:-dotnet}"
native=artifacts/native/Release/native_tests.exe # built by scripts/build.ps1
"$DN" build Trainer.sln -v q -nologo || exit 1
out=$(mktemp -d); status=0
run() { "$DN" test "tests/$2" --no-build --nologo --filter "$3" > "$out/$1.txt" 2>&1; }
run unit Unit "FullyQualifiedName~Trainer" & p1=$!
run integration Integration "FullyQualifiedName~Live" & p4=$!
run reference VisualRegression "FullyQualifiedName~Matches" & p2=$!
run captures VisualRegression "FullyQualifiedName~Captures|FullyQualifiedName~reflection|FullyQualifiedName~Cover_|FullyQualifiedName~picture|FullyQualifiedName~Font|FullyQualifiedName~languages|FullyQualifiedName~Action" & p3=$!
if [ -x $native ]; then $native > "$out/native.txt" 2>&1 & else echo "SKIPPED: run scripts/build.ps1 first" > "$out/native.txt" & fi; p5=$!
for p in $p1 $p2 $p3 $p4 $p5; do wait "$p" || status=1; done
for f in "$out"/*.txt; do echo "== $(basename "$f" .txt)"; if [ $status = 0 ]; then tail -1 "$f"; else grep -vE '^\s*(em|at) ' "$f" | tail -20; fi; done
for f in artifacts/visual/report-*.txt; do echo "$(basename "$f"): $(cat "$f")"; done
exit $status
