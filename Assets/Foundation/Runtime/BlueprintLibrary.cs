using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int BlueprintLibraryPage = 35, BlueprintLibraryLimit = 48, BlueprintPartLimit = 32, BlueprintLinkLimit = 80;
        const float BlueprintMaxSize = 5f;
        [Serializable] sealed class BlueprintPart
        {
            public StockKind stock;
            public Vector3 position, size;
            public Quaternion rotation;
            public bool wasCut;
            public Vector2[] footprint;
            public MetalCutShape metalCut;
        }
        [Serializable] struct BlueprintLink { public int a,b; }
        [Serializable] sealed class WorkshopBlueprint
        {
            public string id, label, folder, tags;
            public List<BlueprintPart> parts = new();
            public List<BlueprintLink> links = new();
        }
        [Serializable] sealed class PrivateBlueprintLibrary
        {
            public int schema = 1;
            public List<WorkshopBlueprint> entries = new();
        }
        PrivateBlueprintLibrary blueprintLibrary;
        WorkshopBlueprint blueprintSelected,blueprintDraft;
        readonly Collider[] blueprintHits = new Collider[48];
        int blueprintAimMode,blueprintTurns,blueprintPage,blueprintTextMode;
        bool blueprintMirrored,blueprintShift=true,blueprintBackupLoaded,blueprintDiskUnavailable;
        string blueprintQuery="",blueprintStatus="",blueprintText="";
        float blueprintNextClearance;
        bool blueprintPreviewClear;
        GameObject blueprintGhost;
        Material blueprintGhostMaterial;
        readonly List<Transform> blueprintGhostParts = new();
        bool CanUseBlueprints => !atTitle && !CrewGuest;
        bool CanWriteBlueprintLibrary => CanUseBlueprints && !blueprintDiskUnavailable;
        string BlueprintFile => Path.Combine(saveDirectory??Application.persistentDataPath,"foundation-blueprints-v1.json");

        static bool SupportedBlueprintStock(StockKind stock) =>
            stock==StockKind.Timber || stock==StockKind.Plywood || stock==StockKind.Drywall ||
            stock==StockKind.Steel || stock==StockKind.SheetSteel || stock==StockKind.Brick;
        static string CleanBlueprintField(string value,int max)
        {
            if(string.IsNullOrWhiteSpace(value))return "";
            var b=new System.Text.StringBuilder(max);
            foreach(char c in value.Trim()){
                if(b.Length>=max)break;
                if(char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='_' || c=='#' || c==',')b.Append(c);
            }
            return b.ToString().Trim();
        }
        static Vector3 BlueprintHalfBounds(Vector3 size,Quaternion rotation)
        {
            var x=rotation*Vector3.right;var y=rotation*Vector3.up;var z=rotation*Vector3.forward;var h=size*.5f;
            return new(Mathf.Abs(x.x)*h.x+Mathf.Abs(y.x)*h.y+Mathf.Abs(z.x)*h.z,
                Mathf.Abs(x.y)*h.x+Mathf.Abs(y.y)*h.y+Mathf.Abs(z.y)*h.z,
                Mathf.Abs(x.z)*h.x+Mathf.Abs(y.z)*h.y+Mathf.Abs(z.z)*h.z);
        }
        static Quaternion MirrorBlueprintRotation(Quaternion r)
        {
            // S*R*S is a proper rotation: mirror both the assembly's X axis and the local
            // model's X axis. Supported shapes are left/right symmetric stock.
            var f=r*Vector3.forward;var up=r*Vector3.up;
            f.x=-f.x;up.x=-up.x;
            return Quaternion.LookRotation(f,up);
        }
        static void BlueprintPose(BlueprintPart part,Vector3 pivot,int turns,bool mirror,out Vector3 p,out Quaternion r)
        {
            var yaw=Quaternion.Euler(0,90*(turns&3),0);var relative=part.position;
            if(mirror)relative.x=-relative.x;
            p=pivot+yaw*relative;
            r=yaw*(mirror?MirrorBlueprintRotation(part.rotation):part.rotation);
        }
        static bool BlueprintPartValid(BlueprintPart part)
        {
            if(part==null || !SupportedBlueprintStock(part.stock) || !FinitePoint(part.position) || !Unit(part.rotation) ||
                !FinitePoint(part.size) || part.size.x<.002f || part.size.y<.002f || part.size.z<.002f ||
                Mathf.Max(part.size.x,part.size.y,part.size.z)>BlueprintMaxSize ||
                part.position.sqrMagnitude>BlueprintMaxSize*BlueprintMaxSize*3f)return false;
            var shape=new PieceData{Stock=part.stock,Size=part.size,WasCut=part.wasCut,CutFootprint=part.footprint,MetalCut=part.metalCut};
            if(!ValidCutFootprint(shape) || !ValidMetalCut(shape))return false;
            if(part.metalCut==null && part.stock==StockKind.SheetSteel && !ValidSheetSteelSize(part.size) &&
                !ValidCutSheetSteel(shape))return false;
            if(part.stock==StockKind.Brick && (part.size-new Vector3(.2f,.065f,.1f)).sqrMagnitude>1e-6f)return false;
            return true;
        }
        static bool ValidBlueprint(WorkshopBlueprint bp)
        {
            if(bp==null || !Guid.TryParseExact(bp.id,"N",out _) || string.IsNullOrEmpty(bp.label) ||
                bp.label!=CleanBlueprintField(bp.label,24) || bp.folder!=CleanBlueprintField(bp.folder,18) || bp.tags!=CleanBlueprintField(bp.tags,28) ||
                bp.parts==null || bp.links==null || bp.parts.Count<1 || bp.parts.Count>BlueprintPartLimit ||
                bp.links.Count>BlueprintLinkLimit || bp.parts.Any(x=>!BlueprintPartValid(x)))return false;
            var box=new Bounds(bp.parts[0].position,BlueprintHalfBounds(bp.parts[0].size,bp.parts[0].rotation)*2f);
            foreach(var part in bp.parts)box.Encapsulate(new Bounds(part.position,BlueprintHalfBounds(part.size,part.rotation)*2f));
            if(Mathf.Max(box.size.x,box.size.y,box.size.z)>BlueprintMaxSize || Mathf.Abs(box.min.y)>.025f)return false;
            var keys=new HashSet<int>();var groups=new int[bp.parts.Count];
            for(int i=0;i<groups.Length;i++)groups[i]=i;
            int Root(int x){while(groups[x]!=x)x=groups[x];return x;}
            foreach(var e in bp.links){
                if(e.a<0 || e.a>=bp.parts.Count || e.b<0 || e.b>=bp.parts.Count || e.a>=e.b ||
                    !keys.Add(e.a*BlueprintPartLimit+e.b))return false;
                if(Vector3.Distance(bp.parts[e.a].position,bp.parts[e.b].position)>.13f+
                   .5f*(bp.parts[e.a].size.magnitude+bp.parts[e.b].size.magnitude))return false;
                groups[Root(e.b)]=Root(e.a);
            }
            for(int i=1;i<groups.Length;i++)if(Root(i)!=Root(0))return false;
            return true;
        }

        PrivateBlueprintLibrary ReadBlueprintFile(string path)
        {
            var file=new FileInfo(path);
            if(file.Length>800_000)throw new InvalidDataException();
            var data=JsonUtility.FromJson<PrivateBlueprintLibrary>(File.ReadAllText(path));
            if(data==null || data.schema<1 || data.schema>3 || data.entries==null || data.entries.Count>BlueprintLibraryLimit ||
                data.entries.Any(x=>!ValidBlueprint(x) || (data.schema<3 && x.parts.Any(p=>p.metalCut!=null)) ||
                    (data.schema==1 && x.parts.Any(p=>HasCutFootprint(p.footprint)))) || data.entries.Select(x=>x.id).Distinct().Count()!=data.entries.Count)
                throw new InvalidDataException();
            return data;
        }

        void ReadBlueprintLibrary()
        {
            if(blueprintLibrary!=null || blueprintDiskUnavailable)return;
            var path=BlueprintFile;
            if(!File.Exists(path) && !File.Exists(path+".bak")){blueprintLibrary=new();return;}
            if(File.Exists(path))try { blueprintLibrary=ReadBlueprintFile(path);return; }
                catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { }
            try {
                blueprintLibrary=ReadBlueprintFile(path+".bak");
                blueprintBackupLoaded=true;blueprintStatus="Recovered your blueprint backup.";
            }catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException){
                blueprintDiskUnavailable=true;
                blueprintStatus="Blueprint file could not be read. It has been kept unchanged.";
            }
        }

        bool PersistBlueprintLibrary()
        {
            if(!CanWriteBlueprintLibrary || blueprintLibrary==null)return false;
            var path=BlueprintFile;var temp=path+".tmp";
            try{
                blueprintLibrary.schema=blueprintLibrary.entries.Any(x=>x.parts.Any(p=>p.metalCut!=null))?3:
                    blueprintLibrary.entries.Any(x=>x.parts.Any(p=>HasCutFootprint(p.footprint)))?2:1;
                var json=JsonUtility.ToJson(blueprintLibrary);
                if(System.Text.Encoding.UTF8.GetByteCount(json)>800_000)throw new InvalidDataException();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp,json);
                if(File.Exists(path))File.Replace(temp,path,blueprintBackupLoaded?null:path+".bak");
                else File.Move(temp,path);
                blueprintBackupLoaded=false;
                return true;
            }catch(Exception e) when(e is IOException || e is ArgumentException || e is UnauthorizedAccessException){return false;}
        }

        bool TryCaptureBlueprint(SiteObject first,out WorkshopBlueprint result)
        {
            result=null;
            if(!CanWriteBlueprintLibrary || !first || !pieces.Contains(first))return false;
            var all=new List<SiteObject>{first};
            var partIds=new Dictionary<string,int>(StringComparer.Ordinal){{first.Id,0}};
            for(int i=0;i<all.Count;i++){
                var o=all[i];
                if(!o || o.IsTool || !o.Body || o.Body.isKinematic || o.BuriedByEarthwork || o==held || o==leftHeld ||
                    o==peerRackItem || IsAssemblyFollower(o) || !SupportedBlueprintStock(o.Stock) || !InSite(o.transform.position) ||
                    TouchesUncured(o) || !CanTakeFromSoil(o) ||
                    (o.Stock==StockKind.Brick && o.MortarUnits>0) ||
                    workshopHinges.Any(h=>h!=null && (h.Base==o.Id || h.Door==o.Id || h.Hardware==o.Id)))return false;
                foreach(var j in joints){
                    string id=j.A==o.Id?j.B:j.B==o.Id?j.A:null;
                    if(id==null || partIds.ContainsKey(id))continue;
                    var member=pieces.Find(p=>p && p.Id==id);
                    if(all.Count>=BlueprintPartLimit || !member)return false;
                    partIds.Add(id,all.Count);all.Add(member);
                }
            }
            var bp=new WorkshopBlueprint{id=Guid.NewGuid().ToString("N"),label="New blueprint",folder="",tags=""};
            var box=new Bounds(first.transform.position,BlueprintHalfBounds(first.Extents,first.transform.rotation)*2f);
            foreach(var o in all)box.Encapsulate(new Bounds(o.transform.position,BlueprintHalfBounds(o.Extents,o.transform.rotation)*2f));
            var pivot=new Vector3(box.center.x,box.min.y,box.center.z);
            foreach(var o in all)bp.parts.Add(new BlueprintPart{
                stock=o.Stock,position=o.transform.position-pivot,size=o.Extents,rotation=o.transform.rotation,wasCut=o.WasCut,footprint=o.CutFootprint,metalCut=o.MetalCut});
            var seen=new HashSet<int>();
            foreach(var j in joints)if(partIds.TryGetValue(j.A,out var a) && partIds.TryGetValue(j.B,out var b) && a!=b){
                int low=Mathf.Min(a,b),high=Mathf.Max(a,b);
                if(seen.Add(low*BlueprintPartLimit+high))bp.links.Add(new BlueprintLink{a=low,b=high});
            }
            if(!ValidBlueprint(bp))return false;
            result=bp;return true;
        }
    }
}
