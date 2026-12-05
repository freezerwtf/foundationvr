using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int ConeMaterialId=35,BarrierMaterialId=36,ScaffoldMaterialId=37;
        static readonly Vector3 ConeSize=new(.31f,.46f,.31f);
        static readonly Vector3 LegacyConeSize=new(.50f,.71f,.50f);
        const float ScaffoldDeckY=.70f,LadderSectionHeight=2.10f;
        static readonly Vector3 ScaffoldLadderCentre=new(1.25f,-.29f,0);
        static readonly Vector3 ScaffoldLadderSize=new(.44f,LadderSectionHeight,.13f);
        static readonly Quaternion ScaffoldLadderFacing=Quaternion.Euler(0,90,0);
        static readonly Vector3 BarrierSize=new(1.98f,1.08f,.61f);
        static readonly Vector3 ScaffoldSize=new(2.34f,2.81f,.86f);
        Material trafficOrange,trafficReflector,siteScaffoldDeck;
        static string SitePropModel(StockKind stock)=>stock switch{
            StockKind.TrafficCone=>"site_cone_cc0",StockKind.StreetBarrier=>"site_barrier_cc0",
            StockKind.Scaffold=>"site_scaffold_cc0",_=>null
        };
        static Vector3 SitePropSize(StockKind stock)=>stock switch{
            StockKind.TrafficCone=>ConeSize,StockKind.StreetBarrier=>BarrierSize,StockKind.Scaffold=>ScaffoldSize,_=>Vector3.zero
        };
        static bool SitePropLoaded(StockKind stock)=>Resources.Load<GameObject>("WorkshopModels/"+SitePropModel(stock)+"/Mesh");
        bool BuildSiteProp(Transform root,StockKind stock,Vector3 size,bool collision)
        {
            // The cone source has its broad base at max Y. Rotate before measuring and fitting.
            var orientation=stock==StockKind.TrafficCone?Quaternion.Euler(0,0,180):Quaternion.identity;
            if(!PlaceImported(SitePropModel(stock),root,Vector3.zero,size,orientation,out _,true))return false;
            trafficOrange??=Shaded("Traffic orange",new(.92f,.177f,.034f),.12f);
            trafficReflector??=Shaded("White retroreflective trim",new(.91f,.91f,.84f),.27f);
            siteScaffoldDeck??=Surface("concrete_floor_worn_001",new(.39f,.33f,.24f),.10f,0,Vector2.one);
            foreach(var part in root.GetComponentsInChildren<Renderer>(true)){
                var finish=part.name.StartsWith("Dark")?dark:part.name.StartsWith("HiVis")?trafficReflector:
                    stock==StockKind.TrafficCone?trafficOrange:
                    stock==StockKind.Scaffold && part.name.StartsWith("Deck")?siteScaffoldDeck:steel;
                var slots=part.sharedMaterials;
                for(int i=0;i<slots.Length;i++)slots[i]=finish;
                if(slots.Length==0)part.sharedMaterial=finish;else part.sharedMaterials=slots;
            }
            if(stock==StockKind.Scaffold){
                var ladder=new GameObject("End access ladder").transform;
                ladder.SetParent(root,false);
                ladder.SetLocalPositionAndRotation(ScaffoldLadderCentre,ScaffoldLadderFacing);
                if(!BuildSectionedLadder(ladder,ScaffoldLadderSize,collision)){
                    Destroy(ladder.gameObject);return false;
                }
            }
            if(!collision)return true;
            if(stock==StockKind.TrafficCone){
                ExpandedCollider(root,new(0,-size.y*.45f,0),new(size.x*.98f,size.y*.10f,size.z*.98f));
                ExpandedCollider(root,new(0,-size.y*.17f,0),new(size.x*.56f,size.y*.52f,size.z*.56f));
                ExpandedCollider(root,new(0,size.y*.26f,0),new(size.x*.28f,size.y*.39f,size.z*.28f));
            }else if(stock==StockKind.StreetBarrier){
                ExpandedCollider(root,new(0,.02f,0),new(size.x,.85f,.065f));
                foreach(float side in new[]{-1f,1f})ExpandedCollider(root,new(side*.76f,-.49f,0),new(.12f,.10f,size.z));
            }else{
                // Scaffold allows walking through the open bay and standing on the deck.
                ExpandedCollider(root,new(0,.70f,0),new(size.x*.89f,.085f,size.z*.91f));
                foreach(float x in new[]{-1f,1f})foreach(float z in new[]{-1f,1f})
                    ExpandedCollider(root,new(x*1.04f,0,z*.38f),new(.10f,size.y,.105f));
                foreach(float z in new[]{-1f,1f})ExpandedCollider(root,new(0,1.20f,z*.37f),new(2.05f,.055f,.055f));
            }
            return true;
        }

        bool BuildSectionedLadder(Transform root,Vector3 size,bool collision)
        {
            const float baseHeight=LadderSectionHeight;
            float rise=Mathf.Max(0,size.y-baseHeight),width=size.x;
            var lowCentre=new Vector3(0,-rise*.5f,-.025f);
            if(!PlaceImported("ladder_sectioned_01",root,lowCentre,new(width,baseHeight,size.z*.82f),
                Quaternion.identity,out _,true))return false;
            var topCentre=new Vector3(0,rise*.5f,.038f);
            if(rise>.01f && !PlaceImported("ladder_sectioned_01",root,topCentre,new(width*.84f,baseHeight,size.z*.72f),
                Quaternion.identity,out _,true))return false;
            if(collision){
                void RailAndRungs(Vector3 centre,float w,float depth)
                {
                    float rail=.036f;
                    foreach(float side in new[]{-1f,1f})
                        ExpandedCollider(root,centre+new Vector3(side*(w-rail)*.5f,0,0),new(rail,baseHeight,depth));
                    for(int i=0;i<9;i++)ExpandedCollider(root,centre+Vector3.up*LadderRungY(baseHeight,i),new(w,.038f,depth*.72f));
                }
                RailAndRungs(lowCentre,width,size.z*.56f);
                if(rise>.01f)RailAndRungs(topCentre,width*.84f,size.z*.48f);
            }
            return true;
        }

        static bool OnExtendableLadderRung(SiteObject ladder,Vector3 local)
        {
            const float baseHeight=LadderSectionHeight;
            var size=ladder.Extents;
            if(ladder.Stock==StockKind.Scaffold){
                local=Quaternion.Inverse(ScaffoldLadderFacing)*(local-ScaffoldLadderCentre);
                size=ScaffoldLadderSize;
            }
            float rise=Mathf.Max(0,size.y-baseHeight);
            if(Mathf.Abs(local.x)>size.x*.49f || Mathf.Abs(local.z)>size.z*.5f+.15f)return false;
            for(int i=0;i<9;i++){
                var y=LadderRungY(baseHeight,i);
                if(Mathf.Abs(local.y-(y-rise*.5f))<.075f ||
                   (rise>.01f && Mathf.Abs(local.y-(y+rise*.5f))<.075f))return true;
            }
            return false;
        }

        readonly Collider[] ladderExtensionSweep=new Collider[32];
        bool HandleLadderExtension(RaycastHit hit)
        {
            if(CrewGuest || held || leftHeld || atTitle)return false;
            var ladder=hit.collider.GetComponentInParent<SiteObject>();
            if(!ladder || ladder.IsTool || ladder.Stock!=StockKind.Ladder || ladder==ladderGrab ||
                (hit.point-eyes.position).sqrMagnitude>3.2f*3.2f || Mathf.Abs(ladder.transform.up.y)<.60f ||
                ladder.Body.linearVelocity.sqrMagnitude>.09f || ladder.Body.angularVelocity.sqrMagnitude>.36f)return false;
            var local=ladder.transform.InverseTransformPoint(hit.point);
            // The player can reach both extend and retract while standing on the ground.
            if(local.y<-.10f)return false;
            bool extend=ladder.Extents.y<2.70f;
            var next=LadderSize(extend?1:0);
            float delta=next.y-ladder.Extents.y;
            var pose=ladder.transform.position+ladder.transform.up*delta*.5f;
            var rotation=ladder.transform.rotation;
            if(extend){
                var upper=ladder.transform.TransformPoint(new Vector3(0,(ladder.Extents.y+delta)*.5f,0));
                int n=Physics.OverlapBoxNonAlloc(upper,new(next.x*.53f,delta*.5f+.012f,next.z*.53f),
                    ladderExtensionSweep,rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(n>=ladderExtensionSweep.Length)return true;
                for(int i=0;i<n;i++){
                    var other=ladderExtensionSweep[i];
                    if(other && !other.transform.IsChildOf(ladder.transform))return true;
                }
            }
            // Keep the feet planted across both lengths. Preserve ID for saves and world state.
            var stableId=ladder.Id;
            var replacement=Spawn(StockKind.Ladder,next,pose,rotation,stableId);
            pieces.Remove(ladder);
            ladder.gameObject.SetActive(false);
            Destroy(ladder.gameObject);
            replacement.Body.Sleep();
            Feedback(.12f);
            PlayWorkshopCue(WorkshopCue.LadderRung,hit.point);
            return true;
        }

        static void PaintWorkshopGrass(TerrainData ground,Texture2D soilMap,Texture2D soilNormal)
        {
            var grass=Resources.Load<Texture2D>("WorkshopScans/ReferenceFieldGrass");
            if(!grass)return;
            ground.terrainLayers=new[]{
                new TerrainLayer{diffuseTexture=soilMap,normalMapTexture=soilNormal,normalScale=.4f,tileSize=new(1.85f,1.85f)},
                new TerrainLayer{diffuseTexture=grass,normalScale=0f,tileSize=new(2.7f,2.7f),smoothness=.03f}
            };
            const int resolution=128;
            ground.alphamapResolution=resolution;
            var bands=new float[resolution,resolution,2];
            for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++){
                float u=x/(resolution-1f),v=z/(resolution-1f);
                float edge=Mathf.Min(Mathf.Min(u,1-u),Mathf.Min(v,1-v));
                float offset=Mathf.PerlinNoise(1+u*12f,9+v*12f);
                float field=(1-Mathf.SmoothStep(0,1,(edge-.035f)/.17f))*Mathf.SmoothStep(.35f,1,offset+.3f);
                bands[z,x,1]=field;bands[z,x,0]=1-field;
            }
            ground.SetAlphamaps(0,0,bands);
        }
    }
}
