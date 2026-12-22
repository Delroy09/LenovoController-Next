using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace LenovoController
{
    internal sealed class StartupTaskStatus
    {
        internal bool IsEnabled { get; set; }
        internal bool StartMinimized { get; set; }
        internal int DelaySeconds { get; set; }
        internal string RawDelay { get; set; }
        internal string RegisteredExePath { get; set; }
        internal bool MatchesCurrentExecutable { get; set; }
        internal string ErrorMessage { get; set; }
    }

    internal static class StartupTaskManager
    {
        private const string TaskName = "LenovoController-Next";
        private const string TaskNamespaceUri = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        private const string MinimizedArgument = "--minimized";
        private const int ProcessTimeoutMs = 10000;
        private const int StreamDrainTimeoutMs = 2000;

        private static string SchtasksPath
        {
            get { return Path.Combine(Environment.SystemDirectory, "schtasks.exe"); }
        }

        internal static StartupTaskStatus QueryStatus()
        {
            var status = new StartupTaskStatus();
            string currentExePath = GetCurrentExecutablePath();

            ProcessResult result;
            try
            {
                result = RunSchtasks("/Query /TN \"" + TaskName + "\" /XML");
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not query scheduled task: {0}", exception);
                status.ErrorMessage = "Could not query Windows startup task: " + exception.Message;
                return status;
            }

            if (result.ExitCode != 0)
            {
                string combined = (result.StdErr + " " + result.StdOut).Trim();
                Trace.TraceInformation("Scheduled task query exited with {0}: {1}", result.ExitCode, combined);
                if (IsAccessDenied(combined))
                    status.ErrorMessage = "Access denied while querying the startup task.";
                return status;
            }

            try
            {
                string command;
                string arguments;
                int delaySeconds;
                string rawDelay;
                ParseTaskXml(result.StdOut, out command, out arguments, out delaySeconds, out rawDelay);

                status.IsEnabled = true;
                status.RegisteredExePath = NormalizeExecutablePath(command);
                status.StartMinimized = ContainsMinimizedArgument(arguments);
                status.DelaySeconds = delaySeconds;
                status.RawDelay = rawDelay;
                status.MatchesCurrentExecutable = PathsEqual(status.RegisteredExePath, currentExePath);
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not parse scheduled task XML: {0}", exception);
                status.IsEnabled = true;
                status.ErrorMessage = "Could not read startup task details: " + exception.Message;
            }

            return status;
        }

        internal static void Enable(bool startMinimized, int delaySeconds)
        {
            if (delaySeconds < 0)
                delaySeconds = 0;

            string exePath = GetCurrentExecutablePath();
            string exeDirectory = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(exeDirectory))
                throw new InvalidOperationException("Could not determine the executable directory.");

            string userSid;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                if (identity == null || identity.User == null)
                    throw new InvalidOperationException("Could not determine the current Windows user SID.");
                userSid = identity.User.Value;
            }

            string tempXmlPath = Path.Combine(
                Path.GetTempPath(),
                "LenovoController-Next-" + Guid.NewGuid().ToString("N") + ".xml");

            try
            {
                WriteTaskXml(tempXmlPath, userSid, exePath, exeDirectory, startMinimized, delaySeconds);
                ProcessResult result = RunSchtasks(
                    "/Create /TN \"" + TaskName + "\" /XML \"" + tempXmlPath + "\" /F");
                if (result.ExitCode != 0)
                {
                    string message = GetFailureMessage(result, "Failed to register startup task.");
                    throw new InvalidOperationException(message);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempXmlPath))
                        File.Delete(tempXmlPath);
                }
                catch (Exception cleanupException)
                {
                    Trace.TraceWarning("Could not remove temporary task XML file: {0}", cleanupException);
                }
            }
        }

        internal static void Disable()
        {
            ProcessResult result = RunSchtasks("/Delete /TN \"" + TaskName + "\" /F");
            if (result.ExitCode == 0)
                return;

            StartupTaskStatus afterStatus = QueryStatus();
            if (!afterStatus.IsEnabled && afterStatus.ErrorMessage == null)
                return;

            string message = GetFailureMessage(result, "Failed to remove startup task.");
            throw new InvalidOperationException(message);
        }

        private static string GetCurrentExecutablePath()
        {
            string location = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrEmpty(location))
                throw new InvalidOperationException("Could not determine the executable path.");
            return Path.GetFullPath(location);
        }

        internal static string BuildTaskXml(
            string userSid,
            string exePath,
            string exeDirectory,
            bool startMinimized,
            int delaySeconds)
        {
            var settings = new XmlWriterSettings
            {
                Encoding = Encoding.Unicode,
                Indent = true
            };

            using (var stringWriter = new StringWriter(CultureInfo.InvariantCulture))
            using (XmlWriter writer = XmlWriter.Create(stringWriter, settings))
            {
                WriteTaskXmlContent(writer, userSid, exePath, exeDirectory, startMinimized, delaySeconds);
                writer.Flush();
                return stringWriter.ToString();
            }
        }

        private static void WriteTaskXml(
            string path,
            string userSid,
            string exePath,
            string exeDirectory,
            bool startMinimized,
            int delaySeconds)
        {
            var settings = new XmlWriterSettings
            {
                Encoding = Encoding.Unicode,
                Indent = true
            };

            using (XmlWriter writer = XmlWriter.Create(path, settings))
            {
                WriteTaskXmlContent(writer, userSid, exePath, exeDirectory, startMinimized, delaySeconds);
            }
        }

        private static void WriteTaskXmlContent(
            XmlWriter writer,
            string userSid,
            string exePath,
            string exeDirectory,
            bool startMinimized,
            int delaySeconds)
        {
            int clampedDelaySeconds = delaySeconds < 0 ? 0 : delaySeconds;

            writer.WriteStartDocument();
            writer.WriteStartElement("Task", TaskNamespaceUri);
            writer.WriteAttributeString("version", "1.2");

            writer.WriteStartElement("RegistrationInfo", TaskNamespaceUri);
            writer.WriteElementString("Description", TaskNamespaceUri, "Launches LenovoController-Next at user logon.");
            writer.WriteEndElement();

            writer.WriteStartElement("Triggers", TaskNamespaceUri);
            writer.WriteStartElement("LogonTrigger", TaskNamespaceUri);
            writer.WriteElementString("Enabled", TaskNamespaceUri, "true");
            writer.WriteElementString("UserId", TaskNamespaceUri, userSid);
            if (clampedDelaySeconds > 0)
            {
                writer.WriteElementString(
                    "Delay",
                    TaskNamespaceUri,
                    "PT" + clampedDelaySeconds.ToString(CultureInfo.InvariantCulture) + "S");
            }

            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteStartElement("Principals", TaskNamespaceUri);
            writer.WriteStartElement("Principal", TaskNamespaceUri);
            writer.WriteAttributeString("id", "Author");
            writer.WriteElementString("UserId", TaskNamespaceUri, userSid);
            writer.WriteElementString("LogonType", TaskNamespaceUri, "InteractiveToken");
            writer.WriteElementString("RunLevel", TaskNamespaceUri, "HighestAvailable");
            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteStartElement("Settings", TaskNamespaceUri);
            writer.WriteElementString("MultipleInstancesPolicy", TaskNamespaceUri, "IgnoreNew");
            writer.WriteElementString("DisallowStartIfOnBatteries", TaskNamespaceUri, "false");
            writer.WriteElementString("StopIfGoingOnBatteries", TaskNamespaceUri, "false");
            writer.WriteElementString("AllowHardTerminate", TaskNamespaceUri, "true");
            writer.WriteElementString("StartWhenAvailable", TaskNamespaceUri, "false");
            writer.WriteElementString("RunOnlyIfNetworkAvailable", TaskNamespaceUri, "false");
            writer.WriteStartElement("IdleSettings", TaskNamespaceUri);
            writer.WriteElementString("StopOnIdleEnd", TaskNamespaceUri, "false");
            writer.WriteElementString("RestartOnIdle", TaskNamespaceUri, "false");
            writer.WriteEndElement();
            writer.WriteElementString("AllowStartOnDemand", TaskNamespaceUri, "true");
            writer.WriteElementString("Enabled", TaskNamespaceUri, "true");
            writer.WriteElementString("Hidden", TaskNamespaceUri, "false");
            writer.WriteElementString("RunOnlyIfIdle", TaskNamespaceUri, "false");
            writer.WriteElementString("WakeToRun", TaskNamespaceUri, "false");
            writer.WriteElementString("ExecutionTimeLimit", TaskNamespaceUri, "PT0S");
            writer.WriteElementString("Priority", TaskNamespaceUri, "7");
            writer.WriteEndElement();

            writer.WriteStartElement("Actions", TaskNamespaceUri);
            writer.WriteAttributeString("Context", "Author");
            writer.WriteStartElement("Exec", TaskNamespaceUri);
            string command = ContainsWhitespace(exePath) ? "\"" + exePath + "\"" : exePath;
            writer.WriteElementString("Command", TaskNamespaceUri, command);
            if (startMinimized)
                writer.WriteElementString("Arguments", TaskNamespaceUri, MinimizedArgument);
            writer.WriteElementString("WorkingDirectory", TaskNamespaceUri, exeDirectory);
            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        internal static void ParseTaskXml(
            string xml,
            out string command,
            out string arguments,
            out int delaySeconds,
            out string rawDelay)
        {
            command = null;
            arguments = null;
            delaySeconds = 0;
            rawDelay = null;

            var readerSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };

            XDocument document;
            using (var stringReader = new StringReader(xml))
            using (XmlReader xmlReader = XmlReader.Create(stringReader, readerSettings))
            {
                document = XDocument.Load(xmlReader);
            }

            if (document.Root == null)
                return;

            XElement execElement = FindElement(document.Root, "Exec");
            if (execElement != null)
            {
                foreach (XElement child in execElement.Elements())
                {
                    if (string.Equals(child.Name.LocalName, "Command", StringComparison.OrdinalIgnoreCase))
                        command = child.Value;
                    else if (string.Equals(child.Name.LocalName, "Arguments", StringComparison.OrdinalIgnoreCase))
                        arguments = child.Value;
                }
            }

            XElement logonTriggerElement = FindElement(document.Root, "LogonTrigger");
            if (logonTriggerElement != null)
            {
                foreach (XElement child in logonTriggerElement.Elements())
                {
                    if (string.Equals(child.Name.LocalName, "Delay", StringComparison.OrdinalIgnoreCase))
                    {
                        rawDelay = string.IsNullOrWhiteSpace(child.Value) ? null : child.Value.Trim();
                        delaySeconds = ParseDelaySeconds(rawDelay);
                        break;
                    }
                }
            }
        }

        internal static int ParseDelaySeconds(string rawDelay)
        {
            if (string.IsNullOrWhiteSpace(rawDelay))
                return 0;

            try
            {
                TimeSpan parsed = XmlConvert.ToTimeSpan(rawDelay.Trim());
                if (parsed <= TimeSpan.Zero)
                    return 0;

                double totalSeconds = Math.Round(parsed.TotalSeconds);
                if (totalSeconds >= int.MaxValue)
                    return int.MaxValue;

                return (int) totalSeconds;
            }
            catch (FormatException exception)
            {
                Trace.TraceWarning("Could not parse task delay '{0}': {1}", rawDelay, exception.Message);
                return 0;
            }
            catch (OverflowException exception)
            {
                Trace.TraceWarning("Task delay '{0}' overflowed TimeSpan: {1}", rawDelay, exception.Message);
                return 0;
            }
        }

        private static XElement FindElement(XElement root, string localName)
        {
            XNamespace ns = TaskNamespaceUri;
            foreach (XElement element in root.Descendants(ns + localName))
                return element;

            foreach (XElement element in root.Descendants())
            {
                if (string.Equals(element.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                    return element;
            }

            return null;
        }

        internal static string NormalizeExecutablePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return null;

            string trimmed = rawPath.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();

            try
            {
                return Path.GetFullPath(trimmed);
            }
            catch (Exception)
            {
                return trimmed;
            }
        }

        private static bool ContainsWhitespace(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            foreach (char c in value)
            {
                if (char.IsWhiteSpace(c))
                    return true;
            }

            return false;
        }

        private static bool PathsEqual(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB))
                return false;

            return string.Equals(pathA, pathB, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool ContainsMinimizedArgument(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
                return false;

            int index = 0;
            int length = arguments.Length;
            while (index < length)
            {
                while (index < length && char.IsWhiteSpace(arguments[index]))
                    index++;
                if (index >= length)
                    break;

                bool quoted = false;
                var token = new StringBuilder();
                while (index < length)
                {
                    char c = arguments[index];
                    if (c == '"')
                    {
                        quoted = !quoted;
                    }
                    else if (!quoted && char.IsWhiteSpace(c))
                    {
                        break;
                    }
                    else
                    {
                        token.Append(c);
                    }

                    index++;
                }

                if (string.Equals(token.ToString(), MinimizedArgument, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static bool IsAccessDenied(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            return text.IndexOf("access is denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("0x80070005", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetFailureMessage(ProcessResult result, string fallback)
        {
            string err = (result.StdErr ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(err))
                return err;

            string output = (result.StdOut ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(output))
                return output;

            return fallback + " (exit code " + result.ExitCode + ")";
        }

        private static ProcessResult RunSchtasks(string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = SchtasksPath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                if (!process.Start())
                    throw new InvalidOperationException("Could not start schtasks.exe.");

                Task<string> stdOutTask = process.StandardOutput.ReadToEndAsync();
                Task<string> stdErrTask = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(ProcessTimeoutMs))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception killException)
                    {
                        Trace.TraceWarning("Could not terminate timed-out schtasks.exe process: {0}", killException);
                    }

                    throw new TimeoutException("schtasks.exe timed out.");
                }

                try
                {
                    Task.WaitAll(new Task[] { stdOutTask, stdErrTask }, StreamDrainTimeoutMs);
                }
                catch (AggregateException)
                {
                }

                string stdOut = stdOutTask.Status == TaskStatus.RanToCompletion ? stdOutTask.Result : string.Empty;
                string stdErr = stdErrTask.Status == TaskStatus.RanToCompletion ? stdErrTask.Result : string.Empty;
                return new ProcessResult(process.ExitCode, stdOut, stdErr);
            }
        }

        private struct ProcessResult
        {
            internal ProcessResult(int exitCode, string stdOut, string stdErr)
            {
                ExitCode = exitCode;
                StdOut = stdOut;
                StdErr = stdErr;
            }

            internal int ExitCode { get; private set; }
            internal string StdOut { get; private set; }
            internal string StdErr { get; private set; }
        }
    }
}
