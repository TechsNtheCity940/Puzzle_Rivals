using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds spaced, seedable optical circuits and evaluates one board snapshot.</summary>
public static class MirrorMazeGenerator
{
    public const int FLOOR=0, EMITTER=1, RECEIVER=2, MIRROR=3, PRISM=4, SWITCH=5,
        CHARGE=6, SHUTTER=7, RELAY=8;
    public const int SLASH=0, BACKSLASH=1;
    public enum Band { Cyan, Gold, Violet, Mint, Rose }
    public static readonly Vector2Int[] Directions={Vector2Int.right,Vector2Int.down,Vector2Int.left,Vector2Int.up};
    public struct Emitter
    {
        public Vector2Int heading;
        public Band band;
        public Vector2Int[] needs;
    }

    public struct BoardPlan
    {
        public int boardSize;
        public Vector2Int emitterPos,emitDir,receiverPos;
        public Dictionary<Vector2Int,int> plan;
        public Dictionary<Vector2Int,Band> spectra;
        public Dictionary<Vector2Int,Emitter> emitters;
        public Dictionary<Vector2Int,Vector2Int> shutters;
        public Dictionary<Vector2Int,int> offsets;
        public List<List<Vector2Int>> groups;
        public int[] scrambledStates,solutionStates;
        public int relayInputs;
        public bool cascade;
    }

    public static BoardPlan Generate(int gridSize,int difficulty,System.Random rng)
    {
        int tier=Mathf.Clamp(difficulty,1,4);
        int minimum=2*tier+2;
        for(int tries=0;tries<64;tries++)
        {
            var b=Build(gridSize,tier,rng,tries>=48);
            if(BothLocked(b,Trace(b,Orientations(b,b.solutionStates))) &&
                !CanWinWithin(b,minimum-1))return b;
        }
        // Use a verified same-tier board instead of downgrading its goal.
        var fallback=Build(gridSize,tier,new System.Random(1331),true);
        if(!BothLocked(fallback,Trace(fallback,Orientations(fallback,fallback.solutionStates))) ||
            CanWinWithin(fallback,minimum-1))
            throw new InvalidOperationException("Mirror Maze could not build a circuit at the required depth.");
        return fallback;
    }

    private static BoardPlan Build(int gridSize,int difficulty,System.Random rng,bool safety=false)
    {
        int inputs=safety||difficulty>=3?3:difficulty==2?rng.Next(2,4):rng.Next(1,4);
        bool gate=safety||difficulty>=2||rng.Next(4)!=0;
        bool cascade=difficulty>=3||inputs>=2&&(safety||rng.Next(difficulty==2?2:4)==0);
        bool triple=difficulty>=4;
        if(cascade)gate=true;
        int n=Mathf.Max(triple?15:cascade?13:11,Mathf.Clamp(gridSize,11,15));
        int cx=rng.Next(2,4), cy=inputs==3?5:rng.Next(5,7);
        int top=inputs==3?2:rng.Next(gate?2:1,Mathf.Min(4,cy-1));
        int stageRow=rng.Next(7,9), lower=stageRow+2;
        int spin=rng.Next(4);bool flip=rng.Next(2)==0;
        Vector2Int At(int x,int y)
        {
            if(flip)y=n-1-y;
            for(int i=0;i<spin;i++)(x,y)=(n-1-y,x);
            return new Vector2Int(x,y);
        }
        var east=At(1,0)-At(0,0);
        var north=At(0,0)-At(0,1);
        var south=-north;
        var b=new BoardPlan {
            boardSize=n,emitterPos=At(0,cy),emitDir=east,relayInputs=inputs,cascade=cascade,
            plan=new(),spectra=new(),emitters=new(),shutters=new(),offsets=new(),groups=new()
        };
        var want=new List<int>();
        var open=new List<int>();
        void Device(Vector2Int p,int role,Band band)
        {
            b.plan.Add(p,role);
            b.spectra[p]=band;
        }
        void Send(Vector2Int p,Vector2Int d,Band band,Vector2Int[] needs=null)
        {
            Device(p,needs==null?EMITTER:RELAY,band);
            b.emitters.Add(p,new Emitter{heading=d,band=band,needs=needs??Array.Empty<Vector2Int>()});
        }
        int Control(Vector2Int p,int role,int state)
        {
            b.groups.Add(new List<Vector2Int>{p});want.Add(state);
            open.Add(role==MIRROR?1-state:(state-(safety?3:rng.Next(Mathf.Min(difficulty,3),4))+4)%4);
            return b.groups.Count-1;
        }
        int Mirror(Vector2Int p,Vector2Int incoming,Vector2Int outgoing,int link=-1)
        {
            Device(p,MIRROR,Band.Cyan);
            int state=Reflect(incoming,SLASH)==outgoing?SLASH:BACKSLASH;
            if(link<0)return Control(p,MIRROR,state);
            b.groups[link].Add(p);
            b.offsets[p]=state^want[link];
            return link;
        }
        void Prism(Vector2Int p,Vector2Int d,Band input)
        {
            Device(p,PRISM,input);Control(p,PRISM,Array.IndexOf(Directions,d));
        }
        Band Side(Vector2Int inDir,Vector2Int outDir)=>TurnRight(inDir)==outDir?Band.Gold:Band.Violet;

        Send(b.emitterPos,east,Band.Cyan);
        Prism(At(cx,cy),east,Band.Cyan);
        int pair=Mirror(At(cx,top),north,east);
        bool linkBranches=rng.Next(2)==0;
        Mirror(At(cx,lower),south,east,linkBranches?pair:-1);
        var topBand=Side(east,north);
        var lowerBand=Side(east,south);
        var bottomPad=At(rng.Next(7,cascade?9:10),lower);
        var charge=new List<Vector2Int>();
        if(inputs==3)
        {
            int px=gate?6:rng.Next(6,8);
            Prism(At(px,top),east,topBand);
            var topPad=At(px,0);var middlePad=At(px,4);
            Device(topPad,CHARGE,Side(east,north));Device(middlePad,CHARGE,Side(east,south));
            charge.Add(topPad);charge.Add(middlePad);
        }
        else
        {
            var topPad=At(rng.Next(7,9),top);
            Device(topPad,CHARGE,topBand);
            // In one-pad layouts the seeded relay uses one branch, not both.
            // The other charge pad remains a live route but is not wired to R1.
            if(inputs==2||rng.Next(2)==0)charge.Add(topPad);
        }
        Device(bottomPad,CHARGE,lowerBand);
        if(charge.Count<inputs)charge.Add(bottomPad);
        Send(At(rng.Next(4,6),stageRow),east,Band.Mint,charge.ToArray());
        if(gate)
        {
            // Independent optical key path. Neither the primary nor the powered
            // relay can open this shutter with its own wavelength.
            Send(At(10,rng.Next(5,7)),north,Band.Rose);
            Mirror(At(10,0),north,-east);
            var key=At(8,0);Device(key,SWITCH,Band.Rose);
            var shutter=At(7,stageRow);Device(shutter,SHUTTER,Band.Mint);b.shutters.Add(shutter,key);
        }
        Mirror(At(9,stageRow),east,north,linkBranches?-1:pair);
        var finish=At(9,4);
        if(cascade)
        {
            Device(finish,CHARGE,Band.Mint);
            Send(At(12,12),north,Band.Mint,new[]{finish});
            Mirror(At(12,10),north,-east);
            finish=At(10,10);
        }
        if(triple)
        {
            Device(finish,CHARGE,Band.Mint);
            Send(At(14,3),south,Band.Mint,new[]{finish});
            Mirror(At(14,7),south,-east);
            finish=At(12,7);
        }
        Device(finish,RECEIVER,Band.Mint);b.receiverPos=finish;
        b.solutionStates=want.ToArray();b.scrambledStates=open.ToArray();
        return b;
    }

    public struct Span
    {
        public Vector2Int from,to;
        public Band band;
        public int start,end;
        // Earlier spans which must reach their endpoints before this span can start.
        // Empty for primary emitters. Used only by the live beam presentation.
        public int[] parents;
    }
    public sealed class TraceResult
    {
        public readonly List<Span> spans=new();
        public readonly Dictionary<Vector2Int,int> hits=new(),rejected=new(),optics=new(),
            blockedPrisms=new(),powered=new(),opened=new(),blockedShutters=new();
        public readonly Dictionary<Vector2Int,int> hitCause=new(), rejectedCause=new(),
            opticCause=new(), blockedPrismCause=new(), blockedShutterCause=new();
        public int duration;
    }

    public static TraceResult Trace(BoardPlan board,int[,] orientation)
    {
        var result=new TraceResult();
        var queue=new SortedDictionary<int,List<(Vector2Int at,Vector2Int direction,Band band,int span)>>();
        var held=new Dictionary<Vector2Int,List<(Vector2Int direction,Band band,int span)>>();
        var seen=new HashSet<(Vector2Int,Vector2Int,Band)>();
        void Launch(Vector2Int at,Vector2Int direction,Band band,int time,params int[] parents)
        {
            if(!seen.Add((at,direction,band)))return;
            var end=at;
            int distance=0,role=FLOOR;
            while(true)
            {
                var next=end+direction;
                if(next.x<0||next.y<0||next.x>=board.boardSize||next.y>=board.boardSize)break;
                end=next;distance++;
                if(board.plan.TryGetValue(end,out role)&&role!=FLOOR)break;
            }
            if(distance==0)return;
            int arrives=time+distance;
            result.duration=Mathf.Max(result.duration,arrives);
            int i=result.spans.Count;
            result.spans.Add(new Span{from=at,to=end,band=band,start=time,end=arrives,parents=parents});
            if(role==FLOOR)return;
            if(!queue.TryGetValue(arrives,out var arrivals))queue.Add(arrives,arrivals=new());
            arrivals.Add((end,direction,band,i));
        }
        void Activate(Vector2Int p,Emitter source,int tick)
        {
            result.powered.Add(p,tick);
            var parents=new int[source.needs.Length];
            for(int i=0;i<parents.Length;i++)parents[i]=result.hitCause[source.needs[i]];
            Launch(p,source.heading,source.band,tick,parents);
        }
        foreach(var pair in board.emitters)
            if(pair.Value.needs.Length==0)Activate(pair.Key,pair.Value,0);
        while(queue.Count>0)
        {
            using var q=queue.GetEnumerator();q.MoveNext();
            var (tick,arrivals)=q.Current;queue.Remove(tick);
            foreach(var (at,d,band,span) in arrivals)
            {
                int role=board.plan[at];
                if(role==MIRROR)
                {
                    if(result.optics.TryAdd(at,tick))result.opticCause.Add(at,span);
                    Launch(at,Reflect(d,orientation[at.y,at.x]),band,tick,span);
                }
                else if(role==PRISM)
                {
                    if(band!=board.spectra[at]||d!=Directions[orientation[at.y,at.x]])
                    {
                        if(result.blockedPrisms.TryAdd(at,tick))result.blockedPrismCause.Add(at,span);
                        continue;
                    }
                    if(result.optics.TryAdd(at,tick))result.opticCause.Add(at,span);
                    var right=TurnRight(d);
                    Launch(at,right,Band.Gold,tick,span);Launch(at,-right,Band.Violet,tick,span);
                }
                else if(role==SHUTTER)
                {
                    if(result.opened.ContainsKey(at))Launch(at,d,band,tick,span,result.hitCause[board.shutters[at]]);
                    else
                    {
                        if(result.blockedShutters.TryAdd(at,tick))result.blockedShutterCause.Add(at,span);
                        if(!held.TryGetValue(at,out var rays))held.Add(at,rays=new());
                        rays.Add((d,band,span));
                    }
                }
                else if(role==RECEIVER||role==CHARGE||role==SWITCH)
                {
                    if(band!=board.spectra[at])
                    {
                        if(result.rejected.TryAdd(at,tick))result.rejectedCause.Add(at,span);
                        continue;
                    }
                    if(!result.hits.TryAdd(at,tick))continue;
                    result.hitCause.Add(at,span);
                    if(role==SWITCH)
                        foreach(var gate in board.shutters)
                        {
                            if(gate.Value!=at||!result.opened.TryAdd(gate.Key,tick))continue;
                            if(held.TryGetValue(gate.Key,out var waiting))
                                foreach(var ray in waiting)Launch(gate.Key,ray.direction,ray.band,tick,ray.span,span);
                        }
                    if(role==CHARGE)
                        foreach(var emitter in board.emitters)
                        {
                            if(result.powered.ContainsKey(emitter.Key))continue;
                            bool ready=true;
                            foreach(var need in emitter.Value.needs)
                                if(!result.hits.ContainsKey(need)){ready=false;break;}
                            if(ready)Activate(emitter.Key,emitter.Value,tick);
                        }
                }
            }
        }
        return result;
    }

    private static Vector2Int TurnRight(Vector2Int d)=>new(-d.y,d.x);
    public static Vector2Int Reflect(Vector2Int d,int o)=>o==SLASH?new Vector2Int(-d.y,-d.x):new Vector2Int(d.y,d.x);
    public static int GroupStates(BoardPlan b,int group)=>b.plan[b.groups[group][0]]==MIRROR?2:4;
    public static int AtState(BoardPlan b,Vector2Int p,int s)=>b.offsets.TryGetValue(p,out int offset)?s^offset:s;
    public static int[,] Orientations(BoardPlan b,int[] states)
    {
        var grid=new int[b.boardSize,b.boardSize];
        for(int i=0;i<states.Length;i++)
            foreach(var p in b.groups[i])grid[p.y,p.x]=AtState(b,p,states[i]);
        return grid;
    }
    public static bool BothLocked(BoardPlan b,TraceResult result)=>result.hits.ContainsKey(b.receiverPos);
    public static bool CanWinFromOpeningInOneTurn(BoardPlan b)=>CanWinWithin(b,1);
    public static bool CanWinWithin(BoardPlan b,int max)
    {
        var states=(int[])b.scrambledStates.Clone();
        bool Search(int i,int left)
        {
            if(i==states.Length)return BothLocked(b,Trace(b,Orientations(b,states)));
            int size=GroupStates(b,i),opening=b.scrambledStates[i];
            for(int cost=0;cost<=left&&cost<size;cost++)
            {
                states[i]=(opening+cost)%size;
                if(Search(i+1,left-cost))return true;
            }
            return false;
        }
        return Search(0,max);
    }
}