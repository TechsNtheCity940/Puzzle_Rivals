using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PlayerCardUI : MonoBehaviour
{
    public UnityEngine.UI.Image bannerImage;
    public UnityEngine.UI.Image frameImage;
    public UnityEngine.UI.Image avatarImage;
    public UnityEngine.UI.Image emblemImage;

    public TextMeshProUGUI nameText;
    public TextMeshProUGUI levelText;
    public TextMeshProUGUI statsText;

    public void Refresh(PlayerProfileData profile)
    {
        nameText.text = profile.playerName;
        levelText.text = $"Level {profile.level}";
        statsText.text = $"Wins: {profile.totalWins} | Losses: {profile.totalLosses}\nPuzzles: {profile.totalPuzzlesSolved}";

        if (PuzzleAssetLibrary.Instance != null)
        {
            if (profile.bannerId < PuzzleAssetLibrary.Instance.profileBanners.Length)
                bannerImage.sprite = PuzzleAssetLibrary.Instance.profileBanners[profile.bannerId];
            
            if (profile.frameId < PuzzleAssetLibrary.Instance.profileFrames.Length)
                frameImage.sprite = PuzzleAssetLibrary.Instance.profileFrames[profile.frameId];

            if (profile.avatarId < PuzzleAssetLibrary.Instance.avatarImages.Length)
                avatarImage.sprite = PuzzleAssetLibrary.Instance.avatarImages[profile.avatarId];

            if (profile.emblemId < PuzzleAssetLibrary.Instance.profileEmblems.Length)
                emblemImage.sprite = PuzzleAssetLibrary.Instance.profileEmblems[profile.emblemId];
        }
    }
}
