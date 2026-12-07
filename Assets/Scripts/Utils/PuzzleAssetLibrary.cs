using UnityEngine;
using System.Collections.Generic;
using System.Linq;

[CreateAssetMenu(fileName = "PuzzleAssetLibrary", menuName = "PuzzleRivals/AssetLibrary")]
public class PuzzleAssetLibrary : ScriptableObject
{
    private static PuzzleAssetLibrary instance;
    public static PuzzleAssetLibrary Instance => instance != null ? instance : (instance = Resources.Load<PuzzleAssetLibrary>("PuzzleAssetLibrary"));

    [Header("Combo Rush")]
    public Sprite[] comboTiles;
    public AnimationClip comboTileIdle;
    public AnimationClip comboBurst;

    [Header("Rule Breaker")]
    public Sprite[] ruleShapes;
    public Color[] ruleColors;
    public AnimationClip ruleTileIdle;

    [Header("Link Lock")]
    public Sprite nodeSprite;
    public Sprite pathSprite;

    [Header("Maze Rush")]
public Sprite mazeWall;
    public Sprite mazePath;
    public AnimationClip mazePathIdle;
    public Sprite checkpointSprite;
    public Sprite exitSprite;

    [Header("Circuit Scramble")]
    public Sprite wireStraight;
    public Sprite wireCorner;
    public Sprite gateAND;
    public Sprite gateOR;
    public Sprite coreSprite;
    public Sprite resonanceNode;

    [Header("Mirror Maze")]
    public Sprite mirrorSprite;
    public Sprite sourceSprite;
    public Sprite targetSprite;
    public Sprite beamSprite;

    [Header("Pipe Pulse")]
    public Sprite pipeStraight;
    public Sprite pipeCurve;
    public Sprite pipePump;
    public Sprite pipeReservoir;
    public Sprite pipeSource;
    public Sprite pipeOutsource;

    [Header("Global Assets")]
public Sprite gameLogo;
    public Sprite[] profileBanners;
    public Sprite[] profileEmblems;
    public Sprite[] profileFrames;
    public Sprite[] avatarImages;

    public void Initialize()
    {
        instance = this;
    }
}
