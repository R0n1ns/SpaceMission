using UnityEngine;
using static UnityEngine.Mathf;

namespace FirstCrew
{
    // One small alpha mask per instrument. Strokes share a 32 x 32 drafting grid.
    public sealed partial class FirstCrewGame
    {
        readonly Sprite[] glyphs=new Sprite[10];
        static readonly int[][] Strokes={
            new[]{16,3,28,10,28,23,16,30,4,23,4,10,16,3,-1,4,10,16,17,28,10,-1,16,17,16,30},
            new[]{4,10,8,7,24,7,28,10,28,22,24,25,8,25,4,22,4,10,-1,10,7,10,25,-1,22,7,22,25,-1,15,16,17,16},
            new[]{2,7,12,7,12,24,2,24,2,7,-1,20,7,30,7,30,24,20,24,20,7,-1,2,15,30,15,-1,16,11,16,28},
            new[]{18,2,6,18,15,18,13,30,26,12,17,12,18,2},
            new[]{4,5,24,25,18,27,12,26,7,22,4,16,4,5,-1,14,15,23,6,-1,18,4,24,4,26,7,26,11,-1,12,26,8,30,20,30},
            new[]{27,4,20,11,22,14,29,8,29,15,25,19,19,19,9,29,4,24,14,14,14,8,18,4,27,4},
            new[]{12,21,10,14,17,7,28,4,25,15,18,22,12,21,-1,10,14,4,15,11,8,17,7,-1,18,22,17,28,24,21,25,15,-1,9,23,4,28,-1,20,12,21,13},
            new[]{7,14,7,10,11,5,21,5,25,10,25,19,21,24,11,24,7,19,7,14,-1,11,12,21,12,21,18,11,18,11,12,-1,12,24,5,29,-1,20,24,27,29},
            new[]{7,16,13,23,26,9},
            new[]{11,6,11,26,-1,21,6,21,26}
        };
        Sprite Glyph(int index)
        {
            if(glyphs[index])return glyphs[index];
            var tex=new Texture2D(96,96,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name="Task "+index};
            var pixels=new Color32[96*96];
            var line=Strokes[index];
            Vector2 a=default;
            bool pen=false;
            for(int j=0;j<line.Length;)
            {
                if(line[j]<0){pen=false;j++;continue;}
                Vector2 b=new Vector2(line[j++],32-line[j++])*3;
                if(pen)
                {
                    Vector2 d=b-a;
                    for(int y=0;y<96;y++)for(int x=0;x<96;x++)
                    {
                        Vector2 p=new Vector2(x+.5f,y+.5f)-a;
                        float dist=(p-d*Clamp01(Vector2.Dot(p,d)/Max(d.sqrMagnitude,.001f))).magnitude;
                        float opacity=Clamp01((index==9?6:3.5f)-dist);
                        if(opacity*255>pixels[y*96+x].a)
                            pixels[y*96+x]=new Color32(255,255,255,(byte)(opacity*255));
                    }
                }
                a=b;pen=true;
            }
            tex.SetPixels32(pixels);tex.Apply(false,true);
            var icon=Sprite.Create(tex,new Rect(0,0,96,96),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            owned.Add(tex);owned.Add(icon);
            return glyphs[index]=icon;
        }

        void Icon(int index,Vector2 centre,float size,Color color)
        {
            if(ni==images.Count)images.Add(Make<UnityEngine.UI.Image>());
            var g=images[ni++];
            g.sprite=Glyph(index);
            g.type=UnityEngine.UI.Image.Type.Simple;
            SetRect(g,new Rect(centre.x-size/2,centre.y-size/2,size,size),color);
        }
    }
}
