using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public sealed class ConcreteData
    {
        public int CementScoops, AggregateScoops, WaterMeasures, ReadyCharges, BucketCharges;
        public int BucketScoopsRemoved;
        public bool TrowelLoaded;
        public float MixRemaining, TipRemaining;
        public int GuideStep;
        public string GuideFootingId;
        public List<FootingData> Footings = new();
    }

    [Serializable] public sealed class FootingData
    {
        public string PieceId;
        public float Age, TrowelFinish;
    }

    public sealed partial class FoundationWorld
    {
        const float MixSeconds=5f, TipSeconds=1.6f, SetSeconds=8f, CureSeconds=32f;
        const float PourReach=.30f, PadWidth=.5f, PadThickness=.10f;
        int cementScoops, aggregateScoops, waterMeasures, readyCharges, bucketCharges;
        const int ScoopsPerBucket=16;
        const float TrowelPatchWidth=.22f, TrowelPatchThickness=PadWidth*PadWidth*PadThickness/(ScoopsPerBucket*TrowelPatchWidth*TrowelPatchWidth);
        int bucketScoopsRemoved;
        bool trowelLoaded;
        GameObject trowelLoadVisual;
        Vector3 trowelScoopStart;
        bool trowelScooping;
        float BucketFillFraction=>bucketCharges==0?0:1f-bucketScoopsRemoved/(float)ScoopsPerBucket;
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
            public float Age, TrowelFinish;
        }
        readonly Dictionary<string,PouredFooting> pouredFootings=new();
        readonly List<PouredFooting> curingFootings=new();
        readonly List<string> staleFootings=new();
        readonly HashSet<string> restoredFootingIds=new();
        readonly Material[] footingFinishes=new Material[3];
        Mesh pouredFootingMesh;

        SiteObject cementPourBag;
        float cementPourTime,physicalCementOriginUntil;
        Vector3 physicalCementOrigin;
        void UpdatePhysicalCement(SiteObject right,SiteObject left,float dt)
        {
            if(CrewGuest || !mixerYoke || !mixerFrame){cementPourBag=null;cementPourTime=0;return;}
            var bag=right && right.Stock==StockKind.CementBag && !right.IsTool?right:
                left && left.Stock==StockKind.CementBag && !left.IsTool?left:null;
            if(!bag || bag.SupplyUnits<=0){cementPourBag=null;cementPourTime=0;return;}
            var mouth=mixerYoke.position+Vector3.up*.25f+mixerFrame.forward*.13f;
            var lip=bag.transform.TransformPoint(new Vector3(0,bag.Extents.y*.5f,0));
            if(Vector3.Dot(bag.transform.up,Vector3.down)<.60f || (lip-mouth).sqrMagnitude>.36f*.36f){cementPourBag=null;cementPourTime=0;return;}
            if(cementPourBag!=bag){cementPourBag=bag;cementPourTime=0;}
            cementPourTime+=Mathf.Clamp(dt,0,.10f);
            if(cementPourTime<.65f)return;
            cementPourTime=0;
            if(MixerAction("cement",lip)){
                bag.SupplyUnits--;crewRevision++;
                physicalCementOrigin=lip;physicalCementOriginUntil=Time.unscaledTime+1f;
                Feedback(.20f);
            }
        }
        SiteObject waterPourCan;
        float waterPourTime,physicalWaterOriginUntil;
        Vector3 physicalWaterOrigin;
        static Vector3 WaterCanSpout(SiteObject can)
        {
            if(!can)return default;
            var bounds=can.GetComponent<BoxCollider>();if(!bounds)return can.transform.position;
            // The source FBX spout extends along local +Z; its outlet is above the centre.
            return can.transform.TransformPoint(bounds.center+new Vector3(0,bounds.size.y*.37f,bounds.size.z*.49f));
        }
        void UpdatePhysicalWater(SiteObject right,SiteObject left,float dt)
        {
            if(CrewGuest || !mixerYoke || !mixerFrame){waterPourCan=null;waterPourTime=0;return;}
            var can=right && !right.IsTool && right.Stock==StockKind.WaterCan?right:
                left && !left.IsTool && left.Stock==StockKind.WaterCan?left:null;
            if(!can || can.SupplyUnits<=0){waterPourCan=null;waterPourTime=0;return;}
            var mouth=mixerYoke.position+Vector3.up*.25f+mixerFrame.forward*.13f;
            var spout=WaterCanSpout(can);
            if(Vector3.Dot(can.transform.forward,Vector3.down)<.30f || (spout-mouth).sqrMagnitude>.36f*.36f){waterPourCan=null;waterPourTime=0;return;}
            if(waterPourCan!=can){waterPourCan=can;waterPourTime=0;}
            waterPourTime+=Mathf.Clamp(dt,0,.10f);
            if(waterPourTime<.65f)return;
            waterPourTime=0;
            if(MixerAction("water",spout)){
                can.SupplyUnits--;crewRevision++;physicalWaterOrigin=spout;physicalWaterOriginUntil=Time.unscaledTime+1f;
                FeedEffect("water",.65f);Feedback(.20f);
            }
        }
        const int AggregateBucketCapacity=2;
        static readonly Vector3 AggregateBucketSize=new(.30f,.25f,.30f);
        static readonly Vector3 GravelPatchSize=new(.72f,.042f,.61f);
        SiteObject tippingAggregate;
        float aggregatePourTime,physicalAggregateOriginUntil;
        Vector3 physicalAggregateOrigin,gravelPourDestination,tippingAggregateOrigin;
        Mesh aggregateDepositMesh;
        static bool ValidAggregateUnits(int units)=>units>=0 && units<=AggregateBucketCapacity;
        static int RemainingAggregate(int units,bool accepted)=>accepted && units>0?units-1:units;
        Transform AddAggregateMesh(Transform parent,Vector3 offset,Vector3 size)
        {
            if(!aggregateDepositMesh){
                var vertices=new List<Vector3>(288);var indices=new List<int>(1152);
                Vector3[] chip={Vector3.up,Vector3.right,Vector3.forward,Vector3.left,Vector3.back,Vector3.down};
                int[] triangles={0,2,1,0,3,2,0,4,3,0,1,4,5,1,2,5,2,3,5,3,4,5,4,1};
                for(int j=0;j<48;j++){
                    float angle=j*2.399963f,radial=Mathf.Sqrt((j+.5f)/48f);
                    Vector3 p=new(Mathf.Cos(angle)*radial*.45f,-.05f+radial*.10f,Mathf.Sin(angle)*radial*.44f);
                    var r=Quaternion.Euler(0,35f*j,0);
                    int offsetIndex=vertices.Count;
                    foreach(var v in chip)vertices.Add(p+r*Vector3.Scale(v,new(.073f,.25f+(j%3)*.05f,.068f)));
                    foreach(int i in triangles)indices.Add(offsetIndex+i);
                }
                aggregateDepositMesh=new Mesh{name="Batched gravel stones"};
                aggregateDepositMesh.SetVertices(vertices);aggregateDepositMesh.SetTriangles(indices,0);
                aggregateDepositMesh.RecalculateNormals();aggregateDepositMesh.RecalculateBounds();aggregateDepositMesh.UploadMeshData(true);
            }
            var cover=new GameObject("Gravel stones");
            cover.transform.SetParent(parent,false);cover.transform.localPosition=offset;cover.transform.localScale=size;
            cover.AddComponent<MeshFilter>().sharedMesh=aggregateDepositMesh;
            cover.AddComponent<MeshRenderer>().sharedMaterial=mixerStone?mixerStone:concrete;
            return cover.transform;
        }
        void RefreshAggregateFill(SiteObject stock)
        {
            if(!stock || !stock.AggregateFill)return;
            stock.AggregateFill.gameObject.SetActive(stock.SupplyUnits>0);
            var collider=stock.GetComponent<BoxCollider>();
            if(collider)stock.AggregateFill.localPosition=collider.center+Vector3.up*collider.size.y*(stock.SupplyUnits==2?.23f:-.09f);
            if(stock.Body)stock.Body.mass=2f+3f*stock.SupplyUnits;
            stock.InspectionLabel=stock.SupplyUnits>0?"Gravel bucket | "+stock.SupplyUnits+" measures":"Empty gravel bucket";
        }
        void UpdatePhysicalAggregate(SiteObject right,SiteObject left,float dt)
        {
            if(CrewGuest || !mixerYoke || !mixerFrame){tippingAggregate=null;aggregatePourTime=0;return;}
            var bucket=right && !right.IsTool && right.Stock==StockKind.AggregateBucket?right:
                left && !left.IsTool && left.Stock==StockKind.AggregateBucket?left:null;
            if(!bucket || bucket.SupplyUnits<=0 || bucket.transform.up.y>.26f){tippingAggregate=null;aggregatePourTime=0;return;}
            var rim=BucketAperture(bucket);
            var mouth=mixerYoke.position+Vector3.up*.25f+mixerFrame.forward*.13f;
            bool overMixer=(rim-mouth).sqrMagnitude<.36f*.36f;
            if(tippingAggregate!=bucket || (rim-tippingAggregateOrigin).sqrMagnitude>.12f*.12f){
                tippingAggregate=bucket;tippingAggregateOrigin=rim;aggregatePourTime=0;
            }
            aggregatePourTime+=Mathf.Clamp(dt,0,.10f);
            if(aggregatePourTime<.62f)return;
            aggregatePourTime=0;
            bool accepted=overMixer?MixerAction("aggregate",rim):TrySpreadGravel(rim);
            if(!accepted)return;
            bucket.SupplyUnits=RemainingAggregate(bucket.SupplyUnits,true);
            RefreshAggregateFill(bucket);crewRevision++;Feedback(.20f);
            if(overMixer){physicalAggregateOrigin=rim;physicalAggregateOriginUntil=Time.unscaledTime+1f;}
            else{physicalAggregateOrigin=rim;FeedEffect("gravel",.46f);}
        }
        bool TrySpreadGravel(Vector3 rim)
        {
            if(pieces.Count>=400 || !FinitePoint(rim) || !InSite(rim) || !OutdoorDigCentre(rim))return false;
            var terrain=AimCrewSurface(rim,Vector3.down*.52f);
            if(!terrain.HasValue || terrain.Value.collider is not TerrainCollider || terrain.Value.normal.y<.90f)return false;
            var surface=terrain.Value.point;
            foreach(var dx in new[]{-GravelPatchSize.x*.5f,GravelPatchSize.x*.5f})
            foreach(var dz in new[]{-GravelPatchSize.z*.5f,GravelPatchSize.z*.5f}){
                var corner=surface+new Vector3(dx,0,dz);
                if(!OutdoorDigCentre(corner) || Mathf.Abs(SoilElevation(corner)-surface.y)>.032f)return false;
            }
            var placement=surface+Vector3.up*(GravelPatchSize.y*.5f-.010f);
            var hits=Physics.OverlapBoxNonAlloc(placement,GravelPatchSize*.5f,materialDeliveryHits,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(hits==materialDeliveryHits.Length)return false;
            for(int i=0;i<hits;i++)if(materialDeliveryHits[i] is not TerrainCollider)return false;
            Spawn(StockKind.GravelPatch,GravelPatchSize,placement,Quaternion.identity);
            gravelPourDestination=surface;
            return true;
        }
        static Vector3 BucketAperture(SiteObject bucket)
        {
            if(!bucket)return default;
            var bounds=bucket.GetComponent<BoxCollider>();
            return bounds?bucket.transform.TransformPoint(bounds.center+Vector3.up*(bounds.size.y*.5f)):bucket.transform.position+bucket.transform.up*.125f;
        }
        float bucketFillTime,bucketPourTime;
        void UpdatePhysicalBucket(SiteObject right,SiteObject left,float dt)
        {
            if(CrewGuest){bucketFillTime=bucketPourTime=0;return;}
            var bucket=right && right.IsTool && right.Tool==ToolKind.ConcreteBucket?right:
                left && left.IsTool && left.Tool==ToolKind.ConcreteBucket?left:null;
            if(!bucket){bucketFillTime=bucketPourTime=0;return;}
            float step=Mathf.Clamp(dt,0,.10f);
            Vector3 rim=BucketAperture(bucket);
            bool belowSpout=BucketUnderMixerSpout(bucket);
            if(bucketCharges==0 && readyCharges>0 && !MixerRunning && mixerTiltGrip && tiltAngle>40f && bucket.transform.up.y>.60f && belowSpout){
                bucketFillTime+=step;
                if(bucketFillTime>=.50f){
                    readyCharges--;bucketCharges=1;bucketScoopsRemoved=0;bucketFillTime=0;crewRevision++;
                    FeedEffect("pour",.8f);Tell("Bucket filled with wet concrete.");Feedback(.20f);
                }
            }else bucketFillTime=0;
            if(bucketCharges==0 || bucket.transform.up.y>.25f){bucketPourTime=0;return;}
            bucketPourTime+=step;
            if(bucketPourTime<.60f)return;
            bucketPourTime=0;
            if(pieces.Count>=400){Tell("Workshop piece limit reached. Concrete remains in the bucket.");return;}
            float width=PadWidth*Mathf.Sqrt(BucketFillFraction);
            if(!FindPourSite(rim,out var centre,out float height,out string problem,width)){Tell(problem);return;}
            var pad=Spawn(StockKind.Concrete,new Vector3(width,height,width),centre,Quaternion.identity);
            AttachFooting(pad,0);
            if(concreteGuideStep==2){concreteGuideStep=3;guideFooting=pad.Id;}
            bucketCharges=0;bucketScoopsRemoved=0;bucketPourOrigin=rim;FeedEffect("bucket",.65f);crewRevision++;Tell("Wet footing poured. Let it set and cure before building.");Feedback(.38f);
        }
        SiteObject trowelTarget;
        Vector3 trowelLastLocal;
        MaterialPropertyBlock trowelSurfaceProperties;
        void UpdatePhysicalTrowel(SiteObject right,SiteObject left)
        {
            if(CrewGuest){trowelTarget=null;trowelScooping=false;return;}
            var tool=right && right.IsTool && right.Tool==ToolKind.Trowel?right:
                left && left.IsTool && left.Tool==ToolKind.Trowel?left:null;
            var blade=tool?tool.GetComponent<BoxCollider>():null;
            if(!blade){trowelTarget=null;trowelScooping=false;return;}
            var tip=tool.transform.TransformPoint(blade.center+Vector3.forward*(blade.size.z*.35f));
            if(hardwareXR && TransferPlaster(tool,tip)){trowelTarget=null;return;}
            if(TransferTrowelLoad(tool,tip)){trowelTarget=null;return;}
            PouredFooting target=null;Vector3 local=default;
            foreach(var footing in curingFootings){
                if(!footing.Piece || footing.Age>=SetSeconds || footing.TrowelFinish>=1f)continue;
                var p=footing.Piece.transform.InverseTransformPoint(tip);var half=footing.Piece.Extents*.5f;
                if(Mathf.Abs(p.x)>half.x || Mathf.Abs(p.z)>half.z || Mathf.Abs(p.y-half.y)>.045f)continue;
                target=footing;local=p;break;
            }
            if(target==null){trowelTarget=null;return;}
            if(trowelTarget!=target.Piece){trowelTarget=target.Piece;trowelLastLocal=local;return;}
            var movement=local-trowelLastLocal;trowelLastLocal=local;movement.y=0;
            float distance=movement.magnitude;
            if(distance<.008f)return;
            if(distance>.16f){trowelTarget=null;return;}
            target.TrowelFinish=Mathf.Clamp01(target.TrowelFinish+distance/1.2f);
            ApplyTrowelFinish(target);crewRevision++;
        }
        bool TransferTrowelLoad(SiteObject tool,Vector3 tip)
        {
            if(trowelLoaded){
                trowelScooping=false;
                // Tip the blade down at the prepared ground rather than depositing with a button.
                if(tool.transform.forward.y<-.35f && TryLayTrowelPatch(tip)){
                    trowelLoaded=false;RefreshTrowelLoadVisual(tool);crewRevision++;Feedback(.18f);
                }
                return true;
            }
            if(bucketCharges==0){trowelScooping=false;return false;}
            var bucket=tools.Find(t=>t && t.gameObject.activeInHierarchy && t.Tool==ToolKind.ConcreteBucket);
            var box=bucket?bucket.GetComponent<BoxCollider>():null;
            if(!box || bucket.transform.up.y<.69f || tool.transform.up.y<.45f){trowelScooping=false;return false;}
            var offset=bucket.transform.InverseTransformPoint(tip)-box.center;
            var half=box.size*.5f;
            float wetY=Mathf.Lerp(-half.y*.58f,half.y*.43f,BucketFillFraction);
            if(Mathf.Abs(offset.x)>half.x*.63f || Mathf.Abs(offset.z)>half.z*.63f ||
                offset.y>wetY+.018f || offset.y<wetY-.065f){
                trowelScooping=false;return false;
            }
            if(!trowelScooping){trowelScoopStart=offset;trowelScooping=true;return true;}
            var stroke=offset-trowelScoopStart;
            if(stroke.x*stroke.x+stroke.z*stroke.z<.031f*.031f)return true;
            if(!TryScoopConcrete())return false;
            trowelScooping=false;RefreshTrowelLoadVisual(tool);crewRevision++;Feedback(.14f);
            return true;
        }
        bool TryScoopConcrete()
        {
            if(trowelLoaded || bucketCharges==0)return false;
            if(++bucketScoopsRemoved>=ScoopsPerBucket){bucketCharges=0;bucketScoopsRemoved=0;}
            trowelLoaded=true;
            return true;
        }
        bool TryLayTrowelPatch(Vector3 tip)
        {
            if(pieces.Count>=400 || !FinitePoint(tip) || !InSite(tip))return false;
            bool excavated=false;
            foreach(var dig in digs){
                var dx=dig.x-tip.x;var dz=dig.z-tip.z;
                if(dx*dx+dz*dz<.24f*.24f){excavated=true;break;}
            }
            if(!excavated || FootingOccupies(tip,TrowelPatchWidth*.5f+.008f))return false;
            var bottom=SoilElevation(tip);
            if(tip.y<bottom-.020f || tip.y>bottom+.13f || groundOrigin.y+soil.size.y*.5f-bottom<.023f)return false;
            var size=new Vector3(TrowelPatchWidth,TrowelPatchThickness,TrowelPatchWidth);
            var position=new Vector3(tip.x,bottom+size.y*.5f,tip.z);
            var clearance=new Bounds(position,size);
            foreach(var piece in pieces){
                var collider=piece.GetComponentInChildren<Collider>();
                if(collider && collider.bounds.Intersects(clearance))return false;
            }
            var patch=Spawn(StockKind.Concrete,size,position,Quaternion.identity);
            AttachFooting(patch,0);
            return true;
        }
        void RefreshTrowelLoadVisual(SiteObject tool)
        {
            if(!tool)return;
            if(!trowelLoadVisual && trowelLoaded){
                var blade=tool.GetComponent<BoxCollider>();if(!blade)return;
                trowelLoadVisual=Box("Wet concrete on blade",blade.center+new Vector3(0,.013f,blade.size.z*.25f),
                    new Vector3(blade.size.x*.51f,.021f,blade.size.z*.40f),concrete,tool.transform,false);
                var collider=trowelLoadVisual.GetComponent<Collider>();if(collider)collider.enabled=false;
            }
            if(trowelLoadVisual)trowelLoadVisual.SetActive(trowelLoaded);
        }
        void ApplyTrowelFinish(PouredFooting footing)
        {
            if(!footing.Face)return;
            trowelSurfaceProperties??=new MaterialPropertyBlock();
            footing.Face.GetPropertyBlock(trowelSurfaceProperties);
            bool wet=footing.Age<SetSeconds;
            trowelSurfaceProperties.SetFloat("_Glossiness",wet?Mathf.Lerp(.80f,.94f,footing.TrowelFinish):footing.Age<CureSeconds?.34f:.14f);
            trowelSurfaceProperties.SetFloat("_BumpScale",wet?Mathf.Lerp(.13f,.035f,footing.TrowelFinish):.36f);
            footing.Face.SetPropertyBlock(trowelSurfaceProperties);
        }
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
        bool FindPourSite(out Vector3 centre,out float height,out string problem)=>FindPourSite(MixerSpout,out centre,out height,out problem);
        bool FindPourSite(Vector3 outlet,out Vector3 centre,out float height,out string problem,float width=PadWidth)
        {
            centre=default;height=0;
            problem="Keep the concrete. Hold the outlet above a dug hole.";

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
            if(FootingOccupies(centre,width*.5f)){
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
            var cavity=new Bounds(centre,new Vector3(width-.02f,height,width-.02f));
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
                if(d.y>=-.20f && d.y<.55f && Mathf.Abs(d.x)<=f.Piece.Extents.x*.5f+.05f && Mathf.Abs(d.z)<=f.Piece.Extents.z*.5f+.05f)return true;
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
            ClearBatch();bucketCharges=0;bucketScoopsRemoved=0;trowelLoaded=trowelScooping=false;if(trowelLoadVisual)trowelLoadVisual.SetActive(false);trowelTarget=null;waterPourCan=null;waterPourTime=0;tippingAggregate=null;aggregatePourTime=0;EndConcreteGuide();MixerFeedback="";curingFootings.Clear();pouredFootings.Clear();
        }
        ConcreteData CaptureConcrete()
        {
            var data=new ConcreteData{
                CementScoops=cementScoops,AggregateScoops=aggregateScoops,WaterMeasures=waterMeasures,
                ReadyCharges=readyCharges,BucketCharges=bucketCharges,BucketScoopsRemoved=bucketScoopsRemoved,TrowelLoaded=trowelLoaded,MixRemaining=mixRemaining,TipRemaining=tipRemaining,GuideStep=concreteGuideStep,GuideFootingId=guideFooting};
            foreach(var entry in pouredFootings)
                data.Footings.Add(new FootingData{PieceId=entry.Key,Age=entry.Value.Age,TrowelFinish=entry.Value.TrowelFinish});
            return data;
        }
        static void ValidateConcrete(WorldData world)
        {
            var data=world.Concrete;if(data==null)return;
            static bool InRange(float n,float max)=>n>=0 && n<=max;
            bool dry=data.CementScoops+data.AggregateScoops+data.WaterMeasures>0;
            if(data.CementScoops<0 || data.CementScoops>2 || data.AggregateScoops<0 || data.AggregateScoops>4 ||
                data.WaterMeasures<0 || data.WaterMeasures>4 || data.ReadyCharges<0 || data.ReadyCharges>2 || data.BucketCharges<0 || data.BucketCharges>1 ||
                data.BucketScoopsRemoved<0 || data.BucketScoopsRemoved>=ScoopsPerBucket || (data.BucketCharges==0 && data.BucketScoopsRemoved>0) ||
                (data.TrowelLoaded && (world.PlacedTools==null || !world.PlacedTools.Exists(t=>t!=null && t.Kind==ToolKind.Trowel))) ||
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
                if(footing==null || string.IsNullOrEmpty(footing.PieceId) || !ids.Remove(footing.PieceId) || !InRange(footing.Age,CureSeconds) || !InRange(footing.TrowelFinish,1f))
                    throw new InvalidDataException("Invalid poured footing.");
        }
        void RestoreConcrete(ConcreteData data)
        {
            ClearBatch();bucketCharges=0;bucketScoopsRemoved=0;trowelLoaded=trowelScooping=false;EndConcreteGuide();
            if(data!=null){
                if(!CrewGuest){concreteGuideStep=data.GuideStep;guideFooting=data.GuideFootingId;}
                cementScoops=data.CementScoops;aggregateScoops=data.AggregateScoops;waterMeasures=data.WaterMeasures;
                readyCharges=data.ReadyCharges;bucketCharges=data.BucketCharges;bucketScoopsRemoved=data.BucketScoopsRemoved;trowelLoaded=data.TrowelLoaded;mixRemaining=data.MixRemaining;tipRemaining=data.TipRemaining;
                // Older saves recorded bucket contents without a placed-tool record.
                if(!CrewGuest && bucketCharges>0){
                    var bucket=tools.Find(t=>t && t.PaletteManaged && t.Tool==ToolKind.ConcreteBucket);
                    if(bucket && !bucket.gameObject.activeSelf){
                        var home=new Vector3(2.47f,.245f,5.63f);bucket.transform.SetPositionAndRotation(home,Quaternion.identity);
                        bucket.HomePosition=home;bucket.HomeRotation=Quaternion.identity;bucket.Body.isKinematic=true;bucket.Body.detectCollisions=true;bucket.gameObject.SetActive(true);
                    }
                }
            }
            RefreshTrowelLoadVisual(tools.Find(t=>t && t.Tool==ToolKind.Trowel));
            restoredFootingIds.Clear();curingFootings.Clear();
            if(data?.Footings!=null){
                Dictionary<string,SiteObject> missing=null;
                foreach(var saved in data.Footings){
                    restoredFootingIds.Add(saved.PieceId);
                    if(pouredFootings.TryGetValue(saved.PieceId,out var f) && f.Piece && f.Piece.gameObject.activeSelf){
                        int stage=CureStage(f.Age);
                        f.Age=saved.Age;f.TrowelFinish=saved.TrowelFinish;ApplyTrowelFinish(f);
                        if(CureStage(f.Age)!=stage)ApplyFinish(f);
                        if(f.Age<CureSeconds)curingFootings.Add(f);
                    }else{
                        if(missing==null){
                            missing=new Dictionary<string,SiteObject>(pieces.Count);
                            foreach(var p in pieces)missing[p.Id]=p;
                        }
                        if(missing.TryGetValue(saved.PieceId,out var piece))AttachFooting(piece,saved.Age,saved.TrowelFinish);
                    }
                }
            }
            staleFootings.Clear();
            foreach(var id in pouredFootings.Keys)if(!restoredFootingIds.Contains(id))staleFootings.Add(id);
            foreach(var id in staleFootings)pouredFootings.Remove(id);
        }

        void AttachFooting(SiteObject piece,float age,float finish=0)
        {
            var face=piece.GetComponentInChildren<MeshRenderer>();
            if(!pouredFootingMesh)pouredFootingMesh=BuildFootingMesh();
            face.GetComponent<MeshFilter>().sharedMesh=pouredFootingMesh;
            var f=new PouredFooting{Piece=piece,Face=face,Age=age,TrowelFinish=finish};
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
            footing.Face.sharedMaterial=footingFinishes[stage];ApplyTrowelFinish(footing);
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