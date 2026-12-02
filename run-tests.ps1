# run-tests.ps1 — local build + test runner for Windows (issue #13).
#
# The Windows equivalent of run-tests.sh / `make test`. Instead of Mono's
# mcs it uses MSBuild (bundled with Visual Studio / the .NET Framework
# developer tools) to build the two net47.2 projects, then runs the same
# unit suite and smoke tests that CI runs on Linux, so a Windows
# contributor gets the identical coverage locally:
#
#   .\run-tests.ps1
#
# Exit code 0 = all green, non-zero = a step failed.
#
# The .NET Framework 4.7.2 target is part of Windows; no NuGet restore is
# needed (the projects are dependency-free).

$ErrorActionPreference = 'Stop'

# Run from the repo root no matter where it is invoked from.
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

function Step($msg) { Write-Host "`n==> $msg" }
function Fail($msg) { Write-Error "FAIL: $msg"; exit 1 }

# ---------------------------------------------------------------------------
# Locate MSBuild (Developer Command Prompt sets it; otherwise search VS).
# ---------------------------------------------------------------------------
function Find-MSBuild {
    if ($env:MSBUILD_EXE_PATH -and (Test-Path $env:MSBUILD_EXE_PATH)) { return $env:MSBUILD_EXE_PATH }
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $path = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($path) { return $path }
    }
    $candidates = @(
        "${env:ProgramFiles}\Microsoft Visual Studio\2022\*\MSBuild\Current\Bin\MSBuild.exe",
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2019\*\MSBuild\Current\Bin\MSBuild.exe",
        "${env:windir}\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
    )
    foreach ($c in $candidates) {
        $m = Get-Item $c -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($m) { return $m.FullName }
    }
    return $null
}

$msbuild = Find-MSBuild
if (-not $msbuild) { Fail "MSBuild not found — open a Visual Studio Developer Command Prompt or install the .NET Framework 4.7.2 build tools" }
Write-Host "Using MSBuild: $msbuild"

# ---------------------------------------------------------------------------
# 1. Build (Release, AnyCPU) — both projects via the solution.
# ---------------------------------------------------------------------------
Step "Build solution (msbuild -m -p:Configuration=Release)"
& $msbuild BasicGuessingGame.sln /nologo /m /v:minimal /p:Configuration=Release "/p:Platform=Any CPU"
if ($LASTEXITCODE -ne 0) { Fail "build" }

$gameBin = Join-Path $root "BasicGuessingGame\bin\Release\BasicGuessingGame.exe"
$testBin = Join-Path $root "BasicGuessingGame.Tests\bin\Release\GameEngineTests.exe"
if (-not (Test-Path $gameBin)) { Fail "game exe missing after build ($gameBin)" }
if (-not (Test-Path $testBin)) { Fail "test exe missing after build ($testBin)" }

# Helper: run the game with a scripted stdin and return its stdout.
function Invoke-Game([string[]]$lines, [string[]]$args_) {
    $input = ($lines -join "`r`n") + ($lines.Length -gt 0 ? "`r`n" : "")
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo.FileName = $gameBin
    $proc.StartInfo.Arguments = ($args_ -join ' ')
    $proc.StartInfo.UseShellExecute = $false
    $proc.StartInfo.RedirectStandardInput = $true
    $proc.StartInfo.RedirectStandardOutput = $true
    $proc.StartInfo.RedirectStandardError = $true
    $proc.Start() | Out-Null
    if ($input.Length -gt 0) { $proc.StandardInput.Write($input) }
    $proc.StandardInput.Close()
    $out = $proc.StandardOutput.ReadToEnd()
    $proc.WaitForExit()
    return $out
}

# Like Invoke-Game but returns the process exit code (for issue #17).
function Invoke-Game-Exit([string[]]$lines, [string[]]$args_) {
    $input = ($lines -join "`r`n") + ($lines.Length -gt 0 ? "`r`n" : "")
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo.FileName = $gameBin
    $proc.StartInfo.Arguments = ($args_ -join ' ')
    $proc.StartInfo.UseShellExecute = $false
    $proc.StartInfo.RedirectStandardInput = $true
    $proc.StartInfo.RedirectStandardOutput = $true
    $proc.StartInfo.RedirectStandardError = $true
    $proc.Start() | Out-Null
    if ($input.Length -gt 0) { $proc.StandardInput.Write($input) }
    $proc.StandardInput.Close()
    [void]$proc.StandardOutput.ReadToEnd()
    $proc.WaitForExit()
    return $proc.ExitCode
}
function Assert-ExitCode([string]$name, [int]$code, [int]$expected) {
    if ($code -ne $expected) { Fail "$name : exit code $code (want $expected)" }
}

# ---------------------------------------------------------------------------
# 2. Unit tests (the suite prints "N passed, M failed" and exits non-zero on failure).
# ---------------------------------------------------------------------------
Step "Unit tests (deterministic via injected seed)"
& $testBin
if ($LASTEXITCODE -ne 0) { Fail "unit tests" }

# ---------------------------------------------------------------------------
# 3. Smoke tests (mirror CI)
# ---------------------------------------------------------------------------
function Assert-Output([string]$name, [string]$output, [string]$mustMatch, [switch]$mustNotMatch) {
    if ($mustNotMatch) {
        if ($output -match $mustMatch) { Fail "$name : unexpectedly matched '$mustMatch'" }
    } else {
        if ($output -notmatch $mustMatch) { Fail "$name : did not match '$mustMatch'`n$output" }
    }
}

Step "Smoke: invalid input is not silently treated as 0"
Assert-Output "invalid input" (Invoke-Game @('abc') @()) 'Invalid number'

Step "Smoke: EOF exits cleanly"
Assert-Output "EOF" (Invoke-Game @() @()) 'Input closed. Goodbye!'

Step "Smoke: guaranteed win (0-99, limit 200)"
$seq = 0..99 | ForEach-Object { [string]$_ }
Assert-Output "guaranteed win" (Invoke-Game $seq @(200)) 'Correct! You have guessed the number.'

Step "Smoke: high out-of-range guess is rejected, not 'too high'"
$out = Invoke-Game @('150') @(50)
Assert-Output "high oob message" $out 'Please enter a number between 0 and 99'
Assert-Output "high oob not 'too high'" $out 'too high' -MustNotMatch

Step "Smoke: low out-of-range guess is rejected, not 'too low'"
$out = Invoke-Game @('-5') @(50)
Assert-Output "low oob message" $out 'Please enter a number between 0 and 99'
Assert-Output "low oob not 'too low'" $out 'too low' -MustNotMatch

Step "Smoke: player can lose when the guess limit is hit"
$found = $false
for ($i = 1; $i -le 20; $i++) {
    $out = Invoke-Game @('0','1','2') @(3)
    if ($out -match 'ran out of guesses') {
        Write-Host "Observed the loss path on attempt $i"
        Assert-Output "loss reveals number" $out 'The number was'
        $found = $true
        break
    }
}
if (-not $found) { Fail "loss path not observed in 20 attempts" }

Step "Smoke: seeded round is deterministic (guaranteed loss, secret 24)"
$out = Invoke-Game @('0','1','2') @(3,1)
Assert-Output "seeded loss" $out 'ran out of guesses'
Assert-Output "seeded secret is 24" $out 'The number was 24'

Step "Smoke: seeded round is deterministic (guaranteed win on one guess)"
$out = Invoke-Game @('24') @(10,1)
Assert-Output "seeded win" $out 'Correct! You have guessed the number.'

Step "Smoke: seeded custom range (issue #12: [min] [max], seed 1, 10-50, secret 20)"
$out = Invoke-Game @('20') @(10,1,10,50)
Assert-Output "custom range banner" $out 'between 10-50'
Assert-Output "custom range win" $out 'Correct! You have guessed the number.'

Step "Smoke: invalid guess limit falls back to 10 and says so"
$out = Invoke-Game @() @('abc')
Assert-Output "invalid limit message" $out 'is not a valid guess limit'
Assert-Output "invalid limit fell back to 10" $out 'You have 10 guesses'

Step "Smoke: guess limit above the cap is clamped to 100 and says so"
$out = Invoke-Game @() @(999999999)
Assert-Output "clamp message" $out 'above the maximum of 100'
Assert-Output "limit clamped to 100" $out 'You have 100 guesses'

Step "Smoke: play-again prompt appears after a win"
$seq = 0..99 | ForEach-Object { [string]$_ }
Assert-Output "play again" (Invoke-Game $seq @(200)) 'Play again? \(y/n\)'

Step "Smoke: exit codes surface the session outcome (issue #17)"
# Win -> 0 (guessing 0-99 with limit 200 always wins)
Assert-ExitCode "win exit code" (Invoke-Game-Exit $seq @(200)) 0
# Ran out of guesses -> 1 (seeded round, secret 24, guesses 0/1/2)
Assert-ExitCode "loss exit code" (Invoke-Game-Exit @('0','1','2') @(3,1)) 1
# Aborted (EOF before any round) -> 2
Assert-ExitCode "abort exit code" (Invoke-Game-Exit @() @()) 2
# Help -> 3
Assert-ExitCode "help exit code" (Invoke-Game-Exit @() @('-h')) 3

Step "Smoke: extra positional args are announced (issue #18)"
$out = Invoke-Game @() @('10','1','10','50','999')
Assert-Output "extra-arg notice" $out 'Ignoring extra argument "999"'
Assert-Output "range still in effect" $out 'between 10-50'

Step "Smoke: Windows-console help idioms print usage and exit 3 (issue #20)"
$winFlags = @('/?', '/help', '-help', 'help')
foreach ($flag in $winFlags) {
    $out = Invoke-Game @() @($flag)
    Assert-Output "win-help $flag usage" $out 'Usage: Guess\.exe'
    Assert-Output "win-help $flag not a guess limit" $out 'not a valid guess limit' -MustNotMatch
    Assert-Output "win-help $flag no round started" $out 'Guess a number' -MustNotMatch
    Assert-ExitCode "win-help $flag exit code" (Invoke-Game-Exit @() @($flag)) 3
}

Step "Smoke: in-round help/? prints a reminder and does not consume a guess (issue #23)"
# Seed 1 -> secret 24, limit 2: 'help' and '?' must not consume guesses.
$out = Invoke-Game @('help', '?', '0', '24') @(2, 1)
Assert-Output "in-round help reminder" $out 'Number is between 0 and 99'
Assert-Output "in-round help guess count" $out 'guesses left'
Assert-Output "in-round help still wins" $out 'Correct! You have guessed the number\.'
Assert-Output "in-round help not invalid" $out 'Invalid number' -MustNotMatch

Step "Smoke: in-round q/quit/exit ends the session cleanly (issue #24)"
$out = Invoke-Game @('q') @(5, 1)
Assert-Output "in-round quit goodbye" $out 'Goodbye!'
Assert-Output "in-round quit not invalid" $out 'Invalid number' -MustNotMatch
Assert-Output "in-round quit not a loss" $out 'ran out of guesses' -MustNotMatch
# Issue #17 — quit exits 2 (the same code as an abort) by design.
Assert-ExitCode "in-round quit exit code" (Invoke-Game-Exit @('q') @(5, 1)) 2

Step "Smoke: forgiving play-again prompt re-asks on garbage (issue #27)"
# 1. Lone 'n' and 'NO' skip play-again and exit cleanly with round outcome.
foreach ($ans in @('n', '  NO  ')) {
    $out = Invoke-Game @('24', $ans) @(10, 1)
    Assert-Output "play-again '$ans' thanks" $out 'Thanks for playing!'
    Assert-Output "play-again '$ans' no re-ask" $out 'Please answer y or n\.' -MustNotMatch
    Assert-Output "play-again '$ans' not EOF" $out 'Input closed\. Goodbye!' -MustNotMatch
    $rounds = ([regex]::Matches($out, 'The computer has chosen')).Count
    if ($rounds -ne 1) { Fail "play-again '$ans': expected 1 round, got $rounds" }
    Assert-ExitCode "play-again '$ans' exit code" (Invoke-Game-Exit @('24', $ans) @(10, 1)) 0
}
# 2. Garbage re-asks; a later 'y' starts a second round (and 'q' quits with code 2).
$out = Invoke-Game @('24', 'yup', 'n0', 'y', 'q') @(10, 1)
Assert-Output "play-again garbage+y re-ask" $out 'Please answer y or n\.'
Assert-Output "play-again garbage+y no thanks" $out 'Thanks for playing!' -MustNotMatch
$rounds = ([regex]::Matches($out, 'The computer has chosen')).Count
if ($rounds -ne 2) { Fail "play-again garbage+y: expected 2 rounds, got $rounds" }
Assert-Output "play-again garbage+y second round quit" $out 'Goodbye!'
Assert-ExitCode "play-again garbage+y exit code" (Invoke-Game-Exit @('24', 'yup', 'n0', 'y', 'q') @(10, 1)) 2
# 3. Garbage re-asks; a later 'no' exits cleanly with round 1's outcome.
$out = Invoke-Game @('24', 'sure', 'no') @(10, 1)
Assert-Output "play-again garbage+no re-ask" $out 'Please answer y or n\.'
Assert-Output "play-again garbage+no thanks" $out 'Thanks for playing!'
$rounds = ([regex]::Matches($out, 'The computer has chosen')).Count
if ($rounds -ne 1) { Fail "play-again garbage+no: expected 1 round, got $rounds" }
Assert-ExitCode "play-again garbage+no exit code" (Invoke-Game-Exit @('24', 'sure', 'no') @(10, 1)) 0
# 4. EOF at the play-again prompt still ends cleanly and preserves last round's exit code.
$outWin = Invoke-Game @('24') @(10, 1)
Assert-Output "play-again EOF after win" $outWin 'Input closed\. Goodbye!'
Assert-ExitCode "play-again EOF after win exit code" (Invoke-Game-Exit @('24') @(10, 1)) 0
$outLoss = Invoke-Game @('0', '1', '2') @(3, 1)
Assert-Output "play-again EOF after loss" $outLoss 'Input closed\. Goodbye!'
Assert-ExitCode "play-again EOF after loss exit code" (Invoke-Game-Exit @('0', '1', '2') @(3, 1)) 1

Step "ALL GREEN"
Write-Host "Local runner finished: all checks passed."
exit 0
