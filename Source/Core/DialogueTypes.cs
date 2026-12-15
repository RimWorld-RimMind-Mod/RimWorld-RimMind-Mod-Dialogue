namespace RimMind.Dialogue.Core
{
    public static class DialogueModuleIds
    {
        public const string OwnerModId = "RimMindDialogue";
    }

    public enum DialogueTriggerType { Chitchat, Hediff, LevelUp, Thought, Auto, PlayerInput }

    public enum DialogueCategory { ColonistMonologue, ColonistDialogue, PlayerDialogue, NonColonistMonologue, NonColonistDialogue }
}
