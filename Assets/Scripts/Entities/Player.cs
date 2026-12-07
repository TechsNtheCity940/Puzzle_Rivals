using UnityEngine;
using System.Collections;

namespace PuzzleRivals.SceneArena
{
    /// <summary>
    /// Player entity for Puzzle Rivals game.
    /// Handles movement, animation, and player state.
    /// Supports both local player and networked/AI-controlled instances.
    /// </summary>
    public class Player : MonoBehaviour
    {
        [Header("Player Properties")]
        public int playerId;
        public string playerName;
        public Color playerColor;
        public bool isAlive = true;
        public bool hasBomb = false;
        public int score = 0;
        public int solveStreak = 0;
        
        [Header("Movement")]
        public float moveSpeed = 5f;
        public float bombMoveSpeed = 3f;
        public float idleSpeedThreshold = 0.1f;
        
        [Header("Components")]
        public Animator animator;
        public Rigidbody2D rb;
        public SpriteRenderer spriteRenderer;
        
        [Header("Animation")]
        public string speedParameter = "Speed";
        public string isAliveParameter = "IsAlive";
        public int animationLayerIndex = 0;
        
        protected Vector2 movementInput;
        protected Vector3? moveTarget;
        private System.Action onTargetReached;
        protected string currentAnimation = "Idle";
        protected float velocityMagnitude = 0f;
        
        protected virtual void Start()
        {
            rb = GetComponent<Rigidbody2D>();
            animator = GetComponent<Animator>();
            spriteRenderer = GetComponent<SpriteRenderer>();
            
            // Ensure animator parameters are set
            InitializeAnimatorParameters();
        }
        
        protected virtual void Update()
        {
            if (isAlive)
            {
                if (moveTarget.HasValue)
                {
                    UpdateMoveToTarget();
                }
                else
                {
                    HandleInput();
                }
                UpdateAnimation();
            }
            else
            {
                // Play death/elimination animation
                if (animator != null)
                {
                    animator.SetBool(isAliveParameter, false);
                    PlayAnimation("Dead", 0f);
                }
            }
        }
        
        /// <summary>
        /// Initializes animator parameters to ensure they exist
        /// </summary>
        private void InitializeAnimatorParameters()
        {
            if (animator == null) return;
            
            var controller = animator.runtimeAnimatorController;
            if (controller == null) return;
            
            // Check if parameters exist, if not we'll handle it at runtime
            foreach (var param in animator.parameters)
            {
                if (param.name == speedParameter && param.type == AnimatorControllerParameterType.Float)
                    continue;
                if (param.name == isAliveParameter && param.type == AnimatorControllerParameterType.Bool)
                    continue;
            }
        }
        
        public void SetMoveTarget(Vector3 target, System.Action onReached)
        {
            moveTarget = target;
            onTargetReached = onReached;
        }
        
        private void UpdateMoveToTarget()
        {
            if (rb != null) rb.linearVelocity = Vector2.zero;
            float step = moveSpeed * Time.deltaTime;
            transform.position = Vector3.MoveTowards(transform.position, moveTarget.Value, step);

            if (Vector3.Distance(transform.position, moveTarget.Value) < 0.1f)
            {
                moveTarget = null;
                onTargetReached?.Invoke();
            }
        }

        protected virtual void HandleInput()
        {
            // Handle player input based on player ID
            // This will be implemented per player
        }
        
        protected virtual void UpdateAnimation()
        {
            if (animator == null || !isAlive) return;
            
            // Calculate velocity magnitude for animation blending
            velocityMagnitude = rb != null ? rb.linearVelocity.magnitude : 0f;
            
            // Set animator parameters
            animator.SetFloat(speedParameter, velocityMagnitude);
            animator.SetBool(isAliveParameter, isAlive);
            
            // Determine current animation state
            string targetAnimation = GetAnimationForVelocity(velocityMagnitude);
            
            // Play animation if changed
            if (currentAnimation != targetAnimation)
            {
                PlayAnimation(targetAnimation, velocityMagnitude);
                currentAnimation = targetAnimation;
            }
        }
        
        /// <summary>
        /// Gets the appropriate animation name based on velocity
        /// </summary>
        protected virtual string GetAnimationForVelocity(float velocity)
        {
            if (velocity > idleSpeedThreshold)
                return "Run";
            return "Idle";
        }
        
        /// <summary>
        /// Plays an animation by name
        /// </summary>
        protected void PlayAnimation(string animationName, float normalizedTime = 0f)
        {
            if (animator == null) return;
            
            // Try to play by name
            animator.Play(animationName, animationLayerIndex, normalizedTime);
        }
        
        public void Move(Vector2 direction)
        {
            if (isAlive && rb != null)
            {
                float speed = hasBomb ? bombMoveSpeed : moveSpeed;
                rb.linearVelocity = direction * speed;
            }
        }
        
        /// <summary>
        /// Sets the player's color visually
        /// </summary>
        public void SetPlayerColor(Color color)
        {
            playerColor = color;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = color;
            }
            // Also update outline or other visual elements
            UpdateVisuals();
        }
        
        /// <summary>
        /// Updates all visual components for this player
        /// </summary>
        protected virtual void UpdateVisuals()
        {
            // Optional visual overrides belong in subclasses.
        }
        
        public virtual void Eliminate()
        {
            isAlive = false;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            
            // Play elimination animation
            if (animator != null)
            {
                animator.SetBool(isAliveParameter, false);
                PlayAnimation("Dead", 0f);
            }
            
            // Disable player control
            StartCoroutine(DisableAfterDelay(2f));
        }
        
        protected virtual IEnumerator DisableAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            gameObject.SetActive(false);
        }
        
        /// <summary>
        /// Called when player is revived/spawned
        /// </summary>
        public virtual void Respawn(Vector3 position)
        {
            isAlive = true;
            transform.position = position;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (animator != null)
            {
                animator.SetBool(isAliveParameter, true);
                PlayAnimation("Idle", 0f);
            }
            currentAnimation = "Idle";
            velocityMagnitude = 0f;
        }
        
        /// <summary>
        /// Sync data from network/AI player to local player
        /// </summary>
        public void SyncState(bool alive, Vector2 velocity, bool bomb, int currentScore)
        {
            isAlive = alive;
            hasBomb = bomb;
            score = currentScore;
            
            if (rb != null && alive)
            {
                rb.linearVelocity = velocity;
            }
            
            UpdateAnimation();
        }
    }
}
