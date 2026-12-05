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
        SiteObject pendingBulkBucket;
        const int BulkLandingProbes=7, MaxDirtLandingCells=3;
        readonly Vector3[] pendingBulkLandings=new Vector3[BulkLandingProbes];
        readonly Vector2Int[] bulkDirtCells=new Vector2Int[MaxDirtLandingCells];
        readonly Vector3[] bulkDirtPoints=new Vector3[MaxDirtLandingCells];
        readonly int[] bulkDirtWeights=new int[MaxDirtLandingCells];
        readonly RaycastHit[] settledBulkContacts=new RaycastHit[BulkLandingProbes];
        Vector3 pendingBulkHeading;
        int pendingBulkCargo,pendingBulkHits;
        float pendingBulkSeconds;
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
            if(surface.collider && !IsBulkReceivingSurface(surface))return false;
            return surface.collider && surface.normal.y>=.38f;
        }
        static bool IsBulkReceivingSurface(RaycastHit hit)
        {
            if(!hit.collider)return false;
            var item=hit.collider.GetComponentInParent<SiteObject>();
            return !item?hit.collider.attachedRigidbody==null:item.Stock==StockKind.Concrete || IsLooseBulkPatch(item.Stock);
        }
        // Follow a small ballistic path off the low rim. An obstruction blocks the direct path;
        // search close to its edge for a supported low point instead of pouring through it.
        bool TryBulkPourLanding(Vector3 lip,Vector3 velocity,SiteObject bucket,int cargo,out RaycastHit landing,int spreadChecks=6)
        {
            landing=default;
            if(!FinitePoint(lip) || !InSite(lip))return false;
            const float step=.055f;
            Vector3 start=lip;
            for(int i=0;i<19;i++){
                var end=start+velocity*step+Physics.gravity*(.5f*step*step);
                var delta=end-start;
                int n=Physics.RaycastNonAlloc(start,delta.normalized,bulkSurfaceHits,delta.magnitude,
                    Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore);
                if(n==bulkSurfaceHits.Length)return false;
                RaycastHit contact=default;
                for(int k=0;k<n;k++){
                    var hit=bulkSurfaceHits[k];
                    if(!hit.collider || hit.collider==walker)continue;
                    var item=hit.collider.GetComponentInParent<SiteObject>();
                    if(item && (item==bucket || item==held || item==leftHeld))continue;
                    if(!contact.collider || hit.distance<contact.distance)contact=hit;
                }
                if(contact.collider){
                    if(contact.normal.y>=.38f && IsBulkReceivingSurface(contact))landing=contact;
                    // Only settle into accessible adjacent gaps. Check that the short horizontal
                    // path is clear so earth walls and narrow trench edges are respected.
                    var centre=contact.point;
                    var across=new Vector3(velocity.x,0,velocity.z).normalized;
                    if(across==Vector3.zero)across=Vector3.forward;
                    var lateral=Vector3.Cross(Vector3.up,across);
                    float radius=cargo==WaterCargo?.29f:cargo==GravelCargo?.21f:.17f;
                    for(int a=0;a<spreadChecks;a++){
                        float angle=a*2*Mathf.PI/Mathf.Max(1,spreadChecks);
                        var offset=(across*Mathf.Cos(angle)+lateral*Mathf.Sin(angle))*radius;
                        var edge=centre+Vector3.up*.045f;
                        if(Physics.Raycast(edge,offset.normalized,offset.magnitude,Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore))continue;
                        if(TryBulkSurface(edge+offset,bucket,1.35f,out var lower) &&
                            (!landing.collider || lower.point.y<landing.point.y-.012f))landing=lower;
                    }
                    return landing.collider && InSite(landing.point) && landing.point.y<=lip.y+.005f;
                }
                start=end;velocity+=Physics.gravity*step;
            }
            return false;
        }
        static Vector3 BulkGrainSpread(int index)
        {
            if(index==0)return Vector3.zero;
            float angle=(index-1)*2.399963f;
            float spread=.30f+(index%3)*.12f;
            return new Vector3(Mathf.Cos(angle),-.16f,Mathf.Sin(angle))*spread;
        }
        int GatherBulkLandings(Vector3 lip,Vector3 velocity,SiteObject bucket,int cargo)
        {
            int count=0;
            for(int i=0;i<BulkLandingProbes;i++){
                var spread=BulkGrainSpread(i);
                if(TryBulkPourLanding(lip+spread*.04f,velocity+spread,bucket,cargo,out var landing,i==0?6:3))
                    pendingBulkLandings[count++]=landing.point;
            }
            return count;
        }
        bool SettleBulkLanding(SiteObject bucket)
        {
            if(!bucket || !pieces.Contains(bucket) || BucketCargo(bucket)!=pendingBulkCargo)return false;
            int count=0,cargo=pendingBulkCargo;
            var centre=Vector3.zero;
            for(int i=0;i<pendingBulkHits;i++){
                if(!TryBulkSurface(pendingBulkLandings[i]+Vector3.up*.18f,bucket,.44f,out var hit))continue;
                settledBulkContacts[count++]=hit;centre+=hit.point;
            }
            if(count==0)return false;
            centre/=count;
            int nearest=0;
            for(int i=1;i<count;i++)if((settledBulkContacts[i].point-centre).sqrMagnitude<
                (settledBulkContacts[nearest].point-centre).sqrMagnitude)nearest=i;
            if(cargo==DirtCargo && settledBulkContacts[nearest].collider is TerrainCollider){
                // Feed representative grains into the terrain cells they really reached,
                // while the normal saved soil records conserve and replay the actual volume.
                int cells=0,total=0;
                for(int i=0;i<count;i++){
                    var hit=settledBulkContacts[i];
                    if(!(hit.collider is TerrainCollider) || !SoilCoordinates(hit.point,out var x,out var z))continue;
                    var cell=new Vector2Int(x,z);int slot=0;
                    while(slot<cells && bulkDirtCells[slot]!=cell)slot++;
                    if(slot==cells && cells<MaxDirtLandingCells){
                        cells++;bulkDirtCells[slot]=cell;bulkDirtPoints[slot]=hit.point;bulkDirtWeights[slot]=0;
                    }
                    if(slot<cells){bulkDirtWeights[slot]++;total++;}
                }
                int measures=BucketQuantity(bucket);
                float amount=bucket.BucketSoil/measures,used=0;
                for(int i=0;i<cells;i++){
                    float share=amount*bulkDirtWeights[i]/total;
                    if(share>SoilNoiseEpsilon)used+=DepositSoil(bulkDirtPoints[i],share,true);
                }
                if(used<=SoilNoiseEpsilon)return false;
                used=Mathf.Min(used,amount);
                bool drained=used>=amount-SoilNoiseEpsilon;
                SetBucketCargo(bucket,cargo,drained?measures-1:measures,Mathf.Max(0,bucket.BucketSoil-used));
                crewRevision++;
                PlayWorkshopCue(WorkshopCue.SoilDump,settledBulkContacts[nearest].point);
                return true;
            }
            // Aggregate the impact cloud into one saved and recoverable measure. The footprint
            // follows the physical spread axis without adding fields to a world or relay packet.
            Vector3 planarHeading=Vector3.ProjectOnPlane(pendingBulkHeading,Vector3.up);
            var strongest=planarHeading;float spreadWidth=.022f;
            for(int i=0;i<count;i++)for(int j=i+1;j<count;j++){
                var offset=Vector3.ProjectOnPlane(settledBulkContacts[j].point-settledBulkContacts[i].point,Vector3.up);
                if(offset.sqrMagnitude>spreadWidth){strongest=offset;spreadWidth=offset.sqrMagnitude;}
            }
            var yaw=strongest.sqrMagnitude>1e-6f?Quaternion.LookRotation(strongest):Quaternion.identity;
            return PourBucketAt(bucket,settledBulkContacts[nearest],yaw);
        }
        readonly ParticleSystem[] bulkFlights=new ParticleSystem[DirtCargo+1];
        ParticleSystem BulkFlights(int cargo)
        {
            if(bulkFlights[cargo])return bulkFlights[cargo];
            var stream=new GameObject(CargoName(cargo)+" falling particles");
            stream.SetActive(false);stream.transform.SetParent(transform,false);
            var system=stream.AddComponent<ParticleSystem>();
            var main=system.main;
            main.playOnAwake=false;main.loop=false;main.duration=1.25f;main.maxParticles=64;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.gravityModifier=1;main.startLifetime=1.15f;main.startSpeed=0;
            var emission=system.emission;emission.enabled=false;
            var shape=system.shape;shape.enabled=false;
            var collision=system.collision;
            collision.enabled=true;collision.type=ParticleSystemCollisionType.World;
            collision.mode=ParticleSystemCollisionMode.Collision3D;
            collision.quality=ParticleSystemCollisionQuality.Medium;
            collision.collidesWith=Physics.DefaultRaycastLayers & ~(1<<5);
            collision.enableDynamicColliders=false;
            collision.radiusScale=.45f;collision.bounce=cargo==GravelCargo?.18f:.04f;
            collision.dampen=.70f;collision.lifetimeLoss=.52f;
            var renderer=stream.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode=ParticleSystemRenderMode.Mesh;
            renderer.mesh=BulkGrainMesh();renderer.sharedMaterial=BulkMaterial(cargo);
            stream.SetActive(true);bulkFlights[cargo]=system;
            return system;
        }
        Mesh bulkGrainMesh;
        Mesh BulkGrainMesh()
        {
            if(bulkGrainMesh)return bulkGrainMesh;
            bulkGrainMesh=new Mesh{name="Low-poly falling material grain",
                vertices=new[]{Vector3.up,Vector3.right,Vector3.forward*.73f,Vector3.left*.85f,Vector3.back,Vector3.down*.68f},
                triangles=new[]{0,2,1,0,3,2,0,4,3,0,1,4,5,1,2,5,2,3,5,3,4,5,4,1}};
            bulkGrainMesh.RecalculateNormals();bulkGrainMesh.RecalculateBounds();bulkGrainMesh.UploadMeshData(true);
            return bulkGrainMesh;
        }
        void EmitBulkPour(int cargo,Vector3 lip,Vector3 velocity,int count)
        {
            var system=BulkFlights(cargo);
            if(!system.isPlaying)system.Play();
            float width=cargo==GravelCargo?.013f:cargo==WaterCargo?.009f:.006f;
            for(int i=0;i<count;i++){
                float angle=i*2.399963f+bulkActionTime;
                var drift=i<BulkLandingProbes?BulkGrainSpread(i):new Vector3(Mathf.Sin(angle),-.35f,Mathf.Cos(angle));
                float noise=.32f+((i*17)%13)/25f;
                var grain=new ParticleSystem.EmitParams {
                    position=lip+drift*.04f,velocity=velocity+drift*(i<BulkLandingProbes?1f:noise),
                    startSize=width*(.58f+noise),startLifetime=.8f+noise*.6f,
                    rotation3D=drift*(i*49f)
                };
                system.Emit(grain,1);
            }
        }
        bool TryPlaceBulkPatch(int cargo,RaycastHit hit,float soilAmount,Quaternion? alignment=null)
        {
            if(pieces.Count>=400 || !hit.collider || cargo==EmptyCargo)return false;
            var stock=PatchForCargo(cargo);
            var size=stock==StockKind.GravelPatch?GravelPatchSize:BulkPatchSize;
            var piece=Spawn(stock,size,hit.point+Vector3.up*(size.y*.35f),alignment??Quaternion.identity);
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
        bool PourBucketAt(SiteObject bucket,RaycastHit surface,Quaternion? alignment=null)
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
                if(!TryPlaceBulkPatch(cargo,surface,portion,alignment))return false;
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
            if(CrewGuest || !hardwareXR){ResetBulkBucketMotion();pendingBulkBucket=null;return;}
            if(pendingBulkBucket){
                pendingBulkSeconds-=dt;
                if(pendingBulkSeconds<=0){
                    var pouring=pendingBulkBucket;
                    pendingBulkBucket=null;
                    if(SettleBulkLanding(pouring))Feedback(.12f);
                }
            }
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
            // Tip the open edge to pour, with a brief dwell to prevent spills while carrying.
            if(up<.36f && BucketQuantity(bucket)>0){
                bulkScoopArmed=false;
                if(!pendingBulkBucket && bulkActionTime>=.23f && pieces.Count<400){
                    bulkActionTime=0;
                    var axis=bucket.transform.up;
                    var downward=Vector3.ProjectOnPlane(Vector3.down,axis).normalized;
                    var aperture=BucketAperture(bucket);
                    var lip=aperture+downward*(Mathf.Min(off.size.x,off.size.z)*.39f);
                    var velocity=axis*.65f+Vector3.down*.38f;
                    int cargo=BucketCargo(bucket);
                    int samples=GatherBulkLandings(lip,velocity,bucket,cargo);
                    if(samples>0){
                        float lowest=pendingBulkLandings[0].y;
                        for(int i=1;i<samples;i++)lowest=Mathf.Min(lowest,pendingBulkLandings[i].y);
                        float drop=Mathf.Max(0,lip.y-lowest);
                        pendingBulkBucket=bucket;pendingBulkCargo=cargo;pendingBulkHits=samples;pendingBulkHeading=velocity;
                        pendingBulkSeconds=Mathf.Clamp(Mathf.Sqrt(2*drop/9.81f)-.06f,.12f,.85f);
                        EmitBulkPour(cargo,lip,velocity,cargo==GravelCargo?32:cargo==WaterCargo?28:38);
                    }
                }
            }else if(up>=.36f && up<.77f && TryBulkSurface(rim+Vector3.up*.09f,bucket,.29f,out var source)){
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
            // The falling stream is selected from the tilted lip, rather than a vertical ray
            // down from the bucket's origin. On level ground its impact should lie ahead.
            var lip=p+Vector3.up*.87f;
            Require(TryBulkPourLanding(lip,new Vector3(.9f,-.36f,0),bucket,GravelCargo,out var gravelImpact) &&
                gravelImpact.collider is TerrainCollider && gravelImpact.point.x>=lip.x+.14f &&
                Mathf.Abs(gravelImpact.point.y-SoilElevation(gravelImpact.point))<.09f,
                "Airborne gravel did not land ahead of a tilted lip on the ground.");
            int scattered=GatherBulkLandings(lip,new Vector3(.9f,-.36f,0),bucket,GravelCargo);
            Require(scattered>=3 && scattered<=BulkLandingProbes &&
                Array.Exists(pendingBulkLandings,point=>point!=Vector3.zero &&
                    (point-pendingBulkLandings[0]).sqrMagnitude>.02f*.02f),
                "Individual gravel trajectories did not produce distinct bounded landing samples.");
            Require(BulkFlights(GravelCargo).main.maxParticles==64 && BulkFlights(WaterCargo).collision.enabled,
                "Bucket stream exceeded its particle budget or omitted world collisions.");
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
