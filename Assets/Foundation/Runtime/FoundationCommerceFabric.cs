using UnityEngine;

namespace Freezer.Foundation
{
    // Freezer.wtf original fabric swatches, tiled over the existing wardrobe UVs.
    internal static class FoundationFabric
    {
        static readonly Texture2D[][] textures = {new Texture2D[9],new Texture2D[9],new Texture2D[4]};
        static readonly bool[][] attempted = {new bool[9],new bool[9],new bool[4]};
        static readonly string[] texturePrefixes = {"Shirt","Trouser","Glove"};
        static readonly Material[] gloveMaterials = new Material[4];

        public static Texture2D WardrobeTexture(int category,int style)
        {
            if(category<0 || category>=textures.Length || style<1 || style>=textures[category].Length)return null;
            if(!attempted[category][style]){
                attempted[category][style]=true;
                textures[category][style]=Resources.Load<Texture2D>("FoundationFabrics/"+texturePrefixes[category]+style.ToString("00"));
                if(!textures[category][style])Debug.LogWarning("[Foundation] Missing wardrobe fabric: "+category+"/"+style);
            }
            return textures[category][style];
        }

        static readonly Color32[][] samples = {
            new Color32[]{new(145,137,120,255),new(155,52,55,255),new(57,86,66,255),new(37,52,75,255),
                new(233,100,28,255),new(54,57,61,255),new(216,205,47,255),new(44,62,84,255),new(143,110,69,255)},
            new Color32[]{new(145,137,120,255),new(81,87,54,255),new(66,100,142,255),new(233,100,28,255),
                new(54,57,61,255),new(75,73,61,255),new(216,205,47,255),new(44,62,84,255),new(143,110,69,255)},
            new Color32[]{new(145,137,120,255),new(43,46,48,255),new(163,108,64,255),new(71,94,66,255)}
        };
        public static Color Sample(int category,int style) =>
            category>=0 && category<samples.Length && style>=0 && style<samples[category].Length?
                samples[category][style]:samples[0][0];

        public static void Apply(Material part,Material original,bool shirt,int style)
        {
            if(!part || !original)return;
            var texture=WardrobeTexture(shirt?0:1,style);
            bool highVis=shirt?(style==4 || style==6):(style==3 || style==6);
            part.mainTexture=texture?texture:original.mainTexture;
            // Plaid and reflective bands are broader than the tightly woven solid fabrics.
            float repeat=highVis?1.6f:shirt && style==1?2.6f:3.4f;
            part.mainTextureScale=texture?original.mainTextureScale*repeat:original.mainTextureScale;
            part.mainTextureOffset=original.mainTextureOffset;
            part.color=Color.white;
            part.SetFloat("_BumpScale",texture?.18f:original.GetFloat("_BumpScale"));
            part.SetFloat("_Glossiness",texture?(highVis?.24f:style==2 && !shirt?.14f:.09f):original.GetFloat("_Glossiness"));
        }

        public static Material Glove(Material bare,int style)
        {
            if(!bare || style<1 || style>=gloveMaterials.Length)return bare;
            if(gloveMaterials[style])return gloveMaterials[style];
            var texture=WardrobeTexture(2,style);
            if(!texture)return bare;
            var material=new Material(bare){name="Foundation glove finish "+style,mainTexture=texture,color=Color.white};
            material.mainTextureScale=bare.mainTextureScale*(style==1?2.6f:3.5f);
            material.mainTextureOffset=bare.mainTextureOffset;
            material.SetFloat("_Glossiness",style==2?.24f:.12f);
            return gloveMaterials[style]=material;
        }
    }
}
