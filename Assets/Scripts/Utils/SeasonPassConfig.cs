using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "SeasonPassConfig", menuName = "PuzzleRivals/SeasonPassConfig")]
public class SeasonPassConfig : ScriptableObject
{
    public float premiumPassPriceUSD = 9.99f;
    public List<SeasonPassTier> tiers = new List<SeasonPassTier>();
}
