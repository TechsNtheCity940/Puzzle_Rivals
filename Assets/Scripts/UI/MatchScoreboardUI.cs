using UnityEngine;
using UnityEngine.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;

[Serializable]
public class MatchResult
{
    public string playerName;
    public int score;
    public float multiplier;
    public bool isWinner;
    public int xpGained;
    public int coinsGained;
}

public class MatchScoreboardUI : MonoBehaviour
{
    public static MatchScoreboardUI Instance;

    public GameObject panel;
    public Transform container;
    public GameObject rowPrefab;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
        
        if (panel != null) panel.SetActive(false);
    }

    public void Show(List<MatchResult> results)
    {
        if (panel != null) panel.SetActive(true);
        
        foreach (Transform child in container) Destroy(child.gameObject);

        foreach (var res in results.OrderByDescending(r => r.score))
        {
            GameObject go = Instantiate(rowPrefab, container);
            // Assuming rowPrefab has a script or specific names
            var texts = go.GetComponentsInChildren<TextMeshProUGUI>();
            if (texts.Length >= 3)
            {
                texts[0].text = res.playerName + (res.isWinner ? " (WINNER)" : "");
                texts[1].text = $"Score: {res.score}";
                texts[2].text = $"+{res.xpGained} XP / +{res.coinsGained} Coins";
            }
        }
    }

    public void OnContinueClicked()
    {
        if (GameManager.Instance != null) GameManager.Instance.ReturnToMenu();
    }
}
