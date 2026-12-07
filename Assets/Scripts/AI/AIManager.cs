using UnityEngine;
using System.Collections.Generic;

public class AIManager : MonoBehaviour
{
    public static AIManager Instance;
    
    [Header("AI Configuration")]
    public int maxAIs = 10;
    public float aiThinkTime = 0.5f;
    public bool useAnimations = true;
    
    [Header("Animation Settings")]
    public string speedParameter = "Speed";
    public string isActiveParameter = "IsActive";
    public string isAliveParameter = "IsAlive";
    
    public List<AIPlayer> aiPlayers = new List<AIPlayer>();
    
    private float thinkTimer = 0f;
    private int currentAiIndex = 0;
    
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
    
    private void Start()
    {
        InitializeAIPlayers();
    }
    
    public void AddAIPlayer(AIPlayer aiPlayer)
    {
        if (!aiPlayers.Contains(aiPlayer))
        {
            aiPlayers.Add(aiPlayer);
        }
    }
    
    public void RemoveAIPlayer(AIPlayer aiPlayer)
    {
        aiPlayers.Remove(aiPlayer);
    }
    
    private void InitializeAIPlayers()
    {
        // AI Players will be spawned by the match system
        // This is a placeholder for initialization logic
    }
    
    // Called by AIPlayer to get decision input
    public Vector2 GetAITargetPosition(AIPlayer aiPlayer, Vector2 currentPosition, Vector2 playerPosition)
    {
        // Simple AI: move toward player with some randomness
        Vector2 direction = (playerPosition - currentPosition).normalized;
        
        // Add some randomness to make AI less predictable
        direction += new Vector2(Random.Range(-0.2f, 0.2f), Random.Range(-0.2f, 0.2f)).normalized;
        direction.Normalize();
        
        return currentPosition + direction * aiPlayer.moveSpeed * Time.deltaTime;
    }
    
    // Update all AI players with their animation states
    private void Update()
    {
        thinkTimer += Time.deltaTime;
        
        if (thinkTimer >= aiThinkTime && aiPlayers.Count > 0)
        {
            UpdateAIAnimations();
            thinkTimer = 0f;
        }
    }
    
    private void UpdateAIAnimations()
    {
        foreach (var aiPlayer in aiPlayers)
        {
            if (aiPlayer.animator != null)
            {
                // Set speed parameter based on movement
                float speed = (aiPlayer.rb != null ? aiPlayer.rb.linearVelocity.magnitude : 0f);
                aiPlayer.animator.SetFloat(speedParameter, speed);
                
                // Set active state
                aiPlayer.animator.SetBool(isActiveParameter, true);
                
                // Set alive state
                aiPlayer.animator.SetBool(isAliveParameter, aiPlayer.isAlive);
            }
        }
    }
    
    // Spawn AI players when needed (called by game manager)
    public void SpawnAIPlayers(int count, Vector2 spawnPosition)
    {
        for (int i = 0; i < count && i < maxAIs; i++)
        {
            // AIPlayer will handle its own instantiation
            // This is a notification point for the game systems
        }
    }
    
    // Handle round resets
    public void ResetAllAIPlayers()
    {
        thinkTimer = 0f;
        currentAiIndex = 0;
        
        foreach (var aiPlayer in aiPlayers)
        {
            if (aiPlayer.animator != null)
            {
                aiPlayer.animator.SetFloat(speedParameter, 0f);
                aiPlayer.animator.SetBool(isActiveParameter, false);
                aiPlayer.animator.SetBool(isAliveParameter, true);
            }
        }
    }
    
    // Called when game ends
    public void DestroyAllAIPlayers()
    {
        foreach (var aiPlayer in aiPlayers)
        {
            if (aiPlayer != null)
            {
                Destroy(aiPlayer.gameObject);
            }
        }
        aiPlayers.Clear();
    }
    
    private void OnDestroy()
    {
        // Clean up on scene unload
        ResetAllAIPlayers();
    }
}