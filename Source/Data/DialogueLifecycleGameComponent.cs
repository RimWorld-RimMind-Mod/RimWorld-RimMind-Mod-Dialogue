using RimMind.Dialogue.Core;
using RimMind.Dialogue.Patches;
using Verse;

namespace RimMind.Dialogue.Data
{
    /// <summary>
    /// Native RimWorld <see cref="GameComponent"/> handling new-game and loaded-game lifecycle
    /// resets for RimMind-Dialogue without Harmony patches on GameComponentUtility or Game.
    /// </summary>
    public sealed class DialogueLifecycleGameComponent : GameComponent
    {
        public DialogueLifecycleGameComponent(Game game)
        {
        }

        public override void LoadedGame()
        {
            ClearTriggerCooldowns();
            RimMindDialogueService.NotifyGameLoaded(clearLog: false);
        }

        public override void StartedNewGame()
        {
            ClearTriggerCooldowns();
            RimMindDialogueService.NotifyGameLoaded(clearLog: true);
        }

        internal static void ClearTriggerCooldowns()
        {
            ThoughtPatch.LastTriggeredTicks.Clear();
            DialogueGameEventHandlers.ClearCooldowns();
        }
    }
}
