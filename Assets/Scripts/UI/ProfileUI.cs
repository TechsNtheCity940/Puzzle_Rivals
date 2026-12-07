using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

public class ProfileUI : MonoBehaviour
{
    public GameObject profilePanel;
    
    [Header("Preview Elements")]
    public Image avatarImage;
    public Image bannerImage;
    public Image emblemImage;
    public Image frameImage;
    public TMP_InputField nameInput;

    [Header("Selection Lists")]
    private Sprite[] avatars;
    private Sprite[] banners;
    private Sprite[] emblems;
    private Sprite[] frames;

    void Start()
    {
        UpdateUI();
        if (nameInput != null)
        {
            nameInput.onEndEdit.AddListener(OnNameChanged);
        }
    }

    public void UpdateUI()
    {
        if (ProfileManager.Instance == null || PuzzleAssetLibrary.Instance == null) return;
        
        var profile = ProfileManager.Instance.currentProfile;
        var lib = PuzzleAssetLibrary.Instance;
        
        if (nameInput != null) nameInput.text = profile.playerName;
        if (avatarImage != null && lib.avatarImages.Length > profile.avatarId) avatarImage.sprite = lib.avatarImages[profile.avatarId];
        if (bannerImage != null && lib.profileBanners.Length > profile.bannerId) bannerImage.sprite = lib.profileBanners[profile.bannerId];
        if (emblemImage != null && lib.profileEmblems.Length > profile.emblemId) emblemImage.sprite = lib.profileEmblems[profile.emblemId];
        if (frameImage != null && lib.profileFrames.Length > profile.frameId) frameImage.sprite = lib.profileFrames[profile.frameId];
    }

    public void OnNameChanged(string newName)
    {
        if (RivalCloudAccount.SignedIn) return;
        ProfileManager.Instance.currentProfile.playerName = newName;
        ProfileManager.Instance.SaveProfile();
    }

    public void NextAvatar() { ChangeSelection(ref ProfileManager.Instance.currentProfile.avatarId, PuzzleAssetLibrary.Instance.avatarImages.Length); }
    public void NextBanner() { ChangeSelection(ref ProfileManager.Instance.currentProfile.bannerId, PuzzleAssetLibrary.Instance.profileBanners.Length); }
    public void NextEmblem() { ChangeSelection(ref ProfileManager.Instance.currentProfile.emblemId, PuzzleAssetLibrary.Instance.profileEmblems.Length); }
    public void NextFrame() { ChangeSelection(ref ProfileManager.Instance.currentProfile.frameId, PuzzleAssetLibrary.Instance.profileFrames.Length); }

    private void ChangeSelection(ref int currentId, int length)
    {
        if (RivalCloudAccount.SignedIn) return;
        if (length == 0) return;
        currentId = (currentId + 1) % length;
        ProfileManager.Instance.SaveProfile();
        UpdateUI();
    }

    public void CloseProfile()
    {
        profilePanel.SetActive(false);
    }
}
