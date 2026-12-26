using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Any NPC/object you can talk to (needs a Collider for Interactor's raycast).
/// Interacting starts its conversation, with the camera turning to its head.
///
/// Its own choice actions: list an Action Id (the same text as a choice's
/// actionId in its dialogue) and wire what it does - e.g. "OpenShop" ->
/// Shop.Open on the shopkeeper. The NPC lives in the scene, so it can point at
/// scene objects, which the persistent DialogueActionRouter (on the Overlay)
/// can't. Actions it doesn't list go to the router (GetTools...).
///
/// A choice that opens a popup should END the conversation (no Next Node): the
/// dialogue closes and releases the player first, then the popup takes over.
///
/// Auntie and Virgil are this same script under their own names (so scenes and
/// FindFirstObjectByType keep working); a new NPC can just use this one.
/// </summary>
public class NPCDialogueTrigger : MonoBehaviour, IInteractable, IDialogueActionHandler
{
    [Serializable]
    public class DialogueAction
    {
        [Tooltip("A choice's actionId in this NPC's dialogue.")]
        public string actionId;
        public UnityEvent onChosen = new UnityEvent();
    }

    [SerializeField] private DialogueData dialogueData;
    [Tooltip("Optional: an empty child placed at the NPC's head - the camera turns to look at it when the dialogue starts. If empty, roughly head height is guessed from the collider.")]
    [SerializeField] private Transform lookTarget;
    [Tooltip("What this NPC's dialogue choices do (by actionId). Ids not listed here go to DialogueActionRouter.")]
    [SerializeField] private List<DialogueAction> actions = new List<DialogueAction>();

    public DialogueData Dialogue => dialogueData;

    /// <summary>Where to point the camera when it talks (see DialogueManager.StartDialogue's focusPoint).</summary>
    public Vector3 HeadPoint => DialogueManager.GetHeadPoint(transform, lookTarget);

    public void Interact() => StartDialogue(dialogueData);

    /// <summary>Starts a conversation with this NPC - its usual one, or another (Auntie refusing her meal) - with its head and its actions.</summary>
    virtual public void StartDialogue(DialogueData data)
    {
        if (data == null || DialogueManager.Instance == null) return;
        DialogueManager.Instance.StartDialogue(data, HeadPoint, this);
    }

    public bool HandleDialogueAction(string actionId)
    {
        bool handled = false;
        foreach (var action in actions)
        {
            if (action == null || action.actionId != actionId) continue;
            action.onChosen?.Invoke();
            handled = true;
        }
        return handled;
    }
}
