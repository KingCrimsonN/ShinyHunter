using UnityEngine;

/// <summary>
/// Choice actions (DialogueChoice.actionId) that work anywhere, through the
/// persistent managers (GetTools...). It lives on the persistent Overlay, so it
/// holds no scene references: an action that needs a scene object (opening the
/// shop) goes on the NPC instead - NPCDialogueTrigger's Actions list, which gets
/// first go. Only what the NPC doesn't handle reaches this.
/// </summary>
public class DialogueActionRouter : MonoBehaviour
{
    private DialogueManager subscribedTo;

    // DialogueManager is persistent and its Awake may not have run yet when
    // this OnEnable does (scene start order is undefined) - the old
    // `Instance.OnChoiceAction += ...` here threw a NullReferenceException in
    // that case and the router NEVER subscribed, so choice actions like
    // GetTools silently did nothing. Start is guaranteed to run after every
    // Awake, so it retries if OnEnable couldn't.
    private void OnEnable() => Subscribe();

    private void Start() => Subscribe();

    private void OnDisable()
    {
        if (subscribedTo != null) subscribedTo.OnChoiceAction -= HandleAction;
        subscribedTo = null;
    }

    private void Subscribe()
    {
        var manager = DialogueManager.Instance;
        if (manager == null || subscribedTo == manager) return;

        manager.OnChoiceAction += HandleAction;
        subscribedTo = manager;
    }

    private void HandleAction(string actionId)
    {
        print("HANDLE OPETION");
        switch (actionId)
        {
            case "GetTools":
                print("GIVING TOOLS");
                ToolInventoryManager.Instance.AddDefaultTools();
                break;

            case "ClaimMoney":
                // TODO: wire up to your money system, e.g. MoneyManager.Instance.AddMoney(amount);
                Debug.Log("ClaimMoney action fired - hook up your money system here.");
                break;

            default:
                Debug.LogWarning($"DialogueActionRouter: unhandled actionId '{actionId}'");
                break;
        }
    }
}
