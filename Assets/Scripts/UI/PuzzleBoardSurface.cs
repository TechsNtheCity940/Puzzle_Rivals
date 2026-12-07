using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Drawn between arena furniture and the original puzzle artwork. Solid board
// material and sockets are independent of sprite alpha and never catch input.
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("")]
internal sealed class PuzzleBoardSurface : MaskableGraphic
{
    internal enum Style { Console, Rocker, Cards, Circuit, Gems, Tower, Mosaic, Hex,
        Cables, Maze, Optics, Pipes, Rules, Rune, Wave, Range, Orb }
    internal struct Socket
    {
        internal Rect rect;
        internal bool alternate, wall;
        internal Socket(Rect rect, bool alternate, bool wall)
        { this.rect=rect;this.alternate=alternate;this.wall=wall; }
    }
    static readonly Color32[] Accents={
        new(92,197,225,255),new(245,113,76,255),new(240,184,84,255),
        new(105,213,156,255),new(180,140,248,255),new(239,159,86,255),
        new(117,174,237,255),new(90,211,234,255),new(91,220,210,255),
        new(115,192,166,255),new(157,164,251,255),new(226,178,110,255),
        new(236,143,123,255),new(204,157,247,255),new(91,206,227,255),
        new(246,117,98,255),new(103,227,155,255)
    };
    readonly List<Socket> sockets=new();
    Rect footprint;
    Style style;
    internal int SocketCount=>sockets.Count;
    internal Rect Footprint=>footprint;
    internal void UpdateGeometry(Style theme, Rect field, List<Socket> cells)
    {
        style=theme;footprint=field;sockets.Clear();sockets.AddRange(cells);
        SetVerticesDirty();
    }
    Texture2D SurfaceArt => PuzzleProductionArt.Surface;
    public override Texture mainTexture => SurfaceArt != null ? SurfaceArt : base.mainTexture;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r=GetPixelAdjustedRect();
        var accent=Accents[(int)style];
        if(SurfaceArt != null)
        {
            DrawAuthoredSurface(mesh,r,accent);
            return;
        }
        var black=new Color32(10,16,24,255);
        var baseColor=Mix(new Color32(20,28,38,255),accent,.14f);
        var rail=Mix(black,accent,.40f);
        var bright=Mix(black,accent,.72f);
        Shape(mesh,r,16,rail);
        Shape(mesh,Inset(r,4),13,black);
        Shape(mesh,Inset(r,9),10,baseColor);
        Rect f=footprint.width>1 ? footprint : Inset(r,24);
        Rect tray=Rect.MinMaxRect(Mathf.Max(r.xMin+13,f.xMin-18),Mathf.Max(r.yMin+13,f.yMin-18),
            Mathf.Min(r.xMax-13,f.xMax+18),Mathf.Min(r.yMax-13,f.yMax+18));
        Shape(mesh,tray,15,rail);
        Shape(mesh,Inset(tray,3),12,Mix(black,accent,.07f));
        for(int i=0;i<sockets.Count;i++){
            var s=sockets[i];
            bool hex=style==Style.Hex;
            var cell=Inset(s.rect,Mathf.Max(1.8f,Mathf.Min(s.rect.width,s.rect.height)*.035f));
            var rim=Mix(baseColor,accent,s.wall?.52f:.35f);
            var face=Mix(baseColor,accent,s.wall?.34f:s.alternate?.19f:.10f);
            if(hex){Hex(mesh,cell,rim);Hex(mesh,Inset(cell,3),face);}
            else{
                float chamfer=Mathf.Min(9,cell.height*.10f);
                Shape(mesh,cell,chamfer,rim);Shape(mesh,Inset(cell,2.6f),chamfer*.8f,face);
                if(style is Style.Circuit or Style.Cables or Style.Pipes or Style.Optics)
                    Quad(mesh,new Rect(cell.xMin+5,cell.yMax-7,Mathf.Min(11,cell.width*.21f),2),bright);
            }
        }
        if(style==Style.Range || style==Style.Orb || style==Style.Wave)
            FieldMarks(mesh,Inset(tray,12),Mix(black,accent,.26f),style);
        float cornerLength=Mathf.Min(r.width,r.height)*.07f;
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2){
            Vector2 c=new(x>0?r.xMax-11:r.xMin+11,y>0?r.yMax-11:r.yMin+11);
            Quad(mesh,new Rect(x>0?c.x-cornerLength:c.x,c.y-2,cornerLength,4),bright);
            Quad(mesh,new Rect(c.x-2,y>0?c.y-cornerLength:c.y,4,cornerLength),bright);
        }
    }
    void DrawAuthoredSurface(VertexHelper mesh,Rect r,Color32 accent)
    {
        // All decorative graphics share one atlas and one maskable canvas mesh.
        // Gameplay images and labels render above it and retain their hitboxes.
        Color32 cast=Mix(new Color32(218,226,235,255),accent,.24f);
        Quad(mesh,r,new Color32(12,18,28,255));
        DrawHousing(mesh,r,0,cast);
        Rect deck=Inset(r,Mathf.Min(29,Mathf.Min(r.width,r.height)*.085f));
        int finish=style switch
        {
            Style.Circuit or Style.Wave or Style.Optics => 3,
            Style.Cables or Style.Maze => 2,
            Style.Rune or Style.Rocker or Style.Cards => 5,
            Style.Pipes or Style.Tower => 4,
            _ => 10
        };
        if(deck.width<1||deck.height<1)return;
        Art(mesh,deck,finish,Mix(new Color32(220,231,244,255),accent,.20f));
        bool texturedCells=style is Style.Circuit or Style.Cables or Style.Console;
        if(texturedCells)
        {
            foreach(var s in sockets)
            {
                int asset=style switch
                {
                    Style.Circuit => 1,
                    Style.Cables => 4,
                    _ => 7
                };
                Color32 tone=Mix(s.alternate?new Color32(231,237,246,255):
                    new Color32(191,200,214,255),accent,.16f);
                float gap=style==Style.Circuit?0.65f:Mathf.Max(1.1f,Mathf.Min(s.rect.width,s.rect.height)*.019f);
                Art(mesh,Inset(s.rect,gap),asset,tone);
            }
        }
        if(style == Style.Range || style == Style.Orb)
            FieldMarks(mesh,Inset(deck,16),Mix(new Color32(29,37,50,255),accent,.21f),style);
    }
    static void DrawHousing(VertexHelper m,Rect r,int slot,Color32 color)
    {
        float border=Mathf.Min(30,Mathf.Min(r.width,r.height)*.12f);
        float X(int i)=>i switch {0=>r.xMin,1=>r.xMin+border,2=>r.xMax-border,_=>r.xMax};
        float Y(int i)=>i switch {0=>r.yMin,1=>r.yMin+border,2=>r.yMax-border,_=>r.yMax};
        float U(int i)=>i switch {0=>0f,1=>.135f,2=>.865f,_=>1f};
        for(int y=0;y<3;y++)for(int x=0;x<3;x++)
        {
            if(x==1&&y==1)continue;
            Art(m,Rect.MinMaxRect(X(x),Y(y),X(x+1),Y(y+1)),slot,color,
                Rect.MinMaxRect(U(x),U(y),U(x+1),U(y+1)));
        }
    }
    static void Art(VertexHelper m,Rect r,int slot,Color32 c) =>
        Art(m,r,slot,c,new Rect(0,0,1,1));
    static void Art(VertexHelper m,Rect r,int slot,Color32 c,Rect uv)
    {
        if(r.width<1 || r.height<1)return;
        float u(float x)=>(slot%4*256+.5f+x*255)/1024;
        float v(float y)=>((3-slot/4)*256+.5f+y*255)/1024;
        int n=m.currentVertCount;
        Point(m,new(r.xMin,r.yMin),c,new(u(uv.xMin),v(uv.yMin)));
        Point(m,new(r.xMin,r.yMax),c,new(u(uv.xMin),v(uv.yMax)));
        Point(m,new(r.xMax,r.yMax),c,new(u(uv.xMax),v(uv.yMax)));
        Point(m,new(r.xMax,r.yMin),c,new(u(uv.xMax),v(uv.yMin)));
        m.AddTriangle(n,n+1,n+2);m.AddTriangle(n,n+2,n+3);
    }
    static void FieldMarks(VertexHelper m,Rect r,Color32 color,Style style)
    {
        if(r.width<1 || r.height<1)return;
        if(style==Style.Range){
            for(int i=1;i<5;i++){
                float x=r.xMin+r.width*i/5;
                Quad(m,new Rect(x,r.yMin+3,1,r.height-6),color);
            }
            for(int i=1;i<5;i++){
                float y=r.yMin+r.height*i/5;
                Quad(m,new Rect(r.xMin+3,y,r.width-6,1),color);
            }
        }else if(style==Style.Orb){
            for(int i=0;i<13;i++){
                float x=r.xMin+r.width*i/13;
                Quad(m,new Rect(x,r.center.y,Mathf.Min(18,r.width/22),2),color);
            }
        }else{
            for(int i=1;i<5;i++){
                float x=r.xMin+r.width*i/5;
                Quad(m,new Rect(x,r.yMin,2,12),color);
                Quad(m,new Rect(x,r.yMax-12,2,12),color);
            }
        }
    }
    static Color32 Mix(Color32 a,Color32 b,float t)=>Color32.Lerp(a,b,t);
    static Rect Inset(Rect r,float n)=>new(r.xMin+n,r.yMin+n,r.width-2*n,r.height-2*n);
    static void Point(VertexHelper mesh,Vector2 p, Color32 color)
        => Point(mesh,p,color,new Vector2(.875f,.125f));
    static void Point(VertexHelper mesh,Vector2 p,Color32 color,Vector2 uv)
    { var v=UIVertex.simpleVert;v.position=p;v.color=color;v.uv0=uv;mesh.AddVert(v); }
    static void Quad(VertexHelper mesh,Rect r,Color32 c)=>Shape(mesh,r,0,c);
    static void Shape(VertexHelper mesh,Rect r,float cut,Color32 c)
    {
        if(r.width<1 || r.height<1)return;
        cut=Mathf.Clamp(cut,0,Mathf.Min(r.width,r.height)*.49f);
        int n=mesh.currentVertCount;
        if(cut<.1f){
            Point(mesh,new(r.xMin,r.yMin),c); Point(mesh,new(r.xMin,r.yMax),c);
            Point(mesh,new(r.xMax,r.yMax),c); Point(mesh,new(r.xMax,r.yMin),c);
            mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);return;
        }
        Point(mesh,new(r.xMin+cut,r.yMin),c);Point(mesh,new(r.xMin,r.yMin+cut),c);
        Point(mesh,new(r.xMin,r.yMax-cut),c);Point(mesh,new(r.xMin+cut,r.yMax),c);
        Point(mesh,new(r.xMax-cut,r.yMax),c);Point(mesh,new(r.xMax,r.yMax-cut),c);
        Point(mesh,new(r.xMax,r.yMin+cut),c);Point(mesh,new(r.xMax-cut,r.yMin),c);
        for(int i=1;i<7;i++)mesh.AddTriangle(n,n+i,n+i+1);
    }
    static void Hex(VertexHelper mesh,Rect r,Color32 c)
    {
        if(r.width<1||r.height<1)return;
        int n=mesh.currentVertCount;
        Point(mesh,new(r.center.x,r.yMax),c);
        Point(mesh,new(r.xMax,r.center.y+r.height*.25f),c);
        Point(mesh,new(r.xMax,r.center.y-r.height*.25f),c);
        Point(mesh,new(r.center.x,r.yMin),c);
        Point(mesh,new(r.xMin,r.center.y-r.height*.25f),c);
        Point(mesh,new(r.xMin,r.center.y+r.height*.25f),c);
        for(int i=1;i<5;i++)mesh.AddTriangle(n,n+i,n+i+1);
    }
}