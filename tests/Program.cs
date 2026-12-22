using System;
using System.Collections.Generic;

namespace LenovoController.Tests
{
    internal static class Assert
    {
        internal static void True(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("Expected true: " + message);
        }

        internal static void False(bool condition, string message)
        {
            if (condition)
                throw new InvalidOperationException("Expected false: " + message);
        }

        internal static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    string.Format(
                        "{0} (expected: '{1}', actual: '{2}')",
                        message,
                        expected,
                        actual));
            }
        }
    }

    internal sealed class TestCase
    {
        internal TestCase(string name, Action run)
        {
            Name = name;
            Run = run;
        }

        internal string Name { get; private set; }
        internal Action Run { get; private set; }
    }

    internal static class Program
    {
        private static int Main()
        {
            var tests = new List<TestCase>();
            StartupTaskManagerTests.Register(tests);
            UpdateCheckerTests.Register(tests);
            BatteryAutomationPolicyTests.Register(tests);

            int passed = 0;
            int failed = 0;

            foreach (TestCase test in tests)
            {
                try
                {
                    test.Run();
                    passed++;
                    Console.WriteLine("[PASS] " + test.Name);
                }
                catch (Exception exception)
                {
                    failed++;
                    Console.Error.WriteLine("[FAIL] " + test.Name + ": " + exception.Message);
                }
            }

            Console.WriteLine(
                string.Format("Total: {0}, Passed: {1}, Failed: {2}", tests.Count, passed, failed));

            return failed == 0 ? 0 : 1;
        }
    }
}
