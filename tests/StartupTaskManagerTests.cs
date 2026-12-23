using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace LenovoController.Tests
{
    internal static class StartupTaskManagerTests
    {
        private const string TaskNamespaceUri = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        private const string TestSid = "S-1-5-21-1000000000-2000000000-3000000000-1001";

        internal static void Register(List<TestCase> tests)
        {
            tests.Add(new TestCase("TaskXml_EmitsDelayStrictlyAfterUserId", EmitsDelayStrictlyAfterUserId));
            tests.Add(new TestCase("TaskXml_OmitsDelayWhenZeroOrNegative", OmitsDelayWhenZeroOrNegative));
            tests.Add(new TestCase("TaskXml_QuotesCommandWithSpacesOnly", QuotesCommandWithSpacesOnly));
            tests.Add(new TestCase("TaskXml_MinimizedArgumentPresence", MinimizedArgumentPresence));
            tests.Add(new TestCase("TaskXml_IncludesRequiredSettingsAndPrincipal", IncludesRequiredSettingsAndPrincipal));
            tests.Add(new TestCase("TaskXml_ParsesStandardAndNormalizedDelays", ParsesStandardAndNormalizedDelays));
            tests.Add(new TestCase("TaskXml_HandlesMissingMalformedAndNegativeDelay", HandlesMissingMalformedAndNegativeDelay));
            tests.Add(new TestCase("TaskXml_ParsesQuotedCommandAndMinimizedFlags", ParsesQuotedCommandAndMinimizedFlags));
            tests.Add(new TestCase("TaskXml_ParsesWithoutNamespaceFallback", ParsesWithoutNamespaceFallback));
            tests.Add(new TestCase("TaskXml_NormalizeExecutablePath_EdgeCases", NormalizeExecutablePathEdgeCases));
        }

        private static XDocument LoadStrict(string xml)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using (var reader = new StringReader(xml))
            using (XmlReader xmlReader = XmlReader.Create(reader, settings))
            {
                return XDocument.Load(xmlReader);
            }
        }

        private static void EmitsDelayStrictlyAfterUserId()
        {
            string xml = StartupTaskManager.BuildTaskXml(
                TestSid,
                @"C:\Tools\LenovoController-Next.exe",
                @"C:\Tools",
                true,
                15);

            XDocument doc = LoadStrict(xml);
            XNamespace ns = TaskNamespaceUri;
            Assert.Equal("1.2", (string) doc.Root.Attribute("version"), "Task schema version");

            XElement trigger = doc.Root.Descendants(ns + "LogonTrigger").Single();
            List<string> childNames = trigger.Elements().Select(e => e.Name.LocalName).ToList();
            Assert.Equal(3, childNames.Count, "LogonTrigger child count");
            Assert.Equal("Enabled", childNames[0], "First child should be Enabled");
            Assert.Equal("UserId", childNames[1], "Second child should be UserId");
            Assert.Equal("Delay", childNames[2], "Third child should be Delay");
            Assert.Equal("PT15S", trigger.Element(ns + "Delay").Value, "Delay ISO-8601 value");
            Assert.Equal(TestSid, trigger.Element(ns + "UserId").Value, "Trigger UserId");
        }

        private static void OmitsDelayWhenZeroOrNegative()
        {
            XNamespace ns = TaskNamespaceUri;
            int[] values = new[] { 0, -5 };
            foreach (int delay in values)
            {
                string xml = StartupTaskManager.BuildTaskXml(
                    TestSid,
                    @"C:\Tools\LenovoController-Next.exe",
                    @"C:\Tools",
                    false,
                    delay);

                XDocument doc = LoadStrict(xml);
                XElement trigger = doc.Root.Descendants(ns + "LogonTrigger").Single();
                Assert.True(trigger.Element(ns + "Delay") == null, "Delay should be omitted for " + delay);
            }
        }

        private static void QuotesCommandWithSpacesOnly()
        {
            XNamespace ns = TaskNamespaceUri;

            string spacedPath = @"C:\Program Files\Lenovo Controller & Tools\LenovoController-Next.exe";
            string spacedXml = StartupTaskManager.BuildTaskXml(
                TestSid,
                spacedPath,
                @"C:\Program Files\Lenovo Controller & Tools",
                false,
                60);
            XDocument spacedDoc = LoadStrict(spacedXml);
            XElement spacedExec = spacedDoc.Root.Descendants(ns + "Exec").Single();
            Assert.Equal("\"" + spacedPath + "\"", spacedExec.Element(ns + "Command").Value, "Spaced path quoted");
            Assert.Equal(
                @"C:\Program Files\Lenovo Controller & Tools",
                spacedExec.Element(ns + "WorkingDirectory").Value,
                "WorkingDirectory unescaped properly");
            Assert.Equal("PT60S", spacedDoc.Root.Descendants(ns + "Delay").Single().Value, "60s delay emitted");

            string plainPath = @"C:\Tools\LenovoController-Next.exe";
            string plainXml = StartupTaskManager.BuildTaskXml(
                TestSid,
                plainPath,
                @"C:\Tools",
                false,
                0);
            XDocument plainDoc = LoadStrict(plainXml);
            XElement plainExec = plainDoc.Root.Descendants(ns + "Exec").Single();
            Assert.Equal(plainPath, plainExec.Element(ns + "Command").Value, "Plain path unquoted");
        }

        private static void MinimizedArgumentPresence()
        {
            XNamespace ns = TaskNamespaceUri;

            XDocument withArg = LoadStrict(StartupTaskManager.BuildTaskXml(
                TestSid,
                @"C:\Tools\LenovoController-Next.exe",
                @"C:\Tools",
                true,
                10));
            XElement withExec = withArg.Root.Descendants(ns + "Exec").Single();
            Assert.Equal("--minimized", withExec.Element(ns + "Arguments").Value, "Minimized argument emitted");

            XDocument withoutArg = LoadStrict(StartupTaskManager.BuildTaskXml(
                TestSid,
                @"C:\Tools\LenovoController-Next.exe",
                @"C:\Tools",
                false,
                10));
            XElement withoutExec = withoutArg.Root.Descendants(ns + "Exec").Single();
            Assert.True(withoutExec.Element(ns + "Arguments") == null, "Arguments omitted when not minimized");
        }

        private static void IncludesRequiredSettingsAndPrincipal()
        {
            XNamespace ns = TaskNamespaceUri;
            XDocument doc = LoadStrict(StartupTaskManager.BuildTaskXml(
                TestSid,
                @"C:\Tools\LenovoController-Next.exe",
                @"C:\Tools",
                true,
                30));

            XElement principal = doc.Root.Descendants(ns + "Principal").Single();
            Assert.Equal("HighestAvailable", principal.Element(ns + "RunLevel").Value, "RunLevel");
            Assert.Equal("InteractiveToken", principal.Element(ns + "LogonType").Value, "LogonType");
            Assert.Equal(TestSid, principal.Element(ns + "UserId").Value, "Principal UserId");

            XElement settings = doc.Root.Descendants(ns + "Settings").Single();
            Assert.Equal("false", settings.Element(ns + "DisallowStartIfOnBatteries").Value, "DisallowStartIfOnBatteries");
            Assert.Equal("false", settings.Element(ns + "StopIfGoingOnBatteries").Value, "StopIfGoingOnBatteries");
            Assert.Equal("PT0S", settings.Element(ns + "ExecutionTimeLimit").Value, "ExecutionTimeLimit");
            Assert.Equal("IgnoreNew", settings.Element(ns + "MultipleInstancesPolicy").Value, "MultipleInstancesPolicy");
        }

        private static void ParsesStandardAndNormalizedDelays()
        {
            AssertDelay("PT10S", 10);
            AssertDelay("PT15S", 15);
            AssertDelay("PT30S", 30);
            AssertDelay("PT60S", 60);
            AssertDelay("PT1M", 60);
            AssertDelay("PT0S", 0);
            AssertDelay("PT0M", 0);
            AssertDelay("PT45S", 45);
            AssertDelay("PT2M", 120);
        }

        private static void AssertDelay(string rawDelayValue, int expectedSeconds)
        {
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                "<Task version=\"1.2\" xmlns=\"" + TaskNamespaceUri + "\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + TestSid + "</UserId>" +
                "<Delay>" + rawDelayValue + "</Delay></LogonTrigger></Triggers>" +
                "<Actions><Exec><Command>C:\\Tools\\App.exe</Command></Exec></Actions>" +
                "</Task>";

            string command;
            string arguments;
            int delaySeconds;
            string rawDelay;
            StartupTaskManager.ParseTaskXml(xml, out command, out arguments, out delaySeconds, out rawDelay);

            Assert.Equal(expectedSeconds, delaySeconds, "Parsed delay for " + rawDelayValue);
            Assert.Equal(rawDelayValue, rawDelay, "RawDelay preserved for " + rawDelayValue);
        }

        private static void HandlesMissingMalformedAndNegativeDelay()
        {
            string noDelayXml = StartupTaskManager.BuildTaskXml(
                TestSid,
                @"C:\Tools\App.exe",
                @"C:\Tools",
                false,
                0);
            string command;
            string arguments;
            int delaySeconds;
            string rawDelay;
            StartupTaskManager.ParseTaskXml(noDelayXml, out command, out arguments, out delaySeconds, out rawDelay);
            Assert.Equal(0, delaySeconds, "Missing Delay defaults to 0");
            Assert.Equal<string>(null, rawDelay, "Missing RawDelay is null");

            string malformedXml =
                "<Task version=\"1.2\" xmlns=\"" + TaskNamespaceUri + "\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><Delay>NOT_A_DURATION</Delay></LogonTrigger></Triggers>" +
                "<Actions><Exec><Command>C:\\Tools\\App.exe</Command></Exec></Actions>" +
                "</Task>";
            StartupTaskManager.ParseTaskXml(malformedXml, out command, out arguments, out delaySeconds, out rawDelay);
            Assert.Equal(0, delaySeconds, "Malformed Delay falls back to 0");
            Assert.Equal("NOT_A_DURATION", rawDelay, "Malformed RawDelay retained");

            Assert.Equal(0, StartupTaskManager.ParseDelaySeconds("-PT10S"), "Negative duration clamped to 0");
            Assert.Equal(0, StartupTaskManager.ParseDelaySeconds("P999999999D"), "Overflow duration falls back to 0");
        }

        private static void ParsesQuotedCommandAndMinimizedFlags()
        {
            string spacedPath = @"C:\My Tools\LenovoController-Next.exe";
            string xml =
                "<Task version=\"1.2\" xmlns=\"" + TaskNamespaceUri + "\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + TestSid + "</UserId></LogonTrigger></Triggers>" +
                "<Actions><Exec><Command>\"" + spacedPath + "\"</Command><Arguments>--MINIMIZED</Arguments></Exec></Actions>" +
                "</Task>";

            string command;
            string arguments;
            int delaySeconds;
            string rawDelay;
            StartupTaskManager.ParseTaskXml(xml, out command, out arguments, out delaySeconds, out rawDelay);

            Assert.Equal(spacedPath, StartupTaskManager.NormalizeExecutablePath(command), "Quotes stripped from Command");
            Assert.True(StartupTaskManager.ContainsMinimizedArgument(arguments), "Uppercase --MINIMIZED recognized");
            Assert.True(StartupTaskManager.ContainsMinimizedArgument("--Minimized"), "Mixed-case --Minimized recognized");
            Assert.True(StartupTaskManager.ContainsMinimizedArgument("\"--minimized\""), "Quoted --minimized recognized");
            Assert.False(StartupTaskManager.ContainsMinimizedArgument("--minimized-extra"), "Prefix does not false-match");
            Assert.False(StartupTaskManager.ContainsMinimizedArgument(null), "Null arguments return false");
        }

        private static void ParsesWithoutNamespaceFallback()
        {
            string xml =
                "<Task version=\"1.2\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><Delay>PT1M</Delay></LogonTrigger></Triggers>" +
                "<Actions><Exec><Command>C:\\Tools\\App.exe</Command><Arguments>--minimized</Arguments></Exec></Actions>" +
                "</Task>";

            string command;
            string arguments;
            int delaySeconds;
            string rawDelay;
            StartupTaskManager.ParseTaskXml(xml, out command, out arguments, out delaySeconds, out rawDelay);

            Assert.Equal(@"C:\Tools\App.exe", command, "Fallback Command");
            Assert.Equal("--minimized", arguments, "Fallback Arguments");
            Assert.Equal(60, delaySeconds, "Fallback DelaySeconds");
            Assert.Equal("PT1M", rawDelay, "Fallback RawDelay");
        }

        private static void NormalizeExecutablePathEdgeCases()
        {
            Assert.Equal<string>(null, StartupTaskManager.NormalizeExecutablePath(null), "Null path -> null");
            Assert.Equal<string>(null, StartupTaskManager.NormalizeExecutablePath(""), "Empty path -> null");
            Assert.Equal<string>(null, StartupTaskManager.NormalizeExecutablePath("   "), "Whitespace path -> null");
            Assert.Equal(
                @"C:\Tools\App.exe",
                StartupTaskManager.NormalizeExecutablePath("   \"C:\\Tools\\App.exe\"   "),
                "Trimmed and unquoted path");
            Assert.Equal(
                "\"C:\\Tools\\App.exe",
                StartupTaskManager.NormalizeExecutablePath("\"C:\\Tools\\App.exe"),
                "Unmatched leading double quote falls back safely");
            Assert.Equal(
                @"C:\Tools\App's.exe",
                StartupTaskManager.NormalizeExecutablePath(@"C:\Tools\App's.exe"),
                "Unmatched apostrophe preserved");
            Assert.Equal(
                @"C:\Tools\App<bad>.exe",
                StartupTaskManager.NormalizeExecutablePath(@"C:\Tools\App<bad>.exe"),
                "Invalid path characters fall back safely");
        }
    }
}
