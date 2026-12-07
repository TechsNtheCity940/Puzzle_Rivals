using UnityEngine;
using System.Collections.Generic;

[System.Serializable]
public class StoreBundle
{
    public string bundleName;
    public List<CustomizationItem> items = new List<CustomizationItem>();
    public int coinPrice;
    public int gemPrice;
    public float usdPrice;
}

[CreateAssetMenu(fileName = "StoreConfig", menuName = "PuzzleRivals/StoreConfig")]
public class StoreConfig : ScriptableObject
{
    public List<CustomizationItem> singleItems = new List<CustomizationItem>();
    public List<StoreBundle> bundles = new List<StoreBundle>();
}
