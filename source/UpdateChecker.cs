using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LenovoController
{
    internal enum UpdateCheckFrequency
    {
        Off = 0,
        Daily = 1,
        Weekly = 2
    }

    internal enum UpdateCheckStatus
    {
        UpToDate,
        UpdateAvailable,
        Failed
    }

    internal sealed class UpdateCheckResult
    {
        internal UpdateCheckStatus Status { get; private set; }
        internal Version CurrentVersion { get; private set; }
        internal Version LatestVersion { get; private set; }
        internal string ReleaseUrl { get; private set; }
        internal string ErrorMessage { get; private set; }

        internal string CurrentVersionText
        {
            get { return CurrentVersion != null ? "v" + CurrentVersion.ToString(3) : string.Empty; }
        }

        internal string LatestVersionText
        {
            get { return LatestVersion != null ? "v" + LatestVersion.ToString(3) : string.Empty; }
        }

        internal static UpdateCheckResult UpToDate(Version currentVersion, Version latestVersion, string releaseUrl)
        {
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpToDate,
                CurrentVersion = currentVersion,
                LatestVersion = latestVersion,
                ReleaseUrl = releaseUrl
            };
        }

        internal static UpdateCheckResult Available(Version currentVersion, Version latestVersion, string releaseUrl)
        {
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                CurrentVersion = currentVersion,
                LatestVersion = latestVersion,
                ReleaseUrl = releaseUrl
            };
        }

        internal static UpdateCheckResult Failed(Version currentVersion, string errorMessage)
        {
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.Failed,
                CurrentVersion = currentVersion,
                ErrorMessage = errorMessage
            };
        }
    }

    internal static class UpdateChecker
    {
        private const string LatestReleaseUrl =
            "https://github.com/Delroy09/LenovoController-Next/releases/latest";
        private const string AllowedReleaseUrlPrefix =
            "https://github.com/Delroy09/LenovoController-Next/releases/tag/v";
        private const string RegistryPath = @"Software\LenovoController-Next";
        private const string UpdateFrequencyValueName = "UpdateCheckFrequency";
        private const string CheckUpdatesValueName = "CheckUpdatesOnStartup";
        private const string SkippedVersionValueName = "SkippedUpdateVersion";
        private const string LastUpdateCheckValueName = "LastUpdateCheckUtc";

        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan DailyCheckInterval = TimeSpan.FromDays(1);
        private static readonly TimeSpan WeeklyCheckInterval = TimeSpan.FromDays(7);
        private static readonly TimeSpan MaxFutureClockSkew = TimeSpan.FromDays(1);
        private static readonly Regex TagVersionRegex = new Regex(
            @"^v([0-9]+)\.([0-9]+)\.([0-9]+)$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal static Version GetCurrentVersion()
        {
            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            if (version == null)
                return new Version(0, 0, 0);

            return new Version(
                Math.Max(0, version.Major),
                Math.Max(0, version.Minor),
                Math.Max(0, version.Build));
        }

        internal static async Task<UpdateCheckResult> CheckForUpdateAsync()
        {
            Version currentVersion = GetCurrentVersion();

            try
            {
                using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
                using (var client = new HttpClient(handler) { Timeout = RequestTimeout })
                using (var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl))
                {
                    request.Headers.UserAgent.ParseAdd("LenovoController-Next/" + currentVersion.ToString(3));

                    using (HttpResponseMessage response = await client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                        .ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.Found &&
                            response.StatusCode != HttpStatusCode.MovedPermanently)
                        {
                            return UpdateCheckResult.Failed(
                                currentVersion,
                                "Unexpected response status: " + (int) response.StatusCode);
                        }

                        Uri location = response.Headers.Location;
                        if (location == null)
                            return UpdateCheckResult.Failed(currentVersion, "Missing redirect location header.");

                        if (!location.IsAbsoluteUri &&
                            !Uri.TryCreate(new Uri(LatestReleaseUrl), location, out location))
                        {
                            return UpdateCheckResult.Failed(currentVersion, "Invalid redirect location header.");
                        }

                        Version latestVersion;
                        string canonicalUrl;
                        if (!TryParseValidReleaseUrl(location.AbsoluteUri, out latestVersion, out canonicalUrl))
                            return UpdateCheckResult.Failed(currentVersion, "Unexpected release redirect URL.");

                        if (latestVersion > currentVersion)
                            return UpdateCheckResult.Available(currentVersion, latestVersion, canonicalUrl);

                        return UpdateCheckResult.UpToDate(currentVersion, latestVersion, canonicalUrl);
                    }
                }
            }
            catch (TaskCanceledException exception)
            {
                Trace.TraceInformation("Update check timed out: {0}", exception.Message);
                return UpdateCheckResult.Failed(currentVersion, "Update check timed out.");
            }
            catch (Exception exception)
            {
                Trace.TraceInformation("Update check failed: {0}", exception);
                return UpdateCheckResult.Failed(currentVersion, exception.Message);
            }
        }

        internal static UpdateCheckFrequency ResolveFrequency(
            object frequencyValue,
            object legacyCheckOnStartupValue)
        {
            if (frequencyValue != null)
            {
                if (frequencyValue is int)
                {
                    int raw = (int) frequencyValue;
                    if (raw == (int) UpdateCheckFrequency.Off ||
                        raw == (int) UpdateCheckFrequency.Daily ||
                        raw == (int) UpdateCheckFrequency.Weekly)
                    {
                        return (UpdateCheckFrequency) raw;
                    }
                }

                Trace.TraceWarning("UpdateCheckFrequency registry preference has an unexpected value.");
                return UpdateCheckFrequency.Off;
            }

            if (legacyCheckOnStartupValue != null)
            {
                if (legacyCheckOnStartupValue is int)
                {
                    return (int) legacyCheckOnStartupValue != 0
                        ? UpdateCheckFrequency.Weekly
                        : UpdateCheckFrequency.Off;
                }

                Trace.TraceWarning("CheckUpdatesOnStartup registry preference has an unexpected value type.");
            }

            return UpdateCheckFrequency.Off;
        }

        internal static UpdateCheckFrequency ReadUpdateCheckFrequency()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    if (key == null)
                        return UpdateCheckFrequency.Off;

                    return ResolveFrequency(
                        key.GetValue(UpdateFrequencyValueName),
                        key.GetValue(CheckUpdatesValueName));
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException)
            {
                Trace.TraceWarning("Could not read UpdateCheckFrequency preference: {0}", exception);
                return UpdateCheckFrequency.Off;
            }
        }

        internal static void WriteUpdateCheckFrequency(UpdateCheckFrequency frequency)
        {
            if (frequency != UpdateCheckFrequency.Off &&
                frequency != UpdateCheckFrequency.Daily &&
                frequency != UpdateCheckFrequency.Weekly)
            {
                throw new ArgumentOutOfRangeException("frequency");
            }

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null)
                    throw new IOException("Could not create the settings registry key.");

                key.SetValue(UpdateFrequencyValueName, (int) frequency, RegistryValueKind.DWord);
                key.SetValue(
                    CheckUpdatesValueName,
                    frequency == UpdateCheckFrequency.Off ? 0 : 1,
                    RegistryValueKind.DWord);
            }
        }

        internal static DateTime? ReadLastUpdateCheckUtc()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    if (key == null)
                        return null;

                    object value = key.GetValue(LastUpdateCheckValueName);
                    var text = value as string;
                    if (string.IsNullOrWhiteSpace(text))
                        return null;

                    DateTime parsed;
                    if (!DateTime.TryParseExact(
                        text.Trim(),
                        "O",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out parsed))
                    {
                        Trace.TraceWarning("LastUpdateCheckUtc registry value could not be parsed.");
                        return null;
                    }

                    if (parsed.Kind == DateTimeKind.Utc)
                        return parsed;
                    if (parsed.Kind == DateTimeKind.Local)
                        return parsed.ToUniversalTime();
                    return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException)
            {
                Trace.TraceWarning("Could not read LastUpdateCheckUtc preference: {0}", exception);
                return null;
            }
        }

        internal static bool TryWriteLastUpdateCheckUtc(DateTime utcNow)
        {
            try
            {
                DateTime normalized = utcNow.Kind == DateTimeKind.Utc
                    ? utcNow
                    : utcNow.ToUniversalTime();

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
                {
                    if (key == null)
                    {
                        Trace.TraceWarning("Could not create settings registry key to save LastUpdateCheckUtc.");
                        return false;
                    }

                    key.SetValue(
                        LastUpdateCheckValueName,
                        normalized.ToString("O", CultureInfo.InvariantCulture),
                        RegistryValueKind.String);
                    return true;
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException ||
                exception is ObjectDisposedException)
            {
                Trace.TraceWarning("Could not save LastUpdateCheckUtc preference: {0}", exception);
                return false;
            }
        }

        internal static bool IsCheckDue(
            UpdateCheckFrequency frequency,
            DateTime? lastCheckUtc,
            DateTime utcNow)
        {
            TimeSpan interval;
            if (frequency == UpdateCheckFrequency.Daily)
                interval = DailyCheckInterval;
            else if (frequency == UpdateCheckFrequency.Weekly)
                interval = WeeklyCheckInterval;
            else
                return false;

            if (!lastCheckUtc.HasValue)
                return true;

            DateTime normalizedNow = utcNow.Kind == DateTimeKind.Utc
                ? utcNow
                : utcNow.ToUniversalTime();
            DateTime normalizedLast = lastCheckUtc.Value.Kind == DateTimeKind.Utc
                ? lastCheckUtc.Value
                : lastCheckUtc.Value.ToUniversalTime();

            if (normalizedLast > normalizedNow.Add(MaxFutureClockSkew))
                return true;

            return normalizedNow - normalizedLast >= interval;
        }

        internal static bool IsCheckDue(UpdateCheckFrequency frequency, DateTime utcNow)
        {
            return IsCheckDue(frequency, ReadLastUpdateCheckUtc(), utcNow);
        }

        internal static string ReadSkippedVersion()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    if (key == null)
                        return null;

                    object value = key.GetValue(SkippedVersionValueName);
                    var text = value as string;
                    if (string.IsNullOrWhiteSpace(text))
                        return null;

                    return text.Trim();
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException)
            {
                Trace.TraceWarning("Could not read SkippedUpdateVersion preference: {0}", exception);
                return null;
            }
        }

        internal static void WriteSkippedVersion(string versionText)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null)
                    throw new IOException("Could not create the settings registry key.");

                if (string.IsNullOrWhiteSpace(versionText))
                    key.DeleteValue(SkippedVersionValueName, false);
                else
                    key.SetValue(SkippedVersionValueName, versionText.Trim(), RegistryValueKind.String);
            }
        }

        internal static void OpenReleasePage(string releaseUrl)
        {
            Version version;
            string canonicalUrl;
            if (!TryParseValidReleaseUrl(releaseUrl, out version, out canonicalUrl))
                throw new ArgumentException("The release URL is not a valid GitHub release tag URL.", "releaseUrl");

            string explorerPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe");

            var startInfo = new ProcessStartInfo
            {
                FileName = explorerPath,
                Arguments = canonicalUrl,
                UseShellExecute = false
            };

            using (Process.Start(startInfo))
            {
            }
        }

        internal static bool TryParseValidReleaseUrl(
            string url,
            out Version version,
            out string canonicalUrl)
        {
            version = null;
            canonicalUrl = null;

            if (string.IsNullOrEmpty(url))
                return false;

            if (!url.StartsWith(AllowedReleaseUrlPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            Uri parsedUri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsedUri))
                return false;

            if (!string.Equals(parsedUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(parsedUri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(parsedUri.UserInfo) ||
                !string.IsNullOrEmpty(parsedUri.Query) ||
                !string.IsNullOrEmpty(parsedUri.Fragment))
            {
                return false;
            }

            string tagPart = url.Substring(AllowedReleaseUrlPrefix.Length - 1);
            Match match = TagVersionRegex.Match(tagPart);
            if (!match.Success)
                return false;

            int major;
            int minor;
            int build;
            if (!int.TryParse(match.Groups[1].Value, out major) ||
                !int.TryParse(match.Groups[2].Value, out minor) ||
                !int.TryParse(match.Groups[3].Value, out build))
            {
                return false;
            }

            version = new Version(major, minor, build);
            canonicalUrl = AllowedReleaseUrlPrefix + version.ToString(3);
            return string.Equals(url, canonicalUrl, StringComparison.OrdinalIgnoreCase);
        }
    }
}
