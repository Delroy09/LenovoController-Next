using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;
using LenovoController.Features;

namespace LenovoController
{
    internal enum BatteryAutomationReason
    {
        None,
        OverrideAbove76,
        AutoSwitchUnplug,
        AutoSwitchRestore
    }

    internal sealed class BatteryAutomationDecision
    {
        internal BatteryAutomationDecision(
            BatteryState? targetState,
            bool autoRestorePending,
            BatteryAutomationReason reason)
        {
            TargetState = targetState;
            AutoRestorePending = autoRestorePending;
            Reason = reason;
        }

        internal BatteryState? TargetState { get; private set; }
        internal bool AutoRestorePending { get; private set; }
        internal BatteryAutomationReason Reason { get; private set; }
    }

    internal static class BatteryAutomationPolicy
    {
        internal const int OverrideThresholdPercent = 76;
        private const string RegistryPath = @"Software\LenovoController-Next";
        private const string OverrideValueName = "ForceConservationAbove76";

        internal static bool ResolveOverridePreference(object rawValue)
        {
            if (rawValue is int)
                return (int) rawValue != 0;

            return false;
        }

        internal static bool ReadForceConservationAbove76()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    if (key == null)
                        return false;

                    object value = key.GetValue(OverrideValueName);
                    if (value == null)
                        return false;
                    if (value is int)
                        return (int) value != 0;

                    Trace.TraceWarning("ForceConservationAbove76 registry preference has an unexpected value type.");
                    return false;
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException)
            {
                Trace.TraceWarning("Could not read ForceConservationAbove76 preference: {0}", exception);
                return false;
            }
        }

        internal static void WriteForceConservationAbove76(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null)
                    throw new IOException("Could not create the settings registry key.");

                key.SetValue(OverrideValueName, enabled ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        internal static bool IsOverrideEligible(
            bool overrideEnabled,
            byte acLineStatus,
            byte batteryLifePercent)
        {
            return overrideEnabled &&
                   acLineStatus == AcPowerStatusMonitor.AcLineOnline &&
                   batteryLifePercent > OverrideThresholdPercent &&
                   batteryLifePercent <= 100;
        }

        internal static bool ShouldLockNonConservationModes(
            bool overrideEnabled,
            bool batteryFeatureAvailable,
            BatteryState? hardwareState,
            byte acLineStatus,
            byte batteryLifePercent,
            bool overrideWriteFailedLatched)
        {
            return IsOverrideEligible(overrideEnabled, acLineStatus, batteryLifePercent) &&
                   batteryFeatureAvailable &&
                   !overrideWriteFailedLatched &&
                   hardwareState.HasValue &&
                   hardwareState.Value == BatteryState.Conservation;
        }

        internal static BatteryAutomationDecision Evaluate(
            bool overrideEnabled,
            bool autoSwitchEnabled,
            bool autoRestorePending,
            bool overrideWriteFailedLatched,
            byte acLineStatus,
            byte batteryLifePercent,
            bool acChanged,
            BatteryState currentState)
        {
            if (acLineStatus == AcPowerStatusMonitor.AcLineOffline)
            {
                if (autoSwitchEnabled && acChanged && currentState == BatteryState.Conservation)
                {
                    return new BatteryAutomationDecision(
                        BatteryState.Normal,
                        true,
                        BatteryAutomationReason.AutoSwitchUnplug);
                }

                return new BatteryAutomationDecision(
                    null,
                    autoRestorePending,
                    BatteryAutomationReason.None);
            }

            if (acLineStatus == AcPowerStatusMonitor.AcLineOnline)
            {
                if (IsOverrideEligible(overrideEnabled, acLineStatus, batteryLifePercent) &&
                    !overrideWriteFailedLatched)
                {
                    if (currentState != BatteryState.Conservation)
                    {
                        return new BatteryAutomationDecision(
                            BatteryState.Conservation,
                            false,
                            BatteryAutomationReason.OverrideAbove76);
                    }

                    return new BatteryAutomationDecision(
                        null,
                        false,
                        BatteryAutomationReason.None);
                }

                if (autoSwitchEnabled && autoRestorePending)
                {
                    if (currentState == BatteryState.Normal)
                    {
                        return new BatteryAutomationDecision(
                            BatteryState.Conservation,
                            false,
                            BatteryAutomationReason.AutoSwitchRestore);
                    }

                    return new BatteryAutomationDecision(
                        null,
                        false,
                        BatteryAutomationReason.None);
                }

                return new BatteryAutomationDecision(
                    null,
                    autoRestorePending,
                    BatteryAutomationReason.None);
            }

            return new BatteryAutomationDecision(
                null,
                autoRestorePending,
                BatteryAutomationReason.None);
        }
    }
}
