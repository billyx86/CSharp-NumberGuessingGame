#!/bin/sh
# run-tests.sh — local build + test runner for Linux/macOS (issue #13).
#
# Does EXACTLY what .github/workflows/ci.yml does, so a contributor on a
# Unix box can run the same pipeline locally instead of only in CI:
#
#   sh run-tests.sh        # compile game + tests, run the unit suite, run the smoke tests
#
# Exit code 0 = all green, non-zero = a step failed.
#
# Requires the Mono toolchain (mcs + mono), as in CI:
#   sudo apt-get install -y mono-complete
#
# Windows: see run-tests.ps1 (MSBuild / Visual Studio). The Makefile in the
# repo root is a thin wrapper around this script (`make test`).

set -u

# Run from the repo root no matter where it is invoked from.
cd "$(dirname "$0")" || exit 1

GAME_SOURCES="BasicGuessingGame/Program.cs BasicGuessingGame/GameEngine.cs"
TEST_SOURCES="BasicGuessingGame.Tests/GameEngineTests.cs BasicGuessingGame/GameEngine.cs"
GAME_BIN="BasicGuessingGame/bin/Guess.exe"
TEST_BIN="BasicGuessingGame.Tests/bin/GameEngineTests.exe"

step() { printf '\n==> %s\n' "$1"; }
fail() { printf 'FAIL: %s\n' "$1" >&2; exit 1; }

command -v mcs  >/dev/null 2>&1 || fail "mcs (Mono) not found — install mono-complete"
command -v mono >/dev/null 2>&1 || fail "mono not found — install mono-complete"

# ---- 0. Toolchain lockstep guard (issue #31) -----------------------------
# Keep Makefile, run-tests.sh, .github/workflows/ci.yml, and run-tests.ps1
# in lockstep on the Mono/net472 + MSBuild/net472 toolchain (not dotnet SDK)
# and identical source-file lists.
step "Toolchain guard: Makefile / run-tests.sh / ci.yml / run-tests.ps1 lockstep (issue #31)"
MAKEFILE_FILE="${MAKEFILE_PATH:-Makefile}"
CI_FILE=".github/workflows/ci.yml"
PS1_FILE="run-tests.ps1"
SH_FILE="run-tests.sh"
EXPECTED_GAME_SRCS="BasicGuessingGame/Program.cs BasicGuessingGame/GameEngine.cs"
EXPECTED_TEST_SRCS="BasicGuessingGame.Tests/GameEngineTests.cs BasicGuessingGame/GameEngine.cs"

# (a) Makefile: source lists, mcs in build (not dotnet), sh run-tests.sh in test
MK_GAME_SRCS=$(awk -F':=' '/^GAME_SOURCES[[:space:]]*:=/{gsub(/^[[:space:]]+|[[:space:]]+$/, "", $2); print $2}' "$MAKEFILE_FILE")
[ "$MK_GAME_SRCS" = "$EXPECTED_GAME_SRCS" ] || fail "toolchain guard: $MAKEFILE_FILE GAME_SOURCES drifted (got '$MK_GAME_SRCS', want '$EXPECTED_GAME_SRCS')"
MK_TEST_SRCS=$(awk -F':=' '/^TEST_SOURCES[[:space:]]*:=/{gsub(/^[[:space:]]+|[[:space:]]+$/, "", $2); print $2}' "$MAKEFILE_FILE")
[ "$MK_TEST_SRCS" = "$EXPECTED_TEST_SRCS" ] || fail "toolchain guard: $MAKEFILE_FILE TEST_SOURCES drifted (got '$MK_TEST_SRCS', want '$EXPECTED_TEST_SRCS')"
MK_BUILD_RECIPE=$(awk '/^build:/{in_t=1; next} in_t && /^\t/{print; next} in_t{exit}' "$MAKEFILE_FILE")
printf '%s\n' "$MK_BUILD_RECIPE" | grep -Fq 'mcs -warn:4 -out:BasicGuessingGame/bin/Guess.exe $(GAME_SOURCES)' || fail "toolchain guard: $MAKEFILE_FILE build target missing mcs game compile"
printf '%s\n' "$MK_BUILD_RECIPE" | grep -Fq 'mcs -warn:4 -out:BasicGuessingGame.Tests/bin/GameEngineTests.exe $(TEST_SOURCES)' || fail "toolchain guard: $MAKEFILE_FILE build target missing mcs test compile"
! printf '%s\n' "$MK_BUILD_RECIPE" | grep -Eq '(^|[[:space:]])dotnet([[:space:]]|$)' || fail "toolchain guard: $MAKEFILE_FILE build target invokes dotnet (expected mcs)"
MK_TEST_RECIPE=$(awk '/^test:/{in_t=1; next} in_t && /^\t/{print; next} in_t{exit}' "$MAKEFILE_FILE")
printf '%s\n' "$MK_TEST_RECIPE" | grep -Eq '^[[:space:]]*sh run-tests\.sh([[:space:]]|$)' || fail "toolchain guard: $MAKEFILE_FILE test target must call 'sh run-tests.sh'"
! printf '%s\n' "$MK_TEST_RECIPE" | grep -Eq '(^|[[:space:]])dotnet([[:space:]]|$)' || fail "toolchain guard: $MAKEFILE_FILE test target invokes dotnet (expected sh run-tests.sh)"

# (b) run-tests.sh: source lists and mcs compile lines
SH_GAME_SRCS=$(sed -n 's/^GAME_SOURCES="\(.*\)"$/\1/p' "$SH_FILE")
[ "$SH_GAME_SRCS" = "$EXPECTED_GAME_SRCS" ] || fail "toolchain guard: $SH_FILE GAME_SOURCES drifted (got '$SH_GAME_SRCS', want '$EXPECTED_GAME_SRCS')"
SH_TEST_SRCS=$(sed -n 's/^TEST_SOURCES="\(.*\)"$/\1/p' "$SH_FILE")
[ "$SH_TEST_SRCS" = "$EXPECTED_TEST_SRCS" ] || fail "toolchain guard: $SH_FILE TEST_SOURCES drifted (got '$SH_TEST_SRCS', want '$EXPECTED_TEST_SRCS')"
grep -Eq '^mcs -warn:4 -out:"\$GAME_BIN" \$GAME_SOURCES' "$SH_FILE" || fail "toolchain guard: $SH_FILE missing mcs game compile line"
grep -Eq '^mcs -warn:4 -out:"\$TEST_BIN" \$TEST_SOURCES' "$SH_FILE" || fail "toolchain guard: $SH_FILE missing mcs test compile line"
! grep -Eq '^[[:space:]]*dotnet([[:space:]]|$)' "$SH_FILE" || fail "toolchain guard: $SH_FILE invokes dotnet"

# (c) .github/workflows/ci.yml: Linux mcs compile lines + Windows MSBuild
CI_JOINED=$(awk '/\\$/{sub(/\\$/, ""); printf "%s ", $0; next} {print}' "$CI_FILE" | awk '{gsub(/[[:space:]]+/, " "); sub(/^ /, ""); sub(/ $/, ""); print}')
printf '%s\n' "$CI_JOINED" | grep -Fxq "mcs -warn:4 -out:BasicGuessingGame/bin/Guess.exe $EXPECTED_GAME_SRCS" || fail "toolchain guard: $CI_FILE game compile drifted"
printf '%s\n' "$CI_JOINED" | grep -Fxq "mcs -warn:4 -out:BasicGuessingGame.Tests/bin/GameEngineTests.exe $EXPECTED_TEST_SRCS" || fail "toolchain guard: $CI_FILE test compile drifted"
grep -Eq '^[[:space:]]*& \$msbuild BasicGuessingGame\.sln' "$CI_FILE" || fail "toolchain guard: $CI_FILE Windows job missing MSBuild solution build"
! grep -Eq '^[[:space:]]*(run:[[:space:]]*)?dotnet([[:space:]]|$)' "$CI_FILE" || fail "toolchain guard: $CI_FILE invokes dotnet"

# (d) run-tests.ps1 + csproj files: MSBuild net472 + matching sources
grep -Eq '^[[:space:]]*& \$msbuild BasicGuessingGame\.sln' "$PS1_FILE" || fail "toolchain guard: $PS1_FILE missing MSBuild solution build"
! grep -Eq '^[[:space:]]*(&[[:space:]]*)?dotnet([[:space:]]|$)' "$PS1_FILE" || fail "toolchain guard: $PS1_FILE invokes dotnet"
grep -Fq '<TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>' BasicGuessingGame/BasicGuessingGame.csproj || fail "toolchain guard: game csproj not targeting net472"
grep -Fq '<Compile Include="Program.cs" />' BasicGuessingGame/BasicGuessingGame.csproj || fail "toolchain guard: game csproj missing Program.cs"
grep -Fq '<Compile Include="GameEngine.cs" />' BasicGuessingGame/BasicGuessingGame.csproj || fail "toolchain guard: game csproj missing GameEngine.cs"
grep -Fq '<TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>' BasicGuessingGame.Tests/BasicGuessingGame.Tests.csproj || fail "toolchain guard: test csproj not targeting net472"
grep -Fq '<Compile Include="GameEngineTests.cs" />' BasicGuessingGame.Tests/BasicGuessingGame.Tests.csproj || fail "toolchain guard: test csproj missing GameEngineTests.cs"
grep -Fq '<Compile Include="..\BasicGuessingGame\GameEngine.cs"' BasicGuessingGame.Tests/BasicGuessingGame.Tests.csproj || fail "toolchain guard: test csproj missing GameEngine.cs"

echo "Toolchain guard OK"

# ---- 1. Compile ----------------------------------------------------------
step "Compile game (mcs -warn:4)"
mkdir -p BasicGuessingGame/bin
mcs -warn:4 -out:"$GAME_BIN" $GAME_SOURCES || fail "game compile"

step "Compile tests (mcs -warn:4)"
mkdir -p BasicGuessingGame.Tests/bin
mcs -warn:4 -out:"$TEST_BIN" $TEST_SOURCES || fail "test compile"

# ---- 2. Unit tests -------------------------------------------------------
step "Unit tests (deterministic via injected seed)"
mono "$TEST_BIN" || fail "unit tests"

# ---- 3. Smoke tests (mirror CI) -----------------------------------------
step "Smoke: invalid input is not silently treated as 0"
printf 'abc\n' | mono "$GAME_BIN" | grep -q 'Invalid number' || fail "invalid input"

step "Smoke: EOF exits cleanly"
printf '' | mono "$GAME_BIN" | grep -q 'Input closed. Goodbye!' || fail "EOF"

step "Smoke: guaranteed win (0-99, limit 200)"
OUT=$(seq 0 99 | mono "$GAME_BIN" 200)
echo "$OUT" | grep -q 'Correct! You have guessed the number.' || fail "guaranteed win"

step "Smoke: high out-of-range guess is rejected, not 'too high'"
OUT=$(printf '150\n' | mono "$GAME_BIN" 50)
echo "$OUT" | grep -q 'Please enter a number between 0 and 99' || fail "high oob message"
! echo "$OUT" | grep -q 'too high' || fail "high oob was played as 'too high'"

step "Smoke: low out-of-range guess is rejected, not 'too low'"
OUT=$(printf '%s\n' '-5' | mono "$GAME_BIN" 50)
echo "$OUT" | grep -q 'Please enter a number between 0 and 99' || fail "low oob message"
! echo "$OUT" | grep -q 'too low' || fail "low oob was played as 'too low'"

step "Smoke: player can lose when the guess limit is hit"
found=0
for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
  OUT=$(printf '0\n1\n2\n' | mono "$GAME_BIN" 3)
  if echo "$OUT" | grep -q 'ran out of guesses'; then
    echo "Observed the loss path on attempt $i"
    echo "$OUT" | grep -q 'The number was' || fail "loss did not reveal the number"
    found=1
    break
  fi
done
[ "$found" -eq 1 ] || fail "loss path not observed in 20 attempts"

step "Smoke: seeded round is deterministic (guaranteed loss, secret 24)"
OUT=$(printf '0\n1\n2\n' | mono "$GAME_BIN" 3 1)
echo "$OUT" | grep -q 'ran out of guesses' || fail "seeded loss"
echo "$OUT" | grep -q 'The number was 24' || fail "seeded secret is 24"

step "Smoke: seeded round is deterministic (guaranteed win on one guess)"
OUT=$(printf '24\n' | mono "$GAME_BIN" 10 1)
echo "$OUT" | grep -q 'Correct! You have guessed the number.' || fail "seeded win"

step "Smoke: seeded custom range (issue #12: [min] [max], seed 1, 10-50, secret 20)"
OUT=$(printf '20\n' | mono "$GAME_BIN" 10 1 10 50)
echo "$OUT" | grep -q 'between 10-50' || fail "custom range banner"
echo "$OUT" | grep -q 'Correct! You have guessed the number.' || fail "custom range win"

step "Smoke: invalid guess limit falls back to 10 and says so"
OUT=$(printf '' | mono "$GAME_BIN" abc)
echo "$OUT" | grep -q 'is not a valid guess limit' || fail "invalid limit message"
echo "$OUT" | grep -q 'You have 10 guesses' || fail "invalid limit fell back to 10"

step "Smoke: guess limit above the cap is clamped to 100 and says so"
OUT=$(printf '' | mono "$GAME_BIN" 999999999)
echo "$OUT" | grep -q 'above the maximum of 100' || fail "clamp message"
echo "$OUT" | grep -q 'You have 100 guesses' || fail "limit clamped to 100"

step "Smoke: play-again prompt appears after a win"
OUT=$(seq 0 99 | mono "$GAME_BIN" 200)
echo "$OUT" | grep -q 'Play again? (y/n)' || fail "play again"

step "Smoke: exit codes surface the session outcome (issue #17)"
TMPIN="$(mktemp)"
# Win -> 0 (guessing 0-99 with limit 200 always wins)
seq 0 99 > "$TMPIN"
mono "$GAME_BIN" 200 < "$TMPIN" >/dev/null
test $? -eq 0 || fail "win exit code (want 0)"
# Ran out of guesses -> 1 (seeded round, secret 24, guesses 0/1/2)
printf '0\n1\n2\n' > "$TMPIN"
mono "$GAME_BIN" 3 1 < "$TMPIN" >/dev/null
test $? -eq 1 || fail "loss exit code (want 1)"
# Aborted (EOF before any round) -> 2
: > "$TMPIN"
mono "$GAME_BIN" < "$TMPIN" >/dev/null
test $? -eq 2 || fail "abort exit code (want 2)"
# Help -> 3
mono "$GAME_BIN" -h >/dev/null
test $? -eq 3 || fail "help exit code (want 3)"

step "Smoke: extra positional args are announced (issue #18)"
# Still the same (now empty) temp file = immediate EOF.
OUT=$(mono "$GAME_BIN" 10 1 10 50 999 < "$TMPIN")
rm -f "$TMPIN"
echo "$OUT" | grep -q 'Ignoring extra argument "999"' || fail "extra-arg notice"
echo "$OUT" | grep -q 'between 10-50' || fail "range still in effect"

step "Smoke: Windows-console help idioms print usage and exit 3 (issue #20)"
for FLAG in '/?' '/help' '-help' 'help'; do
  OUT=$(mono "$GAME_BIN" "$FLAG")
  code=$?
  echo "$OUT" | grep -q 'Usage: Guess.exe' || fail "$FLAG: usage text missing"
  ! echo "$OUT" | grep -q 'not a valid guess limit' || fail "$FLAG: treated as a guess limit"
  ! echo "$OUT" | grep -q 'Guess a number' || fail "$FLAG: started a round"
  [ "$code" -eq 3 ] || fail "$FLAG: want exit 3, got $code"
  echo "$FLAG: usage + exit 3 OK"
done

step "Smoke: in-round help/? prints a reminder and does not consume a guess (issue #23)"
# Seed 1 -> secret 24, limit 2: 'help' and '?' must not consume guesses.
OUT=$(printf 'help\n?\n0\n24\n' | mono "$GAME_BIN" 2 1)
echo "$OUT" | grep -q 'Number is between 0 and 99' || fail "in-round help: reminder missing"
echo "$OUT" | grep -q 'guesses left' || fail "in-round help: reminder missing the guess count"
echo "$OUT" | grep -q 'Correct! You have guessed the number.' || fail "in-round help: help/? consumed a guess"
! echo "$OUT" | grep -q 'Invalid number' || fail "in-round help: help/? rejected as invalid input"

step "Smoke: in-round q/quit/exit ends the session cleanly (issue #24)"
# Issue #17 — quit exits 2 (the same code as an abort) by design.
OUT=$(printf 'q\n' | mono "$GAME_BIN" 5 1)
code=$?
echo "$OUT" | grep -q 'Goodbye!' || fail "in-round quit: no goodbye line"
! echo "$OUT" | grep -q 'Invalid number' || fail "in-round quit: q rejected as invalid input"
! echo "$OUT" | grep -q 'ran out of guesses' || fail "in-round quit: counted as a loss"
[ "$code" -eq 2 ] || fail "in-round quit: want exit 2, got $code"

step "Smoke: forgiving play-again prompt re-asks on garbage (issue #27)"
# 1. Lone 'n' and 'NO' skip play-again and exit cleanly with round outcome.
for ANSWER in 'n' '  NO  '; do
  OUT=$(printf '24\n%s\n' "$ANSWER" | mono "$GAME_BIN" 10 1)
  code=$?
  echo "$OUT" | grep -q 'Thanks for playing!' || fail "play-again '$ANSWER': missing thanks"
  ! echo "$OUT" | grep -q 'Please answer y or n\.' || fail "play-again '$ANSWER': unexpected re-ask"
  ! echo "$OUT" | grep -q 'Input closed\. Goodbye!' || fail "play-again '$ANSWER': treated as EOF"
  rounds=$(echo "$OUT" | grep -c 'The computer has chosen')
  [ "$rounds" -eq 1 ] || fail "play-again '$ANSWER': expected 1 round, got $rounds"
  [ "$code" -eq 0 ] || fail "play-again '$ANSWER': want exit 0, got $code"
done
# 2. Garbage re-asks; a later 'y' starts a second round (and 'q' quits with code 2).
OUT=$(printf '24\nyup\nn0\ny\nq\n' | mono "$GAME_BIN" 10 1)
code=$?
echo "$OUT" | grep -q 'Please answer y or n\.' || fail "play-again garbage+y: missing re-ask"
! echo "$OUT" | grep -q 'Thanks for playing!' || fail "play-again garbage+y: exited instead of re-asking"
rounds=$(echo "$OUT" | grep -c 'The computer has chosen')
[ "$rounds" -eq 2 ] || fail "play-again garbage+y: expected 2 rounds, got $rounds"
echo "$OUT" | grep -q 'Goodbye!' || fail "play-again garbage+y: second round did not quit cleanly"
[ "$code" -eq 2 ] || fail "play-again garbage+y: want exit 2, got $code"
# 3. Garbage re-asks; a later 'no' exits cleanly with round 1's outcome.
OUT=$(printf '24\nsure\nno\n' | mono "$GAME_BIN" 10 1)
code=$?
echo "$OUT" | grep -q 'Please answer y or n\.' || fail "play-again garbage+no: missing re-ask"
echo "$OUT" | grep -q 'Thanks for playing!' || fail "play-again garbage+no: missing thanks"
rounds=$(echo "$OUT" | grep -c 'The computer has chosen')
[ "$rounds" -eq 1 ] || fail "play-again garbage+no: expected 1 round, got $rounds"
[ "$code" -eq 0 ] || fail "play-again garbage+no: want exit 0, got $code"
# 4. EOF at the play-again prompt still ends cleanly and preserves last round's exit code.
OUT=$(printf '24\n' | mono "$GAME_BIN" 10 1)
code=$?
echo "$OUT" | grep -q 'Input closed\. Goodbye!' || fail "play-again EOF after win: missing EOF goodbye"
[ "$code" -eq 0 ] || fail "play-again EOF after win: want exit 0, got $code"
OUT=$(printf '0\n1\n2\n' | mono "$GAME_BIN" 3 1)
code=$?
echo "$OUT" | grep -q 'Input closed\. Goodbye!' || fail "play-again EOF after loss: missing EOF goodbye"
[ "$code" -eq 1 ] || fail "play-again EOF after loss: want exit 1, got $code"

step "Smoke: CLI args plumb into the engine (issue #32: limit 3, seed 1, 10-50, secret 20)"
OUT=$(printf '20\n' | mono "$GAME_BIN" 3 1 10 50)
echo "$OUT" | grep -q 'between 10-50' || fail "args-plumb: range 10-50 missing"
echo "$OUT" | grep -q 'You have 3 guesses' || fail "args-plumb: limit 3 missing"
echo "$OUT" | grep -q 'Correct! You have guessed the number.' || fail "args-plumb: win on seeded secret 20 missing"

step "ALL GREEN"
printf 'Local runner finished: all checks passed.\n'
exit 0
