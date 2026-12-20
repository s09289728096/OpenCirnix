using System;
using System.IO;

namespace Cirnix.Tests
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool runBaseline = false;
            bool runTests = false;
            string outPath = Path.Combine(Environment.CurrentDirectory, "baseline_benchmarks.json");

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--baseline", StringComparison.OrdinalIgnoreCase))
                {
                    runBaseline = true;
                }
                else if (string.Equals(arg, "--tests", StringComparison.OrdinalIgnoreCase))
                {
                    runTests = true;
                }
                else if (string.Equals(arg, "--out", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("Missing value for --out");
                        return 2;
                    }
                    outPath = args[++i];
                }
                else if (string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) || arg == "-h")
                {
                    Console.WriteLine("Usage: Cirnix.Tests.exe [--baseline --out <path>] [--tests]");
                    return 0;
                }
                else
                {
                    Console.Error.WriteLine("Unknown argument: " + arg);
                    return 2;
                }
            }

            if (!runBaseline && !runTests)
            {
                runTests = true;
            }

            int exitCode = 0;
            try
            {
                if (runBaseline)
                {
                    BaselineBenchmarks.RunAll(outPath);
                }
                if (runTests)
                {
                    int testFailures = TestRunner.RunAll();
                    if (testFailures > 0)
                    {
                        exitCode = 1;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Fatal error: " + ex);
                return 1;
            }

            return exitCode;
        }
    }
}
