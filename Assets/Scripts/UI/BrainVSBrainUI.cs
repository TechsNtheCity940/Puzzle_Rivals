using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BrainVSBrainUI : MonoBehaviour
{
    public static BrainVSBrainUI Instance;

    [Header("Score Meter")]
    public Slider playerPointsSlider;
    public Slider opponentPointsSlider;
    public TextMeshProUGUI playerPointsText;
    public TextMeshProUGUI opponentPointsText;

    [Header("Notifications")]
    public TextMeshProUGUI notificationText;
    public CanvasGroup notificationGroup;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        if (notificationGroup != null) notificationGroup.alpha = 0;
    }

    private void Update()
    {
        if (BrainVSBrainManager.Instance != null)
        {
            UpdateScores(BrainVSBrainManager.Instance.playerPoints, BrainVSBrainManager.Instance.opponentPoints);
        }
    }

    public void UpdateScores(int player, int opponent)
    {
        if (playerPointsSlider != null) playerPointsSlider.value = player;
        if (opponentPointsSlider != null) opponentPointsSlider.value = opponent;

        if (playerPointsText != null) playerPointsText.text = player.ToString();
        if (opponentPointsText != null) opponentPointsText.text = opponent.ToString();
    }

    public void ShowNotification(string message, Color color)
    {
        if (notificationText != null)
        {
            notificationText.text = message;
            notificationText.color = color;
            StopAllCoroutines();
            StartCoroutine(FadeNotification());
        }
    }

    private System.Collections.IEnumerator FadeNotification()
    {
        notificationGroup.alpha = 1;
        yield return new WaitForSeconds(1.5f);
        while (notificationGroup.alpha > 0)
        {
            notificationGroup.alpha -= Time.deltaTime * 2;
            yield return null;
        }
    }
}
