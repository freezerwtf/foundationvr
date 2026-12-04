using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        int materialKind,materialVariant,materialQuantity=1;
        const float ScrewDriveSeconds=.85f;
        bool spawnPaletteShortcut,spawnSelected,spawnGhostValid;
        GameObject spawnGhost;
        Material spawnGhostMaterial;
        Vector3 spawnGhostPosition,spawnGhostSize,spawnGhostOffset;
        bool spawnGhostIsTool,showSpawnTools;
        ToolKind spawnGhostTool;
        StockKind spawnGhostStock;
        bool SpawnPaletteOpen => IsMainMenuOpen() && menuTab==21;

        static bool CrewMaterialAllowed(int kind,int variant)=>variant>=0 && ((kind>=0 && kind<=3 && variant<=(kind<=1?2:0)) || (kind==10 && variant<=2));
        bool GuestPaletteReady=>CrewGuest && authenticated && crewEditor && replicaRevision>=0 && (relay==null || (relayHostOnline && !relayAwaitingSite));
        bool SpawnSelection(out StockKind stock,out Vector3 size)=>ResolveSpawnSelection(materialKind,materialVariant,out stock,out size);
        static bool ResolveSpawnSelection(int materialKind,int materialVariant,out StockKind stock,out Vector3 size)
        {
            stock=StockKind.Timber;size=default;
            if(materialKind<0 || materialKind>11 || materialVariant<0 || materialVariant>2)return false;
            stock=materialKind==0?StockKind.Timber:materialKind==1?StockKind.Steel:materialKind==2?StockKind.Brick:materialKind==3?StockKind.Drywall:materialKind==4?StockKind.CementBag:materialKind==5?StockKind.Nail:materialKind==6?StockKind.WaterCan:materialKind==7?StockKind.Screw:materialKind==8?StockKind.AggregateBucket:materialKind==9?StockKind.SurveyStake:materialKind==10?StockKind.SheetSteel:StockKind.PaintPot;
            float length=materialVariant==0?.60f:materialVariant==1?1.20f:1.60f;
            size=materialKind==0?new Vector3(length,.055f,.135f):materialKind==1?new Vector3(length,.045f,.055f):materialKind==2?new Vector3(.20f,.065f,.10f):materialKind==3?new Vector3(1.20f,.0125f,.60f):materialKind==4?new Vector3(.45f,.16f,.30f):materialKind==5?new Vector3(.014f,.065f,.014f):materialKind==6?new Vector3(.26f,.26f,.50f):materialKind==7?new Vector3(.014f,.065f,.014f):materialKind==8?AggregateBucketSize:materialKind==9?StakeSize:materialKind==10?SheetSteelSize(materialVariant):PaintPotSize;
            if(stock==StockKind.CementBag)return Resources.Load<GameObject>("WorkshopModels/cement_bag/Mesh")!=null;
            if(stock==StockKind.WaterCan)return Resources.Load<GameObject>("WorkshopModels/watering_can_metal_01/Mesh")!=null;
            if(stock==StockKind.AggregateBucket || stock==StockKind.PaintPot)return Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh")!=null;
            return true;
        }
        const float SheetSteelThickness=.006f;
        static Vector3 SheetSteelSize(int variant)=>variant switch{
            0=>new(.65f,SheetSteelThickness,.45f),
            1=>new(1.20f,SheetSteelThickness,.60f),
            2=>new(1.80f,SheetSteelThickness,.90f),
            _=>Vector3.zero
        };
        static bool ValidSheetSteelSize(Vector3 size)
        {
            for(int variant=0;variant<3;variant++)if((size-SheetSteelSize(variant)).sqrMagnitude<.001f*.001f)return true;
            return false;
        }
        static bool IsSteelStock(StockKind kind)=>kind==StockKind.Steel || kind==StockKind.SheetSteel;
        void ClearSpawnGhost()
        {
            spawnGhostValid=false;
            if(spawnGhost){spawnGhost.SetActive(false);Destroy(spawnGhost);spawnGhost=null;}
            if(spawnGhostMaterial){Destroy(spawnGhostMaterial);spawnGhostMaterial=null;}
        }
        void CloseSpawnPalette()
        {
            spawnSelected=false;ClearSpawnGhost();CloseMenuUI();
        }
        void OpenSpawnPalette()
        {
            if(atTitle || IsMainMenuOpen())return;
            if(CrewGuest && !GuestPaletteReady){Tell("The host must grant Editor access before placing materials.");return;}
            if(held || leftHeld){Tell("Put down held items before placing material.");return;}
            if(CrewGuest){showSpawnTools=false;if(!CrewMaterialAllowed(materialKind,materialVariant)){materialKind=0;materialVariant=0;}}
            spawnSelected=false;ClearSpawnGhost();menuTab=21;
            workMenu.gameObject.SetActive(true);PlaceSpawnPalette();DrawMenuPage();
        }
        void PlaceSpawnPalette()
        {
            if(!SpawnPaletteOpen)return;
            if(!hardwareXR){PlaceMenuUI();return;}
            if(!leftTracked || !leftAnchor){workMenu.gameObject.SetActive(false);spawnSelected=false;ClearSpawnGhost();return;}
            var facing=Facing(eyes.rotation);
            workMenu.localScale=Vector3.one*MenuScale*.70f;
            workMenu.SetPositionAndRotation(leftAnchor.position+Vector3.up*.28f+facing*.08f,Quaternion.LookRotation(facing,Vector3.up));
            Physics.SyncTransforms();
        }
        void SelectSpawnMaterial(int kind,int variant)
        {
            if(CrewGuest && (!GuestPaletteReady || !CrewMaterialAllowed(kind,variant)))return;
            spawnGhostIsTool=false;spawnGhostOffset=Vector3.zero;materialKind=kind;materialVariant=variant;spawnSelected=SpawnSelection(out spawnGhostStock,out spawnGhostSize);
            ClearSpawnGhost();
            if(!spawnSelected){AlertMenu("Material model unavailable.");return;}
            spawnGhost=new GameObject("Material placement preview");
            if(spawnGhostStock==StockKind.WaterCan){
                if(!PlaceImported("watering_can_metal_01",spawnGhost.transform,Vector3.zero,spawnGhostSize,Quaternion.identity,out var waterBounds)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Water can model unavailable.");return;
                }
                spawnGhostSize=waterBounds.size;spawnGhostOffset=waterBounds.center;
            }else if(spawnGhostStock==StockKind.PaintPot){
                if(!PlaceImported("concrete_bucket",spawnGhost.transform,Vector3.zero,PaintPotSize,Quaternion.identity,out var fitted)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Paint pail model unavailable.");return;
                }
                spawnGhostOffset=fitted.center;
                var fill=PaintFillVisual(spawnGhost.transform,fitted,materialVariant);
                fill.localPosition=fitted.center+Vector3.up*fitted.size.y*.15f;
            }else if(spawnGhostStock==StockKind.AggregateBucket){
                if(!PlaceImported("concrete_bucket",spawnGhost.transform,Vector3.zero,AggregateBucketSize,Quaternion.identity,out var fitted)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Gravel bucket model unavailable.");return;
                }
                spawnGhostSize=fitted.size;spawnGhostOffset=fitted.center;
                AddAggregateMesh(spawnGhost.transform,fitted.center+Vector3.up*fitted.size.y*.23f,new(fitted.size.x*.61f,.043f,fitted.size.z*.61f));
            }else if(spawnGhostStock==StockKind.CementBag){
                if(!PlaceImported("cement_bag",spawnGhost.transform,Vector3.zero,spawnGhostSize,Quaternion.identity,out _,true)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Material model unavailable.");return;
                }
            }else if(spawnGhostStock==StockKind.SurveyStake){
                BuildSurveyStake(spawnGhost.transform,false);
            }else if(spawnGhostStock==StockKind.Nail || spawnGhostStock==StockKind.Screw){
                BuildLooseFastenerModel(spawnGhost.transform,spawnGhostStock,spawnGhostSize,false);
            }else{
                var shape=GameObject.CreatePrimitive(PrimitiveType.Cube);shape.transform.SetParent(spawnGhost.transform,false);shape.transform.localScale=spawnGhostSize;
                var collider=shape.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            }
            StyleSpawnGhost();
        }
        void SelectSpawnTool(ToolKind kind)
        {
            ClearSpawnGhost();spawnSelected=false;spawnGhostIsTool=true;spawnGhostTool=kind;
            if(CrewGuest){AlertMenu("The host places the shared tools.");return;}
            var tool=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Tool==kind);
            if(!tool || tool==held || tool==leftHeld || tool==peerSaw || !ToolVisualSpec(kind,out var model,out var center,out var size,out var angles)){
                AlertMenu("Put down the tool or choose an available one.");return;
            }
            spawnGhost=new GameObject("Tool placement preview");
            if(!PlaceImported(model,spawnGhost.transform,center,size,Quaternion.Euler(angles),out var fitted)){
                ClearSpawnGhost();AlertMenu("Tool model unavailable.");return;
            }
            spawnGhostSize=Vector3.Max(fitted.size,new Vector3(.035f,.035f,.035f));spawnGhostOffset=fitted.center;
            spawnSelected=true;StyleSpawnGhost();
        }
        void StyleSpawnGhost()
        {
            var shader=Shader.Find("Standard");
            if(!shader){spawnSelected=false;ClearSpawnGhost();return;}
            spawnGhostMaterial=new Material(shader);
            spawnGhostMaterial.SetFloat("_Mode",3);spawnGhostMaterial.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            spawnGhostMaterial.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);spawnGhostMaterial.SetInt("_ZWrite",0);
            spawnGhostMaterial.DisableKeyword("_ALPHATEST_ON");spawnGhostMaterial.EnableKeyword("_ALPHABLEND_ON");spawnGhostMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");spawnGhostMaterial.renderQueue=3000;
            foreach(var child in spawnGhost.GetComponentsInChildren<Transform>(true))child.gameObject.layer=2;
            foreach(var renderer in spawnGhost.GetComponentsInChildren<Renderer>(true))renderer.sharedMaterial=spawnGhostMaterial;
            spawnGhost.SetActive(false);
        }
        bool SpawnPlacement(RaycastHit? hit,out Vector3 position)
        {
            position=default;
            if(!spawnSelected || !hit.HasValue || (CrewGuest && (!GuestPaletteReady || spawnGhostIsTool || !CrewMaterialAllowed(materialKind,materialVariant))))return false;
            if(CrewGuest && (!rightTracked || (hit.Value.point-rightAnchor.position).sqrMagnitude>3.2f*3.2f))return false;
            if(!spawnGhostIsTool && (pieces.Count>=400 || ((spawnGhostStock==StockKind.WaterCan || spawnGhostStock==StockKind.AggregateBucket) && pieces.Count(p=>p.Stock==spawnGhostStock)>=4)))return false;
            if(!spawnGhostIsTool && spawnGhostStock==StockKind.SurveyStake &&
               (hit.Value.collider is not TerrainCollider || !OutdoorDigCentre(hit.Value.point) ||
                pieces.Count(s=>s.Stock==StockKind.SurveyStake)>=MaxSurveyStakes))return false;
            var existing=spawnGhostIsTool?tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Tool==spawnGhostTool):null;
            if(!CheckSpawnClearance(hit.Value,spawnGhostSize,eyes.position,CrewGuest?3.2f:UseDistance,existing,out position))return false;
            if(!spawnGhostIsTool && spawnGhostStock==StockKind.SurveyStake)position-=Vector3.up*.045f;
            return true;
        }
        bool CheckSpawnClearance(RaycastHit hit,Vector3 size,Vector3 actor,float reach,SiteObject existing,out Vector3 position,bool actorIsPeer=false)
        {
            position=default;
            if(!hit.collider || hit.collider==walker || hit.collider.transform.IsChildOf(workMenu) || hit.normal.y<.85f ||
               !FinitePoint(hit.point) || (hit.point-actor).sqrMagnitude>reach*reach || OverUncuredFooting(hit.point))return false;
            var support=hit.collider.attachedRigidbody;
            if(support && !support.isKinematic)return false;
            position=hit.point+Vector3.up*(size.y*.5f+.012f);
            float localRadius=actorIsPeer?1.25f:.55f,peerRadius=actorIsPeer?.55f:1.25f;
            bool nearLocal=(position-eyes.position).sqrMagnitude<localRadius*localRadius;
            bool nearPeer=hasPose && (position-peerHead).sqrMagnitude<peerRadius*peerRadius;
            if(!InSite(position) || nearLocal || nearPeer)return false;
            if(existing && (existing==held || existing==leftHeld || existing==peerSaw || hit.collider.transform.IsChildOf(existing.transform)))return false;
            Physics.SyncTransforms();
            int count=Physics.OverlapBoxNonAlloc(position,size*.5f,materialDeliveryHits,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count==materialDeliveryHits.Length)return false;
            for(int i=0;i<count;i++)if(!existing || !materialDeliveryHits[i].transform.IsChildOf(existing.transform))return false;
            return true;
        }
        void UpdateSpawnGhost(RaycastHit? hit)
        {
            if(!spawnSelected || !spawnGhost)return;
            bool isUI=hit.HasValue && hit.Value.collider.transform.IsChildOf(workMenu);
            spawnGhostValid=!isUI && SpawnPlacement(hit,out spawnGhostPosition);
            spawnGhost.SetActive(hit.HasValue && !isUI);
            if(hit.HasValue && !isUI)spawnGhost.transform.position=(spawnGhostValid?spawnGhostPosition:
                hit.Value.point+Vector3.up*(spawnGhostSize.y*.5f+.012f))-spawnGhostOffset;
            spawnGhostMaterial.color=spawnGhostValid?new Color(.18f,.64f,1f,.42f):new Color(1f,.22f,.18f,.42f);
        }
        void CommitSpawnGhost(RaycastHit? hit)
        {
            if(!spawnGhostValid || !SpawnPlacement(hit,out var position))return;
            if(CrewGuest){
                if(!Send(new Packet{kind="edit",tool="materialPlace",version=3,epoch=crewEpoch,revision=replicaRevision,stock=materialKind,variant=materialVariant,point=hit.Value.point})){
                    AlertMenu("Connection busy. Try placing that again.");return;
                }
                CloseSpawnPalette();return;
            }
            if(spawnGhostIsTool){
                var tool=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Tool==spawnGhostTool);
                if(!tool || tool==held || tool==leftHeld || tool==peerSaw)return;
                tool.Body.isKinematic=true;tool.Body.detectCollisions=true;
                tool.transform.SetPositionAndRotation(position-spawnGhostOffset,Quaternion.identity);
                tool.HomePosition=tool.transform.position;tool.HomeRotation=tool.transform.rotation;tool.gameObject.SetActive(true);
                crewRevision++;
            }else{
                var item=Spawn(spawnGhostStock,spawnGhostSize,position,Quaternion.identity);
                if(item.Stock==StockKind.PaintPot){item.PaintColour=materialVariant;RefreshPaintPot(item);}
            }
            CloseSpawnPalette();
        }
        readonly Collider[] materialDeliveryHits=new Collider[64];
        Vector3 supplyPosition;
        bool HandNearRack(Transform anchor)
        {
            if(!anchor)return false;
            int count=Physics.OverlapSphereNonAlloc(anchor.position,.14f,nearGrabColliders,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)if(nearGrabColliders[i].GetComponent<RackPickup>())return true;
            return false;
        }
        bool TryRackGrab(Transform anchor,RaycastHit? hit,ref SiteObject slot)
        {
            RackPickup pickup=null;
            if(hardwareXR){
                int count=Physics.OverlapSphereNonAlloc(anchor.position,.14f,nearGrabColliders,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++){var candidate=nearGrabColliders[i].GetComponent<RackPickup>();if(candidate){pickup=candidate;break;}}
            } else if(hit.HasValue)pickup=hit.Value.collider.GetComponent<RackPickup>();
            if(!pickup)return false;
            if(CrewGuest){RequestGuestRack(pickup,anchor,object.ReferenceEquals(anchor,leftAnchor));return true;}
            if(pieces.Count>=400){Tell("This world has reached its 400-piece limit.");return true;}
            var item=Spawn(pickup.Stock,pickup.Size,anchor.position,Quaternion.Euler(0,90,0));
            Take(item,ref slot);Step("Supply");Feedback(.20f);return true;
        }
        void OpenSupply(StockKind kind,Vector3 pos)
        {
            // Compare horizontal positions; physical player height and slope do
            // not incorrectly hide the station when standing next to it.
            var distance=eyes.position-pos; distance.y=0;
            if(distance.sqrMagnitude>2.9f*2.9f)
            { Tell("Move closer to the supply rack to place an order."); return; }
            CloseSupply();
            supplyPosition=pos;
            var timber=kind==StockKind.Timber;
            supplyMenu.Add(BuildSupplyPanelUI(kind,pos,length=>
            {
                Vector3 pad=timber?dropRack:new Vector3(1.55f,1.35f,3.03f);
                SpawnPieces(kind,new Vector3(length,timber ? .055f : .045f,timber ? .135f : .055f),1,pad);
                CloseSupply();
            }));
        }
        void CloseSupply()
        {
            foreach(var b in supplyMenu) { if(b) { b.SetActive(false); Destroy(b); } }
            supplyMenu.Clear();
        }
        void SpawnPieces(StockKind kind, Vector3 size,int count,Vector3 at)
        {
            if(pieces.Count+count>400){Tell("This world has reached its 400-piece limit.");return;}
            var height=at.y;
            // Successive orders stack rather than spawning into another body.
            foreach(var item in pieces)
            {
                var delta=item.transform.position-at;delta.y=0;
                if(delta.sqrMagnitude<.32f*.32f)
                    height=Mathf.Max(height,item.transform.position.y+item.Extents.y*.5f+size.y*.5f+.03f);
            }
            if(height>2.0f){Tell("Clear the delivery area before ordering more material.");return;}
            at.y=height;
            for(int i=0;i<count;i++)Spawn(kind,size,at+Vector3.up*i*(size.y+.025f),Quaternion.identity);
            Tell(kind+" delivered.");Step("Supply");
        }
        SiteObject Spawn(StockKind stock,Vector3 size,Vector3 p,Quaternion r,string id=null)
        {
            var o=new GameObject(stock.ToString());
            o.transform.SetPositionAndRotation(p,r);
            var x=o.AddComponent<SiteObject>();
            x.Stock=stock;x.Extents=size;x.Id=id??Guid.NewGuid().ToString("N");
            x.InspectionLabel=stock+"   /   "+size.x.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" m";
            GameObject shape=null;
            if(stock==StockKind.CementBag){
                if(!PlaceImported("cement_bag",o.transform,Vector3.zero,size,Quaternion.identity,out var fitted,true)){
                    Destroy(o);throw new InvalidOperationException("The licensed cement-bag mesh is unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=fitted.center;box.size=fitted.size;x.SupplyUnits=1;
            }else if(stock==StockKind.WaterCan){
                if(!PlaceImported("watering_can_metal_01",o.transform,Vector3.zero,size,Quaternion.identity,out var waterFit)){
                    Destroy(o);throw new InvalidOperationException("The licensed watering-can mesh is unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=waterFit.center;box.size=waterFit.size;x.SupplyUnits=4;
            }else if(stock==StockKind.PaintPot){
                if(!PlaceImported("concrete_bucket",o.transform,Vector3.zero,PaintPotSize,Quaternion.identity,out var paintFit)){
                    Destroy(o);throw new InvalidOperationException("Licensed paint pail mesh unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=paintFit.center;box.size=paintFit.size;
                x.SupplyUnits=PaintPotCapacity;x.PaintFill=PaintFillVisual(o.transform,paintFit,0);RefreshPaintPot(x);
            }else if(stock==StockKind.AggregateBucket){
                if(!PlaceImported("concrete_bucket",o.transform,Vector3.zero,AggregateBucketSize,Quaternion.identity,out var bucketFit)){
                    Destroy(o);throw new InvalidOperationException("Licensed gravel bucket is unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=bucketFit.center;box.size=bucketFit.size;
                x.SupplyUnits=AggregateBucketCapacity;
                x.Extents=AggregateBucketSize;
                x.AggregateFill=AddAggregateMesh(o.transform,bucketFit.center,new(bucketFit.size.x*.61f,.043f,bucketFit.size.z*.61f));
                RefreshAggregateFill(x);
            }else if(stock==StockKind.SheetSteel){
                shape=Box("Sheet steel",Vector3.zero,size,steel,o.transform);
                shape.GetComponent<Collider>().contactOffset=.0015f;
            }else if(stock==StockKind.SurveyStake){
                BuildSurveyStake(o.transform,true);
            }else if(stock==StockKind.GravelPatch){
                var box=o.AddComponent<BoxCollider>();box.size=size;
                AddAggregateMesh(o.transform,Vector3.zero,size);
            }else if(stock==StockKind.Nail || stock==StockKind.Screw){
                BuildLooseFastenerModel(o.transform,stock,size,true);
            }else shape=Box(stock+" mesh",Vector3.zero,size,stock==StockKind.Timber?wood:stock==StockKind.Steel?steel:stock==StockKind.Concrete?concrete:stock==StockKind.Drywall?porcelain:brick,o.transform);
            if(stock==StockKind.Timber)FitStockGrain(shape,size,x.Id);
            x.Body=o.AddComponent<Rigidbody>();
            x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*(stock==StockKind.Timber?540:stock==StockKind.Steel?4900:stock==StockKind.Drywall?800:1700),.08f,50);
            if(stock==StockKind.WaterCan)x.Body.mass=4f;
            if(stock==StockKind.SheetSteel)x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*7800f,1f,35f);
            if(stock==StockKind.AggregateBucket)x.Body.mass=8f;
            if(stock==StockKind.PaintPot)x.Body.mass=3f;
            x.Body.interpolation=RigidbodyInterpolation.Interpolate;
            x.Body.maxAngularVelocity=16f;
            x.Body.solverIterations=9;
            x.Body.solverVelocityIterations=3;
            x.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            if(stock==StockKind.Concrete || stock==StockKind.GravelPatch || stock==StockKind.SurveyStake)x.Body.isKinematic=true;
            pieces.Add(x);crewRevision++; return x;
        }
        void BuildLooseFastenerModel(Transform root,StockKind kind,Vector3 size,bool collision)
        {
            bool screw=kind==StockKind.Screw;
            Box(screw?"Screw shaft":"Nail shaft",Vector3.down*.002f,new Vector3(.006f,size.y-.004f,.006f),steel,root,collision);
            Box(screw?"Screw head":"Nail head",Vector3.up*(size.y*.5f-.002f),new Vector3(.014f,.004f,.014f),steel,root,false);
            if(!screw)return;
            Box("Driver recess",Vector3.up*(size.y*.5f+.0002f),new Vector3(.009f,.0005f,.002f),dark,root,false);
        }

        void AddMark(SiteObject o,Vector3 local)
        {
            if(!o.MarkBatch)
            {
                var markRoot = new GameObject("Graphite markings");
                markRoot.transform.SetParent(o.transform,false);
                o.MarkBatch=markRoot.AddComponent<GraphiteMarkBatch>();
                o.MarkBatch.Initialize(dark,o.Extents);
            }
            crewRevision++;o.Marks.Add(local);
            o.MarkBatch.Add(local);
        }
        sealed class SawProgress { public SiteObject Target; public Vector3 LastLocal; public float CutX,Travel; public int Direction,Reversals; public void Reset(){Target=null;Travel=0;Direction=0;Reversals=0;} }
        readonly SawProgress localSawProgress=new(), peerSawProgress=new();
        void ResetSawContact()=>localSawProgress.Reset();
        void UpdatePhysicalSaw(SiteObject saw,SawProgress progress=null)
        {
            progress??=localSawProgress;
            if(CrewGuest || !saw || !saw.IsTool || saw.Tool!=ToolKind.HandSaw){progress.Reset();return;}
            var blade=saw.GetComponent<BoxCollider>();if(!blade){progress.Reset();return;}
            Vector3 center=saw.transform.TransformPoint(blade.center);SiteObject contact=null;Vector3 contactLocal=default;
            foreach(var item in pieces){
                if(item.Stock!=StockKind.Timber || item==saw || !item.gameObject.activeInHierarchy)continue;
                if(Mathf.Abs(Vector3.Dot(saw.transform.right,item.transform.right))>.60f)continue;
                for(int sample=-1;sample<=1;sample++){
                    var p=item.transform.InverseTransformPoint(center+saw.transform.right*(blade.size.x*(sample*.35f)));
                    var half=item.Extents*.5f;
                    if(Mathf.Abs(p.x)>half.x-.07f || Mathf.Abs(p.y)>half.y+.04f || Mathf.Abs(p.z)>half.z+.04f)continue;
                    contact=item;contactLocal=p;break;
                }
                if(contact)break;
            }
            if(!contact){progress.Reset();return;}
            var position=contact.transform.InverseTransformPoint(center);
            if(progress.Target!=contact || Mathf.Abs(contactLocal.x-progress.CutX)>.055f){
                progress.Reset();progress.Target=contact;progress.LastLocal=position;progress.CutX=contactLocal.x;return;
            }
            var delta=contact.transform.TransformVector(position-progress.LastLocal);progress.LastLocal=position;
            float distance=Vector3.Dot(delta,saw.transform.right);
            if(Mathf.Abs(distance)>.20f){progress.Reset();return;}
            if(Mathf.Abs(distance)<.008f)return;
            int sign=distance>0?1:-1;
            if(progress.Direction!=0 && progress.Direction!=sign)progress.Reversals++;
            progress.Direction=sign;progress.Travel+=Mathf.Abs(distance);
            if(progress.Travel<.35f || progress.Reversals<2)return;
            var point=contact.transform.TransformPoint(new Vector3(progress.CutX,contactLocal.y,contactLocal.z));
            if(leftHeld==contact)Release(ref leftHeld);if(held==contact)Release(ref held);
            if(progress==peerSawProgress && contact==peerRackItem)DropPeerRack();
            progress.Reset();Cut(contact,point);
        }
        void BenchCut()
        {
            var fence=SawFencePoint;
            var candidate=pieces.Where(p=>p.Stock==StockKind.Timber&&p!=held&&p!=leftHeld)
                .Select(p=>(Piece:p,Point:p.GetComponentInChildren<Collider>().ClosestPoint(fence)))
                .Where(p=>Vector3.Distance(p.Point,fence)<.17f)
                .OrderBy(p=>Vector3.Distance(p.Point,fence)).FirstOrDefault();
            if(!candidate.Piece){Tell("Put loose timber across the saw fence first.");return;}
            Cut(candidate.Piece,candidate.Point);
        }
        void Cut(SiteObject target,Vector3 worldPoint)
        {
            if(joints.Any(j=>j.A==target.Id||j.B==target.Id)){Tell("Cut loose timber before joining it.");return;}
            if(placedNails.Values.Any(n=>n.Board==target)){Tell("Remove fasteners before cutting this board.");return;}
            if(pieces.Count>=400){Tell("Cut would exceed the piece limit.");return;}
            var x=target.transform.InverseTransformPoint(worldPoint).x;
            if(!CutGeometry.Split(target.Extents.x,x,out var al,out var bl,out var av,out var bv))
            {Tell("Aim at the side or top away from either end.");return;}
            var size=target.Extents;
            var r=target.transform.rotation;
            var a=Spawn(target.Stock,new(al,size.y,size.z),target.transform.TransformPoint(new(av-.004f,0,0)),r);
            var b=Spawn(target.Stock,new(bl,size.y,size.z),target.transform.TransformPoint(new(bv+.004f,0,0)),r);
            a.WasCut=b.WasCut=true;
            a.InspectionLabel+="   /   cut";b.InspectionLabel+="   /   cut";
            foreach(var m in target.Marks)
            {
                bool isLeft=m.x<x;
                AddMark(isLeft?a:b,new(m.x-(isLeft?av:bv),m.y,m.z));
            }
            foreach(var mark in target.FastenerTargets){
                bool isLeft=mark.x<x;var piece=isLeft?a:b;
                piece.FastenerTargets.Add(new Vector3(mark.x-(isLeft?av:bv),mark.y,mark.z));
            }
            TransferCutPaint(target,a,b,x,av,bv);
            TransferCutIncisions(target,a,b,av,bv);
            a.Body.linearVelocity=target.Body.linearVelocity;b.Body.linearVelocity=target.Body.linearVelocity;
            target.gameObject.SetActive(false);pieces.Remove(target);Destroy(target.gameObject);
            Tell(target.Stock==StockKind.Drywall?"Plasterboard snapped into two pieces.":"Timber cut into two pieces.");Step("Cut");Feedback(.38f);
        }
        SiteObject pencilStrokeBoard;
        readonly List<Vector3> pencilStroke=new();
        Vector3 pencilStrokeNormal;
        float pencilStrokeTime;

        void ResetPencilStroke(){pencilStroke.Clear();pencilStrokeBoard=null;}
        void TrackPencilStroke(SiteObject board,Vector3 point)
        {
            var normal=NailFaceNormal(board,point);
            if(normal==Vector3.zero){ResetPencilStroke();return;}
            if(pencilStrokeBoard!=board || pencilStrokeNormal!=normal || Time.unscaledTime-pencilStrokeTime>.6f ||
               pencilStroke.Count>=56 || (pencilStroke.Count>0 && Vector3.Distance(pencilStroke[^1],point)>.055f)){
                ResetPencilStroke();pencilStrokeBoard=board;pencilStrokeNormal=normal;
            }
            pencilStrokeTime=Time.unscaledTime;pencilStroke.Add(point);
            if(board.FastenerTargets.Count>=100 || !TryPencilCircle(pencilStroke,normal,out var center))return;
            if(!board.FastenerTargets.Any(p=>(p-center).sqrMagnitude<.012f*.012f)){
                // Keep this assist invisible: only the graphite that the player drew is rendered.
                board.FastenerTargets.Add(center);crewRevision++;Feedback(.12f);
            }
            ResetPencilStroke();
        }
        static bool TryPencilCircle(IReadOnlyList<Vector3> points,Vector3 normal,out Vector3 center)
        {
            center=default;
            int count=points.Count;
            if(count<9 || (points[0]-points[count-1]).sqrMagnitude>.013f*.013f)return false;
            var tangent=Vector3.Cross(normal,Mathf.Abs(normal.y)>.5f?Vector3.forward:Vector3.up);
            var bitangent=Vector3.Cross(normal,tangent);
            float minX=float.PositiveInfinity,minY=float.PositiveInfinity,maxX=float.NegativeInfinity,maxY=float.NegativeInfinity;
            foreach(var p in points){
                float x=Vector3.Dot(p,tangent),y=Vector3.Dot(p,bitangent);
                minX=Mathf.Min(minX,x);minY=Mathf.Min(minY,y);maxX=Mathf.Max(maxX,x);maxY=Mathf.Max(maxY,y);
            }
            float width=maxX-minX,height=maxY-minY,radius=(width+height)*.25f;
            if(radius<.014f || radius>.060f || Mathf.Min(width,height)<Mathf.Max(width,height)*.59f)return false;
            var origin=tangent*((minX+maxX)*.5f)+bitangent*((minY+maxY)*.5f)+normal*Vector3.Dot(points[0],normal);
            float turn=0,travel=0;Vector3 previous=Vector3.zero;
            foreach(var p in points){
                var delta=p-origin;
                if(Mathf.Abs(Vector3.Dot(delta,normal))>.007f)return false;
                float length=delta.magnitude;
                if(length<radius*.59f || length>radius*1.42f)return false;
                if(travel>0 || previous!=Vector3.zero){
                    float angle=Vector3.SignedAngle(previous,delta,normal);
                    if(Mathf.Abs(angle)>80)return false;
                    turn+=angle;travel+=Mathf.Abs(angle);
                }
                previous=delta;
            }
            if(Mathf.Abs(turn)<295 || Mathf.Abs(turn)>415 || travel-Mathf.Abs(turn)>55)return false;
            center=origin;return true;
        }

        sealed class PlacedNail { public SiteObject Nail,Board; public Vector3 LocalPoint,LocalNormal; public int Strikes; public float DriveProgress; }
        readonly Dictionary<string,PlacedNail> placedNails=new();
        Vector3 lastHammerHead; bool hammerHeadKnown; float nextHammerStrike;
        Vector3 NailFaceNormal(SiteObject board,Vector3 local)
        {
            var h=board.Extents*.5f;
            float dx=Mathf.Abs(Mathf.Abs(local.x)-h.x),dy=Mathf.Abs(Mathf.Abs(local.y)-h.y),dz=Mathf.Abs(Mathf.Abs(local.z)-h.z);
            float closest=Mathf.Min(dx,Mathf.Min(dy,dz));if(closest>.012f)return Vector3.zero;
            return closest==dx?new Vector3(Mathf.Sign(local.x),0,0):closest==dy?new Vector3(0,Mathf.Sign(local.y),0):new Vector3(0,0,Mathf.Sign(local.z));
        }
        void UpdatePlacedNailPose(PlacedNail nail)
        {
            var normal=nail.Board.transform.TransformDirection(nail.LocalNormal).normalized;
            var mark=nail.Board.transform.TransformPoint(nail.LocalPoint);
            nail.Nail.transform.SetPositionAndRotation(mark+normal*(.030f-(nail.Nail.Stock==StockKind.Screw?nail.DriveProgress*.061f:nail.Strikes*.020f)),Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.AngleAxis(nail.DriveProgress*720f,Vector3.up));
        }
        bool TrySeatHeldNail(ref SiteObject slot)
        {
            var nail=slot;if(!nail || nail.IsTool || (nail.Stock!=StockKind.Nail && nail.Stock!=StockKind.Screw) || placedNails.ContainsKey(nail.Id))return false;
            var tip=nail.transform.position-nail.transform.up*(nail.Extents.y*.5f);
            SiteObject best=null;Vector3 bestPoint=default,bestNormal=default;float nearest=.035f*.035f;
            foreach(var board in pieces){
                if(board.Stock!=StockKind.Timber || board==nail || TouchesUncured(board))continue;
                var marks=board.FastenerTargets.Any(center=>(board.transform.TransformPoint(center)-tip).sqrMagnitude<.035f*.035f)
                    ?board.FastenerTargets:board.Marks;
                foreach(var mark in marks){
                    var normal=NailFaceNormal(board,mark);if(normal==Vector3.zero)continue;
                    float d=(board.transform.TransformPoint(mark)-tip).sqrMagnitude;
                    if(d>=nearest || placedNails.Values.Any(n=>n.Board==board && (n.LocalPoint-mark).sqrMagnitude<.018f*.018f))continue;
                    nearest=d;best=board;bestPoint=mark;bestNormal=normal;
                }
            }
            if(!best)return false;
            Release(ref slot);nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
            var placed=new PlacedNail{Nail=nail,Board=best,LocalPoint=bestPoint,LocalNormal=bestNormal};
            placedNails.Add(nail.Id,placed);UpdatePlacedNailPose(placed);crewRevision++;Feedback(.12f);return true;
        }
        SiteObject NailBacking(PlacedNail nail)=>FindFastenerBacking(nail.Board,nail.LocalPoint,nail.LocalNormal,nail.Nail.Stock==StockKind.Screw,nail.Nail.Extents.y);
        SiteObject FindFastenerBacking(SiteObject a,Vector3 point,Vector3 normal,bool precise,float length)
        {
            if(!a || TouchesUncured(a))return null;
            var h=a.Extents*.5f;float thickness=2*(Mathf.Abs(normal.x)*h.x+Mathf.Abs(normal.y)*h.y+Mathf.Abs(normal.z)*h.z);
            if(precise && thickness>length-.006f)return null;
            var underside=a.transform.TransformPoint(point-normal*(thickness+(precise?-.002f:.003f)));
            foreach(var b in pieces){
                if(b==a || b.Stock!=StockKind.Timber || TouchesUncured(b) || joints.Any(j=>(j.A==a.Id&&j.B==b.Id)||(j.A==b.Id&&j.B==a.Id)))continue;
                var collider=b.GetComponentInChildren<Collider>();if(!collider || !collider.enabled)continue;
                float tolerance=precise?.009f:.025f;
                if((collider.ClosestPoint(underside)-underside).sqrMagnitude<tolerance*tolerance)return b;
            }
            return null;
        }
        void UpdatePhysicalNails(SiteObject right,SiteObject left)
        {
            if(CrewGuest){hammerHeadKnown=false;return;}
            TrySeatHeldNail(ref held);TrySeatHeldNail(ref leftHeld);
            foreach(var entry in placedNails.Values)if(entry.Board && entry.Nail)UpdatePlacedNailPose(entry);
            var hammer=right && right.IsTool && right.Tool==ToolKind.Hammer?right:left && left.IsTool && left.Tool==ToolKind.Hammer?left:null;
            var box=hammer?hammer.GetComponent<BoxCollider>():null;
            if(!box){hammerHeadKnown=false;return;}
            var head=hammer.transform.TransformPoint(box.center+Vector3.up*(box.size.y*.43f));
            if(!hammerHeadKnown){lastHammerHead=head;hammerHeadKnown=true;return;}
            var previous=lastHammerHead;lastHammerHead=head;
            if(Time.unscaledTime<nextHammerStrike)return;
            foreach(var nail in placedNails.Values){
                if(!nail.Board || !nail.Nail || nail.Nail.Stock!=StockKind.Nail || nail.Strikes>=3)continue;
                var axis=nail.Board.transform.TransformDirection(nail.LocalNormal).normalized;
                var nailHead=nail.Nail.transform.position+axis*(nail.Nail.Extents.y*.5f);
                var delta=head-previous;
                if((head-nailHead).sqrMagnitude>.055f*.055f || (previous-nailHead).sqrMagnitude<.055f*.055f ||
                    delta.sqrMagnitude>.45f*.45f || Vector3.Dot(delta,-axis)<.012f)continue;
                var backing=NailBacking(nail);if(!backing || joints.Count>=2000)continue;
                nail.Strikes++;UpdatePlacedNailPose(nail);crewRevision++;nextHammerStrike=Time.unscaledTime+.15f;Feedback(.30f);
                if(nail.Strikes==3){Link(nail.Board,backing);Tell("Timber fastened.");}
                return;
            }
        }
        bool TryApplyNailer(SiteObject tool)
        {
            if(CrewGuest || !tool || !tool.IsTool || tool.Tool!=ToolKind.NailGun ||
               !tool.PaletteManaged || pieces.Count>=400 || joints.Count>=2000)return false;
            var box=tool.GetComponent<BoxCollider>();if(!box)return false;
            var nose=tool.transform.TransformPoint(box.center+new Vector3(0,box.size.y*.40f,box.size.z*.5f));
            var size=new Vector3(.014f,.065f,.014f);
            SiteObject best=null,backing=null;Vector3 bestPoint=default,bestNormal=default;
            float nearest=.032f*.032f;
            foreach(var board in pieces){
                if(!board || board.Stock!=StockKind.Timber || board==held || board==leftHeld)continue;
                var localNose=board.transform.InverseTransformPoint(nose);
                bool circleNear=board.FastenerTargets.Any(m=>(m-localNose).sqrMagnitude<.032f*.032f);
                foreach(var mark in circleNear?board.FastenerTargets:board.Marks){
                    float distance=(localNose-mark).sqrMagnitude;if(distance>=nearest)continue;
                    var normal=NailFaceNormal(board,mark);if(normal==Vector3.zero)continue;
                    var axis=board.transform.TransformDirection(normal);
                    var offset=localNose-mark;
                    if(Vector3.Dot(tool.transform.forward,-axis)<.91f || Vector3.Dot(offset,normal)<-.005f ||
                        Vector3.Dot(offset,normal)>.017f || placedNails.Values.Any(n=>n.Board==board && (n.LocalPoint-mark).sqrMagnitude<.016f*.016f))continue;
                    var other=FindFastenerBacking(board,mark,normal,true,size.y);if(!other)continue;
                    best=board;backing=other;bestPoint=mark;bestNormal=normal;nearest=distance;
                }
            }
            if(!best)return false;
            var nail=Spawn(StockKind.Nail,size,best.transform.TransformPoint(bestPoint),Quaternion.identity);
            nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
            var placed=new PlacedNail{Nail=nail,Board=best,LocalPoint=bestPoint,LocalNormal=bestNormal,Strikes=3};
            placedNails.Add(nail.Id,placed);UpdatePlacedNailPose(placed);
            Link(best,backing);Feedback(.38f);
            return true;
        }
        void UpdatePhysicalScrews(SiteObject drill,bool powered,float dt)
        {
            if(CrewGuest || !powered || dt<=0 || !drill || !drill.IsTool || drill.Tool!=ToolKind.Drill)return;
            var box=drill.GetComponent<BoxCollider>();if(!box)return;
            var bit=drill.transform.TransformPoint(box.center+Vector3.forward*(box.size.z*.50f));
            var best=FindScrewContact(bit,drill.transform.forward,out var backing);
            ApplyScrewProgress(best,backing,Mathf.Min(.05f,dt)/ScrewDriveSeconds);
        }

        PlacedNail FindScrewContact(Vector3 bit,Vector3 direction,out SiteObject backing)
        {
            PlacedNail best=null;backing=null;float nearest=.020f*.020f;
            foreach(var entry in placedNails.Values){
                if(!entry.Board || !entry.Nail || entry.Nail.Stock!=StockKind.Screw || entry.DriveProgress>=1)continue;
                var axis=entry.Board.transform.TransformDirection(entry.LocalNormal).normalized;
                if(Vector3.Dot(direction,-axis)<.94f)continue;
                var head=entry.Nail.transform.position+axis*(entry.Nail.Extents.y*.5f);
                float distance=(bit-head).sqrMagnitude;
                if(distance>=nearest || Vector3.Dot(bit-head,axis)<-.006f)continue;
                var supports=NailBacking(entry);if(!supports)continue;
                best=entry;backing=supports;nearest=distance;
            }
            return best;
        }
        void ApplyScrewProgress(PlacedNail screw,SiteObject backing,float amount)
        {
            if(screw==null || !backing || joints.Count>=2000 || !float.IsFinite(amount))return;
            float progress=Mathf.Clamp01(screw.DriveProgress+amount);
            if(Mathf.Abs(progress-screw.DriveProgress)<.00001f)return;
            screw.DriveProgress=progress;UpdatePlacedNailPose(screw);crewRevision++;
            if(screw.DriveProgress>=1){
                screw.Strikes=3;Link(screw.Board,backing);Tell("Timber screwed together.");Feedback(.35f);
            }
        }

        SiteObject manualDriver;
        PlacedNail manualScrew;
        Vector3 manualLastRoll;
        static float ManualScrewProgress(float clockwiseDegrees)
        {
            if(!float.IsFinite(clockwiseDegrees) || Mathf.Abs(clockwiseDegrees)<.13f || Mathf.Abs(clockwiseDegrees)>34f)return 0;
            return clockwiseDegrees/720f;
        }
        void ResetManualScrewdriver(){manualDriver=null;manualScrew=null;}
        void UpdateManualScrewdriver(SiteObject tool)
        {
            if(CrewGuest || !tool || !tool.IsTool || tool.Tool!=ToolKind.Screwdriver || !tool.HasScrewdriverTip){
                ResetManualScrewdriver();return;
            }
            var axis=tool.transform.TransformDirection(tool.ScrewdriverAxis);
            var tip=tool.transform.TransformPoint(tool.ScrewdriverTip);
            var screw=FindScrewContact(tip,axis,out var backing);
            if(screw==null){ResetManualScrewdriver();return;}
            var roll=tool.transform.right;
            if(tool!=manualDriver || screw!=manualScrew){
                manualDriver=tool;manualScrew=screw;manualLastRoll=roll;return;
            }
            float step=-Vector3.SignedAngle(Vector3.ProjectOnPlane(manualLastRoll,axis),roll,axis);
            manualLastRoll=roll;
            ApplyScrewProgress(screw,backing,ManualScrewProgress(step));
        }

        SiteObject weldA,weldB;
        float weldContactSeconds;
        GameObject weldContactGlow;
        static float AccumulateWeldContact(float current,float dt,bool samePair,bool powered)
        {
            if(!powered || !float.IsFinite(dt) || dt<=0)return 0;
            return (samePair?current:0)+Mathf.Min(dt,.05f);
        }
        void ResetWeldContact()
        {
            weldA=weldB=null;weldContactSeconds=0;
            if(weldContactGlow)weldContactGlow.SetActive(false);
        }
        bool WeldableSteel(SiteObject o)=>o && !o.IsTool && IsSteelStock(o.Stock) && o.gameObject.activeInHierarchy && !TouchesUncured(o);
        void UpdatePhysicalWeld(SiteObject tool,bool powered,float dt)
        {
            if(CrewGuest || !powered || !tool || !tool.IsTool || tool.Tool!=ToolKind.Welder ||
               !tool.WorkingTip || joints.Count>=2000){ResetWeldContact();return;}
            var tip=tool.WorkingTip.position;
            if(!FinitePoint(tip) || !InSite(tip)){ResetWeldContact();return;}
            SiteObject first=null,second=null;
            Vector3 firstPoint=default,secondPoint=default;
            float aDistance=.060f*.060f,bDistance=.068f*.068f;
            foreach(var p in pieces){
                if(!WeldableSteel(p))continue;
                var collider=p.GetComponentInChildren<Collider>();if(!collider || !collider.enabled)continue;
                var point=collider.ClosestPoint(tip);
                float distance=(point-tip).sqrMagnitude;
                if(distance<aDistance){
                    if(first){second=first;secondPoint=firstPoint;bDistance=aDistance;}
                    first=p;firstPoint=point;aDistance=distance;
                }else if(distance<bDistance){second=p;secondPoint=point;bDistance=distance;}
            }
            if(!first || !second || (firstPoint-secondPoint).sqrMagnitude>.025f*.025f ||
               joints.Any(j=>(j.A==first.Id&&j.B==second.Id)||(j.A==second.Id&&j.B==first.Id))){
                ResetWeldContact();return;
            }
            var seam=(firstPoint+secondPoint)*.5f;
            bool same=(first==weldA && second==weldB)||(first==weldB && second==weldA);
            weldContactSeconds=AccumulateWeldContact(weldContactSeconds,dt,same,true);weldA=first;weldB=second;
            if(!weldContactGlow){
                var metal=Mat(new Color(.95f,.44f,.10f),.10f);
                metal.EnableKeyword("_EMISSION");metal.SetColor("_EmissionColor",new Color(.35f,.13f,.02f));
                weldContactGlow=Box("Weld contact glow",seam,new(.014f,.014f,.014f),metal,null,false);
                var c=weldContactGlow.GetComponent<Collider>();if(c)c.enabled=false;
            }
            weldContactGlow.transform.position=seam;weldContactGlow.SetActive(true);
            if(weldContactSeconds<.72f)return;
            Link(first,second);ResetWeldContact();Feedback(.44f);Tell("Steel joined.");
        }
        void JoinNear(SiteObject a)
        {
            if(joints.Count>=2000){Tell("This site has reached its joint limit.");return;}
            if(TouchesUncured(a)){Tell("Wait for the footing to cure before fastening stock here.");return;}
            var ca=a.GetComponentInChildren<Collider>();
            SiteObject best=null;float gap=.10f;
            foreach(var b in pieces)
            {
                if(b==a||b.Stock!=a.Stock||b==held||b==leftHeld||joints.Any(j=>(j.A==a.Id&&j.B==b.Id)||(j.A==b.Id&&j.B==a.Id)))continue;
                var cb=b.GetComponentInChildren<Collider>();
                var p=ca.ClosestPoint(cb.bounds.center);
                var q=cb.ClosestPoint(p);
                var dist=Vector3.Distance(ca.ClosestPoint(q),q);
                if(dist<gap){gap=dist;best=b;}
            }
            if(!best){Tell("Move another matching piece beside this one first.");return;}
            if(TouchesUncured(best)){Tell("Wait for the footing to cure before fastening stock here.");return;}
            Link(a,best);Feedback(.45f);
            Tell(a.Stock==StockKind.Steel?"Steel joined.":a.Stock==StockKind.Brick?"Brick joint placed.":"Timber fastened.");
            if(a.Stock==StockKind.Timber)Step("Join");
        }
        void Link(SiteObject a,SiteObject b)
        {
            var j=a.gameObject.AddComponent<FixedJoint>();j.connectedBody=b.Body;
            j.breakForce=float.PositiveInfinity;j.breakTorque=float.PositiveInfinity;
            crewRevision++;j.enableCollision=false;joints.Add(new JointData{A=a.Id,B=b.Id});
        }
        SiteObject digShovel;
        bool digArmed,haveDigSample;
        float digPreviousGap,digRaisedY,nextBladeDig;
        Vector3 digPreviousEdge;
        void ResetShovelStroke()
        {
            digShovel=null;digArmed=haveDigSample=false;
        }
        static bool OutdoorDigCentre(Vector3 point)=>!(point.z>-.3f && point.z<7.4f && Mathf.Abs(point.x)<4.4f);
        static bool ShovelCrossesSurface(float previousGap,float gap,float drop,float travel,float bladeDown)
        {
            return previousGap>.024f && gap<=.024f && gap>=-.22f && drop>=.105f &&
                   travel<=.32f && bladeDown>=.66f;
        }
        bool UpdateShovelStroke(SiteObject shovel)
        {
            if(CrewGuest || !shovel || !shovel.IsTool || shovel.Tool!=ToolKind.Shovel || soil==null){
                ResetShovelStroke();return false;
            }
            var model=shovel.GetComponent<BoxCollider>();
            if(!model){ResetShovelStroke();return false;}
            // The fitted spade is lengthwise on local Y; its blade is the lower end.
            var edge=shovel.transform.TransformPoint(model.center-Vector3.up*(model.size.y*.48f));
            float bladeDown=Vector3.Dot(-shovel.transform.up,Vector3.down);
            if(!FinitePoint(edge) || !InSite(edge) || !OutdoorDigCentre(edge) || bladeDown<.66f){
                ResetShovelStroke();return false;
            }
            // Preserve the old excavation replay exactly. Reject a new blade strike
            // if any part of its existing five-sample brush could reach the slab.
            int grid=soil.heightmapResolution-1;
            float borderX=2.5f*soil.size.x/grid,borderZ=2.5f*soil.size.z/grid;
            if(Mathf.Abs(edge.x)<4.4f+borderX && edge.z>-.3f-borderZ && edge.z<7.4f+borderZ){
                ResetShovelStroke();return false;
            }
            float height=SoilElevation(edge),gap=edge.y-height;
            bool changedTool=digShovel!=shovel;
            if(changedTool){ResetShovelStroke();digShovel=shovel;}
            float travel=haveDigSample?Vector3.Distance(edge,digPreviousEdge):0;
            if(travel>.32f){digArmed=false;haveDigSample=false;}
            if(gap>=.115f && gap<=.85f){
                if(!digArmed)digRaisedY=edge.y;else digRaisedY=Mathf.Max(digRaisedY,edge.y);
                digArmed=true;
            }
            bool crossed=digArmed && haveDigSample &&
                ShovelCrossesSurface(digPreviousGap,gap,digRaisedY-edge.y,travel,bladeDown);
            digPreviousGap=gap;digPreviousEdge=edge;haveDigSample=true;
            if(!crossed){
                if(gap<=.024f || gap>.85f)digArmed=false;
                return false;
            }
            digArmed=false;
            if(Time.unscaledTime<nextBladeDig)return false;
            var surface=new Vector3(edge.x,height,edge.z);
            // Reject through-shelf/slab/roof motion: the nearby contact must be terrain.
            var hit=AimCrewSurface(surface+Vector3.up*.26f,Vector3.down*.29f);
            if(!hit.HasValue || hit.Value.collider is not TerrainCollider ||
               !Excavate(hit.Value.point))return false;
            nextBladeDig=Time.unscaledTime+.20f;Feedback(.26f);return true;
        }
        bool Excavate(Vector3 hit,bool record=true,bool replay=false)
        {
            if(!OutdoorDigCentre(hit)||digs.Count>=600)return false;
            if(!replay && FootingOccupies(hit,.16f))return false;
            var local=hit-groundOrigin;
            int max=soil.heightmapResolution-1;
            int x=Mathf.RoundToInt(local.x*max/soil.size.x);
            int z=Mathf.RoundToInt(local.z*max/soil.size.z);
            if(x<2||x>max-2||z<2||z>max-2)return false;
            var h=soil.GetHeights(x-2,z-2,5,5);
            bool changed=false;
            for(int i=0;i<5;i++)for(int j=0;j<5;j++)
            {
                float d=Mathf.Sqrt((i-2)*(i-2)+(j-2)*(j-2));
                var lowered=Mathf.Max(.08f,h[i,j]-.045f*Mathf.Clamp01(1-d/2.25f));
                changed|=lowered<h[i,j];h[i,j]=lowered;
            }
            if(!changed && !replay)return false;
            if(changed)soil.SetHeights(x-2,z-2,h);
            if(record){digs.Add(hit);crewRevision++;if(!replay && concreteGuideStep==1)concreteGuideStep=2;}return true;
        }
        WorldData CaptureWorkshop()
        {
            var w=new WorldData{Shutter=new ShutterData{Travel=shutterTravel},ShutterClosed=shutterPanel.activeSelf,Concrete=CaptureConcrete(),Mixer=CaptureMixerPose(),TutorialStepPlusOne=tutorial+1,TutorialPaused=tutorialPaused,SignedOrders=signedOrders,OrderAccepted=orderAccepted,Joints=new(joints),SurveyLines=new(surveyLines),Excavations=new(digs)};
            w.PlacedTools=tools.Where(t=>t && t.PaletteManaged && t.gameObject.activeSelf).Select(t=>new ToolPlacementData{Kind=t.Tool,Position=t.transform.position,Rotation=t.transform.rotation}).ToList();
            w.Nails=placedNails.Values.Select(n=>new NailData{NailId=n.Nail.Id,BoardId=n.Board.Id,LocalPoint=n.LocalPoint,LocalNormal=n.LocalNormal,Strikes=n.Strikes,DriveProgress=n.DriveProgress}).ToList();
            w.Pieces=pieces.Select(x=>new PieceData
            {
                Id=x.Id,WasCut=x.WasCut,SupplyUnits=x.SupplyUnits,DrywallScored=x.DrywallScored,DrywallScoreX=x.DrywallScoreX,Stock=x.Stock,Position=x.transform.position,Size=x.Extents,Rotation=x.transform.rotation,Marks=new(x.Marks),FastenerTargets=new(x.FastenerTargets),PaintColour=x.PaintColour,Paint=x.Paint.Count==0?null:new(x.Paint),Incisions=x.Incisions.Count==0?null:new(x.Incisions)
            }).ToList();
            return w;
        }
        static void ValidateWorkshop(WorldData w)
        {
            if(w?.Shutter!=null && (!float.IsFinite(w.Shutter.Travel) || w.Shutter.Travel<0 || w.Shutter.Travel>1))throw new InvalidDataException("Invalid shutter position");
            if(w==null||(w.Schema!=1 && w.Schema!=2)||w.SignedOrders<0||w.SignedOrders>Orders.Length||w.TutorialStepPlusOne<0||w.TutorialStepPlusOne>8||w.Pieces==null||w.Excavations==null||w.Joints==null||
                w.Pieces.Count>400||w.Pieces.Sum(p=>p?.Paint?.Count??0)>MaxWorldPaintTiles||w.Pieces.Sum(p=>p?.Incisions?.Count??0)>MaxWorldIncisions||w.Excavations.Count>600||w.Joints.Count>2000||
                w.Pieces.Any(p=>p==null||string.IsNullOrEmpty(p.Id)||!Enum.IsDefined(typeof(StockKind),p.Stock)||!Finite(p.Size)||!Finite(p.Position)||
                (p.Stock==StockKind.CementBag && (p.SupplyUnits<0 || p.SupplyUnits>1 || !Resources.Load<GameObject>("WorkshopModels/cement_bag/Mesh")))||
                (p.Stock==StockKind.WaterCan && (p.SupplyUnits<0 || p.SupplyUnits>4 || !Resources.Load<GameObject>("WorkshopModels/watering_can_metal_01/Mesh")))||
                (p.Stock==StockKind.AggregateBucket && (!ValidAggregateUnits(p.SupplyUnits) ||
                  (p.Size-AggregateBucketSize).sqrMagnitude>.001f*.001f || !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh")))||
                (p.Stock==StockKind.GravelPatch && (p.SupplyUnits!=0 || (p.Size-GravelPatchSize).sqrMagnitude>.001f*.001f))||
                !ValidPaintPiece(p)||!ValidCarving(p)||(p.Stock==StockKind.PaintPot && !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh"))||
                (p.Stock==StockKind.SheetSteel && (p.SupplyUnits!=0 || !ValidSheetSteelSize(p.Size)))||
                (p.Stock==StockKind.SurveyStake && (p.SupplyUnits!=0 || (p.Size-StakeSize).sqrMagnitude>.001f*.001f || !InSite(p.Position) || !OutdoorDigCentre(p.Position) || Quaternion.Angle(p.Rotation,Quaternion.identity)>.5f))||
                ((p.Stock==StockKind.Nail || p.Stock==StockKind.Screw) && (p.Size-new Vector3(.014f,.065f,.014f)).sqrMagnitude>.001f*.001f)||
                (p.DrywallScored && (p.Stock!=StockKind.Drywall || !float.IsFinite(p.DrywallScoreX) || Mathf.Abs(p.DrywallScoreX)>=p.Size.x*.5f-.075f))||
                p.Size.x<=0||p.Size.y<=0||p.Size.z<=0||p.Size.magnitude>10||p.Position.magnitude>200||!Finite(new(p.Rotation.x,p.Rotation.y,p.Rotation.z))||
                float.IsNaN(p.Rotation.w)||float.IsInfinity(p.Rotation.w)||Mathf.Abs(Quaternion.Dot(p.Rotation,p.Rotation)-1)>.05f||
                p.Marks==null||p.Marks.Count>200||p.Marks.Any(m=>!Finite(m))||(p.FastenerTargets!=null && (p.FastenerTargets.Count>100 || p.FastenerTargets.Any(m=>!Finite(m)))))||
                w.Pieces.Select(p=>p.Id).Distinct().Count()!=w.Pieces.Count||w.Excavations.Any(x=>!Finite(x)))
                throw new InvalidDataException("Invalid Foundation world.");
            if(w.PlacedTools!=null && (w.PlacedTools.Count>PaletteToolKinds.Length ||
                w.PlacedTools.Any(t=>t==null || !PaletteToolKinds.Contains(t.Kind) || !Finite(t.Position) || !InSite(t.Position) || !Unit(t.Rotation) ||
                    !ToolVisualSpec(t.Kind,out var asset,out _,out _,out _) || !Resources.Load<GameObject>("WorkshopModels/"+asset+"/Mesh")) ||
                w.PlacedTools.Select(t=>t.Kind).Distinct().Count()!=w.PlacedTools.Count))
                throw new InvalidDataException("Invalid placed tool data.");
            if(w.Nails!=null){
                if(w.Nails.Count>400 || w.Nails.Any(n=>n==null || string.IsNullOrEmpty(n.NailId) || string.IsNullOrEmpty(n.BoardId) || !Finite(n.LocalPoint) || !Finite(n.LocalNormal) || n.Strikes<0 || n.Strikes>3 || !float.IsFinite(n.DriveProgress) || n.DriveProgress<0 || n.DriveProgress>1) || w.Nails.Select(n=>n.NailId).Distinct().Count()!=w.Nails.Count)throw new InvalidDataException("Invalid nail data.");
                var piecesById=w.Pieces.ToDictionary(p=>p.Id);
                foreach(var n in w.Nails){
                    if(!piecesById.TryGetValue(n.NailId,out var nail) || (nail.Stock!=StockKind.Nail && nail.Stock!=StockKind.Screw) || !piecesById.TryGetValue(n.BoardId,out var board) || board.Stock!=StockKind.Timber ||
                       Mathf.Abs(n.LocalNormal.sqrMagnitude-1f)>.001f || Mathf.Abs(n.LocalNormal.x)+Mathf.Abs(n.LocalNormal.y)+Mathf.Abs(n.LocalNormal.z)>1.001f ||
                       Mathf.Abs(n.LocalPoint.x)>board.Size.x*.5f+.015f || Mathf.Abs(n.LocalPoint.y)>board.Size.y*.5f+.015f || Mathf.Abs(n.LocalPoint.z)>board.Size.z*.5f+.015f ||
                       Mathf.Abs(Vector3.Dot(n.LocalPoint,n.LocalNormal)-Vector3.Dot(board.Size*.5f,new Vector3(Mathf.Abs(n.LocalNormal.x),Mathf.Abs(n.LocalNormal.y),Mathf.Abs(n.LocalNormal.z))))>.015f ||
                       (nail.Stock==StockKind.Nail ? n.DriveProgress!=0 : (n.Strikes!=0 && n.Strikes!=3) || (n.Strikes==3)!=(n.DriveProgress==1)) ||
                        (!board.Marks.Any(m=>(m-n.LocalPoint).sqrMagnitude<.003f*.003f) &&
                         !(board.FastenerTargets?.Any(m=>(m-n.LocalPoint).sqrMagnitude<.003f*.003f)??false)) ||
                       (n.Strikes==3 && !w.Joints.Any(j=>j!=null && (j.A==n.BoardId || j.B==n.BoardId))))throw new InvalidDataException("Invalid nail attachment.");
                }
            }
            if(w.Pieces.Count(p=>p.Stock==StockKind.WaterCan)>4 || w.Pieces.Count(p=>p.Stock==StockKind.AggregateBucket)>4)
                throw new InvalidDataException("Too many physical ingredient containers.");
            ValidateConcrete(w);ValidateSurvey(w);
            ValidateMixerPose(w.Mixer);
            var idSet=new HashSet<string>(w.Pieces.Select(p=>p.Id));
            if(w.Joints.Any(j=>j==null||j.A==j.B||!idSet.Contains(j.A)||!idSet.Contains(j.B)))
                throw new InvalidDataException("Invalid Foundation joint.");
            static bool Finite(Vector3 v)=>
                !float.IsNaN(v.x)&&!float.IsNaN(v.y)&&!float.IsNaN(v.z)&&!float.IsInfinity(v.x)&&!float.IsInfinity(v.y)&&!float.IsInfinity(v.z);
        }
        void RestoreWorkshop(WorldData w)
        {
            if(peerRackItem)DropPeerRack();
            ResetWorkshop();
            if(w.PlacedTools!=null)foreach(var saved in w.PlacedTools){
                var tool=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Tool==saved.Kind);
                if(!tool)throw new InvalidDataException("Saved tool unavailable.");
                tool.transform.SetPositionAndRotation(saved.Position,saved.Rotation);tool.HomePosition=saved.Position;tool.HomeRotation=saved.Rotation;
                tool.Body.isKinematic=true;tool.Body.detectCollisions=true;tool.gameObject.SetActive(true);
            }
            var map=new Dictionary<string,SiteObject>();
            foreach(var p in w.Pieces)
            {
                var o=Spawn(p.Stock,p.Size,p.Position,p.Rotation,p.Id);map.Add(p.Id,o);o.SupplyUnits=p.SupplyUnits;RefreshAggregateFill(o);o.PaintColour=p.PaintColour;RefreshPaintPot(o);RestorePaint(o,p.Paint);RestoreIncisions(o,p.Incisions);o.WasCut=p.WasCut;if(p.DrywallScored)SetDrywallScore(o,p.DrywallScoreX);if(o.WasCut)o.InspectionLabel+="   /   cut";
                foreach(var m in p.Marks)AddMark(o,m);
                if(p.FastenerTargets!=null)o.FastenerTargets.AddRange(p.FastenerTargets);
            }
            foreach(var j in w.Joints)if(map.TryGetValue(j.A,out var a)&&map.TryGetValue(j.B,out var b)&&a!=b)Link(a,b);
            if(w.Nails!=null)foreach(var saved in w.Nails){
                var nail=map[saved.NailId];var board=map[saved.BoardId];nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
                var entry=new PlacedNail{Nail=nail,Board=board,LocalPoint=saved.LocalPoint,LocalNormal=saved.LocalNormal,Strikes=saved.Strikes,DriveProgress=saved.DriveProgress};
                placedNails.Add(nail.Id,entry);UpdatePlacedNailPose(entry);
            }
            foreach(var d in w.Excavations)Excavate(d,true,true);
            RestoreConcrete(w.Concrete);SetSurveyLines(w.SurveyLines);
            SetShutterTravel(w.Shutter!=null?w.Shutter.Travel:(w.ShutterClosed?1f:0f));
            if(w.Mixer!=null)SetMixerPose(w.Mixer.Ground,w.Mixer.Heading);
            tutorial=w.TutorialStepPlusOne-1;tutorialPaused=w.TutorialPaused;
            signedOrders=w.SignedOrders;orderAccepted=w.OrderAccepted && signedOrders<Orders.Length;
            crewRevision++;
        }
        void Save()=>TrySaveWorkshop();
        bool TrySaveWorkshop()
        {
            try
            {
                if(CrewGuest){Tell("The host owns this workshop save.");return false;}
                if(unreadableSlot){Tell("Recover the backup or start an empty workshop before saving.");return false;}
                var w=CaptureWorkshop();
                if(!tutorialPaused && tutorial==milestones.Length-1)w.TutorialStepPlusOne=milestones.Length+1;
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                var tmp=SavePath+".tmp";File.WriteAllText(tmp,JsonUtility.ToJson(w,true));
                if(File.Exists(SavePath))File.Replace(tmp,SavePath,restoredBackup?null:SavePath+".bak");
                else File.Move(tmp,SavePath);
                Tell("World saved: "+pieces.Count+" pieces.");Step("Save");restoredBackup=false;return true;
            }
            catch(Exception e){Debug.LogException(e);Tell("Save failed. Existing world file was kept.");return false;}
        }
        void Load()=>ReadWorkshop(workshopSlot,false);

        bool ReadWorkshop(int slot,bool backup)
        {
            if(CrewGuest){Tell("Leave the crew to load a solo workshop.");return false;}
            var path=SlotPath(slot)+(backup?".bak":"");
            if(!File.Exists(path)){Tell("No saved world yet.");return false;}
            try
            {
                if(new FileInfo(path).Length>8_000_000) throw new InvalidDataException("Save exceeds size cap.");
                var w=JsonUtility.FromJson<WorldData>(File.ReadAllText(path));
                ValidateWorkshop(w);
                RestoreWorkshop(w);
                SelectSlot(slot);restoredBackup=backup;unreadableSlot=false;
                Tell("World loaded: "+pieces.Count+" pieces.");return true;
            }
            catch(Exception e){Debug.LogWarning("Workshop load failed: "+e.Message);Tell("Could not load this file. Try Load backup on the world selection screen.");return false;}

        }
    }
}
