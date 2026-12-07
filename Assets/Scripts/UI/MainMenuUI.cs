using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class MainMenuUI : MonoBehaviour
{
    public Image logoImage;
    public GameObject profilePanel;
    public GameObject dashboardPanel;

    private void Start()
    {
        if (dashboardPanel != null) dashboardPanel.SetActive(true);
        if (profilePanel != null) profilePanel.SetActive(false);
if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayMenuMusic();
        }

        if (PuzzleAssetLibrary.Instance != null && logoImage != null)
        {
            logoImage.sprite = PuzzleAssetLibrary.Instance.gameLogo;
            logoImage.preserveAspect = true;
        }
    }

    public void OnRanked4PlayerClicked()
{
        if (GameManager.Instance != null)
        {
            GameManager.Instance.StartGame(GameManager.GameMode.Ranked4PlayerFFA);
        }
    }

    public void OnBrainVSBrainClicked()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.StartGame(GameManager.GameMode.BrainVSBrain);
        }
    }

    public void OnProfileClicked()
{
        if (profilePanel != null)
        {
            profilePanel.SetActive(true);
        }
    }

    public void OnStoreClicked()
    {
        Debug.Log("Store clicked");
    }
    
    public void OnSettingsClicked()
    {
        Debug.Log("Settings clicked");
    }
    
    public void OnQuitClicked()
    {
        Debug.Log("Quit clicked");
        Application.Quit();
    }
}
