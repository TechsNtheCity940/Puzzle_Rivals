using UnityEngine;
using TMPro;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance;
    
    [Header("UI Elements")]
    public TextMeshProUGUI timerText;
    public TextMeshProUGUI scoreText;
    public TextMeshProUGUI roundText;
    public GameObject[] playerStatusPanels;
    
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
    
    public void UpdateTimer(float timeLeft)
    {
        if (timerText != null)
            timerText.text = $"Time: {timeLeft:F1}s";
    }
    
    public void UpdateScore(int score)
    {
        if (scoreText != null)
            scoreText.text = $"Score: {score}";
    }
    
    public void UpdateRound(int roundNumber, int playersLeft)
    {
        if (roundText != null)
            roundText.text = $"Round {roundNumber} - {playersLeft} players left";
    }

    [Header("Player Card Preview")]
    public UnityEngine.UI.Image currentAvatar;
    public UnityEngine.UI.Image currentBanner;
    public UnityEngine.UI.Image currentEmblem;
    public UnityEngine.UI.Image currentFrame;
    public TextMeshProUGUI currentPlayerName;

    public void UpdatePlayerCard(PlayerProfileData data)
    {
        if (PuzzleAssetLibrary.Instance == null) return;
        var lib = PuzzleAssetLibrary.Instance;

        if (currentPlayerName != null) currentPlayerName.text = data.playerName;
        if (currentAvatar != null && lib.avatarImages.Length > data.avatarId) currentAvatar.sprite = lib.avatarImages[data.avatarId];
        if (currentBanner != null && lib.profileBanners.Length > data.bannerId) currentBanner.sprite = lib.profileBanners[data.bannerId];
        if (currentEmblem != null && lib.profileEmblems.Length > data.emblemId) currentEmblem.sprite = lib.profileEmblems[data.emblemId];
        if (currentFrame != null && lib.profileFrames.Length > data.frameId) currentFrame.sprite = lib.profileFrames[data.frameId];
    }
}
