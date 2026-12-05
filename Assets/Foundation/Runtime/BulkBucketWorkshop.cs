using System;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int EmptyBucketMaterialId=27,SandBucketMaterialId=28,WaterBucketMaterialId=29,DirtBucketMaterialId=30;
        const int SoilBucketLimit=12;
        const float PresetSoilMeasure=.12f;
        const int EmptyCargo=0,GravelCargo=1,SandCargo=2,WaterCargo=3,DirtCargo=4;
        static readonly Vector3 BulkPatchSize=new(.49f,.035f,.44f);
        Material bulkSand,bulkWater;
        Mesh bulkVolume;
        SiteObject activeBulkBucket;
        Vector3 bulkPreviousRim,scoopOrigin;
        float bulkActionTime;
        bool bulkScoopArmed;
        readonly RaycastHit[] bulkSurfaceHits=new RaycastHit[32];

        static bool IsBulkBucketOption(int kind)=>kind>=EmptyBucketMaterialId && kind<=DirtBucketMaterialId;
        static bool IsLooseBulkPatch(StockKind stock)=>stock is StockKind.GravelPatch or StockKind.SandPatch or StockKind.WaterPatch or StockKind.DirtPatch;
        static bool IsCargoBucket(StockKind stock)=>stock is StockKind.MaterialBucket or StockKind.AggregateBucket;
        static bool CanSpawnAdditionalCargoBucket(StockKind stock,int amount,System.Collections.Generic.List<SiteObject> current)
        {
            if(!IsCargoBucket(stock))return true;
            int count=0;
            foreach(var item in current)if(item && IsCargoBucket(item.Stock))count++;
            return count+amount<=SoilBucketLimit;
        }
        static int CargoForPatch(StockKind stock)=>stock switch{
            StockKind.GravelPatch=>GravelCargo,StockKind.SandPatch=>SandCargo,StockKind.WaterPatch=>WaterCargo,StockKind.DirtPatch=>DirtCargo,_=>EmptyCargo
        };
        static StockKind PatchForCargo(int cargo)=>cargo switch{
            SandCargo=>StockKind.SandPatch,WaterCargo=>StockKind.WaterPatch,DirtCargo=>StockKind.DirtPatch,_=>StockKind.GravelPatch
        };
        static string CargoName(int cargo)=>cargo switch{GravelCargo=>"Gravel",SandCargo=>"Sand",WaterCargo=>"Water",DirtCargo=>"Dirt",_=>"Empty"};
        static int CargoForBucketChoice(int kind)=>kind switch{SandBucketMaterialId=>SandCargo,WaterBucketMaterialId=>WaterCargo,DirtBucketMaterialId=>DirtCargo,_=>EmptyCargo};
        static int BucketQuantity(SiteObject bucket)=>bucket.Stock==StockKind.AggregateBucket?bucket.SupplyUnits:bucket.SupplyUnits%3;
        static int BucketCargo(SiteObject bucket)=>bucket.Stock==StockKind.AggregateBucket?(bucket.SupplyUnits>0?GravelCargo:EmptyCargo):bucket.SupplyUnits/3;
        void SetBucketCargo(SiteObject bucket,int cargo,int measures,float dirtAmount=0)
        {
            bucket.SupplyUnits=bucket.Stock==StockKind.AggregateBucket?measures:(measures==0?0:cargo*3+measures);
            bucket.BucketSoil=cargo==DirtCargo && measures>0?dirtAmount:0;
            RefreshAggregateFill(bucket);
        }
        static bool ValidBulkCargo(PieceData p)
        {
            if(!float.IsFinite(p.BucketSoil) || p.BucketSoil<0)return false;
            if(p.Stock==StockKind.MaterialBucket){
                if((p.Size-AggregateBucketSize).sqrMagnitude>1e-6f || !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh"))return false;
                if(p.SupplyUnits==0)return p.BucketSoil==0;
                int kind=p.SupplyUnits/3,count=p.SupplyUnits%3;
                return kind>=GravelCargo && kind<=DirtCargo && count>0 &&
                    (kind==DirtCargo?p.BucketSoil>SoilNoiseEpsilon && p.BucketSoil<=count*MaxSingleScoop:p.BucketSoil==0);
            }
            if(p.Stock is StockKind.SandPatch or StockKind.WaterPatch or StockKind.DirtPatch)
                return p.SupplyUnits==0 && (p.Size-BulkPatchSize).sqrMagnitude<1e-6f &&
                    (p.Stock==StockKind.DirtPatch?p.BucketSoil>SoilNoiseEpsilon && p.BucketSoil<=MaxSingleScoop:p.BucketSoil==0);
            return p.BucketSoil==0;
        }
        Material BulkMaterial(int cargo)
        {
            switch(cargo){
                case WaterCargo:
                    if(!bulkWater)bulkWater=Shaded("Shallow water",(new Color(.18f,.44f,.51f)),.58f);
                    return bulkWater;
                case SandCargo:
                    if(!bulkSand)bulkSand=Surface("sand_01",new Color(.83f,.68f,.43f),.03f,0,Vector2.one);
                    return bulkSand?bulkSand:dirt;
                case DirtCargo:return dirt;
                default:return mixerStone?mixerStone:concrete;
            }
        }
        // Unit mesh with solid side walls from the bottom and a closed, softly crowned top.
        // The vessel scales this full interior volume, not an isolated plane at the lip.
        Mesh BulkVolumeMesh()
        {
            if(bulkVolume)return bulkVolume;
            const int sides=24;
            var v=new Vector3[2*sides+2];var uv=new Vector2[v.Length];
            var tris=new int[sides*12];
            v[2*sides]=new(0,.505f,0);
            v[2*sides+1]=new(0,-.5f,0);
            uv[2*sides]=uv[2*sides+1]=new(.5f,.5f);
            for(int i=0;i<sides;i++){
                float a=2*Mathf.PI*i/sides;
                float x=Mathf.Cos(a),z=Mathf.Sin(a);
                v[i]=new(x*.41f,-.5f,z*.41f);
                v[sides+i]=new(x*.497f,.5f,z*.497f);
                uv[i]=new(.5f+x*.41f,.5f+z*.41f);
                uv[sides+i]=new(.5f+x*.497f,.5f+z*.497f);
                int j=(i+1)%sides,k=i*12;
                tris[k]=2*sides;tris[k+1]=sides+j;tris[k+2]=sides+i;
                tris[k+3]=i;tris[k+4]=sides+i;tris[k+5]=sides+j;
                tris[k+6]=i;tris[k+7]=sides+j;tris[k+8]=j;
                tris[k+9]=2*sides+1;tris[k+10]=i;tris[k+11]=j;
            }
            bulkVolume=new Mesh{name="Closed loose material volume",vertices=v,uv=uv,triangles=tris};
            bulkVolume.RecalculateNormals();bulkVolume.RecalculateBounds();return bulkVolume;
        }
        Transform AddBulkVolume(Transform root,Vector3 position,Vector3 size,int cargo)
        {
            var body=new GameObject("Bucket contents volume");
            body.transform.SetParent(root,false);body.transform.localPosition=position;body.transform.localScale=size;
            body.AddComponent<MeshFilter>().sharedMesh=BulkVolumeMesh();
            body.AddComponent<MeshRenderer>().sharedMaterial=BulkMaterial(cargo);
            return body.transform;
        }
        void ConfigureBulkPreview(Transform root,Bounds bounds,int cargo)
        {
            if(cargo==EmptyCargo)return;
            var fill=bounds.size;
            AddBulkVolume(root,bounds.center+Vector3.up*fill.y*.015f,new(fill.x*.74f,fill.y*.62f,fill.z*.74f),cargo);
        }
        void UpdateBulkBucketVisual(SiteObject stock)
        {
            if(!stock || !IsCargoBucket(stock.Stock))return;
            var bounds=stock.GetComponent<BoxCollider>();
            if(!bounds)return;
            int count=BucketQuantity(stock),cargo=BucketCargo(stock);
            float depth=(count==2?.63f:.32f)*bounds.size.y;
            float bottom=bounds.center.y-bounds.size.y*.37f;
            float radial=count==2?.78f:.69f;
            var pos=new Vector3(bounds.center.x,bottom+depth*.5f,bounds.center.z);
            var size=new Vector3(bounds.size.x*radial,depth,bounds.size.z*radial);
            if(!stock.BulkFill)stock.BulkFill=AddBulkVolume(stock.transform,pos,size,cargo);
            stock.BulkFill.localPosition=pos;stock.BulkFill.localScale=size;
            stock.BulkFill.GetComponent<MeshRenderer>().sharedMaterial=BulkMaterial(cargo);
            stock.BulkFill.gameObject.SetActive(count>0);
            if(cargo==GravelCargo && !stock.AggregateFill)
                stock.AggregateFill=AddAggregateMesh(stock.transform,pos,size);
            if(stock.AggregateFill){
                stock.AggregateFill.gameObject.SetActive(cargo==GravelCargo && count>0);
                stock.AggregateFill.localPosition=new(pos.x,bottom+depth-.006f,pos.z);
                stock.AggregateFill.localScale=new(size.x,.034f,size.z);
            }
            if(stock.Body)stock.Body.mass=2f+count*(cargo==WaterCargo?2f:3f);
            stock.InspectionLabel=count>0?CargoName(cargo)+" bucket | "+count+"/2":"Empty bucket";
        }
        bool TryBulkSurface(Vector3 at,SiteObject bucket,float range,out RaycastHit surface)
        {
            surface=default;
            if(!FinitePoint(at) || !InSite(at))return false;
            int count=Physics.RaycastNonAlloc(at,Vector3.down,bulkSurfaceHits,range,Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore);
            if(count==bulkSurfaceHits.Length)return false;
            for(int i=0;i<count;i++){
                var h=bulkSurfaceHits[i];
                if(!h.collider || h.collider==walker || h.distance<=.001f)continue;
                var obj=h.collider.GetComponentInParent<SiteObject>();
                if(obj && (obj==bucket || obj==held || obj==leftHeld))continue;
                if(!surface.collider || h.distance<surface.distance)surface=h;
            }
            if(!surface.collider || surface.normal.y<.38f)return false;
            // Static floor/ground and settled material piles are valid. Don't leave a world-anchored
            // deposit floating above a movable plank, or use the bucket through that plank.
            var item=surface.collider.GetComponentInParent<SiteObject>();
            return !item?surface.collider.attachedRigidbody==null:item.Stock==StockKind.Concrete || IsLooseBulkPatch(item.Stock);
        }
        bool TryPlaceBulkPatch(int cargo,RaycastHit hit,float soilAmount)
        {
            if(pieces.Count>=400 || !hit.collider || cargo==EmptyCargo)return false;
            var stock=PatchForCargo(cargo);
            var size=stock==StockKind.GravelPatch?GravelPatchSize:BulkPatchSize;
            var piece=Spawn(stock,size,hit.point+Vector3.up*(size.y*.35f),Quaternion.identity);
            piece.BucketSoil=cargo==DirtCargo?soilAmount:0;
            return true;
        }
        void BuildBulkPatch(SiteObject piece,Vector3 size)
        {
            int cargo=CargoForPatch(piece.Stock);
            var box=piece.gameObject.AddComponent<BoxCollider>();box.size=piece.Stock==StockKind.WaterPatch?
                new(size.x,.009f,size.z):size;
            if(piece.Stock==StockKind.WaterPatch)box.center=Vector3.down*size.y*.27f;
            if(cargo==GravelCargo)AddAggregateMesh(piece.transform,Vector3.zero,size);
            else AddBulkVolume(piece.transform,Vector3.zero,size,cargo);
        }
        bool ScoopBucketAt(SiteObject bucket,RaycastHit surface)
        {
            if(!bucket || !surface.collider)return false;
            int count=BucketQuantity(bucket);
            if(count>=AggregateBucketCapacity)return false;
            var patch=surface.collider.GetComponentInParent<SiteObject>();
            int cargo=patch?CargoForPatch(patch.Stock):surface.collider is TerrainCollider?DirtCargo:EmptyCargo;
            if(cargo==EmptyCargo || (bucket.Stock==StockKind.AggregateBucket && cargo!=GravelCargo) ||
                (count>0 && BucketCargo(bucket)!=cargo))return false;
            float soilAmount=0;
            if(patch){
                if(!pieces.Remove(patch))return false;
                soilAmount=patch.BucketSoil;
                patch.gameObject.SetActive(false);Destroy(patch.gameObject);
                if(cargo!=WaterCargo)OnLocalGroundChanged(surface.point,false);
            }else if(!ExcavateAmount(surface.point,true,false,out soilAmount) || soilAmount<=SoilNoiseEpsilon)return false;
            SetBucketCargo(bucket,cargo,count+1,bucket.BucketSoil+soilAmount);
            crewRevision++;
            PlayWorkshopCue(cargo==GravelCargo?WorkshopCue.GravelScoop:WorkshopCue.SoilScoop,surface.point);
            return true;
        }
        bool PourBucketAt(SiteObject bucket,RaycastHit surface)
        {
            if(!bucket || !surface.collider)return false;
            int count=BucketQuantity(bucket),cargo=BucketCargo(bucket);
            if(count<=0 || cargo==EmptyCargo)return false;
            float portion=cargo==DirtCargo?bucket.BucketSoil/count:0;
            if(cargo==DirtCargo && surface.collider is TerrainCollider){
                portion=DepositSoil(surface.point,portion,true);
                if(portion<=SoilNoiseEpsilon)return false;
                // A partly obstructed pour conserves what couldn't fit.
                bool drained=portion>=bucket.BucketSoil/count-SoilNoiseEpsilon;
                SetBucketCargo(bucket,cargo,drained?count-1:count,Mathf.Max(0,bucket.BucketSoil-portion));
            }else{
                if(!TryPlaceBulkPatch(cargo,surface,portion))return false;
                SetBucketCargo(bucket,cargo,count-1,Mathf.Max(0,bucket.BucketSoil-portion));
            }
            crewRevision++;
            PlayWorkshopCue(cargo==GravelCargo?WorkshopCue.GravelDump:WorkshopCue.SoilDump,surface.point);
            return true;
        }
        void ResetBulkBucketMotion()
        {
            activeBulkBucket=null;bulkActionTime=0;bulkScoopArmed=false;
        }
        void TickBulkBucket(SiteObject right,SiteObject left,float dt)
        {
            if(CrewGuest || !hardwareXR){ResetBulkBucketMotion();return;}
            var bucket=right && !right.IsTool && IsCargoBucket(right.Stock)?right:
                left && !left.IsTool && IsCargoBucket(left.Stock)?left:null;
            if(!bucket){ResetBulkBucketMotion();return;}
            float up=bucket.transform.up.y;
            var off=bucket.GetComponent<BoxCollider>();
            if(!off)return;
            Vector3 rim=bucket.transform.TransformPoint(off.center+Vector3.up*(off.size.y*.34f)+Vector3.forward*off.size.z*.32f);
            if(activeBulkBucket!=bucket){ResetBulkBucketMotion();activeBulkBucket=bucket;bulkPreviousRim=rim;return;}
            float moved=Vector3.Distance(rim,bulkPreviousRim);
            bulkPreviousRim=rim;
            if(moved>.28f){bulkScoopArmed=false;bulkActionTime=0;return;}
            bulkActionTime+=Mathf.Clamp(dt,0,.10f);
            // Open end forward and close to a surface, then drag it through the material.
            // Hold upside down for a short beat to pour one measure instead of accidental spills.
            if(up<.18f && BucketQuantity(bucket)>0){
                bulkScoopArmed=false;
                if(bulkActionTime>=.45f && TryBulkSurface(rim+Vector3.up*.04f,bucket,4f,out var receiving) && PourBucketAt(bucket,receiving)){
                    bulkActionTime=0;Feedback(.12f);
                }
            }else if(up>=.18f && up<.77f && TryBulkSurface(rim+Vector3.up*.09f,bucket,.29f,out var source)){
                if(!bulkScoopArmed){bulkScoopArmed=true;scoopOrigin=rim;bulkActionTime=0;}
                var travel=rim-scoopOrigin;travel.y=0;
                if(bulkActionTime>=.12f && travel.sqrMagnitude>=.045f*.045f && ScoopBucketAt(bucket,source)){
                    bulkScoopArmed=false;bulkActionTime=0;Feedback(.14f);
                }
            }else{bulkScoopArmed=false;bulkActionTime=0;}
        }
        bool UseDesktopBulkBucket(SiteObject bucket,RaycastHit hit)
        {
            if(hardwareXR || CrewGuest || !bucket || bucket.IsTool || !IsCargoBucket(bucket.Stock))return false;
            var item=hit.collider.GetComponentInParent<SiteObject>();
            if(item && IsLooseBulkPatch(item.Stock) && BucketQuantity(bucket)<AggregateBucketCapacity && ScoopBucketAt(bucket,hit)){
                Feedback(.14f);return true;
            }
            if(BucketQuantity(bucket)>0 && TryBulkSurface(hit.point+Vector3.up*.12f,bucket,.20f,out var target) && PourBucketAt(bucket,target)){
                Feedback(.12f);return true;
            }
            if(BucketQuantity(bucket)==0 && ScoopBucketAt(bucket,hit))Feedback(.14f);
            return true;
        }

#if FOUNDATION_CREW_TEST
        void VerifyBulkBucketWorkflow()
        {
            var p=new Vector3(-7,0,-5);p.y=SoilElevation(p);
            Require(TryBulkSurface(p+Vector3.up*.8f,null,1.15f,out var ground) && ground.collider is TerrainCollider,
                "Bucket fixture could not find flat outdoor terrain.");
            var bucket=Spawn(StockKind.MaterialBucket,AggregateBucketSize,p+Vector3.up*.95f,Quaternion.identity);
            int first=surveyCuts.Count;
            Require(ScoopBucketAt(bucket,ground) && BucketCargo(bucket)==DirtCargo && bucket.BucketSoil>.05f &&
                surveyCuts.Count==first+1 && surveyCuts[first].DeepScoop,"Empty bucket did not recover a larger scoop of dirt.");
            Require(PourBucketAt(bucket,ground) && BucketQuantity(bucket)==0 && bucket.BucketSoil==0,
                "Pouring soil back into a cut did not conserve the bucket load.");
            foreach(int cargo in new[]{GravelCargo,SandCargo,WaterCargo}){
                SetBucketCargo(bucket,cargo,2);
                float full=bucket.BulkFill.localScale.y;
                Require(full>.10f && PourBucketAt(bucket,ground) && BucketQuantity(bucket)==1 &&
                    bucket.BulkFill.localScale.y<full,"Pouring did not lower the render volume by one measure.");
                var patch=pieces.FindLast(item=>item.Stock==PatchForCargo(cargo));
                Physics.SyncTransforms();
                Require(patch && TryBulkSurface(patch.transform.position+Vector3.up*.15f,bucket,.32f,out var deposit) &&
                    deposit.collider.GetComponentInParent<SiteObject>()==patch && ScoopBucketAt(bucket,deposit) && BucketQuantity(bucket)==2,
                    "A poured loose material could not be recovered in its bucket.");
            }
            SetBucketCargo(bucket,DirtCargo,2,PresetSoilMeasure*2);
            var snapshot=CaptureWorkshop();
            ValidateWorkshop(snapshot);
            var saved=snapshot.Pieces.Find(item=>item.Id==bucket.Id);
            Require(saved!=null && saved.SupplyUnits==DirtCargo*3+2 && Mathf.Abs(saved.BucketSoil-PresetSoilMeasure*2)<.000001f,
                "Dirt bucket amount was not captured in the save.");
            Require(!ScoopBucketAt(bucket,ground),"A full bucket accepted an extra measure.");
        }
#endif
    }
}
