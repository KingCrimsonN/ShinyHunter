using System.Collections;
using UnityEngine;


/// <summary>
/// Virgil, the caged shopkeeper. Everything is in NPCDialogueTrigger: give him an
/// action "OpenShop" -> Shop.Open (the Shop on the same object) and a choice with
/// that actionId in his dialogue.
/// </summary>
public class Virgil : NPCDialogueTrigger
{

    [SerializeField] private Animator animator;
    [SerializeField] private AudioClip jumpscareSound;
    private bool hasJumpscared = false;

    public void Start()
    {
        if (animator != null)
        {
            hasJumpscared = DialogueManager.Instance.HasStarted(Dialogue);
            animator.SetBool("Idle", hasJumpscared);
        }
    }
    override public void StartDialogue(DialogueData data)
    {
        if (!DialogueManager.Instance.HasStarted(data) && !hasJumpscared)
        {
            StartCoroutine(IntroJumpscare(data));
        }
        else
        {
            hasJumpscared = DialogueManager.Instance.HasStarted(Dialogue);

            animator.SetBool("Idle", hasJumpscared);
            animator.SetTrigger("Laugh");
            if (data == null || DialogueManager.Instance == null) return;
            DialogueManager.Instance.StartDialogue(data, HeadPoint, this);
        }
    }

    private IEnumerator IntroJumpscare(DialogueData data)
    {
        if (animator != null)
        {
            animator.SetBool("Jumpscare", true);
            SoundFXManager.instance.PlaySoundFX(jumpscareSound, transform, 1f);
            hasJumpscared = true;
            yield return new WaitForSeconds(1.5f);
            if (data == null || DialogueManager.Instance == null) yield return null;
            else
                DialogueManager.Instance.StartDialogue(data, HeadPoint, this);
            // animator.SetBool("Talking", false);
        }
    }

}
