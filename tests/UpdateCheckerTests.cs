using System;
using System.Collections.Generic;

namespace LenovoController.Tests
{
    internal static class UpdateCheckerTests
    {
        internal static void Register(List<TestCase> tests)
        {
            tests.Add(new TestCase("UpdateCheck_IsCheckDue_OffAlwaysFalse", IsCheckDueOffAlwaysFalse));
            tests.Add(new TestCase("UpdateCheck_IsCheckDue_DailyInterval", IsCheckDueDailyInterval));
            tests.Add(new TestCase("UpdateCheck_IsCheckDue_WeeklyInterval", IsCheckDueWeeklyInterval));
            tests.Add(new TestCase("UpdateCheck_IsCheckDue_MissingAndClockSkew", IsCheckDueMissingAndClockSkew));
            tests.Add(new TestCase("UpdateCheck_ResolveFrequency_LegacyAndInvalid", ResolveFrequencyLegacyAndInvalid));
            tests.Add(new TestCase("UpdateCheck_TryParseValidReleaseUrl_ValidUrls", ValidReleaseUrlsAccepted));
            tests.Add(new TestCase("UpdateCheck_TryParseValidReleaseUrl_RejectsUnsafeUrls", UnsafeReleaseUrlsRejected));
        }

        private static void IsCheckDueOffAlwaysFalse()
        {
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Assert.False(UpdateChecker.IsCheckDue(UpdateCheckFrequency.Off, null, now), "Off with null");
            Assert.False(UpdateChecker.IsCheckDue(UpdateCheckFrequency.Off, now.AddDays(-30), now), "Off with old check");
            Assert.False(UpdateChecker.IsCheckDue(UpdateCheckFrequency.Off, now.AddDays(5), now), "Off with future skew");
        }

        private static void IsCheckDueDailyInterval()
        {
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Assert.False(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, now.AddHours(-23).AddMinutes(-59), now),
                "Daily under 24h");
            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, now.AddHours(-24), now),
                "Daily at exact 24h");
            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, now.AddHours(-25), now),
                "Daily over 24h");
        }

        private static void IsCheckDueWeeklyInterval()
        {
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Assert.False(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, now.AddDays(-6).AddHours(-23), now),
                "Weekly under 7 days");
            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, now.AddDays(-7), now),
                "Weekly at exact 7 days");
            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, now.AddDays(-10), now),
                "Weekly over 7 days");
        }

        private static void IsCheckDueMissingAndClockSkew()
        {
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Assert.True(UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, null, now), "Missing timestamp Daily");
            Assert.True(UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, null, now), "Missing timestamp Weekly");

            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, now.AddDays(1).AddSeconds(1), now),
                "Future clock skew > 1d Daily");
            Assert.True(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, now.AddDays(2), now),
                "Future clock skew > 1d Weekly");

            Assert.False(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Daily, now.AddHours(12), now),
                "Mild future skew (+12h) Daily");
            Assert.False(
                UpdateChecker.IsCheckDue(UpdateCheckFrequency.Weekly, now.AddHours(12), now),
                "Mild future skew (+12h) Weekly");
        }

        private static void ResolveFrequencyLegacyAndInvalid()
        {
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency(null, null), "Both missing -> Off");
            Assert.Equal(UpdateCheckFrequency.Weekly, UpdateChecker.ResolveFrequency(null, 1), "Legacy 1 -> Weekly");
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency(null, 0), "Legacy 0 -> Off");
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency(null, "1"), "Legacy bad type -> Off");
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency(0, 1), "Explicit Off overrides legacy 1");
            Assert.Equal(UpdateCheckFrequency.Daily, UpdateChecker.ResolveFrequency(1, 0), "Explicit Daily overrides legacy 0");
            Assert.Equal(UpdateCheckFrequency.Weekly, UpdateChecker.ResolveFrequency(2, 0), "Explicit Weekly");
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency(99, 1), "Out-of-range value -> Off");
            Assert.Equal(UpdateCheckFrequency.Off, UpdateChecker.ResolveFrequency("2", 1), "Wrong value type -> Off");
        }

        private static void ValidReleaseUrlsAccepted()
        {
            Version version;
            string canonicalUrl;

            bool ok = UpdateChecker.TryParseValidReleaseUrl(
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                out version,
                out canonicalUrl);
            Assert.True(ok, "Canonical release URL accepted");
            Assert.Equal(new Version(1, 2, 3), version, "Parsed version 1.2.3");
            Assert.Equal(
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                canonicalUrl,
                "Canonical URL preserved");

            ok = UpdateChecker.TryParseValidReleaseUrl(
                "HTTPS://GITHUB.COM/Delroy09/LenovoController-Next/releases/tag/V2.0.10",
                out version,
                out canonicalUrl);
            Assert.True(ok, "Case-insensitive host/scheme/tag accepted");
            Assert.Equal(new Version(2, 0, 10), version, "Parsed version 2.0.10");
            Assert.Equal(
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v2.0.10",
                canonicalUrl,
                "Canonical URL normalized");
        }

        private static void UnsafeReleaseUrlsRejected()
        {
            string[] invalidUrls = new[]
            {
                null,
                "",
                "http://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                "https://evil.example/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                "https://user@github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3?download=1",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3#notes",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3/",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.02.3",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3&calc.exe",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v99999999999999.0.0",
                "https://github.com/OtherOwner/LenovoController-Next/releases/tag/v1.2.3",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3\n",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3\r\n",
                " https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3",
                "https://github.com/Delroy09/LenovoController-Next/releases/tag/v1.2.3 "
            };

            foreach (string url in invalidUrls)
            {
                Version version;
                string canonicalUrl;
                bool ok = UpdateChecker.TryParseValidReleaseUrl(url, out version, out canonicalUrl);
                Assert.False(ok, "URL should be rejected: " + (url ?? "<null>"));
            }
        }
    }
}
