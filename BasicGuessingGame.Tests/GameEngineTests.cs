using System;
using System.Collections.Generic;
using BasicGuessingGame;

namespace BasicGuessingGame.Tests
{
    /// <summary>Scripted input: returns the lines in order, then null (EOF).</summary>
    sealed class ScriptedInput : IGameInput
    {
        readonly Queue<string> lines;
        public ScriptedInput(params string[] lines)
        {
            this.lines = new Queue<string>(lines);
        }
        public string ReadLine()
        {
            return lines.Count > 0 ? lines.Dequeue() : null;
        }
    }

    /// <summary>Output that records every line for assertions.</summary>
    sealed class CapturingOutput : IGameOutput
    {
        public readonly List<string> Lines = new List<string>();
        public void WriteLine(string message) { Lines.Add(message); }
        public bool Contains(string substring)
        {
            foreach (string line in Lines)
            {
                if (line != null && line.Contains(substring)) return true;
            }
            return false;
        }
        public string All()
        {
            return string.Join("\n", Lines);
        }
    }

    /// <summary>
    /// Unit tests for GameEngine + command-line parsing (issue #9). Pure
    /// console-assert style: no NUnit/xUnit dependency, so it builds with a
    /// plain `mcs` on Mono (matching CI) and runs anywhere mono runs.
    /// Exit code 0 = all passed, 1 = at least one failure.
    /// </summary>
    static class GameEngineTests
    {
        static int passed;
        static int failed;

        static void Check(bool condition, string name)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine("PASS " + name);
            }
            else
            {
                failed++;
                Console.WriteLine("FAIL " + name);
            }
        }

        static void CheckEqual<T>(T expected, T actual, string name)
        {
            Check(EqualityComparer<T>.Default.Equals(expected, actual),
                name + " (expected '" + expected + "', got '" + actual + "')");
        }

        static CapturingOutput RunGame(string[] inputLines, int maxGuesses, int? seed)
        {
            CapturingOutput output = new CapturingOutput();
            // Seed 1 -> secret 24 in this runtime (deterministic under mono and
            // .NET Framework, which share the seeded Random algorithm).
            Random rand = new Random(seed ?? 1);
            GameEngine engine = new GameEngine(new ScriptedInput(inputLines), output, rand, maxGuesses);
            engine.PlayRound();
            return output;
        }

        static CapturingOutput RunGameRange(string[] inputLines, int maxGuesses, int? seed, int minGuess, int maxGuess)
        {
            CapturingOutput output = new CapturingOutput();
            Random rand = new Random(seed ?? 1);
            GameEngine engine = new GameEngine(new ScriptedInput(inputLines), output, rand, maxGuesses, minGuess, maxGuess);
            engine.PlayRound();
            return output;
        }

        static void Main()
        {
            Test_InvalidInput_DoesNotConsumeAGuess();
            Test_OutOfRangeInput_DoesNotConsumeAGuess();
            Test_Win_ReturnsWon_AndStopsReading();
            Test_LoseAtExactLimit();
            Test_DirectionHints();
            Test_EofDuringRound_Aborts();
            Test_EofAtPrompt_ExitPath();
            Test_SeededFullTranscript();
            Test_TooLowThenTooHighSequence();
            Test_ParseCommandLineOptions();
            Test_CustomRange_SeededTranscript();
            Test_CustomRange_EnforcesNewBounds();
            Test_GuessLimitCap_ScalesWithRange();
            Test_CustomRange_CapClampsLimit();
            Test_CustomRange_ConstructorValidation();
            Test_ParseCommandLineOptions_Range();
            Test_GuessLimitCap_LargeRange_NoOverflow();
            Test_ParseCommandLineOptions_OverflowRange_FallsBack();
            Test_ParseCommandLineOptions_IntMaxValueRange_Valid();
            Test_ParseCommandLineOptions_MalformedRange_NoLeftoverLocals();
            Test_PlayRound_SecretAtIntMaxValue();
            Test_ParseCommandLineOptions_Help();
            Test_IsHelpFlag_WindowsIdioms();
            Test_ParseCommandLineOptions_ExtraArgs();
            Test_InRoundHelp_PrintsReminder_DoesNotConsumeAGuess();
            Test_InRoundQuit_ExitsCleanly_DoesNotConsumeAGuess();
            Test_PlayAgainYesNo();
            Test_ArgsPlumbIntoEngine_SeededRound();
            Test_ArgsPlumbIntoEngine_CustomRange();
            Test_ArgsPlumbIntoEngine_InvalidLimitFallsBack();

            Console.WriteLine();
            Console.WriteLine(passed + " passed, " + failed + " failed.");
            Environment.Exit(failed == 0 ? 0 : 1);
        }

        static void Test_InvalidInput_DoesNotConsumeAGuess()
        {
            // Limit 2: two invalid inputs followed by the correct secret (24
            // with seed 1). The invalid lines must not consume guesses, so
            // this wins even though only one VALID guess was made.
            CapturingOutput output = RunGame(new[] { "abc", "12.5", "24" }, 2, 1);
            Check(output.Contains("Invalid number. Please enter a whole number."), "invalid-input: non-numeric rejected");
            Check(output.Contains("Correct! You have guessed the number."), "invalid-input: win after 2 invalid + 1 valid guess (limit 2)");
        }

        static void Test_OutOfRangeInput_DoesNotConsumeAGuess()
        {
            // Same idea with out-of-range guesses instead of non-numeric ones.
            CapturingOutput output = RunGame(new[] { "-5", "150", "24" }, 1, 1);
            Check(output.Contains("Please enter a number between 0 and 99."), "out-of-range: rejected with range message");
            Check(!output.Contains("too high"), "out-of-range: 150 not played as 'too high'");
            Check(!output.Contains("too low"), "out-of-range: -5 not played as 'too low'");
            Check(output.Contains("Correct! You have guessed the number."), "out-of-range: win with limit 1 after two out-of-range inputs");
        }

        static void Test_Win_ReturnsWon_AndStopsReading()
        {
            // With limit 1 the very first valid guess ends the round; the
            // remaining scripted lines must stay unread (no further prompts).
            CapturingOutput output = RunGame(new[] { "24", "0", "1" }, 1, 1);
            Check(output.Contains("Correct! You have guessed the number."), "win: correct guess on attempt 1");
            int prompts = 0;
            foreach (string line in output.Lines)
            {
                if (line == "Guess a number: ") prompts++;
            }
            Check(prompts == 1, "win: exactly one prompt (game stops reading after the winning guess)");
        }

        static void Test_LoseAtExactLimit()
        {
            // Limit 3, guesses 0/1/2 — all below the secret (24, seed 1) —
            // must run out of guesses and reveal the number.
            CapturingOutput output = RunGame(new[] { "0", "1", "2" }, 3, 1);
            Check(output.Contains("Sorry, you ran out of guesses."), "lose: ran out at exactly the limit");
            Check(output.Contains("The number was 24."), "lose: secret revealed (seed 1 -> 24)");
            Check(output.All().Split('\n').Length == 1 + 3 * 2 + 1, "lose: banner + 3 prompts/replies + loss line, nothing more");
        }

        static void Test_DirectionHints()
        {
            CapturingOutput output = RunGame(new[] { "0", "99" }, 5, 1);
            // Output is banner, prompt, hint, prompt, hint (input is never echoed).
            Check(output.Lines[1] == "Guess a number: ", "hints: first prompt right after the banner");
            Check(output.Lines[2] == "Your guess was too low. Try again.", "hints: 0 < 24 is 'too low'");
            Check(output.Lines[4] == "Your guess was too high. Try again.", "hints: 99 > 24 is 'too high'");
        }

        static void Test_EofDuringRound_Aborts()
        {
            // One invalid line, then EOF: the round must abort, print the
            // goodbye, and end (Program maps this to session exit).
            CapturingOutput output = RunGame(new[] { "abc" }, 5, 1);
            Check(output.Contains("Input closed. Goodbye!"), "eof: goodbye printed mid-round");
            Check(output.Contains("Invalid number. Please enter a whole number."), "eof: the valid prompt cycle happened before EOF");
            Check(!output.Contains("ran out of guesses"), "eof: EOF is not a loss");
        }

        static void Test_EofAtPrompt_ExitPath()
        {
            // Immediate EOF on the first prompt: banner + prompt + goodbye.
            CapturingOutput output = RunGame(new string[0], 5, 1);
            Check(output.Lines.Count == 3, "eof@prompt: exactly banner, prompt, goodbye");
            CheckEqual("Input closed. Goodbye!", output.Lines[2], "eof@prompt: goodbye line");
        }

        static void Test_SeededFullTranscript()
        {
            // Full deterministic transcript with seed 1 (secret 24): the exact
            // line sequence, including the 'n=..,fp=..' style is NOT used
            // here (that is the Safari extension's log) — this is the plain
            // console transcript.
            CapturingOutput output = RunGame(new[] { "0", "99", "24" }, 10, 1);
            string expected =
                "The computer has chosen a random whole number between 0-99. You have 10 guesses. Try to guess it.\n" +
                "Guess a number: \n" +
                "Your guess was too low. Try again.\n" +
                "Guess a number: \n" +
                "Your guess was too high. Try again.\n" +
                "Guess a number: \n" +
                "Correct! You have guessed the number.";
            CheckEqual(expected, output.All(), "seeded-transcript: exact output for seed 1, guesses 0,99,24");
        }

        static void Test_TooLowThenTooHighSequence()
        {
            // 20 -> low, 50 -> high (secret 24): both directions in one round.
            CapturingOutput output = RunGame(new[] { "20", "50", "24" }, 10, 1);
            Check(output.Lines[2] == "Your guess was too low. Try again.", "sequence: 20 < 24 low");
            Check(output.Lines[4] == "Your guess was too high. Try again.", "sequence: 50 > 24 high");
            Check(output.Lines[6] == "Correct! You have guessed the number.", "sequence: 24 wins on third valid guess");
        }

        static void Test_ParseCommandLineOptions()
        {
            CapturingOutput out1 = new CapturingOutput();
            CommandLineOptions o1 = GameEngine.ParseCommandLineOptions(new string[0], out1);
            CheckEqual(GameEngine.DefaultMaxGuesses, o1.MaxGuesses, "parse: no args -> default limit");
            CheckEqual(null, o1.Seed, "parse: no args -> no seed");
            Check(out1.Lines.Count == 0, "parse: no args -> no messages");

            CapturingOutput out2 = new CapturingOutput();
            CommandLineOptions o2 = GameEngine.ParseCommandLineOptions(new[] { "15" }, out2);
            CheckEqual(15, o2.MaxGuesses, "parse: valid limit 15");
            Check(out2.Lines.Count == 0, "parse: valid limit -> no message");

            CapturingOutput out3 = new CapturingOutput();
            CommandLineOptions o3 = GameEngine.ParseCommandLineOptions(new[] { "abc" }, out3);
            CheckEqual(GameEngine.DefaultMaxGuesses, o3.MaxGuesses, "parse: 'abc' falls back to default");
            Check(out3.Contains("\"abc\" is not a valid guess limit"), "parse: 'abc' announces the fallback (no silent drop)");

            CapturingOutput out4 = new CapturingOutput();
            CommandLineOptions o4 = GameEngine.ParseCommandLineOptions(new[] { "0" }, out4);
            CheckEqual(GameEngine.DefaultMaxGuesses, o4.MaxGuesses, "parse: 0 falls back to default");
            Check(out4.Contains("is not a valid guess limit"), "parse: 0 announces the fallback");

            CapturingOutput out5 = new CapturingOutput();
            CommandLineOptions o5 = GameEngine.ParseCommandLineOptions(new[] { "999999999" }, out5);
            CheckEqual(GameEngine.MaxGuessLimitCap, o5.MaxGuesses, "parse: 999999999 clamped to the cap");
            Check(out5.Contains("above the maximum of " + GameEngine.MaxGuessLimitCap), "parse: clamp announces itself");

            CapturingOutput out6 = new CapturingOutput();
            CommandLineOptions o6 = GameEngine.ParseCommandLineOptions(new[] { "5", "42" }, out6);
            CheckEqual(5, o6.MaxGuesses, "parse: limit with seed");
            CheckEqual(42, o6.Seed, "parse: seed 42 accepted");
            Check(out6.Lines.Count == 0, "parse: valid seed -> no message");

            CapturingOutput out7 = new CapturingOutput();
            CommandLineOptions o7 = GameEngine.ParseCommandLineOptions(new[] { "5", "xyz" }, out7);
            CheckEqual(null, o7.Seed, "parse: 'xyz' seed dropped -> clock-seeded");
            Check(out7.Contains("is not a valid seed"), "parse: invalid seed announces itself");
        }

        static void Test_CustomRange_SeededTranscript()
        {
            // Seed 1, range 10-50 (41 values) -> secret 20. Exact transcript
            // proves the banner, hints and win all use the custom bounds.
            CapturingOutput output = RunGameRange(new[] { "15", "20" }, 10, 1, 10, 50);
            string expected =
                "The computer has chosen a random whole number between 10-50. You have 10 guesses. Try to guess it.\n" +
                "Guess a number: \n" +
                "Your guess was too low. Try again.\n" +
                "Guess a number: \n" +
                "Correct! You have guessed the number.";
            CheckEqual(expected, output.All(), "custom-range: exact transcript for seed 1, range 10-50 (secret 20)");
        }

        static void Test_CustomRange_EnforcesNewBounds()
        {
            // Range 10-50 (secret 20, seed 1): 5 is below the new minimum and
            // 60 above the new maximum — both rejected against 10..50, not
            // 0..99, and neither consumes the single valid guess.
            CapturingOutput output = RunGameRange(new[] { "5", "60", "20" }, 1, 1, 10, 50);
            Check(output.Contains("Please enter a number between 10 and 50."), "custom-range: bounds message uses 10-50");
            Check(!output.Contains("between 0 and 99"), "custom-range: default bounds never mentioned");
            Check(!output.Contains("too high"), "custom-range: 60 rejected, not played as 'too high'");
            Check(!output.Contains("too low"), "custom-range: 5 rejected, not played as 'too low'");
            Check(output.Contains("Correct! You have guessed the number."), "custom-range: win on the one valid guess (limit 1)");
        }

        static void Test_GuessLimitCap_ScalesWithRange()
        {
            // The cap is the size of the range: N values -> at most N guesses.
            CheckEqual(100, GameEngine.GuessLimitCap(0, 99), "cap: default 0-99 range -> 100");
            CheckEqual(41, GameEngine.GuessLimitCap(10, 50), "cap: 10-50 range -> 41");
            CheckEqual(10, GameEngine.GuessLimitCap(0, 9), "cap: 0-9 range -> 10");
            CheckEqual(1, GameEngine.GuessLimitCap(7, 7), "cap: single-value range -> 1");
            CheckEqual(GameEngine.MaxGuessLimitCap, GameEngine.GuessLimitCap(GameEngine.DefaultMinGuess, GameEngine.DefaultMaxGuess), "cap: constant agrees with the function for the default range");
        }

        static void Test_CustomRange_CapClampsLimit()
        {
            // Limit 500 on the 10-50 range must clamp to 41 (the range size),
            // announcing itself — the same visible-clamp contract as #8.
            CapturingOutput output = new CapturingOutput();
            CommandLineOptions options = GameEngine.ParseCommandLineOptions(new[] { "500", "1", "10", "50" }, output);
            CheckEqual(41, options.MaxGuesses, "custom-range cap: 500 clamped to 41");
            CheckEqual(10, options.MinGuess, "custom-range cap: min 10 parsed");
            CheckEqual(50, options.MaxGuess, "custom-range cap: max 50 parsed");
            Check(output.Contains("above the maximum of 41 for the 10-50 range"), "custom-range cap: clamp announces the range-specific maximum");
        }

        static void Test_CustomRange_ConstructorValidation()
        {
            Random rand = new Random(1);
            CapturingOutput output = new CapturingOutput();
            ScriptedInput input = new ScriptedInput();

            bool negativeMinThrown = false;
            try { new GameEngine(input, output, rand, 10, -1, 50); }
            catch (ArgumentOutOfRangeException) { negativeMinThrown = true; }
            Check(negativeMinThrown, "ctor: negative min throws ArgumentOutOfRangeException");

            bool invertedRangeThrown = false;
            try { new GameEngine(input, output, rand, 10, 50, 10); }
            catch (ArgumentOutOfRangeException) { invertedRangeThrown = true; }
            Check(invertedRangeThrown, "ctor: max == min throws ArgumentOutOfRangeException");

            bool invertedMaxBelowMinThrown = false;
            try { new GameEngine(input, output, rand, 10, 20, 19); }
            catch (ArgumentOutOfRangeException) { invertedMaxBelowMinThrown = true; }
            Check(invertedMaxBelowMinThrown, "ctor: max < min throws ArgumentOutOfRangeException");

            GameEngine engine = new GameEngine(input, output, rand, 7, 10, 50);
            CheckEqual(10, engine.MinGuess, "ctor: MinGuess property set");
            CheckEqual(50, engine.MaxGuess, "ctor: MaxGuess property set");
            CheckEqual(7, engine.MaxGuesses, "ctor: MaxGuesses property set");
        }

        static void Test_ParseCommandLineOptions_Range()
        {
            CapturingOutput out1 = new CapturingOutput();
            CommandLineOptions o1 = GameEngine.ParseCommandLineOptions(new[] { "5", "42" }, out1);
            CheckEqual(null, o1.MinGuess, "parse range: limit+seed only -> no custom range");
            CheckEqual(null, o1.MaxGuess, "parse range: limit+seed only -> MaxGuess null");
            Check(out1.Lines.Count == 0, "parse range: no range -> no message");

            CapturingOutput out2 = new CapturingOutput();
            CommandLineOptions o2 = GameEngine.ParseCommandLineOptions(new[] { "5", "42", "10", "50" }, out2);
            CheckEqual(10, o2.MinGuess, "parse range: valid pair 10 50");
            CheckEqual(50, o2.MaxGuess, "parse range: valid pair max 50");
            CheckEqual(5, o2.MaxGuesses, "parse range: limit kept");
            CheckEqual(42, o2.Seed, "parse range: seed kept");
            Check(out2.Lines.Count == 0, "parse range: valid pair -> no message");

            CapturingOutput out3 = new CapturingOutput();
            CommandLineOptions o3 = GameEngine.ParseCommandLineOptions(new[] { "5", "42", "-5", "50" }, out3);
            CheckEqual(null, o3.MinGuess, "parse range: negative min -> default range");
            Check(out3.Contains("Guess range minimum must be 0 or greater"), "parse range: negative min announces the fallback");

            CapturingOutput out4 = new CapturingOutput();
            CommandLineOptions o4 = GameEngine.ParseCommandLineOptions(new[] { "5", "42", "50", "10" }, out4);
            CheckEqual(null, o4.MaxGuess, "parse range: max <= min -> default range");
            Check(out4.Contains("must be greater than the minimum"), "parse range: inverted range announces the fallback");

            CapturingOutput out5 = new CapturingOutput();
            CommandLineOptions o5 = GameEngine.ParseCommandLineOptions(new[] { "5", "42", "10" }, out5);
            CheckEqual(null, o5.MinGuess, "parse range: lone min (no max) -> default range");
            Check(out5.Contains("is not a valid guess range"), "parse range: lone min announces the fallback");

            CapturingOutput out6 = new CapturingOutput();
            CommandLineOptions o6 = GameEngine.ParseCommandLineOptions(new[] { "5", "42", "abc", "50" }, out6);
            CheckEqual(null, o6.MinGuess, "parse range: non-numeric min -> default range");
            Check(out6.Contains("is not a valid guess range"), "parse range: non-numeric range announces the fallback");
        }

        // -------------------------------------------------------------------
        // Issue #15: large custom ranges near int.MaxValue
        // -------------------------------------------------------------------

        static void Test_GuessLimitCap_LargeRange_NoOverflow()
        {
            // The 0..int.MaxValue range spans 2^31 values, which overflows
            // int in the old `max - min + 1`; the cap must not.
            CheckEqual((int)2147483647, GameEngine.GuessLimitCap(0, int.MaxValue), "cap: 0-int.MaxValue -> int.MaxValue (no overflow)");
            CheckEqual((int)1147483648, GameEngine.GuessLimitCap(1000000000, int.MaxValue), "cap: 1e9-int.MaxValue -> 1147483648");
            CheckEqual(100, GameEngine.GuessLimitCap(0, 99), "cap: small ranges unaffected");
        }

        static void Test_ParseCommandLineOptions_OverflowRange_FallsBack()
        {
            // Repro 1 from the issue: 0-2147483647 is exactly 2^31 values —
            // one too many for Random.Next(int, int). Must be announced and
            // fall back to 0-99, never throw.
            CapturingOutput output = new CapturingOutput();
            CommandLineOptions options = GameEngine.ParseCommandLineOptions(new[] { "10", "1", "0", "2147483647" }, output);
            CheckEqual(null, options.MinGuess, "overflow range: rejected, default range used");
            CheckEqual(null, options.MaxGuess, "overflow range: MaxGuess null");
            CheckEqual(10, options.MaxGuesses, "overflow range: limit kept (clamped against the DEFAULT range)");
            Check(output.Contains("is too large"), "overflow range: rejection announced");
            Check(output.Contains("using the default range 0-99"), "overflow range: fallback announced");
            // The cap clamp must run against the default range (cap 100), not
            // a bogus or overflowing one.
            Check(!output.Contains("above the maximum"), "overflow range: no bogus cap clamp");
        }

        static void Test_ParseCommandLineOptions_IntMaxValueRange_Valid()
        {
            // Repro 2 from the issue: 1e9-2147483647 spans 1147483648 values
            // — within Random.Next's reach. Must be accepted (the old code
            // crashed in PlayRound on MaxGuess + 1).
            CapturingOutput output = new CapturingOutput();
            CommandLineOptions options = GameEngine.ParseCommandLineOptions(new[] { "1", "1", "1000000000", "2147483647" }, output);
            CheckEqual(1000000000, options.MinGuess, "int-max range: min accepted");
            CheckEqual(2147483647, options.MaxGuess, "int-max range: max accepted");
            CheckEqual(1, options.MaxGuesses, "int-max range: limit 1 kept");
            Check(output.Lines.Count == 0, "int-max range: no messages for a valid range");

            // And the engine itself must play it without overflowing the
            // secret draw.
            CapturingOutput out2 = new CapturingOutput();
            GameEngine engine = new GameEngine(new ScriptedInput(), out2, new Random(1), 1, 1000000000, int.MaxValue);
            RoundOutcome outcome = engine.PlayRound();   // immediate EOF -> aborted, secret already drawn
            CheckEqual(RoundOutcome.AbortedByInput, outcome, "int-max range: PlayRound survives the secret draw (EOF abort)");
            Check(out2.Contains("between 1000000000-2147483647"), "int-max range: banner uses the custom bounds");
        }

        static void Test_ParseCommandLineOptions_MalformedRange_NoLeftoverLocals()
        {
            // Repro 3 from the issue: a malformed 2nd range value used to
            // leave half-parsed locals (5, 0) behind, so the cap clamp ran
            // against a bogus "5-0" range and crashed. Now the invalid pair
            // resets to the defaults before the clamp.
            CapturingOutput output = new CapturingOutput();
            CommandLineOptions options = GameEngine.ParseCommandLineOptions(new[] { "10", "1", "5", "abc" }, output);
            CheckEqual(null, options.MinGuess, "malformed range: rejected, default range used");
            CheckEqual(10, options.MaxGuesses, "malformed range: limit kept (valid against the default range)");
            Check(output.Contains("is not a valid guess range"), "malformed range: rejection announced");
            Check(!output.Contains("above the maximum"), "malformed range: no bogus cap clamp (no leftover locals)");
        }

        static void Test_PlayRound_SecretAtIntMaxValue()
        {
            // The secret-draw path itself: a range ending exactly at
            // int.MaxValue must not compute MaxGuess + 1 (the old code
            // crashed here). The two-value range [Max-1, Max] is winnable by
            // guessing both values, so a Won outcome proves the draw ran.
            CapturingOutput output = new CapturingOutput();
            GameEngine engine = new GameEngine(
                new ScriptedInput((int.MaxValue - 1).ToString(), int.MaxValue.ToString()),
                output, new Random(1), 2, int.MaxValue - 1, int.MaxValue);
            RoundOutcome outcome = engine.PlayRound();
            CheckEqual(RoundOutcome.Won, outcome, "secret@max: range ending at int.MaxValue plays and can be won");
            Check(output.Contains("Correct! You have guessed the number."), "secret@max: win message");
            Check(output.Contains("between 2147483646-2147483647"), "secret@max: banner uses the custom bounds");
        }

        // -------------------------------------------------------------------
        // Issue #16: help flag
        // -------------------------------------------------------------------

        static void Test_ParseCommandLineOptions_Help()
        {
            CapturingOutput out1 = new CapturingOutput();
            CommandLineOptions o1 = GameEngine.ParseCommandLineOptions(new[] { "-h" }, out1);
            Check(o1.ShowHelp, "help: -h sets ShowHelp");
            CheckEqual(1, out1.Lines.Count, "help: -h prints exactly one line (the usage block)");
            Check(out1.Lines[0].StartsWith("Usage: Guess.exe [maxGuesses] [seed] [min] [max]"), "help: usage line first");

            CapturingOutput out2 = new CapturingOutput();
            CommandLineOptions o2 = GameEngine.ParseCommandLineOptions(new[] { "--help" }, out2);
            Check(o2.ShowHelp, "help: --help sets ShowHelp");
            Check(out2.Lines[0].StartsWith("Usage: Guess.exe"), "help: --help prints the usage line");

            CapturingOutput out3 = new CapturingOutput();
            CommandLineOptions o3 = GameEngine.ParseCommandLineOptions(new[] { "?" }, out3);
            Check(o3.ShowHelp, "help: ? sets ShowHelp");

            // Help wins even when mixed with other (invalid-looking) args.
            CapturingOutput out4 = new CapturingOutput();
            CommandLineOptions o4 = GameEngine.ParseCommandLineOptions(new[] { "abc", "-h" }, out4);
            Check(o4.ShowHelp, "help: -h anywhere on the command line");
            Check(out4.Lines.Count == 1, "help: only the usage is printed, no validation noise");

            // A game that isn't a help request must not set the flag.
            CapturingOutput out5 = new CapturingOutput();
            CommandLineOptions o5 = GameEngine.ParseCommandLineOptions(new[] { "10", "1" }, out5);
            Check(!o5.ShowHelp, "help: normal args do not set ShowHelp");

            // Usage text documents the full optional CLI.
            Check(GameEngine.UsageText.Contains("[maxGuesses] [seed] [min] [max]"), "help: usage documents the full CLI");
        }

        // -------------------------------------------------------------------
        // Issue #20: Windows-console help idioms (/? /help -help help)
        // -------------------------------------------------------------------

        static void Test_IsHelpFlag_WindowsIdioms()
        {
            // The four new idioms are help flags.
            Check(GameEngine.IsHelpFlag("/?"), "win-help: /? is a help flag");
            Check(GameEngine.IsHelpFlag("/help"), "win-help: /help is a help flag");
            Check(GameEngine.IsHelpFlag("-help"), "win-help: -help is a help flag");
            Check(GameEngine.IsHelpFlag("help"), "win-help: bare help is a help flag");

            // The long forms match case-insensitively.
            Check(GameEngine.IsHelpFlag("HELP"), "win-help: HELP is a help flag (case-insensitive)");
            Check(GameEngine.IsHelpFlag("/HELP"), "win-help: /HELP is a help flag (case-insensitive)");
            Check(GameEngine.IsHelpFlag("--Help"), "win-help: --Help is a help flag (case-insensitive)");
            Check(GameEngine.IsHelpFlag("-Help"), "win-help: -Help is a help flag (case-insensitive)");

            // Surrounding whitespace is ignored (console args can carry it).
            Check(GameEngine.IsHelpFlag("  /?  "), "win-help: /? with surrounding whitespace is a help flag");
            Check(GameEngine.IsHelpFlag(" help "), "win-help: help with surrounding whitespace is a help flag");

            // Regression: the original three forms still work.
            Check(GameEngine.IsHelpFlag("-h"), "win-help: -h still a help flag (regression)");
            Check(GameEngine.IsHelpFlag("--help"), "win-help: --help still a help flag (regression)");
            Check(GameEngine.IsHelpFlag("?"), "win-help: ? still a help flag (regression)");

            // Not help flags: numbers, null, empty, whitespace-only, and
            // lookalikes that differ from every documented form.
            Check(!GameEngine.IsHelpFlag("0"), "win-help: 0 is not a help flag");
            Check(!GameEngine.IsHelpFlag("5"), "win-help: 5 is not a help flag");
            Check(!GameEngine.IsHelpFlag(null), "win-help: null is not a help flag");
            Check(!GameEngine.IsHelpFlag(""), "win-help: empty string is not a help flag");
            Check(!GameEngine.IsHelpFlag("   "), "win-help: whitespace-only is not a help flag");
            Check(!GameEngine.IsHelpFlag("/h"), "win-help: /h is not a help flag (not documented)");
            Check(!GameEngine.IsHelpFlag("h"), "win-help: bare h is not a help flag (not documented)");
            Check(!GameEngine.IsHelpFlag("help me"), "win-help: 'help me' is not a help flag (extra words)");
            Check(!GameEngine.IsHelpFlag("helpful"), "win-help: helpful is not a help flag (prefix mismatch)");

            // Parsing: the new idioms set ShowHelp and print only the usage,
            // no round is started (no validation noise, no extra lines).
            foreach (string idiom in new[] { "/?", "/help", "-help", "help", "HELP" })
            {
                CapturingOutput outN = new CapturingOutput();
                CommandLineOptions oN = GameEngine.ParseCommandLineOptions(new[] { idiom }, outN);
                Check(oN.ShowHelp, "win-help: '" + idiom + "' sets ShowHelp");
                CheckEqual(1, outN.Lines.Count, "win-help: '" + idiom + "' prints exactly one line (the usage block)");
            }

            // A new idiom wins over other args too (any position, like -h).
            CapturingOutput outMix = new CapturingOutput();
            CommandLineOptions oMix = GameEngine.ParseCommandLineOptions(new[] { "10", "1", "/?" }, outMix);
            Check(oMix.ShowHelp, "win-help: /? anywhere on the command line");
            CheckEqual(1, outMix.Lines.Count, "win-help: /? mixed with other args prints only the usage");

            // Usage text now documents the new forms.
            Check(GameEngine.UsageText.Contains("/?"), "win-help: usage documents /?");
            Check(GameEngine.UsageText.Contains("/help"), "win-help: usage documents /help");
            Check(GameEngine.UsageText.Contains("-help"), "win-help: usage documents -help");
            Check(GameEngine.UsageText.Contains("help"), "win-help: usage documents help");
        }

        // -------------------------------------------------------------------
        // Issue #18: extra positional args are announced, never dropped
        // -------------------------------------------------------------------

        static void Test_ParseCommandLineOptions_ExtraArgs()
        {
            // One extra arg: announced, first four still parse (issue #18).
            CapturingOutput out1 = new CapturingOutput();
            CommandLineOptions o1 = GameEngine.ParseCommandLineOptions(new[] { "10", "1", "10", "50", "999" }, out1);
            Check(out1.Lines.Count == 1, "extras: exactly one notice");
            Check(out1.Lines[0].Contains("Ignoring extra argument"), "extras: notice names the extras");
            Check(out1.Lines[0].Contains("\"999\""), "extras: the stray value is quoted in the notice");
            CheckEqual(10, o1.MaxGuesses, "extras: maxGuesses still parsed from arg 1");
            CheckEqual(1, o1.Seed, "extras: seed still parsed from arg 2");
            CheckEqual(10, o1.MinGuess, "extras: min still parsed from arg 3");
            CheckEqual(50, o1.MaxGuess, "extras: max still parsed from arg 4");
            Check(!o1.ShowHelp, "extras: not treated as help");

            // Several extra args: all listed, plural notice.
            CapturingOutput out2 = new CapturingOutput();
            CommandLineOptions o2 = GameEngine.ParseCommandLineOptions(new[] { "5", "2", "0", "4", "x", "y" }, out2);
            Check(out2.Lines[0].Contains("Ignoring extra arguments \"x\", \"y\""), "extras: multiple extras listed in order");
            CheckEqual(5, o2.MaxGuesses, "extras(2): maxGuesses unaffected");
            CheckEqual(0, o2.MinGuess, "extras(2): min unaffected");
            CheckEqual(4, o2.MaxGuess, "extras(2): max unaffected");

            // Exactly four args: the documented maximum — no notice at all.
            CapturingOutput out3 = new CapturingOutput();
            GameEngine.ParseCommandLineOptions(new[] { "10", "1", "10", "50" }, out3);
            Check(out3.Lines.Count == 0, "extras: 4 args (the documented max) prints nothing");

            // Extras + invalid range: both notices, in parse order, and the
            // range still falls back to the default.
            CapturingOutput out4 = new CapturingOutput();
            CommandLineOptions o4 = GameEngine.ParseCommandLineOptions(new[] { "10", "1", "50", "10", "zz" }, out4);
            CheckEqual(2, out4.Lines.Count, "extras: invalid range AND extras -> two notices");
            Check(out4.Lines[0].Contains("must be greater than the minimum"), "extras: range notice first (parsed first)");
            Check(out4.Lines[1].Contains("Ignoring extra argument"), "extras: extras notice second");
            Check(!o4.MinGuess.HasValue, "extras: invalid range still falls back to the default");
        }

        // -------------------------------------------------------------------
        // Issue #23: typing help/? at the in-game guess prompt
        // -------------------------------------------------------------------

        static void Test_InRoundHelp_PrintsReminder_DoesNotConsumeAGuess()
        {
            // Seed 1 -> secret 24. Limit 2: 'help' and '?' must not consume
            // guesses, so the round still wins with a single valid guess.
            CapturingOutput output = RunGame(new[] { "help", "0", "?", "24" }, 2, 1);
            Check(output.Contains("Number is between 0 and 99"), "in-round help: reminder states the range");
            Check(output.Contains("2 guesses left"), "in-round help: reminder states remaining guesses before any guess (limit 2)");
            Check(output.Contains("'q' to quit"), "in-round help: reminder documents the quit key");
            Check(output.Contains("too low"), "in-round help: a real guess still happened (0 < 24)");
            Check(output.Contains("Correct! You have guessed the number."), "in-round help: win after 2 help prompts + 2 valid guesses (limit 2)");
            Check(!output.Contains("Invalid number"), "in-round help: help/? are not rejected as invalid input");

            // Exact reminder wording after one valid guess (limit 2):
            // "1 guess left", singular form, and exactly one such line.
            CapturingOutput output2 = RunGame(new[] { "0", "help", "24" }, 2, 1);
            const string exactReminder = "Number is between 0 and 99 - 1 guess left. Type a whole number to guess; 'help' or '?' for this reminder; 'q' to quit (does not count as a guess).";
            int reminderLines = 0;
            foreach (string line in output2.Lines)
            {
                if (line == exactReminder) reminderLines++;
            }
            Check(reminderLines == 1, "in-round help: exact reminder line after one used guess");

            // Case-insensitive (matching the command-line treatment).
            CapturingOutput output3 = RunGame(new[] { "HELP", "24" }, 1, 1);
            Check(output3.Contains("Number is between 0 and 99"), "in-round help: HELP (upper case) also reminds");
            Check(output3.Contains("Correct!"), "in-round help: HELP did not consume the only guess");

            // The usage text now documents the in-round keys.
            Check(GameEngine.UsageText.Contains("'help' or '?'"), "in-round help: usage documents the in-round help key");
            Check(GameEngine.UsageText.Contains("'q', 'quit' or 'exit'"), "in-round help: usage documents the quit keys");
        }

        // -------------------------------------------------------------------
        // Issue #24: q/quit/exit ends the round cleanly mid-round
        // -------------------------------------------------------------------

        static void Test_InRoundQuit_ExitsCleanly_DoesNotConsumeAGuess()
        {
            // 'q' on the first prompt: banner + prompt + goodbye, nothing
            // else — no guess counted, no loss, no play-again.
            CapturingOutput output = RunGame(new[] { "q" }, 10, 1);
            CheckEqual(3, output.Lines.Count, "in-round quit: exactly banner, prompt, goodbye");
            CheckEqual("Goodbye!", output.Lines[2], "in-round quit: goodbye line");
            Check(!output.Contains("Invalid number"), "in-round quit: q is not rejected as invalid input");
            Check(!output.Contains("too low"), "in-round quit: no guess was played");
            Check(!output.Contains("ran out of guesses"), "in-round quit: quitting is not a loss");
            Check(!output.Contains("Play again"), "in-round quit: session ends, no play-again prompt");

            // 'quit' and 'exit' work too, and case-insensitively.
            foreach (string word in new[] { "quit", "EXIT", "  q  " })
            {
                CapturingOutput out2 = RunGame(new[] { word }, 5, 1);
                Check(out2.Contains("Goodbye!"), "in-round quit: '" + word + "' ends the round with a goodbye");
                Check(!out2.Contains("Invalid number"), "in-round quit: '" + word + "' is not invalid input");
            }

            // Quitting does not consume guesses: one 'q' after two valid
            // guesses still leaves the round in the aborted (not lost) state.
            CapturingOutput output2 = RunGame(new[] { "0", "1", "q" }, 10, 1);
            Check(output2.Contains("too low"), "in-round quit: earlier guesses were played");
            Check(output2.Contains("Goodbye!"), "in-round quit: q after real guesses still quits cleanly");
            Check(!output2.Contains("ran out of guesses"), "in-round quit: not a loss even with guesses used");
        }

        // -------------------------------------------------------------------
        // Issue #27: forgiving play-again prompt helpers (IsYes / IsNo)
        // -------------------------------------------------------------------

        static void Test_PlayAgainYesNo()
        {
            // Explicit yes answers (trimmed, case-insensitive).
            foreach (string yes in new[] { "y", "Y", "yes", "YES", " y " })
            {
                Check(GameEngine.IsYes(yes), "play-again yes: '" + yes + "' is yes");
                Check(!GameEngine.IsNo(yes), "play-again yes: '" + yes + "' is not no");
            }

            // Explicit no answers (trimmed, case-insensitive).
            foreach (string no in new[] { "n", "N", "no", "NO", " no " })
            {
                Check(GameEngine.IsNo(no), "play-again no: '" + no + "' is no");
                Check(!GameEngine.IsYes(no), "play-again no: '" + no + "' is not yes");
            }

            // Garbage / unrecognized answers: neither yes nor no (re-asked by Program).
            foreach (string garbage in new[] { "n0", "yup", "sure", "yy", "", "   ", "2", null })
            {
                string label = garbage == null ? "<null>" : "'" + garbage + "'";
                Check(!GameEngine.IsYes(garbage), "play-again garbage: " + label + " is not yes");
                Check(!GameEngine.IsNo(garbage), "play-again garbage: " + label + " is not no");
            }
        }

        // -------------------------------------------------------------------
        // Issue #32: CLI args actually plumb into the engine (end-to-end)
        // -------------------------------------------------------------------

        static GameEngine BuildEngineFromArgs(string[] args, IGameInput input, IGameOutput output, out CommandLineOptions options)
        {
            // Mirror Program.Main's exact construction path so any drift in
            // how parsed CLI options wire into Random and GameEngine is caught.
            options = GameEngine.ParseCommandLineOptions(args, output);
            Random rand = options.Seed.HasValue ? new Random(options.Seed.Value) : new Random();
            return options.MinGuess.HasValue
                ? new GameEngine(input, output, rand, options.MaxGuesses, options.MinGuess.Value, options.MaxGuess.Value)
                : new GameEngine(input, output, rand, options.MaxGuesses);
        }

        static void Test_ArgsPlumbIntoEngine_SeededRound()
        {
            string[] args = new[] { "3", "1" };

            CapturingOutput out1 = new CapturingOutput();
            CommandLineOptions opts1;
            GameEngine engine1 = BuildEngineFromArgs(args, new ScriptedInput("0", "1", "2"), out1, out opts1);

            CapturingOutput out2 = new CapturingOutput();
            CommandLineOptions opts2;
            GameEngine engine2 = BuildEngineFromArgs(args, new ScriptedInput("0", "1", "2"), out2, out opts2);

            CheckEqual(3, engine1.MaxGuesses, "args-plumb seeded: instance 1 MaxGuesses == 3");
            CheckEqual(3, engine2.MaxGuesses, "args-plumb seeded: instance 2 MaxGuesses == 3");
            CheckEqual(1, opts1.Seed, "args-plumb seeded: seed 1 parsed");

            RoundOutcome outcome1 = engine1.PlayRound();
            RoundOutcome outcome2 = engine2.PlayRound();

            CheckEqual(RoundOutcome.RanOutOfGuesses, outcome1, "args-plumb seeded: instance 1 ran out at limit 3");
            CheckEqual(RoundOutcome.RanOutOfGuesses, outcome2, "args-plumb seeded: instance 2 ran out at limit 3");
            string reveal1 = out1.Lines[out1.Lines.Count - 1];
            string reveal2 = out2.Lines[out2.Lines.Count - 1];
            Check(reveal1.Contains("The number was "), "args-plumb seeded: secret revealed on loss");
            CheckEqual(reveal1, reveal2, "args-plumb seeded: same secret across two independent instances");
            CheckEqual(out1.All(), out2.All(), "args-plumb seeded: identical full transcript across instances");
        }

        static void Test_ArgsPlumbIntoEngine_CustomRange()
        {
            string[] args = new[] { "2", "1", "10", "50" };

            // First round: win on the seeded secret (20 for seed 1, range 10-50).
            CapturingOutput outWin = new CapturingOutput();
            CommandLineOptions optsWin;
            GameEngine engineWin = BuildEngineFromArgs(args, new ScriptedInput("20"), outWin, out optsWin);

            CheckEqual(2, engineWin.MaxGuesses, "args-plumb custom-range: MaxGuesses == 2");
            CheckEqual(10, engineWin.MinGuess, "args-plumb custom-range: MinGuess == 10");
            CheckEqual(50, engineWin.MaxGuess, "args-plumb custom-range: MaxGuess == 50");

            RoundOutcome winOutcome = engineWin.PlayRound();
            Check(outWin.Lines.Count > 0 && outWin.Lines[0].Contains("between 10-50"), "args-plumb custom-range: banner contains 'between 10-50'");
            Check(outWin.Lines.Count > 0 && outWin.Lines[0].Contains("You have 2 guesses"), "args-plumb custom-range: banner reflects limit 2");
            CheckEqual(RoundOutcome.Won, winOutcome, "args-plumb custom-range: guessing 20 wins (seeded secret is 20)");
            Check(outWin.Contains("Correct! You have guessed the number."), "args-plumb custom-range: win message printed");

            // Second round: lose after 2 wrong guesses to confirm secret == 20 explicitly.
            CapturingOutput outLose = new CapturingOutput();
            CommandLineOptions optsLose;
            GameEngine engineLose = BuildEngineFromArgs(args, new ScriptedInput("10", "11"), outLose, out optsLose);
            RoundOutcome loseOutcome = engineLose.PlayRound();
            CheckEqual(RoundOutcome.RanOutOfGuesses, loseOutcome, "args-plumb custom-range: 2 wrong guesses exhaust limit 2");
            Check(outLose.Contains("The number was 20."), "args-plumb custom-range: revealed secret for (seed 1, 10-50) is 20");
        }

        static void Test_ArgsPlumbIntoEngine_InvalidLimitFallsBack()
        {
            string[] args = new[] { "abc", "1" };

            CapturingOutput output = new CapturingOutput();
            CommandLineOptions options;
            GameEngine engine = BuildEngineFromArgs(args, new ScriptedInput("24"), output, out options);

            CheckEqual(GameEngine.DefaultMaxGuesses, options.MaxGuesses, "args-plumb invalid-limit: MaxGuesses falls back to 10");
            CheckEqual(1, options.Seed, "args-plumb invalid-limit: Seed == 1 preserved");
            Check(output.Contains("is not a valid guess limit"), "args-plumb invalid-limit: fallback notice captured");
            CheckEqual(10, engine.MaxGuesses, "args-plumb invalid-limit: engine receives fallback MaxGuesses == 10");

            RoundOutcome outcome = engine.PlayRound();
            Check(output.Contains("You have 10 guesses"), "args-plumb invalid-limit: banner announces 10 guesses");
            CheckEqual(RoundOutcome.Won, outcome, "args-plumb invalid-limit: seed 1 still plumbs into engine (secret 24)");
        }
    }
}
