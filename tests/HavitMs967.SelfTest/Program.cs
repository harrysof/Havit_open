using HavitMs967.Diagnostics;

namespace HavitMs967.SelfTestRunner;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string? configPath = null;
        if (args.Length >= 2 && args[0] == "--config")
        {
            configPath = args[1];
        }
        else if (args.Length == 1)
        {
            configPath = args[0];
        }

        List<TestResult> results = SelfTest.Run(configPath);
        int passed = results.Count(r => r.Passed);
        int failed = results.Count(r => !r.Passed && !r.Skipped);
        int skipped = results.Count(r => r.Skipped);

        Console.WriteLine("Havit Open self-test (no hardware required)");
        Console.WriteLine();
        foreach (TestResult r in results)
        {
            if (r.Skipped)
                Write("SKIP", r.Name, r.Detail, ConsoleColor.Yellow);
            else if (r.Passed)
                Write("PASS", r.Name, r.Detail, ConsoleColor.Green);
            else
                Write("FAIL", r.Name, r.Detail, ConsoleColor.Red);
        }

        Console.WriteLine();
        Console.WriteLine($"Summary: {passed} passed, {failed} failed, {skipped} skipped");
        return failed == 0 ? 0 : 1;
    }

    private static void Write(string badge, string name, string detail, ConsoleColor color)
    {
        ConsoleColor old = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.Write($"[{badge}] ");
        Console.ForegroundColor = old;
        Console.WriteLine($"{name}: {detail}");
    }
}
