using UnityEngine;

public class TileAnimator : MonoBehaviour
{
    private Animator animator;

    /// <summary>
    /// Plays an idle state from the Animator Controller assigned to this object.
    /// Runtime code must not create editor-only AnimatorController assets.
    /// </summary>
    public void PlayIdle(AnimationClip clip)
    {
        if (clip == null) return;

        if (animator == null)
            animator = GetComponent<Animator>();

        if (animator == null || animator.runtimeAnimatorController == null)
        {
            Debug.LogWarning($"TileAnimator on {name} needs an Animator with a RuntimeAnimatorController to play {clip.name}.", this);
            return;
        }

        int stateHash = Animator.StringToHash(clip.name);
        if (!animator.HasState(0, stateHash))
        {
            Debug.LogWarning($"Animator Controller on {name} has no state named '{clip.name}'.", this);
            return;
        }

        animator.Play(stateHash, 0, 0f);
    }
}
