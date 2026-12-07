using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

public class SeasonPassUI : MonoBehaviour
{
    public static SeasonPassUI Instance;

    public GameObject panel;
    public Transform tierContainer;
    public GameObject tierRowPrefab;
    
    public Slider globalXPProgress;
    public TextMeshProUGUI levelText;
    public Button buyPremiumButton;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public void Open()
    {
        panel.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        panel.SetActive(false);
    }

    public void Refresh()
    {
        if (SeasonPassManager.Instance == null || ProfileManager.Instance == null) return;

        var profile = ProfileManager.Instance.currentProfile;
        var config = SeasonPassManager.Instance.config;

        levelText.text = $"LEVEL {profile.level}";
        
        // Progress (assuming 1000 XP per level for simple slider display relative to next tier)
        var currentTier = config.tiers.Find(t => t.level == profile.level);
        var nextTier = config.tiers.Find(t => t.level == profile.level + 1);
        if (nextTier != null)
        {
            float startXP = currentTier != null ? currentTier.xpRequired : 0;
            globalXPProgress.value = (float)(profile.xp - startXP) / (nextTier.xpRequired - startXP);
        }
        else
        {
            globalXPProgress.value = 1f;
        }

        buyPremiumButton.gameObject.SetActive(!profile.isPremiumSeasonPassActive);

        // Populate Tiers
        foreach (Transform child in tierContainer) Destroy(child.gameObject);

        foreach (var tier in config.tiers)
        {
            GameObject go = Instantiate(tierRowPrefab, tierContainer);
            var texts = go.GetComponentsInChildren<TextMeshProUGUI>();
            // Assuming row structure: Level [0], Free Reward [1], Premium Reward [2]
            if (texts.Length >= 3)
            {
                texts[0].text = $"LV {tier.level}";
                texts[1].text = tier.freeReward != null ? tier.freeReward.itemName : "None";
                texts[2].text = tier.premiumReward != null ? tier.premiumReward.itemName : "None";
                
                // Dim rewards not yet reached
                bool reached = profile.level >= tier.level;
                var images = go.GetComponentsInChildren<UnityEngine.UI.Image>();
                foreach (var img in images)
                {
                    if (!reached) img.color = new Color(1, 1, 1, 0.3f);
                }
            }
        }
    }

    public void OnBuyPremiumClicked()
    {
        SeasonPassManager.Instance.PurchasePremiumPass();
        Refresh();
    }
}
