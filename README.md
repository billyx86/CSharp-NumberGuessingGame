# CSharp-NumberGuessingGame

A light number-guessing game in C# targeting .NET Framework 4.7.2 (builds with
Mono on Linux / MSBuild on Windows). The game logic lives in `GameEngine.cs`
behind a small input/output/RNG seam, so the whole suite can be unit-tested
deterministically; see the [Layout](#layout) section.

## Requirements

- **Mono** (`mcs` + `mono`) on Linux, or
- **Visual Studio / MSBuild** on Windows (the project targets .NET Framework 4.7.2).

## Build & run

With Mono (matching the CI workflow):

```sh
mkdir -p BasicGuessingGame/bin
mcs -warn:4 -out:BasicGuessingGame/bin/Guess.exe BasicGuessingGame/Program.cs BasicGuessingGame/GameEngine.cs
mono BasicGuessingGame/bin/Guess.exe              # 10 guesses per round (default)
mono BasicGuessingGame/bin/Guess.exe 15           # 15 guesses per round
mono BasicGuessingGame/bin/Guess.exe 15 42        # 15 guesses, deterministic (seed 42)
mono BasicGuessingGame/bin/Guess.exe 15 42 10 50  # 15 guesses, seed 42, secret in 10-50
```

With MSBuild (Visual Studio Developer Command Prompt on Windows — the .NET SDK / `dotnet` is not used):

```sh
msbuild BasicGuessingGame/BasicGuessingGame.csproj /p:Configuration=Release
```

## Usage

```text
Guess.exe [maxGuesses] [seed] [min] [max]
```

All arguments are optional and positional — defaults are `maxGuesses` **10**
(capped at the active range size — **100** for the default 0–99 range),
`seed` **none** (clock-seeded), and `min` / `max` **0–99** (both required
together):

| Arg | What it does | Default | Example |
|-----|--------------|---------|---------|
| `maxGuesses` | Valid guesses allowed per round (capped at the active range size) | `10` (cap `100` for `0–99`) | `Guess.exe 15` |
| `seed` | Integer RNG seed (`new Random(seed)`) for deterministic rounds | none (clock-seeded) | `Guess.exe 15 42` |
| `min` | Inclusive lower bound of the guess range (`0 <= min < max`, required with `max`) | `0` (with `max = 99`) | `Guess.exe 15 42 10 50` |
| `max` | Inclusive upper bound of the guess range (`max > min`, required with `min`) | `99` (with `min = 0`) | `Guess.exe 15 42 10 50` |

**Clamp & fallback contract:** invalid values and extra positional arguments
are **announced, never silently dropped**. Limits above the range size are
clamped with a notice; invalid limits, seeds, or ranges fall back to their
defaults with a notice; extra arguments past the fourth are listed and ignored.

**Help flags (exit code `3`):** passing `-h`, `--help`, `?`, `/?`, `/help`,
`-help`, or `help` anywhere on the command line (long forms match
case-insensitively, e.g. `/HELP`, `--Help`) prints the usage block and exits
with code **3** without starting a round.

### Command-line details

- `<maxGuesses>` defaults to **10** and is clamped to the size of the range
  (the cap for the default 0–99 range is **100**): a bigger limit than there
  are possible numbers would be a guaranteed win, not a difficulty. An
  invalid value (non-numeric, zero, or negative) is **not** silently
  ignored — the program prints a notice and uses the default of 10
  (issue #8).
- `<seed>` (optional) makes the round deterministic for testing and
  reproducible play: `new Random(seed)`. With no seed the number is
  clock-seeded exactly as before (issue #7). An unparseable seed falls back
  to a clock-seeded round with a notice.
- `<min>` / `<max>` (optional, issue #12) set a custom guess range
  `[min, max]` inclusive — e.g. `10 50` or `0 1`. The pair is given
  together (a lone value is not a range and falls back to the default 0–99
  with a notice); `min` must be `>= 0` and `max > min`. The bounds message,
  out-of-range rejection, and the guess-limit cap all track the active
  range, so the game stays consistent for any range. A range whose span is
  too large for `Random.Next` to draw from (e.g. `0 2147483647`, issue #15)
  is announced and falls back to the default range instead of crashing
  mid-round.
- Anything beyond the fourth positional argument is **not** silently
  dropped (issue #18) — the program prints a notice listing the extra
  arguments and uses the first four, matching the "announce, never
  silently drop" contract of the other invalid-input paths.
- `-h` / `--help` / `?` anywhere on the command line (issue #16) — or the
  Windows-console idioms `/?` / `/help` / `-help` / `help` (issue #20),
  with the long forms matching case-insensitively (`/HELP`, `--Help`, …) —
  prints a usage block and exits with code **3** without starting a round.

### Exit codes (issue #17)

The process exit code surfaces how the session ended, so shell scripts can
tell:

| Exit code | Meaning                                                        |
|-----------|----------------------------------------------------------------|
| `0`       | won the last round                                             |
| `1`       | ran out of guesses on the last round                           |
| `2`       | aborted — EOF before a round finished, or the in-round quit key `q`/`quit`/`exit` (issue #24) |
| `3`       | help requested (any help flag — `-h` / `--help` / `?` / `/?` / `/help` / `-help` / `help`) |

A multi-round session exits with the code of the **last** round (a win
after a loss exits `0`).

## Toolchain (issue #31)

This repository uses **Mono (`mcs` + `mono`)** on Linux/macOS and **MSBuild**
on Windows — **not** the .NET SDK (`dotnet`):

- **Why:** both projects (`BasicGuessingGame.csproj` and
  `BasicGuessingGame.Tests.csproj`) are classic non-SDK `.NET Framework 4.7.2`
  (`net472`) projects with zero NuGet dependencies, so they build directly with
  `mcs` on Unix or MSBuild on Windows with no restore step and no test
  framework packages.
- **Linux / macOS path:** `mcs -warn:4` compiles the game and test `.exe`
  binaries and `mono` runs them.
- **Windows path:** MSBuild (bundled with Visual Studio or the .NET Framework
  4.7.2 build tools) compiles `BasicGuessingGame.sln` (`Release` / `Any CPU`)
  and runs the native `.exe` binaries via `run-tests.ps1` and the `windows` CI
  job.
- **Files that must agree:** on Unix/CI, the three pipeline files — `Makefile`,
  `run-tests.sh`, and `.github/workflows/ci.yml` — must stay in lockstep on the
  exact source-file lists (`BasicGuessingGame/Program.cs` +
  `BasicGuessingGame/GameEngine.cs` for the game;
  `BasicGuessingGame.Tests/GameEngineTests.cs` +
  `BasicGuessingGame/GameEngine.cs` for the tests) and the Mono/MSBuild
  toolchain (alongside `run-tests.ps1` and the `net472` `.csproj` files).
- **Single source of truth:** `Makefile`'s `build`/`test` targets stay thin
  wrappers around the Mono pipeline — `make build` compiles the same two source
  lists with `mcs` and `make test` wraps `sh run-tests.sh`, so `run-tests.sh`
  is the single local source of truth for the full pipeline. A toolchain guard
  step in both `run-tests.sh` and `.github/workflows/ci.yml` verifies this
  lockstep on every run and fails loudly on drift.

## Run the tests locally (issue #13)

The same build + test pipeline CI runs is available locally, so contributors
don't have to push to see whether their change broke anything:

- **Linux/macOS (Mono):** `sh run-tests.sh` (or `make test` / `make build`).
- **Windows (MSBuild):** `.\run-tests.ps1` from a Developer Command Prompt.

On Linux/macOS, the pipeline starts with the **toolchain guard** (issue #31),
which asserts that `Makefile`, `run-tests.sh`, `.github/workflows/ci.yml`,
`run-tests.ps1`, and the `net472` `.csproj` files all agree on the Mono/MSBuild
toolchain and source-file lists. Both runners then compile the game and the
unit-test exe, run the deterministic unit suite (seeded for reproducibility —
the runner prints the live pass/fail count as a trailing line, so the number
always tracks the suite), and run the same `printf`/scripted-stdin smoke tests
the CI workflow runs. They exit non-zero on the first failure.

## Layout

The solution has two projects (plus the test project), so it is no longer a
single file (issue #11):

- `BasicGuessingGame/` — the game project (a .NET Framework 4.7.2 exe):
  - `GameEngine.cs` — all game logic (issue #9): range checking, guess
    counting, win/lose, and command-line parsing, including the optional
    custom range (issue #12). It takes its input, output, RNG, guess limit,
    and range bounds through interfaces/constructor arguments instead of
    touching `Console` or hard-coded constants, so tests can drive a full
    round with scripted input.
  - `Program.cs` — thin console adapter: parses the command line, creates the
    (single) `Random` once per session, and runs the play-again loop.
  - `BasicGuessingGame.csproj` — MSBuild project file (Windows/Visual
    Studio).
- `BasicGuessingGame.Tests/` — dependency-free console-assert unit tests for
  the engine (no NUnit/xUnit, so it builds with plain `mcs` under Mono).
  Compiles `GameEngine.cs` directly (not `Program.cs`) so it has its own
  `Main`.
- `BasicGuessingGame.sln` — the solution tying the two projects together.
- `run-tests.sh` / `Makefile` — local build + test runner for Linux/macOS
  (issue #13).
- `run-tests.ps1` — the same for Windows via MSBuild (issue #13).
- `.github/workflows/ci.yml` — the CI workflow (Mono on a Linux runner + MSBuild on a Windows runner).

## Gameplay

By default the computer picks a random whole number between **0 and 99**
(inclusive) — or between `[min]` and `[max]` if those optional arguments are
supplied (issue #12). Each round you get a limited number of guesses (the
"difficulty"):

- Guess too low / too high → you're told which direction to go.
- Guess correctly → you win the round.
- Run out of guesses → you lose, and the number is revealed.
- Type `help` or `?` at the guess prompt → a short reminder (the active
  range, how many guesses remain, and the help/quit keys) is re-printed
  **without** using a guess (issue #23).
- Type `q`, `quit` or `exit` at the guess prompt → the session ends cleanly
  with `Goodbye!` and exit code **2** (the same code as an EOF abort) — it
  does not count as a guess (issue #24).
- After a round you're asked to play again (`y`/`yes` or `n`/`no`; anything
  else prints `Please answer y or n.` and re-asks instead of quitting, issue
  #27).

## Guess validation

The input handling is intentional and covered by the CI smoke tests:

- **Whole numbers only.** Non-numeric input (e.g. `abc`) prints
  `Invalid number. Please enter a whole number.` and does **not** count as a
  guess — it is no longer silently treated as `0`.
- **Range enforced (0–99 by default).** Out-of-range guesses (e.g. `150`,
  `-5`) print `Please enter a number between 0 and 99.` (with the active
  range's bounds when a custom `[min] [max]` is in effect, e.g.
  `Please enter a number between 10 and 50.`) and do **not** count as a
  guess. They are no longer played as a legitimate "too high"/"too low"
  guess.
- **Only valid, in-range guesses count** against the limit, so typos don't
  cost you a turn.
- **In-round help (issue #23).** `help` or `?` (case-insensitive, matching
  the command-line treatment) at the guess prompt re-prints a short
  reminder — the active range, how many guesses remain, and the help/quit
  keys — without consuming a guess and without ending the round.
- **In-round quit (issue #24).** `q`, `quit` or `exit` (case-insensitive)
  at the guess prompt ends the session cleanly with `Goodbye!` and exit
  code **2** (the same code as an EOF abort — an abort is an abort, so no
  new code is introduced). It does not count as a guess.
- **EOF** (closed input) exits cleanly with `Input closed. Goodbye!` instead
  of looping forever.

## Tests

CI (`.github/workflows/ci.yml`) runs the toolchain lockstep guard (issue #31),
compiles the game and the unit-test projects, and runs the full pipeline: a
deterministic unit suite (seeded for reproducibility — the runner prints the
live pass/fail count as a trailing line, driven through the engine's injected
seed, covering win/lose, hints, out-of-range rejection, invalid input, EOF,
command-line parsing and CLI-to-engine plumbing (issue #32), custom range
bounds, the help flag, the in-round `help`/`?` reminder (issue #23), the
in-round `q`/`quit`/`exit` quit (issue #24), the play-again `y`/`n` helpers
(issue #27), extra-argument notices, and the int.MaxValue-adjacent range draw)
plus a set of `printf`-driven smoke tests against the real console program:
invalid input, EOF, guaranteed win, out-of-range rejection (both directions),
the loss path, seeded deterministic rounds, custom range rounds, CLI-to-engine
plumbing (`limit 3`, `seed 1`, `10-50`, issue #32), guess-limit
fallback/clamping, the play-again prompt (including re-asking on garbage
answers, issue #27), the session outcome's exit codes (0/1/2/3, issue #17), the
extra-argument notice (issue #18), the Windows-console help idioms printing
usage and exiting 3 (issue #20), the in-round help reminder (issue #23), and
the in-round quit with exit code 2 (issue #24).

A second CI job (`windows`, issue #22) exercises the Windows/MSBuild build
path: it builds both .NET Framework 4.7.2 `csproj` projects from the
solution with MSBuild, runs the MSBuild-built unit-test exe and verifies it
reports zero failures (issue #26), and syntax-validates `run-tests.ps1` with
the PowerShell parser.

The same pipeline runs locally via `run-tests.sh` / `make test`
(Linux/macOS, Mono) or `run-tests.ps1` (Windows, MSBuild) — see
[Run the tests locally](#run-the-tests-locally-issue-13).
