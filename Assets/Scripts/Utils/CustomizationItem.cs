using UnityEngine;

public enum ItemType { Banner, Frame, Avatar, Emblem }

[CreateAssetMenu(fileName = "NewItem", menuName = "PuzzleRivals/CustomizationItem")]
public class CustomizationItem : ScriptableObject
{
    public int id;
    public string itemName;
    public ItemType type;
    public Sprite icon;
    public int coinPrice;
    public int gemPrice;
    public bool isPremiumOnly;
}

[System.Serializable]
public class SeasonPassTier
{
    public int level;
    public int xpRequired;
    public CustomizationItem freeReward;
    public CustomizationItem premiumReward;
}
