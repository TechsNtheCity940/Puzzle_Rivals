using UnityEngine;
using System.Collections;

public class BrainOpponentAI : MonoBehaviour
{
    public BasePuzzle opponentPuzzle;
    public float basePointsPerSecond = 15f;
    public float skillMultiplier = 1.0f;

    private void Start()
    {
        if (opponentPuzzle == null) opponentPuzzle = GetComponent<BasePuzzle>();
        if (opponentPuzzle != null) opponentPuzzle.isPlayerControlled = false;
        
        StartCoroutine(SolvingRoutine());
    }

    private IEnumerator SolvingRoutine()
    {
        while (true)
        {
            if (BrainVSBrainManager.Instance != null && BrainVSBrainManager.Instance.isMatchActive)
            {
                if (opponentPuzzle != null && opponentPuzzle.isInteractable)
                {
                    // Simulate points based on "skill"
                    float delay = Random.Range(0.5f, 1.5f);
                    yield return new WaitForSeconds(delay);
                    
                    int points = Mathf.RoundToInt(basePointsPerSecond * delay * skillMultiplier * Random.Range(0.8f, 1.2f));
                    BrainVSBrainManager.Instance.AddPoints(points, false);
                }
                else
                {
                    yield return new WaitForSeconds(0.5f);
                }
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }
        }
    }

    public void AdjustSkill(float multiplier)
    {
        skillMultiplier = multiplier;
    }
}
