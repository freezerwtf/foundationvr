using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public sealed class ConcreteData
    {
        public int CementScoops, AggregateScoops, WaterMeasures, ReadyCharges;
        public float MixRemaining, TipRemaining;
        public int GuideStep;
        public string GuideFootingId;
        public List<FootingData> Footings = new();
    }

    [Serializable] public sealed class FootingData
    {
        public string PieceId;
        public float Age;
    }

    public sealed partial class FoundationWorld
    {
        const float MixSeconds=5f, TipSeconds=1.6f, SetSeconds=8f, CureSeconds=32f;
        const float PourReach=.30f, PadWidth=.5f, PadThickness=.10f;
        int cementScoops, aggregateScoops, waterMeasures, readyCharges;
        float mixRemaining, tipRemaining, washoutUntil;
        string MixerFeedback { get; set; }="";
        int MixerCement=>cementScoops;
        int MixerAggregate=>aggregateScoops;
        int MixerWater=>waterMeasures;
        bool MixerRunning=>mixRemaining>0;
        bool MixerTipped=>tipRemaining>0;
        float MixerFill=>readyCharges>0 ? readyCharges*.44f :
            Mathf.Clamp01((cementScoops*10+aggregateScoops*20+waterMeasures*2.5f)/110f)*.88f;
        string MixerReadout=>MixerRunning?"Mixing":readyCharges>0?readyCharges+" pour"+(readyCharges==1?"":"s")+" ready":
            cementScoops*10+" kg cement, "+aggregateScoops*20+" kg ballast, "+(waterMeasures*2.5f).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" L water";

        sealed class PouredFooting
        {
            public SiteObject Piece;
            public Renderer Face;
            public float Age;
        }
        readonly Dictionary<string,PouredFooting> pouredFootings=new();
        readonly List<PouredFooting> curingFootings=new();
        readonly List<string> staleFootings=new();
        readonly HashSet<string> restoredFootingIds=new();
        readonly Material[] footingFinishes=new Material[3];
        Mesh pouredFootingMesh;

        bool MixerAction(string action,Vector3 point)
        {
            if(CrewGuest || !FinitePoint(point))return false;
            if(action!="washout")washoutUntil=0;
            switch(action){
                case "cement":case "aggregate":case "water":
                    if(MixerRunning || MixerTipped || readyCharges>0)
                        return MixerResult(false,"Finish pouring this batch before loading the drum.");
                    if(action=="cement" && cementScoops<2)cementScoops++;
                    else if(action=="aggregate" && aggregateScoops<4)aggregateScoops++;
                    else if(action=="water" && waterMeasures<4)waterMeasures++;
                    else return MixerResult(false,"That measure is full. "+RecipeCorrection());
                    return MixerResult(true,MixerReadout+". "+RecipeCorrection());
                case "mix":
                    if(MixerRunning)return MixerResult(false,"The drum is mixing. Give it a moment.");
                    if(MixerTipped || readyCharges>0)return MixerResult(false,"Concrete ready. Position the outlet above a dug hole and tip.");
                    if(!CorrectRatio(cementScoops,aggregateScoops,waterMeasures))return MixerResult(false,RecipeCorrection());
                    mixRemaining=MixSeconds;
                    return MixerResult(true,"Drum running. Mix for 5 seconds, then wheel the outlet over a dug hole.");
                case "pour":
                    if(MixerRunning)return MixerResult(false,"Still mixing. Leave the drum running.");
                    if(MixerTipped)return MixerResult(false,"Let the drum return upright.");
                    if(readyCharges==0)return MixerResult(false,"Load 10 kg cement, 40 kg ballast and 5 L water. Run the drum first.");
                    if(pieces.Count>=400)return MixerResult(false,"Workshop piece limit reached. Your batch is still in the drum.");
                    if(!FindPourSite(out var centre,out float height,out string problem))return MixerResult(false,problem);
                    var pad=Spawn(StockKind.Concrete,new Vector3(PadWidth,height,PadWidth),centre,Quaternion.identity);
                    AttachFooting(pad,0);
                    if(concreteGuideStep==2){concreteGuideStep=3;guideFooting=pad.Id;}
                    readyCharges--;tipRemaining=TipSeconds;
                    return MixerResult(true,"Wet footing poured. Let it set and cure for 32 seconds of play before building.");
                case "washout":
                    if(MixerTipped)return MixerResult(false,"Let the drum return upright.");
                    if(cementScoops+aggregateScoops+waterMeasures+readyCharges==0)return MixerResult(false,"The drum is already empty.");
                    if(washoutUntil<=Time.unscaledTime){
                        washoutUntil=Time.unscaledTime+4;
                        return MixerResult(false,"Discard this batch? Use washout again within four seconds.");
                    }
                    ClearBatch();
                    return MixerResult(true,"Drum rinsed. Start a fresh batch.");
                default:return false;
            }
        }

        static bool CorrectRatio(int cement,int aggregate,int water)=>cement>0 && aggregate==2*cement && water==2*cement;
        string RecipeCorrection()
        {
            if(CorrectRatio(cementScoops,aggregateScoops,waterMeasures))return "Recipe ready. Start the motor.";
            int charges=Mathf.Max(1,Mathf.Max(cementScoops,(Mathf.Max(aggregateScoops,waterMeasures)+1)/2));
            if(cementScoops<charges)return "Add "+(charges-cementScoops)+" cement bag"+(charges-cementScoops==1?".":"s.");
            if(aggregateScoops<charges*2)return "Add "+(charges*2-aggregateScoops)+" ballast measure"+(charges*2-aggregateScoops==1?".":"s.");
            return "Add "+(charges*2-waterMeasures)+" water measure"+(charges*2-waterMeasures==1?".":"s.");
        }
        bool MixerResult(bool changed,string message)
        {
            MixerFeedback=message;Tell(message);
            if(changed)crewRevision++;
            return changed;
        }
        void ClearBatch()
        {
            cementScoops=aggregateScoops=waterMeasures=readyCharges=0;
            mixRemaining=tipRemaining=washoutUntil=0;
        }
        float SoilElevation(Vector3 point)
        {
            var p=point-groundOrigin;
            return groundOrigin.y+soil.GetInterpolatedHeight(p.x/soil.size.x,p.z/soil.size.z);
        }
        bool FindPourSite(out Vector3 centre,out float height,out string problem)
        {
            centre=default;height=0;
            problem="Keep the batch. Dig a hole, then roll the mixer until the outlet is directly above it.";
            Vector3 outlet=MixerSpout;
            float best=PourReach*PourReach;
            bool found=false;
            // All positions originate on the authoritative terrain. A client never chooses its pour position.
            for(int i=digs.Count-1;i>=0;i--){
                var dig=digs[i];float dx=dig.x-outlet.x,dz=dig.z-outlet.z;
                float distance=dx*dx+dz*dz;
                if(distance>=best)continue;
                best=distance;centre=dig;found=true;
            }
            if(!found)return false;
            float bottom=SoilElevation(centre);
            if(outlet.y-bottom<.12f || outlet.y-bottom>2f)return false;
            if(FootingOccupies(centre,PadWidth*.5f)){
                problem="This hole is already filled. Roll the mixer to another excavation.";return false;
            }
            if(groundOrigin.y+soil.size.y*.5f-bottom<.035f){
                problem="Dig a little deeper under the outlet before tipping.";return false;
            }
            float grade=groundOrigin.y+soil.size.y*.5f;
            // A tapered excavation uses most material at the shoulder. One load can
            // finish a normal shovel cut slightly proud of the surrounding soil.
            height=Mathf.Clamp(grade+.022f-bottom,PadThickness,.22f);
            centre.y=bottom+height*.5f;
            var cavity=new Bounds(centre,new Vector3(PadWidth-.02f,height,PadWidth-.02f));
            foreach(var item in pieces){
                if(item.Stock==StockKind.Concrete)continue;
                var body=item.GetComponentInChildren<Collider>();
                if(body && body.bounds.Intersects(cavity)){
                    problem="Clear loose stock from this excavation before pouring.";return false;
                }
            }
            return true;
        }
        bool FootingOccupies(Vector3 point,float margin)
        {
            foreach(var p in pieces){
                if(p.Stock!=StockKind.Concrete)continue;
                var d=p.transform.InverseTransformPoint(point);
                if(Mathf.Abs(d.x)<p.Extents.x*.5f+margin && Mathf.Abs(d.z)<p.Extents.z*.5f+margin)return true;
            }
            return false;
        }
        bool OverUncuredFooting(Vector3 point)
        {
            foreach(var f in curingFootings){
                var d=point-f.Piece.transform.position;
                if(d.y>=-.20f && d.y<.55f && Mathf.Abs(d.x)<=PadWidth*.5f+.05f && Mathf.Abs(d.z)<=PadWidth*.5f+.05f)return true;
            }
            return false;
        }
        bool AnchorFooting(SiteObject pad,Vector3 contact)
        {
            if(!pad || pad.IsTool || pad.Stock!=StockKind.Concrete)return false;
            if(!BearingFooting(pad.Id)){Tell("Let the footing cure before drilling the base anchor.");return false;}
            if(joints.Count>=2000){Tell("This site has reached its joint limit.");return false;}
            var footing=pad.GetComponentInChildren<Collider>();
            var half=pad.Extents*.5f;
            SiteObject baseStock=null;
            float closest=.40f*.40f;
            foreach(var piece in pieces){
                if((piece.Stock!=StockKind.Timber && piece.Stock!=StockKind.Steel) || piece==held || piece==leftHeld)continue;
                var stock=piece.GetComponentInChildren<Collider>();
                if(!stock || !stock.enabled || !piece.Body.detectCollisions)continue;
                var shoulder=footing.ClosestPoint(stock.bounds.center);
                var bearing=stock.ClosestPoint(shoulder);
                var local=pad.transform.InverseTransformPoint(bearing);
                if(Mathf.Abs(local.x)>half.x+.008f || Mathf.Abs(local.z)>half.z+.008f ||
                    local.y<half.y-.014f || local.y>half.y+.025f)continue;
                float distance=(bearing-contact).sqrMagnitude;
                if(distance>=closest)continue;
                closest=distance;baseStock=piece;
            }
            if(!baseStock){Tell("Rest timber or steel directly on the pad. Drill the concrete beside its base.");return false;}
            foreach(var joint in joints){
                if(joint.A==baseStock.Id && joint.B==pad.Id || joint.B==baseStock.Id && joint.A==pad.Id){
                    Tell("This base is already anchored.");return false;
                }
            }
            Link(baseStock,pad);
            if(concreteGuideStep>=3 && guideFooting==pad.Id){EndConcreteGuide();Tell("Footing practice complete. Base anchored.");}
            else Tell("Base anchored to the cured footing.");
            return true;
        }
        bool TouchesUncured(SiteObject piece)
        {
            if(curingFootings.Count==0)return false;
            var bounds=piece.GetComponentInChildren<Collider>().bounds;
            foreach(var f in curingFootings){
                var top=f.Piece.transform.position+f.Piece.transform.up*(f.Piece.Extents.y*.5f);
                var delta=bounds.ClosestPoint(top)-top;
                if(Mathf.Abs(delta.y)<.22f && Mathf.Abs(delta.x)<PadWidth*.5f && Mathf.Abs(delta.z)<PadWidth*.5f)return true;
            }
            return false;
        }
        bool InspectionHandFree=>CrewGuest ? !crewEditor || CrewTools[crewTool]=="Inspect" : !held || held.IsTool && held.Tool==ToolKind.Trowel;
        bool CanInspectPour(RaycastHit? hit)
        {
            if(!InspectionHandFree || !hit.HasValue)return false;
            var piece=hit.Value.collider.GetComponentInParent<SiteObject>();
            return piece && !piece.IsTool && piece.Stock==StockKind.Concrete;
        }
        bool InspectPouredFooting(SiteObject target)
        {
            if(!target || target.IsTool || target.Stock!=StockKind.Concrete)return false;
            if(!pouredFootings.TryGetValue(target.Id,out var footing) || footing.Age>=CureSeconds){
                if(concreteGuideStep>=3 && footing!=null){guideFooting=target.Id;concreteGuideStep=4;}
                Tell("Cured footing. Ready to build. Drill the pad beside timber or steel to anchor its base.");
            }
            else{
                string stage=footing.Age<SetSeconds?"Wet concrete. ":"Setting concrete. ";
                Tell(stage+"Ready to build in "+Mathf.CeilToInt(CureSeconds-footing.Age)+" s of workshop time.");
            }
            Feedback(.12f);return true;
        }
        bool BearingFooting(string id)=>!pouredFootings.TryGetValue(id,out var f)||f.Age>=CureSeconds;
        static int CureStage(float age)=>age>=CureSeconds?2:age>=SetSeconds?1:0;

        void TickConcrete(float dt)
        {
            if(!(dt>0))return;
            bool changed=false;
            if(tipRemaining>0){
                tipRemaining=Mathf.Max(0,tipRemaining-dt);changed=tipRemaining==0;
            }
            if(mixRemaining>0){
                mixRemaining=Mathf.Max(0,mixRemaining-dt);
                if(mixRemaining==0){
                    readyCharges=cementScoops;cementScoops=aggregateScoops=waterMeasures=0;
                    changed=true;
                    if(!CrewGuest && eyes && (eyes.position-MixerPosition).sqrMagnitude<16)
                        Tell("Concrete mixed. Wheel the outlet over an excavation and tip.");
                }
            }
            for(int i=curingFootings.Count-1;i>=0;i--){
                var f=curingFootings[i];int stage=CureStage(f.Age);
                f.Age=Mathf.Min(CureSeconds,f.Age+dt);
                if(CureStage(f.Age)==stage)continue;
                ApplyFinish(f);changed=true;
                if(f.Age>=CureSeconds)curingFootings.RemoveAt(i);
            }
            if(changed && !CrewGuest)crewRevision++;
        }

        void ResetConcrete()
        {
            ClearBatch();EndConcreteGuide();MixerFeedback="";curingFootings.Clear();pouredFootings.Clear();
        }
        ConcreteData CaptureConcrete()
        {
            var data=new ConcreteData{
                CementScoops=cementScoops,AggregateScoops=aggregateScoops,WaterMeasures=waterMeasures,
                ReadyCharges=readyCharges,MixRemaining=mixRemaining,TipRemaining=tipRemaining,GuideStep=concreteGuideStep,GuideFootingId=guideFooting};
            foreach(var entry in pouredFootings)
                data.Footings.Add(new FootingData{PieceId=entry.Key,Age=entry.Value.Age});
            return data;
        }
        static void ValidateConcrete(WorldData world)
        {
            var data=world.Concrete;if(data==null)return;
            static bool InRange(float n,float max)=>n>=0 && n<=max;
            bool dry=data.CementScoops+data.AggregateScoops+data.WaterMeasures>0;
            if(data.CementScoops<0 || data.CementScoops>2 || data.AggregateScoops<0 || data.AggregateScoops>4 ||
                data.WaterMeasures<0 || data.WaterMeasures>4 || data.ReadyCharges<0 || data.ReadyCharges>2 ||
                !InRange(data.MixRemaining,MixSeconds) || !InRange(data.TipRemaining,TipSeconds) ||
                (dry && (data.ReadyCharges>0||data.TipRemaining>0)) || (data.MixRemaining>0 &&
                !CorrectRatio(data.CementScoops,data.AggregateScoops,data.WaterMeasures)) ||
                (data.Footings!=null && data.Footings.Count>400))throw new InvalidDataException("Invalid mixer batch.");
            if(data.GuideStep<0 || data.GuideStep>4 || (data.GuideStep<=2 && !string.IsNullOrEmpty(data.GuideFootingId)) ||
                (data.GuideStep>=3 && (string.IsNullOrEmpty(data.GuideFootingId) || data.Footings==null ||
                !data.Footings.Exists(f=>f!=null && f.PieceId==data.GuideFootingId))))throw new InvalidDataException("Invalid footing practice.");
            if(data.Footings==null || data.Footings.Count==0)return;
            var ids=new HashSet<string>();
            foreach(var piece in world.Pieces)if(piece.Stock==StockKind.Concrete)ids.Add(piece.Id);
            foreach(var footing in data.Footings)
                if(footing==null || string.IsNullOrEmpty(footing.PieceId) || !ids.Remove(footing.PieceId) || !InRange(footing.Age,CureSeconds))
                    throw new InvalidDataException("Invalid poured footing.");
        }
        void RestoreConcrete(ConcreteData data)
        {
            ClearBatch();EndConcreteGuide();
            if(data!=null){
                if(!CrewGuest){concreteGuideStep=data.GuideStep;guideFooting=data.GuideFootingId;}
                cementScoops=data.CementScoops;aggregateScoops=data.AggregateScoops;waterMeasures=data.WaterMeasures;
                readyCharges=data.ReadyCharges;mixRemaining=data.MixRemaining;tipRemaining=data.TipRemaining;
            }
            restoredFootingIds.Clear();curingFootings.Clear();
            if(data?.Footings!=null){
                Dictionary<string,SiteObject> missing=null;
                foreach(var saved in data.Footings){
                    restoredFootingIds.Add(saved.PieceId);
                    if(pouredFootings.TryGetValue(saved.PieceId,out var f) && f.Piece && f.Piece.gameObject.activeSelf){
                        int stage=CureStage(f.Age);
                        f.Age=saved.Age;
                        if(CureStage(f.Age)!=stage)ApplyFinish(f);
                        if(f.Age<CureSeconds)curingFootings.Add(f);
                    }else{
                        if(missing==null){
                            missing=new Dictionary<string,SiteObject>(pieces.Count);
                            foreach(var p in pieces)missing[p.Id]=p;
                        }
                        if(missing.TryGetValue(saved.PieceId,out var piece))AttachFooting(piece,saved.Age);
                    }
                }
            }
            staleFootings.Clear();
            foreach(var id in pouredFootings.Keys)if(!restoredFootingIds.Contains(id))staleFootings.Add(id);
            foreach(var id in staleFootings)pouredFootings.Remove(id);
        }

        void AttachFooting(SiteObject piece,float age)
        {
            var face=piece.GetComponentInChildren<MeshRenderer>();
            if(!pouredFootingMesh)pouredFootingMesh=BuildFootingMesh();
            face.GetComponent<MeshFilter>().sharedMesh=pouredFootingMesh;
            var f=new PouredFooting{Piece=piece,Face=face,Age=age};
            pouredFootings[piece.Id]=f;
            if(age<CureSeconds)curingFootings.Add(f);
            ApplyFinish(f);
        }
        void ApplyFinish(PouredFooting footing)
        {
            int stage=CureStage(footing.Age);
            if(!footingFinishes[stage]){
                var mat=new Material(concrete);
                mat.name=stage==0?"Fresh wet concrete":stage==1?"Setting concrete":"Cured concrete";
                mat.color=stage==0?new Color(1.14f,1.17f,1.18f):stage==1?new Color(1.62f,1.64f,1.64f):new Color(2.03f,2.01f,1.96f);
                mat.mainTextureScale=Vector2.one*.65f;
                mat.SetTexture("_OcclusionMap",null);mat.SetFloat("_OcclusionStrength",0);
                mat.DisableKeyword("_METALLICGLOSSMAP");mat.SetFloat("_Metallic",0);
                mat.SetFloat("_BumpScale",stage==0?.13f:.36f);
                mat.SetFloat("_Glossiness",stage==0?.80f:stage==1?.34f:.14f);
                footingFinishes[stage]=mat;
            }
            footing.Face.sharedMaterial=footingFinishes[stage];
            footing.Piece.InspectionLabel=stage==0?"Wet concrete | Leave undisturbed":stage==1?"Setting concrete | Hold construction":"Cured footing | Ready to build";
        }
        static Mesh BuildFootingMesh()
        {
            // A shallow cast with clipped corners and a slightly crowned surface catches grazing light.
            Vector2[] edge={new(-.45f,-.50f),new(-.50f,-.43f),new(-.50f,.44f),new(-.43f,.50f),
                new(.43f,.50f),new(.50f,.43f),new(.50f,-.44f),new(.44f,-.50f)};
            var verts=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
            void Face(Vector3 a,Vector3 b,Vector3 c){
                int n=verts.Count;verts.Add(a);verts.Add(b);verts.Add(c);
                uv.Add(new Vector2(a.x+.5f,a.z+.5f));uv.Add(new Vector2(b.x+.5f,b.z+.5f));uv.Add(new Vector2(c.x+.5f,c.z+.5f));
                triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
            }
            for(int i=0;i<edge.Length;i++){
                var a=edge[i];var b=edge[(i+1)%edge.Length];
                var lowA=new Vector3(a.x*.52f,-.5f,a.y*.52f);var lowB=new Vector3(b.x*.52f,-.5f,b.y*.52f);
                var topA=new Vector3(a.x*.97f,.50f,a.y*.97f);var topB=new Vector3(b.x*.97f,.50f,b.y*.97f);
                Face(Vector3.up*.50f,topA,topB);Face(topB,topA,lowA);Face(topB,lowA,lowB);
            }
            var mesh=new Mesh{name="Cast footing"};mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }
    }
}