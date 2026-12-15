using RimMind.Application.Common.Interfaces.Extension;
using RimMind.Dialogue.Core;
using RimMind.Dialogue.Settings;

namespace RimMind.Dialogue
{
    internal sealed class DialogueOverlayToggleBehavior : IToggleBehavior
    {
        public string Id => "dialogue_overlay";
        public string OwnerModId => DialogueModuleIds.OwnerModId;
        public bool IsActive => RimMindDialogueSettings.Get().overlayEnabled;
        public void Toggle()
        {
            var s = RimMindDialogueSettings.Get();
            s.overlayEnabled = !s.overlayEnabled;
            s.Write();
        }
    }
}
