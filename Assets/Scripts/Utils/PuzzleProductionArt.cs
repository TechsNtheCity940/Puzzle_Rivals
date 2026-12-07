using System.Collections.Generic;
using UnityEngine;

// A small runtime bank of cropped project art. The original source sheets and
// project import settings are unchanged; the gameplay fallbacks stay available.
internal static class PuzzleProductionArt
{
    const string Root="PuzzleProductionArt/";
    static readonly Dictionary<string,Sprite> sprites=new();
    static Texture2D surface;
    static bool hasQueriedSurface;
    static Sprite[][] circuit=new Sprite[2][];
    static bool[] hasQueriedCircuit=new bool[2];

    internal static Texture2D Surface
    {
        get
        {
            if(!hasQueriedSurface)
            {
                hasQueriedSurface=true;
                surface=Resources.Load<Texture2D>(Root+"surface_atlas");
            }
            return surface;
        }
    }

    internal static Sprite Sprite(string key)
    {
        if(!sprites.TryGetValue(key,out var sprite))
        {
            sprite=Resources.Load<Sprite>(Root+key);
            sprites.Add(key,sprite);
        }
        return sprite;
    }

    internal static Sprite Gem(int index) => index>=0 && index<5 ? Sprite("gem_"+index) : null;

    internal static Sprite[] CircuitFrames(bool corner)
    {
        int index=corner?1:0;
        if(hasQueriedCircuit[index])return circuit[index];
        hasQueriedCircuit[index]=true;
        string prefix=corner?"wire_corner_flow_":"wire_straight_flow_";
        var frames=new Sprite[5];
        for(int i=0;i<frames.Length;i++)
        {
            frames[i]=Sprite(prefix+i);
            if(frames[i]==null)return null;
        }
        circuit[index]=frames;
        return frames;
    }
}