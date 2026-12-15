using System;
using System.Collections.Generic;
using RimMind.Application.Common.Helpers;
using RimMind.Application.Features.GameEvents;
using RimMind.Dialogue.Comps;
using RimMind.Dialogue.Core;
using RimMind.Dialogue.Settings;
using RimMind.Domain.ValueObjects;
using RimMind.Presentation.Api;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimMind.Dialogue.Patches
{
    /// <summary>
    /// Subscribes RimMind-Dialogue to Core's canonical <see cref="RimMindAPI.GameEvents"/> bus
    /// and humanlike ThingComp registry for skills, hediffs, float-menu options, and comp attachment.
    /// </summary>
    public static class DialogueGameEventHandlers
    {
        public const float MinHediffSeverity = 0.20f;
        public const int HediffCooldownTicks = 2500;
        private const int ClickRadiusCells = 1;

        internal static readonly KeyedCooldownGate<int> LastHediffTriggerTickByPawn = new KeyedCooldownGate<int>();

        internal static void Register(string ownerModId)
        {
            RimMindAPI.GameEvents.RegisterHumanlikeComp<CompProperties_RimMindDialogue>(ownerModId);
            RimMindAPI.GameEvents.UnsubscribeByOwner(ownerModId);
            RimMindAPI.GameEvents.Subscribe<SkillLevelUpGameEvent>(ownerModId, OnSkillLevelUp);
            RimMindAPI.GameEvents.Subscribe<HediffAddedGameEvent>(ownerModId, OnHediffAdded);
            RimMindAPI.GameEvents.Subscribe<FloatMenuOptionsGameEvent>(ownerModId, OnFloatMenuOptions);
        }

        internal static void ClearCooldowns() => LastHediffTriggerTickByPawn.Clear();

        public static bool ShouldTriggerHediffDialogue(
            bool isBad,
            bool isTendable,
            bool makesSickThought,
            float severity,
            bool isLifeThreatening,
            int nowTick,
            int? lastTriggerTick,
            int cooldownTicks = HediffCooldownTicks)
        {
            if (!GameEventSignificancePolicy.IsSignificantInjury(
                    isBad,
                    isTendable,
                    makesSickThought,
                    isLifeThreatening,
                    severity,
                    MinHediffSeverity))
            {
                return false;
            }
            if (lastTriggerTick.HasValue
                && nowTick >= lastTriggerTick.Value
                && (nowTick - lastTriggerTick.Value) < cooldownTicks)
            {
                return false;
            }
            return true;
        }

        private static void OnSkillLevelUp(SkillLevelUpGameEvent evt)
        {
            if (evt == null || evt.NewLevel <= evt.OldLevel) return;
            var settings = RimMindDialogueSettings.Get();
            if (!settings.enabled || !settings.levelUpEnabled) return;

            var pawn = evt.PawnRef as Pawn ?? RimMindPawnLookup.FindPawnByNumber(evt.PawnId);
            if (pawn == null || !RimMindPawnLookup.IsEligibleColonist(pawn) || pawn.Downed) return;

            string skillLabel = !string.IsNullOrEmpty(evt.SkillLabel) ? evt.SkillLabel! : evt.SkillDefName;
            string context = RimMindAPI.Text.TrOr(
                "RimMind.Dialogue.Context.SkillLevelUp",
                "{0} skill reached level {1}",
                skillLabel,
                evt.NewLevel);
            RimMindDialogueService.HandleTrigger(pawn, context, DialogueTriggerType.LevelUp, null);
        }

        private static void OnHediffAdded(HediffAddedGameEvent evt)
        {
            if (evt == null) return;
            var settings = RimMindDialogueSettings.Get();
            if (!settings.enabled || !settings.hediffEnabled) return;

            if (!ShouldTriggerHediffDialogue(
                    evt.IsBad,
                    evt.Tendable,
                    evt.MakesSickThought,
                    evt.Severity,
                    evt.IsLifeThreatening,
                    0,
                    null))
            {
                return;
            }

            var pawn = evt.PawnRef as Pawn ?? RimMindPawnLookup.FindPawnByNumber(evt.PawnId);
            if (!RimMindPawnLookup.IsEligibleColonist(pawn) || pawn!.Downed) return;
            if (!RimMindDialogueService.IsReady) return;

            int now = Find.TickManager?.TicksGame ?? 0;
            int cooldown = Math.Max(HediffCooldownTicks, settings.monologueCooldownTicks);
            if (!LastHediffTriggerTickByPawn.TryEnter(pawn.thingIDNumber, now, cooldown))
            {
                return;
            }

            string label = !string.IsNullOrEmpty(evt.HediffLabel) ? evt.HediffLabel : evt.HediffDefName;
            string context = RimMindAPI.Text.TrOr("RimMind.Dialogue.Context.HediffOccurred", "{0}", label);
            RimMindDialogueService.HandleTrigger(pawn, context, DialogueTriggerType.Hediff, null);
        }

        private static void OnFloatMenuOptions(FloatMenuOptionsGameEvent evt)
        {
            if (evt == null) return;
            if (evt.OptionsRef is not List<FloatMenuOption> result) return;
            var selectedPawn = evt.SelectedPawnRef as Pawn ?? RimMindPawnLookup.FindPawnByNumber(evt.SelectedPawnId);
            TryAddTalkOption(result, selectedPawn, new Vector3(evt.ClickX, evt.ClickY, evt.ClickZ));
        }

        private static void TryAddTalkOption(List<FloatMenuOption> result, Pawn? selectedPawn, Vector3 clickPos)
        {
            if (result == null) return;
            if (!RimMindDialogueSettings.Get().enabled) return;
            if (!RimMindDialogueSettings.Get().playerDialogueEnabled) return;
            if (selectedPawn == null || selectedPawn.Drafted || selectedPawn.Downed) return;
            if (!RimMindPawnLookup.IsEligibleColonist(selectedPawn)) return;

            Map map = selectedPawn.Map;
            if (map == null) return;
            IntVec3 clickCell = IntVec3.FromVector3(clickPos);

            HashSet<Pawn> processedPawns = new HashSet<Pawn>();

            for (int dx = -ClickRadiusCells; dx <= ClickRadiusCells; dx++)
            {
                for (int dz = -ClickRadiusCells; dz <= ClickRadiusCells; dz++)
                {
                    IntVec3 curCell = clickCell + new IntVec3(dx, 0, dz);
                    if (!curCell.InBounds(map)) continue;

                    List<Thing> thingList = map.thingGrid.ThingsListAt(curCell);
                    for (int i = 0; i < thingList.Count; i++)
                    {
                        if (thingList[i] is Pawn hitPawn)
                        {
                            if (!processedPawns.Add(hitPawn)) continue;
                            if (hitPawn == selectedPawn) continue;
                            if (!IsValidTarget(hitPawn)) continue;

                            AddTalkOption(result, selectedPawn, hitPawn);
                        }
                    }
                }
            }
        }

        private static bool IsValidTarget(Pawn target)
        {
            if (target == null || target.Downed) return false;
            if (!RimMindPawnLookup.IsEligibleColonist(target)) return false;
            if (!(target.RaceProps?.Humanlike ?? false)) return false;
            return true;
        }

        private static void AddTalkOption(List<FloatMenuOption> result, Pawn initiator, Pawn target)
        {
            if (RimMindAPI.Ext.ShouldSkipFloatMenu()) return;

            string initiatorName = initiator.Name?.ToStringShort ?? initiator.LabelShort;
            string targetName = target.Name?.ToStringShort ?? target.LabelShort;

            result.Add(new FloatMenuOption(
                RimMindAPI.Text.TrOr("RimMind.Dialogue.UI.FloatMenu.ChatWith", "Chat with {0}", target.LabelShortCap),
                delegate
                {
                    if (!RimMindAPI.Settings.IsConfigured())
                    {
                        Messages.Message(
                            RimMindAPI.Text.TrOr("RimMind.Dialogue.UI.FloatMenu.APINotConfigured", "API not configured, cannot dialogue"),
                            MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    if (!RimMindDialogueService.IsReady)
                    {
                        Messages.Message(
                            RimMindAPI.Text.TrOr("RimMind.Dialogue.UI.FloatMenu.NotReady", "Dialogue system not ready, please try again later"),
                            MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    if (RimMindDialogueService.IsDialoguePending(initiator.thingIDNumber, target.thingIDNumber))
                    {
                        Messages.Message(
                            RimMindAPI.Text.TrOr("RimMind.Dialogue.UI.FloatMenu.Pending", "Dialogue request in progress, please wait"),
                            MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    int count = RimMindDialogueService.GetDailyDialogueCount(initiator.thingIDNumber, target.thingIDNumber);
                    if (count >= RimMindDialogueSettings.Get().maxDailyDialogueRounds)
                    {
                        Messages.Message(
                            RimMindAPI.Text.TrOr("RimMind.Dialogue.UI.FloatMenu.DailyLimitReached", "Daily dialogue limit reached"),
                            MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    string context = RimMindAPI.Text.TrOr(
                        "RimMind.Dialogue.Context.PlayerInitiate",
                        "{0} initiates conversation with {1}",
                        initiatorName,
                        targetName);
                    RimMindDialogueService.HandleTrigger(
                        initiator,
                        context,
                        DialogueTriggerType.Chitchat,
                        target,
                        onError: error =>
                        {
                            RimMindErrors.Warn($"[RimMind-Dialogue] FloatMenu dialogue error: {error}");
                            Messages.Message(
                                RimMindAPI.Text.TrOr(
                                    "RimMind.Dialogue.UI.FloatMenu.RequestFailed",
                                    "Dialogue request for {0} failed",
                                    initiatorName),
                                MessageTypeDefOf.RejectInput,
                                false);
                        });
                },
                MenuOptionPriority.Default,
                null,
                target));
        }
    }
}
