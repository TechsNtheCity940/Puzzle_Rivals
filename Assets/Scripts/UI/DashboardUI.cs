using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class DashboardUI : MonoBehaviour
{
    public static DashboardUI Instance;

    private void Awake()
    {
        if (Instance == null) Instance = this;
    }

    [Header("User Info")]
public TextMeshProUGUI playerNameText;
    public TextMeshProUGUI playerRankText;
    public Image avatarImage;
    public Slider levelProgressSlider;

    [Header("Currency")]
    public TextMeshProUGUI coinsText;
    public TextMeshProUGUI gemsText;

    [Header("Panels")]
    public GameObject dashboardPanel;
    public GameObject gameSelectionPanel;
    public GameObject profilePanel;

    private void Start()
    {
        UpdateUserInfo();
    }

    [Header("UI Panels")]
    public PlayerCardUI playerCard;
    public SeasonPassUI seasonPassPanel;
    public StoreUI storePanel;

    public void UpdateUserInfo()
    {
        if (ProfileManager.Instance != null)
        {
            var profile = ProfileManager.Instance.currentProfile;
            if (playerNameText != null) playerNameText.text = profile.playerName;
            if (coinsText != null) coinsText.text = profile.coins.ToString();
            if (gemsText != null) gemsText.text = profile.gems.ToString();
            
            if (levelProgressSlider != null)
            {
                levelProgressSlider.value = (float)profile.xp / 1000f; // Simplified
            }

            if (playerCard != null) playerCard.Refresh(profile);
        }
    }

    public void OpenSeasonPass()
    {
        if (seasonPassPanel != null) seasonPassPanel.Open();
    }

    public void OpenStore()
    {
        if (storePanel != null) storePanel.Open();
    }

    public void ShowGameSelection()
    {
        dashboardPanel.SetActive(false);
        gameSelectionPanel.SetActive(true);
    }

    public void BackToDashboard()
    {
        gameSelectionPanel.SetActive(false);
        dashboardPanel.SetActive(true);
    }

    public void OnRankedMatchClicked()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.StartGame(GameManager.GameMode.Ranked4PlayerFFA);
        }
    }

    public void OnBrainMatchClicked()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.StartGame(GameManager.GameMode.BrainVSBrain);
        }
    }
}
