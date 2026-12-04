using UnityEngine;

namespace Freezer.Foundation
{
    // Original authored finish patterns, applied to the licensed existing apparel mesh.
    internal static class FoundationFabric
    {
        static readonly Texture2D[] shirtPatterns = new Texture2D[9], trouserPatterns = new Texture2D[9];
        static readonly Material[] gloveMaterials = new Material[4];

        public static Color Sample(int category,int style)
        {
            if(style<=0)return new Color32(145,137,120,255);
            return category==2?GlovePixel(style,20,20):ClothPixel(category==0,style,11,19);
        }

        static Color32 ClothPixel(bool shirt,int style,int x,int y)
        {
            bool highVis=shirt?style==4||style==6:style==3||style==6;
            if(highVis){
                bool tape=y%64>=19&&y%64<29 || x%64>=55&&x%64<60;
                if(tape)return new Color32(211,222,221,255);
                if(!shirt && y%64<12)return new Color32(52,55,58,255);
                return style==6?new Color32(220,223,51,255):new Color32(225,99,32,255);
            }
            bool overalls=shirt?style==5||style==7||style==8:style==4||style==7||style==8;
            if(overalls){
                var cotton=style==7?new Color32(48,66,89,255):style==8?new Color32(142,114,70,255):new Color32(53,57,61,255);
                var pocket=style==7?new Color32(57,76,100,255):style==8?new Color32(156,126,80,255):new Color32(63,67,72,255);
                int ax=x%64,ay=y%64;
                bool panel=ax>=14&&ax<=49&&ay>=17&&ay<=46;
                bool seam=((ax==14||ax==49)&&ay>=17&&ay<=46 || (ay==17||ay==46)&&ax>=14&&ax<=49) && (ax+ay)%5<3;
                if(seam)return new Color32(168,149,118,255);
                if((ax==21||ax==42)&&ay==16)return new Color32(187,164,116,255);
                return panel?pocket:cotton;
            }
            if(shirt && style==1){
                bool broadX=x%32<10,broadY=y%32<10;
                if(x%32==10 || y%32==10)return new Color32(211,133,121,255);
                return broadX&&broadY?new Color32(120,43,51,255):broadX||broadY?new Color32(69,22,30,255):new Color32(169,49,60,255);
            }
            if(shirt && style==2){
                bool trim=y%64<2 || y%64>=60;
                return trim?new Color32(136,161,126,255):(x+y)%4<2?new Color32(58,87,65,255):new Color32(53,82,61,255);
            }
            if(shirt && style==3){
                bool seam=y%64==0;
                return seam?new Color32(53,69,93,255):new Color32(35,48,64,255);
            }
            if(style==1){
                int cx=x%64,cy=y%64;
                bool pocket=cx>14&&cx<51&&cy>13&&cy<46;
                bool stitch=((cx==14||cx==51)&&cy>=13&&cy<=46 || (cy==13||cy==46)&&cx>=14&&cx<=51) && (cx+cy)%6<4;
                return stitch?new Color32(147,145,92,255):pocket?new Color32(93,101,65,255):new Color32(77,80,52,255);
            }
            if(style==5){
                int ay=y%64,ax=x%64;
                bool reinforced=ay>=14&&ay<=51&&ax>=10&&ax<=55;
                bool seam=reinforced&&(ay==14||ay==51||ax==10||ax==55)&&(ax+ay)%4<2;
                if(seam)return new Color32(139,132,114,255);
                return reinforced?new Color32(47,50,55,255):new Color32(83,80,71,255);
            }
            bool diagonal=(x+y)%4<2;
            if(x%64==1&&(y%5)<3)return new Color32(173,131,80,255);
            return diagonal?new Color32(72,102,133,255):new Color32(57,83,116,255);
        }

        static Texture2D Pattern(bool shirt, int style)
        {
            var set = shirt ? shirtPatterns : trouserPatterns;
            if (style < 1 || style >= set.Length) return null;
            if (set[style]) return set[style];
            const int size=128;
            var tex=new Texture2D(size,size,TextureFormat.RGB24,true){name=(shirt?"Shirt ":"Trouser ")+"fabric "+style,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=2};
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                int weave=(x*13+y*3+x*y*7)%13-6;
                var c=ClothPixel(shirt,style,x,y);
                c.r=(byte)Mathf.Clamp(c.r+weave,0,255); c.g=(byte)Mathf.Clamp(c.g+weave,0,255); c.b=(byte)Mathf.Clamp(c.b+weave,0,255);
                pixels[y*size+x]=c;
            }
            tex.SetPixels32(pixels);tex.Apply(true,true);
            return set[style]=tex;
        }

        public static void Apply(Material part,Material original,bool shirt,int style)
        {
            if(!part || !original)return;
            var pattern=Pattern(shirt,style);
            part.mainTexture=pattern?pattern:original.mainTexture;
            part.mainTextureScale=pattern?new Vector2(3.5f,3.5f):original.mainTextureScale;
            part.mainTextureOffset=pattern?Vector2.zero:original.mainTextureOffset;
            part.color=Color.white;
            part.SetFloat("_BumpScale",pattern?.18f:original.GetFloat("_BumpScale"));
            part.SetFloat("_Glossiness",pattern?(style==4||style==6?.24f:.09f):original.GetFloat("_Glossiness"));
        }

        static Color32 GlovePixel(int style,int x,int y)
        {
            if(style==1){
                bool grip=((x%8-4)*(x%8-4)+(y%8-4)*(y%8-4))<=5;
                return grip?new Color32(62,65,69,255):new Color32(28,30,31,255);
            }
            if(style==2){
                bool stitch=y%16==2 && x%7<4;
                return stitch?new Color32(225,181,119,255):new Color32(162,104,55,255);
            }
            bool warp=(x+y)%4<2;
            bool cuff=y%32<6;
            return cuff?new Color32(39,60,46,255):warp?new Color32(82,108,70,255):new Color32(70,96,61,255);
        }

        public static Material Glove(Material bare,int style)
        {
            if(!bare || style<1 || style>=gloveMaterials.Length)return bare;
            if(gloveMaterials[style])return gloveMaterials[style];
            const int size=64;
            var fabric=new Texture2D(size,size,TextureFormat.RGB24,true){name="Work glove fabric "+style,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear};
            var colors=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                int n=(x*7+y*11+x*y*3)%11;
                var c=GlovePixel(style,x,y);
                colors[y*size+x]=new Color32((byte)(c.r+n),(byte)(c.g+n),(byte)(c.b+n),255);
            }
            fabric.SetPixels32(colors);fabric.Apply(true,true);
            var material=new Material(bare){name="Foundation glove finish "+style,mainTexture=fabric,color=Color.white};
            material.mainTextureScale=new Vector2(3,3);
            material.SetFloat("_Glossiness",style==2?.24f:.12f);
            return gloveMaterials[style]=material;
        }
    }
}
