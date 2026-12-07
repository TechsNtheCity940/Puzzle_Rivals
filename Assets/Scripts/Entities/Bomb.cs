using UnityEngine;
using System.Collections;

namespace PuzzleRivals.SceneArena
{
    public class Bomb : MonoBehaviour
    {
        public float timer = 30f;
        public float maxTimer = 30f;
        public float minTimer = 8f;
        public int passCount = 0;

        public Player currentHolder;
        public bool isExploding = false;

        [Header("Visual Effects")]
        public ParticleSystem fuseParticles;
        public ParticleSystem explosionEffect;

        private void Start()
        {
            ResetTimer();
        }

        public float speedMultiplier = 1.0f;

        private void Update()
        {
            if (currentHolder != null && !isExploding)
            {
                timer -= Time.deltaTime * speedMultiplier;
                UpdateVisuals();

                if (timer <= 0f)
                    Explode();
            }
        }

        public void ResetTimer(float newSpeedMultiplier = 1.0f)
        {
            speedMultiplier = Mathf.Max(0.01f, newSpeedMultiplier);
            timer = maxTimer;
            isExploding = false;
            UpdateVisuals();
        }

        public void ReduceTimer()
        {
            maxTimer = Mathf.Max(maxTimer - 3f, minTimer);
            timer = maxTimer;
        }

        public void AttachToPlayer(Player player)
        {
            if (player == null) return;

            if (currentHolder != null && currentHolder != player)
                currentHolder.hasBomb = false;

            currentHolder = player;
            currentHolder.hasBomb = true;
            transform.SetParent(player.transform);
            transform.localPosition = new Vector3(0, 0.5f, 0);
            isExploding = false;
        }

        public void PassTo(Player targetPlayer)
        {
            if (targetPlayer == null || isExploding) return;
            AttachToPlayer(targetPlayer);
            ReduceTimer();
        }

        private void UpdateVisuals()
        {
            if (maxTimer <= 0f) return;
            float ratio = timer / maxTimer;

            if (ratio < 0.2f)
            {
                // Reserved for the critical fuse warning effect.
            }
        }

        public void Explode()
        {
            if (isExploding) return;
            isExploding = true;

            if (explosionEffect != null)
                explosionEffect.Play();

            Player eliminatedPlayer = currentHolder;
            if (eliminatedPlayer != null)
            {
                eliminatedPlayer.hasBomb = false;

                if (RankedMatchManager.Instance != null)
                    RankedMatchManager.Instance.OnBombExploded(eliminatedPlayer);
                else
                    eliminatedPlayer.Eliminate();
            }

            currentHolder = null;
            transform.SetParent(null);
            gameObject.SetActive(false);
        }
    }
}
