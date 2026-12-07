using UnityEngine;
using System.Collections;

/// <summary>
/// AI-controlled player that extends the base Player class.
/// Provides decision-making logic for computer-controlled opponents.
/// </summary>
public class AIPlayer : PuzzleRivals.SceneArena.Player
{
    [Header("AI Settings")]
    public float aiReactionTime = 0.5f;
    public float aiDifficulty = 1.0f;  // 0.1 (easy) to 1.0 (hard)
    public bool usePathfinding = true;
    
    [Header("Behavior")]
    public float idleTimeMin = 1f;
    public float idleTimeMax = 3f;
    public float moveInterval = 0.5f;
    
    private bool isThinking = false;
    private float nextThinkTime;
    private Vector3 currentTarget;
    private Coroutine thinkCoroutine;

    protected override void Start()
    {
        base.Start();
        
        // Set default animation parameters
        if (animator != null)
        {
            animator.SetFloat(speedParameter, 0f);
            animator.SetBool(isAliveParameter, true);
        }
        
        // Start AI thinking
        thinkCoroutine = StartCoroutine(AIThinkLoop());
    }

    protected override void UpdateAnimation()
    {
        if (animator == null || !isAlive) return;
        
        // AI-specific animation handling
        velocityMagnitude = rb != null ? rb.linearVelocity.magnitude : 0f;
        
        // Apply difficulty modifier to movement speed
        float effectiveSpeed = velocityMagnitude * aiDifficulty;
        
        animator.SetFloat(speedParameter, effectiveSpeed);
        animator.SetBool(isAliveParameter, isAlive);
        
        // Smooth animation transitions
        string targetAnimation = GetAnimationForVelocity(velocityMagnitude);
        if (currentAnimation != targetAnimation)
        {
            PlayAnimation(targetAnimation, effectiveSpeed);
            currentAnimation = targetAnimation;
        }
    }

    private IEnumerator AIThinkLoop()
    {
        while (isAlive)
        {
            if (!isThinking)
            {
                isThinking = true;
                Think();
                isThinking = false;
            }
            
            float idleTime = Random.Range(idleTimeMin, idleTimeMax);
            yield return new WaitForSeconds(idleTime);
        }
    }

    /// <summary>
    /// Main AI decision making logic
    /// </summary>
    public void Think()
    {
        if (!isAlive || moveTarget.HasValue)
        {
            // AI is currently moving to a target, don't interrupt
            return;
        }

        // Basic AI behavior: patrol between positions
        Vector3 newTarget = GetPatrolTarget();
        if (newTarget != currentTarget)
        {
            currentTarget = newTarget;
            SetMoveTarget(newTarget, OnReachedPatrolPoint);
        }
    }

    /// <summary>
    /// Gets a patrol target location for the AI
    /// </summary>
    private Vector3 GetPatrolTarget()
    {
        // Simple patrol pattern - could be expanded with more complex logic
        float time = Time.time;
        float patrolRadius = 3f;
        
        // Move in a circular pattern based on player ID
        float angle = (playerId * 90f) + (time * 30f * aiDifficulty);
        float x = transform.position.x + Mathf.Cos(angle * Mathf.Deg2Rad) * patrolRadius;
        float z = transform.position.z + Mathf.Sin(angle * Mathf.Deg2Rad) * patrolRadius;
        
        return new Vector3(x, transform.position.y, z);
    }

    private void OnReachedPatrolPoint()
    {
        // AI reached a patrol point, will think again next cycle
    }

    /// <summary>
    /// AI makes a decision when puzzle is available
    /// </summary>
    public void OnPuzzleStartTime(System.Action onComplete)
    {
        // AI should attempt to solve puzzle
        StartCoroutine(AISolveRoutine(onComplete));
    }

    private IEnumerator AISolveRoutine(System.Action onComplete)
    {
        // Simulate thinking time based on difficulty
        float thinkingTime = 3f / aiDifficulty;
        
        // Sometimes make mistakes on easier difficulty
        if (aiDifficulty < 0.5f && Random.value < (1 - aiDifficulty) * 0.3f)
        {
            thinkingTime *= 1.5f;  // Take longer on mistakes
        }
        
        // Play thinking animation
        if (animator != null)
        {
            PlayAnimation("Idle", 0f);  // Or specific "thinking" animation
        }
        
        yield return new WaitForSeconds(thinkingTime);
        
        onComplete?.Invoke();
    }

    public override void Eliminate()
    {
        base.Eliminate();
        
        // Stop AI thinking
        if (thinkCoroutine != null)
        {
            StopCoroutine(thinkCoroutine);
            thinkCoroutine = null;
        }
    }

    public override void Respawn(Vector3 position)
    {
        base.Respawn(position);
        currentTarget = position;
        thinkCoroutine = StartCoroutine(AIThinkLoop());
    }

    /// <summary>
    /// Called when this AI should make a decision about the puzzle
    /// Override this in subclasses for specific AI types
    /// </summary>
    public virtual void MakePuzzleDecision(BasePuzzle puzzle)
    {
        // Base implementation - subclasses can override
    }
}