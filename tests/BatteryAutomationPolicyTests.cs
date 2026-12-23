using System.Collections.Generic;
using LenovoController.Features;

namespace LenovoController.Tests
{
    internal static class BatteryAutomationPolicyTests
    {
        internal static void Register(List<TestCase> tests)
        {
            tests.Add(new TestCase("BatteryPolicy_OnAc81_NormalAndRapidChargeSwitchToConservation", OnAc81SwitchesToConservation));
            tests.Add(new TestCase("BatteryPolicy_OnAc81_AlreadyConservationIsNoOpAndClearsPending", OnAc81AlreadyConservationNoOp));
            tests.Add(new TestCase("BatteryPolicy_Boundary76And77_AndDrop77To76", Boundary76And77));
            tests.Add(new TestCase("BatteryPolicy_UnplugAt80_OverrideOn_AswOn", UnplugAt80OverrideOnAswOn));
            tests.Add(new TestCase("BatteryPolicy_UnplugAt80_OverrideOn_AswOff", UnplugAt80OverrideOnAswOff));
            tests.Add(new TestCase("BatteryPolicy_ReplugAt78_OverrideOn_AswOn", ReplugAt78OverrideOnAswOn));
            tests.Add(new TestCase("BatteryPolicy_ReplugAt60_AswRestoresUnlocked", ReplugAt60AswRestoresUnlocked));
            tests.Add(new TestCase("BatteryPolicy_UnknownBatteryOrAc_NoOpAndUnlocked", UnknownBatteryOrAc));
            tests.Add(new TestCase("BatteryPolicy_WriteFailureLatch_StopsRetryAndUnlocks", WriteFailureLatch));
            tests.Add(new TestCase("BatteryPolicy_ExternalSwitchToNormalAt82_NeverLocks", ExternalSwitchToNormalAt82NeverLocks));
            tests.Add(new TestCase("BatteryPolicy_ResolveOverridePreference_SafeFallback", ResolveOverridePreference));
            tests.Add(new TestCase("BatteryPolicy_ReplugAt60_AlreadyConservationNoOpClearsPending", ReplugAt60AlreadyConservationNoOp));
            tests.Add(new TestCase("BatteryPolicy_UnplugAt80_NonConservationNoOp", UnplugAt80NonConservationNoOp));
            tests.Add(new TestCase("BatteryPolicy_OfflineWithoutAcChange_NoOp", OfflineWithoutAcChangeNoOp));
            tests.Add(new TestCase("BatteryPolicy_InvalidBatteryPercentRange_Ineligible", InvalidBatteryPercentRangeIneligible));
            tests.Add(new TestCase("BatteryPolicy_OnAc100_OverrideEligibleAndLocks", OnAc100OverrideEligibleAndLocks));
        }

        private static void OnAc81SwitchesToConservation()
        {
            bool[] aswModes = new[] { false, true };
            BatteryState[] startStates = new[] { BatteryState.Normal, BatteryState.RapidCharge };

            foreach (bool asw in aswModes)
            {
                foreach (BatteryState startState in startStates)
                {
                    BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                        true,
                        asw,
                        true,
                        false,
                        AcPowerStatusMonitor.AcLineOnline,
                        81,
                        false,
                        startState);

                    Assert.Equal<BatteryState?>(
                        BatteryState.Conservation,
                        decision.TargetState,
                        "Expected Conservation for " + startState + " (ASW=" + asw + ")");
                    Assert.False(decision.AutoRestorePending, "autoRestorePending cleared");
                    Assert.Equal(BatteryAutomationReason.OverrideAbove76, decision.Reason, "Reason OverrideAbove76");
                }
            }
        }

        private static void OnAc81AlreadyConservationNoOp()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                81,
                false,
                BatteryState.Conservation);

            Assert.Equal<BatteryState?>(null, decision.TargetState, "No redundant SetState");
            Assert.False(decision.AutoRestorePending, "autoRestorePending cleared");
            Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None");

            Assert.True(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    81,
                    false),
                "Locks non-Conservation controls at 81% on AC in Conservation");
        }

        private static void Boundary76And77()
        {
            BatteryAutomationDecision at76 = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                76,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(null, at76.TargetState, "76% does not switch");
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    76,
                    false),
                "76% stays unlocked");

            BatteryAutomationDecision at77 = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                77,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(BatteryState.Conservation, at77.TargetState, "77% switches to Conservation");
            Assert.Equal(BatteryAutomationReason.OverrideAbove76, at77.Reason, "77% reason OverrideAbove76");
            Assert.True(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    77,
                    false),
                "77% locks when hardware is Conservation");

            BatteryAutomationDecision drop77To76 = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                false,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                76,
                false,
                BatteryState.Conservation);
            Assert.Equal<BatteryState?>(null, drop77To76.TargetState, "77% -> 76% never switches out of Conservation");
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    76,
                    false),
                "77% -> 76% unlocks controls");
        }

        private static void UnplugAt80OverrideOnAswOn()
        {
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOffline,
                    80,
                    false),
                "Unplug unlocks controls");

            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                false,
                false,
                AcPowerStatusMonitor.AcLineOffline,
                80,
                true,
                BatteryState.Conservation);
            Assert.Equal<BatteryState?>(BatteryState.Normal, decision.TargetState, "ASW switches to Normal on unplug");
            Assert.True(decision.AutoRestorePending, "ASW sets autoRestorePending");
            Assert.Equal(BatteryAutomationReason.AutoSwitchUnplug, decision.Reason, "Reason AutoSwitchUnplug");
        }

        private static void UnplugAt80OverrideOnAswOff()
        {
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOffline,
                    80,
                    false),
                "Unplug unlocks controls");

            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                false,
                AcPowerStatusMonitor.AcLineOffline,
                80,
                true,
                BatteryState.Conservation);
            Assert.Equal<BatteryState?>(null, decision.TargetState, "No hardware switch when ASW is off");
            Assert.False(decision.AutoRestorePending, "autoRestorePending stays false");
            Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None");
        }

        private static void ReplugAt78OverrideOnAswOn()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                78,
                true,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(BatteryState.Conservation, decision.TargetState, "Single switch to Conservation");
            Assert.False(decision.AutoRestorePending, "autoRestorePending cleared");
            Assert.Equal(BatteryAutomationReason.OverrideAbove76, decision.Reason, "Reason OverrideAbove76");
        }

        private static void ReplugAt60AswRestoresUnlocked()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                60,
                true,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(BatteryState.Conservation, decision.TargetState, "ASW restores Conservation");
            Assert.False(decision.AutoRestorePending, "autoRestorePending cleared");
            Assert.Equal(BatteryAutomationReason.AutoSwitchRestore, decision.Reason, "Reason AutoSwitchRestore");

            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    60,
                    false),
                "Controls remain unlocked at 60%");
        }

        private static void UnknownBatteryOrAc()
        {
            Assert.False(
                BatteryAutomationPolicy.IsOverrideEligible(
                    true,
                    AcPowerStatusMonitor.AcLineOnline,
                    AcPowerStatusMonitor.BatteryPercentUnknown),
                "255 unknown battery ineligible");
            Assert.False(
                BatteryAutomationPolicy.IsOverrideEligible(
                    true,
                    AcPowerStatusMonitor.AcLineUnknown,
                    85),
                "255 unknown AC ineligible");

            BatteryAutomationDecision unknownBattery = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                AcPowerStatusMonitor.BatteryPercentUnknown,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(null, unknownBattery.TargetState, "Unknown battery no-op");

            BatteryAutomationDecision unknownAc = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineUnknown,
                85,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(null, unknownAc.TargetState, "Unknown AC no-op");
            Assert.True(unknownAc.AutoRestorePending, "Unknown AC preserves autoRestorePending");

            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    AcPowerStatusMonitor.BatteryPercentUnknown,
                    false),
                "Unknown battery stays unlocked");
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineUnknown,
                    85,
                    false),
                "Unknown AC stays unlocked");
        }

        private static void WriteFailureLatch()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                true,
                AcPowerStatusMonitor.AcLineOnline,
                82,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(null, decision.TargetState, "Latched failure stops Override retry");
            Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None");

            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    82,
                    true),
                "Latched failure keeps controls unlocked");
        }

        private static void ExternalSwitchToNormalAt82NeverLocks()
        {
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Normal,
                    AcPowerStatusMonitor.AcLineOnline,
                    82,
                    false),
                "Hardware in Normal at 82% is never locked");
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.RapidCharge,
                    AcPowerStatusMonitor.AcLineOnline,
                    82,
                    false),
                "Hardware in RapidCharge at 82% is never locked");
            Assert.False(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    false,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    82,
                    false),
                "Unavailable battery feature is never locked");
        }

        private static void ResolveOverridePreference()
        {
            Assert.False(BatteryAutomationPolicy.ResolveOverridePreference(null), "null -> false");
            Assert.False(BatteryAutomationPolicy.ResolveOverridePreference(0), "0 -> false");
            Assert.True(BatteryAutomationPolicy.ResolveOverridePreference(1), "1 -> true");
            Assert.False(BatteryAutomationPolicy.ResolveOverridePreference("1"), "string -> false");
            Assert.False(BatteryAutomationPolicy.ResolveOverridePreference(true), "bool -> false");
        }

        private static void ReplugAt60AlreadyConservationNoOp()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                60,
                true,
                BatteryState.Conservation);

            Assert.Equal<BatteryState?>(null, decision.TargetState, "No redundant SetState when already Conservation");
            Assert.False(decision.AutoRestorePending, "autoRestorePending cleared when already Conservation");
            Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None");
        }

        private static void UnplugAt80NonConservationNoOp()
        {
            BatteryState[] nonConservationStates = new[] { BatteryState.Normal, BatteryState.RapidCharge };
            foreach (BatteryState startState in nonConservationStates)
            {
                BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                    true,
                    true,
                    false,
                    false,
                    AcPowerStatusMonitor.AcLineOffline,
                    80,
                    true,
                    startState);

                Assert.Equal<BatteryState?>(null, decision.TargetState, "No switch on unplug from " + startState);
                Assert.False(decision.AutoRestorePending, "autoRestorePending stays false for " + startState);
                Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None for " + startState);
            }
        }

        private static void OfflineWithoutAcChangeNoOp()
        {
            BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                true,
                true,
                true,
                false,
                AcPowerStatusMonitor.AcLineOffline,
                55,
                false,
                BatteryState.Conservation);

            Assert.Equal<BatteryState?>(null, decision.TargetState, "No switch while offline without AC edge");
            Assert.True(decision.AutoRestorePending, "autoRestorePending preserved without AC edge");
            Assert.Equal(BatteryAutomationReason.None, decision.Reason, "Reason None");
        }

        private static void InvalidBatteryPercentRangeIneligible()
        {
            byte[] invalidPercents = new byte[] { 101, 200 };
            foreach (byte percent in invalidPercents)
            {
                Assert.False(
                    BatteryAutomationPolicy.IsOverrideEligible(
                        true,
                        AcPowerStatusMonitor.AcLineOnline,
                        percent),
                    percent + "% ineligible for override");

                BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                    true,
                    false,
                    false,
                    false,
                    AcPowerStatusMonitor.AcLineOnline,
                    percent,
                    false,
                    BatteryState.Normal);
                Assert.Equal<BatteryState?>(null, decision.TargetState, percent + "% does not switch");
                Assert.Equal(BatteryAutomationReason.None, decision.Reason, percent + "% reason None");

                Assert.False(
                    BatteryAutomationPolicy.ShouldLockNonConservationModes(
                        true,
                        true,
                        BatteryState.Conservation,
                        AcPowerStatusMonitor.AcLineOnline,
                        percent,
                        false),
                    percent + "% stays unlocked");
            }
        }

        private static void OnAc100OverrideEligibleAndLocks()
        {
            Assert.True(
                BatteryAutomationPolicy.IsOverrideEligible(
                    true,
                    AcPowerStatusMonitor.AcLineOnline,
                    100),
                "100% on AC is eligible for override");

            BatteryAutomationDecision switchDecision = BatteryAutomationPolicy.Evaluate(
                true,
                false,
                false,
                false,
                AcPowerStatusMonitor.AcLineOnline,
                100,
                false,
                BatteryState.Normal);
            Assert.Equal<BatteryState?>(BatteryState.Conservation, switchDecision.TargetState, "100% switches to Conservation");
            Assert.Equal(BatteryAutomationReason.OverrideAbove76, switchDecision.Reason, "100% reason OverrideAbove76");

            Assert.True(
                BatteryAutomationPolicy.ShouldLockNonConservationModes(
                    true,
                    true,
                    BatteryState.Conservation,
                    AcPowerStatusMonitor.AcLineOnline,
                    100,
                    false),
                "100% on AC in Conservation locks non-Conservation modes");
        }
    }
}
