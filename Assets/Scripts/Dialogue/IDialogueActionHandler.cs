/// <summary>
/// Handles the choice actions (DialogueChoice.actionId) of the conversation it
/// started - see DialogueManager.StartDialogue. NPCDialogueTrigger implements
/// it with an inspector list, so an NPC can wire "OpenShop" to its scene's shop.
/// </summary>
public interface IDialogueActionHandler
{
    /// <summary>Runs the action. False = not one of mine: DialogueManager passes it on to OnChoiceAction (DialogueActionRouter).</summary>
    bool HandleDialogueAction(string actionId);
}
