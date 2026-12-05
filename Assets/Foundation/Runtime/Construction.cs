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

        static bool CrewMaterialAllowed(int kind,int variant)=>variant>=0 && kind!=4 && kind!=6 &&
            kind!=8 && !IsBulkBucketOption(kind) && kind!=9 && kind!=11 && kind!=15 && kind!=17 && kind!=WheelbarrowMaterialId && kind!=ExcavatorMaterialId && kind!=DumpTruckMaterialId && variant<SpawnOptionCount(kind);
        bool GuestPaletteReady=>CrewGuest && authenticated && crewEditor && replicaRevision>=0 && (relay==null || (relayHostOnline && !relayAwaitingSite));
        bool SpawnSelection(out StockKind stock,out Vector3 size)=>ResolveSpawnSelection(materialKind,materialVariant,out stock,out size);
        static bool ResolveSpawnSelection(int kind,int variant,out StockKind stock,out Vector3 size)
        {
            stock=StockKind.Timber;size=default;
            if(IsPlusWorkshopStock(kind))return ResolvePlusWorkshopStock(kind,variant,out stock,out size);
            if(variant<0 || variant>=SpawnOptionCount(kind))return false;
            float length=StockLength(variant);
            switch(kind){
                case 0: size=new(length,.055f,.135f); break;
                case 1: stock=StockKind.Steel; size=new(length,.045f,.055f); break;
                case 2: stock=StockKind.Brick; size=new(.20f,.065f,.10f); break;
                case 3: stock=StockKind.Drywall; size=DrywallStockSize(variant); break;
                case 5: stock=StockKind.Nail; size=NailStockSize(variant); break;
                case 7: stock=StockKind.Screw; size=ScrewStockSize(variant); break;
                case 8: stock=StockKind.AggregateBucket;size=AggregateBucketSize;break;
                case 9: stock=StockKind.SurveyStake;size=StakeSize;break;
                case 10: stock=StockKind.SheetSteel;size=SheetSteelSize(variant);break;
                case 11: case 15: stock=StockKind.PaintPot;size=PaintPotSize;break;
                case 12: size=new(length,.038f,.089f);break;
                case 13: size=new(length,.095f,.095f);break;
                case 14: stock=StockKind.Steel;size=new(length,.008f,.070f);break;
                case 16: stock=StockKind.Plywood;size=PlywoodStockSize(variant);break;
                case 26: stock=StockKind.OSB;size=OsbStockSize(variant);break;
                case 17: stock=StockKind.MortarBucket;size=MortarBucketSize;break;
                case 18: stock=StockKind.AngleBracket;size=AngleBracketSize;break;
                case 19: stock=StockKind.CinderBlock;size=CinderBlockSize(variant);break;
                case 20: stock=StockKind.MetalPipe;size=MetalPipeSize(variant);break;
                case 21: stock=StockKind.Ladder;size=LadderSize(variant);break;
                case 22: stock=StockKind.Hinge;size=HingeSize;break;
                case EmptyBucketMaterialId:case SandBucketMaterialId:case WaterBucketMaterialId:case DirtBucketMaterialId: stock=StockKind.MaterialBucket;size=AggregateBucketSize;break;
                case ExcavatorMaterialId: stock=StockKind.Excavator;size=ExcavatorSize;break;
                case DumpTruckMaterialId: stock=StockKind.DumpTruck;size=DumpTruckSize;break;
                case ConeMaterialId: stock=StockKind.TrafficCone;size=ConeSize;break;
                case BarrierMaterialId: stock=StockKind.StreetBarrier;size=BarrierSize;break;
                case ScaffoldMaterialId: stock=StockKind.Scaffold;size=ScaffoldSize;break;
                default:return false;
            }
            if(IsCargoBucket(stock) || stock==StockKind.PaintPot || stock==StockKind.MortarBucket)
                return Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh");
            if(stock==StockKind.Ladder)return Resources.Load<GameObject>("WorkshopModels/ladder_sectioned_01/Mesh");
            if(SitePropModel(stock)!=null)return SitePropLoaded(stock);
            if(WorkshopMachine(stock))return Resources.Load<GameObject>("WorkshopModels/"+WorkshopMachineModel(stock)+"/Mesh");
            return true;
        }
        static float StockLength(int variant)=>variant switch {0=>.60f,1=>1.20f,2=>1.60f,3=>2.40f,4=>3.00f,_=>0};
        static Vector3 NailStockSize(int variant)=>variant switch {
            0=>new(.014f,.065f,.014f),1=>new(.016f,.100f,.016f),2=>new(.018f,.140f,.018f),
            3=>new(.019f,.180f,.019f),4=>new(.021f,.220f,.021f),_=>Vector3.zero
        };
        static Vector3 ScrewStockSize(int variant)=>variant switch {
            0=>new(.014f,.065f,.014f),1=>new(.015f,.090f,.015f),2=>new(.017f,.120f,.017f),
            3=>new(.020f,.160f,.020f),4=>new(.021f,.200f,.021f),_=>Vector3.zero
        };
        static bool ValidLooseFastenerSize(StockKind stock,Vector3 size)
        {
            for(int i=0;i<5;i++)if((size-(stock==StockKind.Nail?NailStockSize(i):ScrewStockSize(i))).sqrMagnitude<1e-6f)return true;
            return false;
        }
        const float SheetSteelThickness=.006f;
        static Vector3 SheetSteelSize(int variant)=>variant switch{
            0=>new(.65f,SheetSteelThickness,.45f),1=>new(1.20f,SheetSteelThickness,.60f),
            2=>new(1.80f,SheetSteelThickness,.90f),3=>new(2.40f,SheetSteelThickness,1.20f),
            4=>new(3f,SheetSteelThickness,1.50f),_=>Vector3.zero
        };
        static bool ValidSheetSteelSize(Vector3 size)
        {
            for(int variant=0;variant<5;variant++)if((size-SheetSteelSize(variant)).sqrMagnitude<1e-6f)return true;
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
            if(CrewGuest){showSpawnTools=spawnCategory==4;if(spawnCategory!=4 && !SpawnGroupItems[spawnCategory].Any(i=>CrewMaterialAllowed(i,0)))spawnCategory=0;if(!CrewMaterialAllowed(materialKind,materialVariant)){materialKind=0;materialVariant=0;}}
            if(spawnCategory==PlusWorkshopCategory && !HasThisWorkshopMaterialAccess)spawnCategory=0;
            ResetFoundationPlusQuickDrawer();
            materialQuantity=1;spawnSelected=false;ClearSpawnGhost();menuTab=21;
            workMenu.gameObject.SetActive(true);PlaceSpawnPalette();DrawMenuPage();
        }
        void PlaceSpawnPalette()
        {
            if(!SpawnPaletteOpen)return;
            if(!hardwareXR){PlaceMenuUI();return;}
            if(!leftTracked || !leftAnchor)return;
            var facing=Facing(eyes.rotation);
            workMenu.localScale=Vector3.one*MenuScale*.54f;
            workMenu.SetPositionAndRotation(leftAnchor.position+Vector3.up*.29f+facing*.18f,Quaternion.LookRotation(facing,Vector3.up));
            Physics.SyncTransforms();
        }
        void SelectSpawnMaterial(int kind,int variant)
        {
            if(!CanUseWorkshopStock(kind) || (CrewGuest && (!GuestPaletteReady || !CrewMaterialAllowed(kind,variant))))return;
            if(materialKind!=kind || spawnGhostIsTool)materialQuantity=1;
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
                var fill=PaintFillVisual(spawnGhost.transform,fitted,SpawnPaintIndex(materialKind,materialVariant));
                fill.localPosition=fitted.center+Vector3.up*fitted.size.y*.15f;
            }else if(IsCargoBucket(spawnGhostStock)){
                if(!PlaceImported("concrete_bucket",spawnGhost.transform,Vector3.zero,AggregateBucketSize,Quaternion.identity,out var fitted)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Gravel bucket model unavailable.");return;
                }
                spawnGhostSize=fitted.size;spawnGhostOffset=fitted.center;
                ConfigureBulkPreview(spawnGhost.transform,fitted,spawnGhostStock==StockKind.AggregateBucket?GravelCargo:CargoForBucketChoice(materialKind));
            }else if(spawnGhostStock==StockKind.CementBag){
                if(!PlaceImported("cement_bag",spawnGhost.transform,Vector3.zero,spawnGhostSize,Quaternion.identity,out _,true)){
                    spawnSelected=false;ClearSpawnGhost();AlertMenu("Material model unavailable.");return;
                }
            }else if(spawnGhostStock==StockKind.AngleBracket){
                BuildAngleBracket(spawnGhost.transform,false);
            }else if(BuildExpandedStock(spawnGhost.transform,spawnGhostStock,spawnGhostSize,false)){
            }else if(spawnGhostStock==StockKind.SurveyStake){
                BuildSurveyStake(spawnGhost.transform,false);
            }else if(spawnGhostStock==StockKind.Nail || spawnGhostStock==StockKind.Screw){
                BuildLooseFastenerModel(spawnGhost.transform,spawnGhostStock,spawnGhostSize,false);
            }else{
                var shape=GameObject.CreatePrimitive(PrimitiveType.Cube);shape.transform.SetParent(spawnGhost.transform,false);shape.transform.localScale=spawnGhostSize;
                if(spawnGhostStock==StockKind.Brick)shape.GetComponent<MeshFilter>().sharedMesh=PerforatedBrickMesh();
                var collider=shape.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            }
            materialQuantity=Mathf.Clamp(materialQuantity,1,PaletteBatchLimit(spawnGhostStock));
            if(materialQuantity>1){
                int roots=spawnGhost.transform.childCount;
                for(int level=1;level<materialQuantity;level++)for(int i=0;i<roots;i++){
                    var original=spawnGhost.transform.GetChild(i);
                    var copy=Instantiate(original.gameObject,spawnGhost.transform,false).transform;
                    copy.localPosition=original.localPosition+Vector3.up*PaletteStackStep(spawnGhostSize)*level;
                }
            }
            StyleSpawnGhost();
        }
        void SelectSpawnTool(ToolKind kind)
        {
            ClearSpawnGhost();materialQuantity=1;spawnSelected=false;spawnGhostIsTool=true;spawnGhostTool=kind;
            if(CrewGuest && !GuestPaletteReady)return;
            if(!PaletteToolAt(kind,0) || !ToolVisualSpec(kind,out var model,out var center,out var size,out var angles))return;
            if(AvailablePaletteSlot(kind,CrewGuest)<0){AlertMenu("Two of this tool are already placed. Remove one before spawning another.");return;}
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
        static int PaletteBatchLimit(StockKind stock)=>stock is StockKind.Timber or StockKind.Steel or StockKind.Brick or StockKind.Drywall or StockKind.Plywood or StockKind.OSB or StockKind.SheetSteel or StockKind.CinderBlock?6:1;
        static float PaletteStackStep(Vector3 size)=>size.y+.002f;
        static Vector3 PaletteStackBox(Vector3 size,int amount)=>size+Vector3.up*PaletteStackStep(size)*(amount-1);
        static Vector3 PaletteStackBase(Vector3 centre,Vector3 size,int amount)=>centre-Vector3.up*PaletteStackStep(size)*(.5f*(amount-1));
        bool SpawnPlacement(RaycastHit? hit,out Vector3 position)
        {
            position=default;
            if(!spawnSelected || !hit.HasValue || (!spawnGhostIsTool && !CanUseWorkshopStock(materialKind)) || (CrewGuest && (!GuestPaletteReady || (!spawnGhostIsTool && !CrewMaterialAllowed(materialKind,materialVariant)))))return false;
            if(CrewGuest && (!rightTracked || (hit.Value.point-rightAnchor.position).sqrMagnitude>3.2f*3.2f))return false;
            int quantity=spawnGhostIsTool?1:materialQuantity;
            if(!spawnGhostIsTool && (pieces.Count+quantity>400 || !CanSpawnAdditionalCargoBucket(spawnGhostStock,quantity,pieces)))return false;
            if(!spawnGhostIsTool && WorkshopMachine(spawnGhostStock)){
                if(CrewGuest || hit.Value.collider is not TerrainCollider || !OutdoorDigCentre(hit.Value.point) ||
                    pieces.Count(o=>o && !o.IsTool && WorkshopMachine(o.Stock))>=8)return false;
                var footprint=spawnGhostSize*.5f;var distance=eyes.position-hit.Value.point;
                if(Mathf.Abs(distance.x)<footprint.x+.47f && Mathf.Abs(distance.z)<footprint.z+.47f)return false;
            }
            if(!spawnGhostIsTool && spawnGhostStock==StockKind.SurveyStake &&
               (hit.Value.collider is not TerrainCollider || !OutdoorDigCentre(hit.Value.point) ||
                pieces.Count(s=>s.Stock==StockKind.SurveyStake)>=MaxSurveyStakes))return false;
            if(spawnGhostIsTool && AvailablePaletteSlot(spawnGhostTool,CrewGuest)<0)return false;
            var actor=rightAim?rightAim.position:eyes.position;
            if(!CheckSpawnClearance(hit.Value,PaletteStackBox(spawnGhostSize,quantity),actor,CrewGuest?3.2f:UseDistance,null,out var centre))return false;
            position=PaletteStackBase(centre,spawnGhostSize,quantity);
            if(!spawnGhostIsTool && spawnGhostStock==StockKind.SurveyStake)position-=Vector3.up*.045f;
            return true;
        }
        bool CheckSpawnClearance(RaycastHit hit,Vector3 size,Vector3 actor,float reach,SiteObject existing,out Vector3 position,bool actorIsPeer=false)
        {
            position=default;
            if(!hit.collider || hit.collider==walker || hit.collider.transform.IsChildOf(workMenu) || hit.normal.y<.85f ||
               !FinitePoint(hit.point) || (hit.point-actor).sqrMagnitude>reach*reach || OverUncuredFooting(hit.point))return false;
            var support=hit.collider.attachedRigidbody;
            var supportItem=hit.collider.GetComponentInParent<SiteObject>();
            if(supportItem && (supportItem==held || supportItem==leftHeld || supportItem==peerRackItem || supportItem==peerSaw))return false;
            if(support && !support.isKinematic && (!supportItem || supportItem.IsTool || !pieces.Contains(supportItem) ||
                supportItem==held || supportItem==leftHeld || supportItem==peerRackItem ||
                support.linearVelocity.sqrMagnitude>.04f || support.angularVelocity.sqrMagnitude>.25f))return false;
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
        void UpdateSpawnGhost(RaycastHit? hit,bool overPanel=false)
        {
            if(!spawnSelected || !spawnGhost)return;
            bool isUI=overPanel || (hit.HasValue && hit.Value.collider.transform.IsChildOf(workMenu));
            spawnGhostValid=!isUI && SpawnPlacement(hit,out spawnGhostPosition);
            spawnGhost.SetActive(!isUI);
            if(!hit.HasValue && rightAim)spawnGhost.transform.position=rightAim.position+rightAim.forward*UseDistance-spawnGhostOffset;
            if(hit.HasValue && !isUI)spawnGhost.transform.position=(spawnGhostValid?spawnGhostPosition:
                hit.Value.point+Vector3.up*(spawnGhostSize.y*.5f+.012f))-spawnGhostOffset;
            spawnGhostMaterial.color=spawnGhostValid?new Color(.18f,.64f,1f,.42f):new Color(1f,.22f,.18f,.42f);
        }
        void CommitSpawnGhost(RaycastHit? hit)
        {
            if(!spawnGhostValid || !SpawnPlacement(hit,out var position))return;
            if(CrewGuest){
                if(!Send(new Packet{kind="edit",tool=spawnGhostIsTool?"toolPlace":"materialPlace",version=3,epoch=crewEpoch,revision=replicaRevision,stock=spawnGhostIsTool?(int)spawnGhostTool:materialKind,variant=materialVariant,quantity=spawnGhostIsTool?1:materialQuantity,point=hit.Value.point})){
                    AlertMenu("Connection busy. Try placing that again.");return;
                }
                return;
            }
            if(spawnGhostIsTool){
                if(!PlacePaletteTool(spawnGhostTool,false,position-spawnGhostOffset))return;
            }else{
                for(int i=0;i<materialQuantity;i++){
                    var item=Spawn(spawnGhostStock,spawnGhostSize,position+Vector3.up*PaletteStackStep(spawnGhostSize)*i,Quaternion.identity);
                    if(item.Stock==StockKind.MaterialBucket){int cargo=CargoForBucketChoice(materialKind);SetBucketCargo(item,cargo,cargo==EmptyCargo?0:2,cargo==DirtCargo?PresetSoilMeasure*2f:0);}
                    if(item.Stock==StockKind.PaintPot){item.PaintColour=SpawnPaintIndex(materialKind,materialVariant);if(materialKind==15)item.InspectionLabel="Mixing plaster";RefreshPaintPot(item);}
                }
            }
            RecordFoundationPlusPlacement(spawnGhostIsTool,spawnGhostTool,materialKind,materialVariant);
        }
        bool PlacePaletteTool(ToolKind kind,bool guest,Vector3 position)
        {
            var tool=PaletteToolAt(kind,AvailablePaletteSlot(kind,guest),true);
            if(!tool)return false;
            SetPaletteToolPose(tool,position,Quaternion.identity);
            crewRevision++;return true;
        }
        static void SetPaletteToolPose(SiteObject tool,Vector3 position,Quaternion rotation)
        {
            tool.Body.isKinematic=true;tool.Body.detectCollisions=true;
            tool.transform.SetPositionAndRotation(position,rotation);
            tool.HomePosition=position;tool.HomeRotation=rotation;tool.gameObject.SetActive(true);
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
            }else if(stock==StockKind.MortarBucket){
                if(!PlaceImported("concrete_bucket",o.transform,Vector3.zero,MortarBucketSize,Quaternion.identity,out var mortarFit)){
                    Destroy(o);throw new InvalidOperationException("Licensed mortar pail mesh unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=mortarFit.center;box.size=mortarFit.size;
                x.SupplyUnits=MortarBucketCapacity;x.PaintFill=MortarFillVisual(o.transform,mortarFit);RefreshMortarBucket(x);
            }else if(stock==StockKind.PaintPot){
                if(!PlaceImported("concrete_bucket",o.transform,Vector3.zero,PaintPotSize,Quaternion.identity,out var paintFit)){
                    Destroy(o);throw new InvalidOperationException("Licensed paint pail mesh unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=paintFit.center;box.size=paintFit.size;
                x.SupplyUnits=PaintPotCapacity;x.PaintFill=PaintFillVisual(o.transform,paintFit,0);RefreshPaintPot(x);
            }else if(IsCargoBucket(stock)){
                if(!PlaceImported("concrete_bucket",o.transform,Vector3.zero,AggregateBucketSize,Quaternion.identity,out var bucketFit)){
                    Destroy(o);throw new InvalidOperationException("Licensed gravel bucket is unavailable.");
                }
                var box=o.AddComponent<BoxCollider>();box.center=bucketFit.center;box.size=bucketFit.size;
                x.SupplyUnits=stock==StockKind.AggregateBucket?AggregateBucketCapacity:0;
                x.Extents=AggregateBucketSize;

                RefreshAggregateFill(x);
            }else if(stock==StockKind.AngleBracket){
                BuildAngleBracket(o.transform,true);
            }else if(stock==StockKind.SheetSteel){
                shape=Box("Sheet steel",Vector3.zero,size,steel,o.transform);
                shape.GetComponent<Collider>().contactOffset=.0015f;
            }else if(BuildExpandedStock(o.transform,stock,size,true)){
            }else if(stock==StockKind.SurveyStake){
                BuildSurveyStake(o.transform,true);
            }else if(IsLooseBulkPatch(stock)){
                BuildBulkPatch(x,size);
            }else if(stock==StockKind.Nail || stock==StockKind.Screw){
                BuildLooseFastenerModel(o.transform,stock,size,true);
            }else shape=Box(stock+" mesh",Vector3.zero,size,stock==StockKind.OSB?OsbMaterial():IsTimberStock(stock)?wood:stock==StockKind.Steel?steel:stock==StockKind.Concrete?concrete:stock==StockKind.Drywall?porcelain:brick,o.transform);
            if(stock==StockKind.Brick)ApplyPerforatedBrickVisual(shape,size);
            if(IsTimberStock(stock))FitStockGrain(shape,size,x.Id);
            x.Body=o.AddComponent<Rigidbody>();
            x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*(IsTimberStock(stock)?(stock==StockKind.Plywood?650:stock==StockKind.OSB?660:540):stock==StockKind.Steel?4900:stock==StockKind.Drywall?800:1700),.08f,50);
            if(stock==StockKind.AngleBracket)x.Body.mass=.53f;
            if(stock==StockKind.CinderBlock)x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*1050f,7f,18f);
            if(stock==StockKind.MetalPipe)x.Body.mass=Mathf.Clamp(size.x*size.y*.95f*62f,.7f,18f);
            if(stock==StockKind.Ladder)x.Body.mass=5f+size.y*2;
            if(stock==StockKind.TrafficCone)x.Body.mass=2.4f;
            if(stock==StockKind.StreetBarrier)x.Body.mass=14f;
            if(stock==StockKind.Scaffold)x.Body.mass=42f;
            if(stock==StockKind.Hinge)x.Body.mass=.20f;
            if(stock==StockKind.Wheelbarrow)x.Body.mass=19f;
            if(WorkshopMachine(stock)){x.Body.mass=stock==StockKind.Excavator?950f:2400f;x.Body.isKinematic=true;}
            if(stock==StockKind.WaterCan)x.Body.mass=4f;
            if(stock==StockKind.SheetSteel)x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*7800f,1f,35f);
            if(IsCargoBucket(stock))RefreshAggregateFill(x);
            if(stock==StockKind.PaintPot || stock==StockKind.MortarBucket)x.Body.mass=3f;
            x.Body.interpolation=RigidbodyInterpolation.Interpolate;
            x.Body.maxAngularVelocity=16f;
            x.Body.solverIterations=9;
            x.Body.solverVelocityIterations=3;
            x.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            if(stock==StockKind.Concrete || IsLooseBulkPatch(stock) || stock==StockKind.SurveyStake)x.Body.isKinematic=true;
            pieces.Add(x);crewRevision++; return x;
        }
        void BuildLooseFastenerModel(Transform root,StockKind kind,Vector3 size,bool collision)
        {
            bool screw=kind==StockKind.Screw;
            if(collision){
                var box=root.gameObject.AddComponent<BoxCollider>();
                box.size=new Vector3(.010f,size.y,.010f);
            }
            AddFastenerStockVisual(root,screw,size);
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
        sealed class SawProgress
        {
            public SiteObject Target;
            public Vector3 LastLocal;
            public Vector2 Plane;
            public float CutX,Travel,Stroke,LastContact; public int CutAxis;
            public int Direction,CompletedStrokes;
            public void Reset(){Target=null;Travel=Stroke=LastContact=0;Direction=CompletedStrokes=0;}
        }
        readonly SawProgress localSawProgress=new(),peerSawProgress=new();
        void ResetSawContact()=>localSawProgress.Reset();

        struct SawGeometry
        {
            public Vector3 Handle,A,B;
            public Vector3 EdgeMid=>.5f*(A+B);
        }
        static Quaternion SawMeshAlignment(Transform item,Transform mount,Bounds bounds)
        {
            var size=bounds.size;
            int length=size.x>=size.y && size.x>=size.z?0:size.y>=size.z?1:2;
            int thin=size.x<=size.y && size.x<=size.z?0:size.y<=size.z?1:2;
            if(thin==length)return Quaternion.identity;
            int across=3-length-thin;
            float lo=float.PositiveInfinity,hi=float.NegativeInfinity,lowThin=lo,highThin=lo;
            var points=new List<Vector3>();
            foreach(var f in item.GetComponentsInChildren<MeshFilter>(true)){
                if(!f.sharedMesh || !f.sharedMesh.isReadable)continue;
                foreach(var v in f.sharedMesh.vertices){
                    var p=mount.InverseTransformPoint(f.transform.TransformPoint(v));
                    points.Add(p);lo=Mathf.Min(lo,p[length]);hi=Mathf.Max(hi,p[length]);
                }
            }
            if(points.Count==0 || hi-lo<.01f)return Quaternion.identity;
            foreach(var p in points){
                float width=Mathf.Abs(p[thin]-bounds.center[thin]);
                if(p[length]<lo+(hi-lo)*.25f)lowThin=Mathf.Max(lowThin,width);
                if(p[length]>hi-(hi-lo)*.25f)highThin=Mathf.Max(highThin,width);
            }
            if(!float.IsFinite(lowThin) || !float.IsFinite(highThin))return Quaternion.identity;
            // The handle is about 20 times thicker than the toothed plate.
            // Normalize the blade toward +X, independent of FBX axis/import mirroring.
            float bladeSign=highThin>lowThin?-1f:1f;
            float middle=0;int samples=0;
            foreach(var p in points){
                float fraction=(p[length]-lo)/(hi-lo);
                if(bladeSign<0)fraction=1f-fraction;
                // Mid-front vertices are concentrated on the toothed edge.
                if(fraction<.32f || fraction>.58f)continue;
                middle+=p[across]-bounds.center[across];samples++;
            }
            Vector3 right=Vector3.zero,up=Vector3.zero;
            right[length]=bladeSign;up[across]=samples>0 && middle>0?-1f:1f;
            return Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right,up),up));
        }


        SiteObject geometrySaw;
        SawGeometry sawGeometry;
        SawGeometry FittedSawGeometry(SiteObject saw,BoxCollider box)
        {
            if(saw==geometrySaw)return sawGeometry;
            var c=box.center;var size=box.size;
            float minX=c.x-size.x*.5f,maxX=c.x+size.x*.5f;
            float lowMinZ=float.PositiveInfinity,lowMaxZ=float.NegativeInfinity;
            float highMinZ=float.PositiveInfinity,highMaxZ=float.NegativeInfinity;
            var vertices=new List<Vector3>();
            foreach(var mesh in saw.GetComponentsInChildren<MeshFilter>(true)){
                if(!mesh.sharedMesh || !mesh.sharedMesh.isReadable)continue;
                foreach(var vertex in mesh.sharedMesh.vertices){
                    var v=saw.transform.InverseTransformPoint(mesh.transform.TransformPoint(vertex));
                    vertices.Add(v);
                    if(v.x<minX+size.x*.24f){lowMinZ=Mathf.Min(lowMinZ,v.z);lowMaxZ=Mathf.Max(lowMaxZ,v.z);}
                    if(v.x>maxX-size.x*.24f){highMinZ=Mathf.Min(highMinZ,v.z);highMaxZ=Mathf.Max(highMaxZ,v.z);}
                }
            }
            bool handleOnPositiveEnd=float.IsFinite(highMaxZ) && float.IsFinite(lowMaxZ) &&
                highMaxZ-highMinZ>(lowMaxZ-lowMinZ)*1.12f;
            float handleX=handleOnPositiveEnd?maxX-size.x*.10f:minX+size.x*.10f;
            float edgeA=handleOnPositiveEnd?minX+size.x*.075f:minX+size.x*.37f;
            float edgeB=handleOnPositiveEnd?maxX-size.x*.37f:maxX-size.x*.075f;
            float lowEdgeY=float.PositiveInfinity,highEdgeY=float.PositiveInfinity;
            foreach(var v in vertices){
                if(Mathf.Abs(v.x-edgeA)<size.x*.064f)lowEdgeY=Mathf.Min(lowEdgeY,v.y);
                if(Mathf.Abs(v.x-edgeB)<size.x*.064f)highEdgeY=Mathf.Min(highEdgeY,v.y);
            }
            float baseY=c.y-size.y*.43f;
            if(!float.IsFinite(lowEdgeY))lowEdgeY=baseY;
            if(!float.IsFinite(highEdgeY))highEdgeY=baseY;
            geometrySaw=saw;
            sawGeometry=new SawGeometry{
                Handle=new Vector3(handleX,c.y+size.y*.12f,c.z),
                A=new Vector3(edgeA,lowEdgeY,c.z),
                B=new Vector3(edgeB,highEdgeY,c.z)
            };
            return sawGeometry;
        }
        Vector3 SawHandlePoint(SiteObject saw,BoxCollider box)=>FittedSawGeometry(saw,box).Handle;

        void UpdatePhysicalSaw(SiteObject saw,SawProgress progress=null)
        {
            progress??=localSawProgress;
            if(CrewGuest || !saw || !saw.IsTool || saw.Tool!=ToolKind.HandSaw){progress.Reset();return;}
            var box=saw.GetComponent<BoxCollider>();if(!box){progress.Reset();return;}
            var geometry=FittedSawGeometry(saw,box);
            var center=saw.transform.TransformPoint(geometry.EdgeMid);
            var edgeA=saw.transform.TransformPoint(geometry.A);
            var edgeB=saw.transform.TransformPoint(geometry.B);
            SiteObject contact=null;Vector3 contactLocal=default;Vector2 contactPlane=default;int contactAxis=0;
            float best=float.PositiveInfinity;
            foreach(var item in pieces){
                if(!item || item.IsTool || !IsTimberStock(item.Stock) || !item.gameObject.activeInHierarchy)continue;
                var half=item.Extents*.5f;
                var position=item.transform.InverseTransformPoint(center);
                if(Mathf.Abs(position.x)>half.x+box.size.x*.48f ||
                   Mathf.Abs(position.y)>half.y+box.size.x*.48f ||
                   Mathf.Abs(position.z)>half.z+box.size.x*.48f)continue;
                // Use the projected blade plane in stock-local coordinates, not global up
                // or a nearest axis. Rectangular stock still has a fast exact-square path.
                var bladeNormal=Xz(item.transform.InverseTransformDirection(saw.transform.forward));
                if(bladeNormal.sqrMagnitude<.24f)continue;
                var plane=bladeNormal.normalized;
                if(plane.x<-.00001f || (Mathf.Abs(plane.x)<=.00001f && plane.y<0))plane=-plane;
                if(progress.Target==item && Vector2.Dot(plane,progress.Plane)<0)plane=-plane;
                if(progress.Target==item && Vector2.Dot(plane,progress.Plane)>.981f)plane=progress.Plane;
                int axis=Mathf.Abs(plane.y)>Mathf.Abs(plane.x)?2:0;
                bool prism=HasCutFootprint(item.CutFootprint) || Mathf.Abs(plane.x*plane.y)>.001f;
                var bladeUp=item.transform.InverseTransformDirection(saw.transform.up);
                for(int sample=0;sample<=16;sample++){
                    var p=item.transform.InverseTransformPoint(Vector3.Lerp(edgeA,edgeB,sample/16f));
                    if(!prism && Mathf.Abs(p[axis])>half[axis]-MinimumTimberCut(item))continue;
                    float near=SawStockFaceError(item,p,bladeUp,half,axis,prism);
                    if(!float.IsFinite(near))continue;
                    var error=near+Mathf.Abs(sample-8)*.0005f;
                    if(progress.Target==item && Vector2.Dot(plane,progress.Plane)>.98f)
                        error+=Mathf.Abs(Vector2.Dot(plane,Xz(p))-progress.CutX)*1.5f-.025f;
                    if(error>=best)continue;
                    contact=item;contactLocal=p;contactAxis=axis;contactPlane=plane;best=error;
                }
            }
            float now=Time.unscaledTime;
            if(!contact){
                if(now-progress.LastContact>.22f)progress.Reset();
                return;
            }
            var local=contact.transform.InverseTransformPoint(center);
            float contactCut=Vector2.Dot(contactPlane,Xz(contactLocal));
            float needed=Mathf.Clamp(.18f+contact.Extents.y*1.7f,.22f,.58f);
            if(progress.Target!=contact || Vector2.Dot(contactPlane,progress.Plane)<.98f ||
               Mathf.Abs(contactCut-progress.CutX)>(progress.Travel>.04f?.05f:.06f)){
                progress.Reset();progress.Target=contact;progress.LastLocal=local;progress.CutAxis=contactAxis;
                progress.Plane=contactPlane;progress.CutX=contactCut;progress.LastContact=now;
                if(timberKerfs.TryGetValue(contact,out var prior) && Vector2.Dot(prior.Plane,contactPlane)>.98f &&
                   Mathf.Abs(prior.Coordinate-contactCut)<.022f){
                    progress.Plane=prior.Plane;progress.CutX=prior.Coordinate;
                    progress.Travel=needed*Mathf.Min(.8f,prior.Fraction);
                }
                return;
            }
            progress.LastContact=now;
            var delta=contact.transform.TransformVector(local-progress.LastLocal);
            float distance=Vector3.Dot(delta,saw.transform.right);
            if(delta.sqrMagnitude>.195f*.195f){progress.Reset();return;}
            if(Mathf.Abs(distance)<.006f)return;
            if(Mathf.Abs(distance)<delta.magnitude*.65f){progress.LastLocal=local;return;} // no chopping or sideways rubbing
            progress.LastLocal=local;
            int sign=distance>0?1:-1;
            if(progress.Direction!=0 && progress.Direction!=sign){
                if(progress.Stroke>=.036f){progress.CompletedStrokes++;progress.Travel+=progress.Stroke;Feedback(.06f);PlaySawDrag(contact.transform.TransformPoint(contactLocal));RecordWorkshopPractice("saw");}
                progress.Stroke=0;
            }
            progress.Direction=sign;
            progress.Stroke+=Mathf.Abs(distance);
            if(CanSplitStock(contact) && (progress.CompletedStrokes>0 || progress.Stroke>=.014f))
                RecordTimberKerf(contact,contactAxis,progress.CutX,contactLocal,
                    Mathf.Clamp01((progress.Travel+progress.Stroke*.45f)/needed),now,progress.Plane);
            if(progress.CompletedStrokes<2 || progress.Stroke<.036f || progress.Travel+progress.Stroke<needed || !CanSplitStock(contact))return;
            var normal=progress.Plane;float cut=progress.CutX;
            int finalAxis=progress.CutAxis;
            bool finalPrism=HasCutFootprint(contact.CutFootprint) || Mathf.Abs(normal.x*normal.y)>.001f;
            if(!finalPrism){
                contactLocal[finalAxis]=cut*(finalAxis==0?normal.x:normal.y);
                if(Mathf.Abs(contactLocal[finalAxis])>=contact.Extents[finalAxis]*.5f-MinimumTimberCut(contact))return;
            }
            if(leftHeld==contact)Release(ref leftHeld);if(held==contact)Release(ref held);
            if(progress==peerSawProgress && contact==peerRackItem)DropPeerRack();
            progress.Reset();
            if(finalPrism){
                if(TryCutStockPrism(contact,normal,cut)){Step("Cut");Feedback(.38f);}
            }else Cut(contact,contact.transform.TransformPoint(contactLocal),finalAxis);
        }
        static float SawStockFaceError(SiteObject item,Vector3 point,Vector3 up,Vector3 half,int axis,bool prism)
        {
            if(Mathf.Abs(point.x)>half.x+.034f || Mathf.Abs(point.y)>half.y+.034f || Mathf.Abs(point.z)>half.z+.034f)
                return float.PositiveInfinity;
            float near=float.PositiveInfinity;
            var outline=item.CutFootprint;
            if(HasCutFootprint(outline)){
                var point2=Xz(point);
                if(!InsideOutline(outline,point2,.034f))return near;
                float gap=Mathf.Abs(point.y)-half.y;
                if(up.y*Mathf.Sign(point.y)>.22f && gap>=-.055f && gap<=.034f)near=Mathf.Abs(gap);
                for(int i=0;i<outline.Length;i++){
                    var a=outline[i];var b=outline[(i+1)%outline.Length];
                    var edge=(b-a).normalized;var outward=new Vector2(edge.y,-edge.x);
                    gap=Vector2.Dot(point2-a,outward);
                    if(Vector2.Dot(outward,Xz(up))>.22f && gap>=-.055f && gap<=.034f &&
                       Vector2.Dot(point2-a,edge)>=-.025f && Vector2.Dot(point2-b,edge)<=.025f)
                        near=Mathf.Min(near,Mathf.Abs(gap));
                }
                return near;
            }
            for(int k=0;k<3;k++){
                if((!prism && k==axis) || up[k]*Mathf.Sign(point[k])<.22f)continue;
                float gap=Mathf.Abs(point[k])-half[k];
                if(gap>=-.055f && gap<=.034f)near=Mathf.Min(near,Mathf.Abs(gap));
            }
            return near;
        }
        sealed class TimberKerf
        {
            public int Axis;
            public Vector2 Plane;
            public float Coordinate,Fraction,Pressure,Updated;
            public Transform Scar;
        }
        readonly Dictionary<SiteObject,TimberKerf> timberKerfs=new();
        Material timberKerfFinish;
        Vector3 AxisVector(int axis){var v=Vector3.zero;v[axis]=1;return v;}
        void RecordTimberKerf(SiteObject item,int axis,float coordinate,Vector3 at,float fraction,float now,Vector2 plane=default)
        {
            if(timberKerfs.Count>=128)
                foreach(var expired in timberKerfs.Where(p=>!p.Key || now-p.Value.Updated>120f).Take(24).ToArray()){
                    if(expired.Value.Scar)Destroy(expired.Value.Scar.gameObject);
                    timberKerfs.Remove(expired.Key);
                }
            if(!timberKerfs.TryGetValue(item,out var kerf)){
                if(timberKerfs.Count>=128)return;
                timberKerfs[item]=kerf=new TimberKerf();
            }
            if(plane==Vector2.zero)plane=axis==0?Vector2.right:Vector2.up;
            if(Vector2.Dot(kerf.Plane,plane)<.98f || Mathf.Abs(kerf.Coordinate-coordinate)>.035f){
                kerf.Fraction=0;kerf.Pressure=0;
            }
            kerf.Axis=axis;kerf.Plane=plane;kerf.Coordinate=coordinate;kerf.Updated=now;
            kerf.Fraction=Mathf.Max(kerf.Fraction,fraction);
            var h=item.Extents*.5f;
            int face=1;float gap=float.PositiveInfinity;
            for(int k=0;k<3;k++){
                if(k==axis)continue;
                float d=Mathf.Abs(h[k]-Mathf.Abs(at[k]));
                if(d<gap){gap=d;face=k;}
            }
            bool prism=HasCutFootprint(item.CutFootprint) || Mathf.Abs(plane.x*plane.y)>.001f;
            int across=3-axis-face;
            if(!kerf.Scar){
                timberKerfFinish??=Shaded("Dark saw kerf",new Color(.11f,.058f,.026f),.06f);
                var notch=Box("Progressive saw kerf",Vector3.zero,Vector3.one,timberKerfFinish,item.transform,false);
                var collider=notch.GetComponent<Collider>();if(collider)collider.enabled=false;
                kerf.Scar=notch.transform;
            }
            var pos=Vector3.zero;
            pos[axis]=coordinate*(axis==0?plane.x:plane.y);pos[face]=(at[face]<0?-1:1)*(h[face]+.001f);
            pos[across]=Mathf.Clamp(at[across],-h[across]*.3f,h[across]*.3f)*(1f-kerf.Fraction);
            var dimensions=Vector3.one*.002f;dimensions[axis]=.004f;
            dimensions[across]=item.Extents[across]*Mathf.Lerp(.10f,.95f,kerf.Fraction);
            kerf.Scar.localRotation=Quaternion.identity;
            if(prism && CutOutlineLine(StockOutline(item),plane,coordinate,out var start,out var end)){
                float surface=(at.y<0?-1:1)*(h.y+.001f);
                var midpoint=Vector2.Lerp(Vector2.Lerp(start,end,.5f),Xz(at),.36f*(1f-kerf.Fraction));
                pos=Xyz(midpoint,surface);
                dimensions=new Vector3(.003f,.002f,Vector2.Distance(start,end)*Mathf.Lerp(.10f,.94f,kerf.Fraction));
                kerf.Scar.localRotation=Quaternion.LookRotation(Xyz((end-start).normalized),Vector3.up);
            }
            kerf.Scar.localPosition=pos;kerf.Scar.localScale=dimensions;
        }
        void UpdateTwoHandTimberPressure(SiteObject item,Vector3 tensionWorld,float dt)
        {
            if(CrewGuest || !item || item.IsTool || !IsTimberStock(item.Stock) ||
               !timberKerfs.TryGetValue(item,out var kerf) || kerf.Fraction<.46f || !FinitePoint(tensionWorld) ||
               !float.IsFinite(dt) || dt<=0 || !CanSplitStock(item))return;
            float opening=Mathf.Abs(Vector3.Dot(tensionWorld,item.transform.TransformDirection(Xyz(kerf.Plane))));
            float threshold=Mathf.Lerp(.15f,.063f,Mathf.InverseLerp(.46f,.93f,kerf.Fraction));
            kerf.Pressure=Mathf.Clamp(kerf.Pressure+(opening>threshold?1f:-3f)*Mathf.Min(dt,.05f),0f,.4f);
            if(kerf.Pressure<.16f)return;
            var point=item.transform.TransformPoint(Xyz(kerf.Plane*kerf.Coordinate));
            if(held==item)Release(ref held);if(leftHeld==item)Release(ref leftHeld);
            PlaySawDrag(point);
            if(HasCutFootprint(item.CutFootprint) || Mathf.Abs(kerf.Plane.x*kerf.Plane.y)>.001f){
                if(TryCutStockPrism(item,kerf.Plane,kerf.Coordinate,true)){Step("Cut");Feedback(.38f);}
            }else Cut(item,point,kerf.Axis,true);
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
        static float MinimumTimberCut(SiteObject item)=>item.Stock==StockKind.Drywall?.075f:.035f;
        bool CanSplitStock(SiteObject target)=>target && !target.IsTool && target.Body && pieces.Contains(target) &&
            pieces.Count<400;
        void Cut(SiteObject target,Vector3 worldPoint,int axis=0,bool snapped=false)
        {
            if(!CanSplitStock(target))return;
            var size=target.Extents;float half=size[axis]*.5f;
            float split=target.transform.InverseTransformPoint(worldPoint)[axis];
            float al=half+split,bl=half-split;
            if(!float.IsFinite(split) || al<=MinimumTimberCut(target) || bl<=MinimumTimberCut(target))
            {Tell("Move the blade away from the edge.");return;}
            float av=-bl*.5f,bv=al*.5f;
            var sizeA=size;var sizeB=size;sizeA[axis]=al;sizeB[axis]=bl;
            var offsetA=Vector3.zero;offsetA[axis]=av-.004f;
            var offsetB=Vector3.zero;offsetB[axis]=bv+.004f;
            var r=target.transform.rotation;
            var a=Spawn(target.Stock,sizeA,target.transform.TransformPoint(offsetA),r);
            var b=Spawn(target.Stock,sizeB,target.transform.TransformPoint(offsetB),r);
            a.WasCut=b.WasCut=true;
            a.InspectionLabel+="   /   cut";b.InspectionLabel+="   /   cut";
            foreach(var m in target.Marks)
            {
                bool isLeft=m[axis]<split;var shifted=m;shifted[axis]-=isLeft?av:bv;
                AddMark(isLeft?a:b,shifted);
            }
            foreach(var mark in target.FastenerTargets){
                bool isLeft=mark[axis]<split;var piece=isLeft?a:b;
                var shifted=mark;shifted[axis]-=isLeft?av:bv;piece.FastenerTargets.Add(shifted);
            }
            TransferCutPaint(target,a,b,split,av,bv,axis);
            TransferCutIncisions(target,a,b,av,bv,axis);
            TransferCutConnections(target,a,b,AxisVector(axis),split);
            a.Body.linearVelocity=Vector3.ClampMagnitude(target.Body.linearVelocity,3f);
            b.Body.linearVelocity=a.Body.linearVelocity;
            if(snapped){
                AddSnapSplinters(a,axis,1);AddSnapSplinters(b,axis,-1);
                var separation=r*AxisVector(axis)*.18f;
                a.Body.linearVelocity-=separation;b.Body.linearVelocity+=separation;
            }
            timberKerfs.Remove(target);
            target.gameObject.SetActive(false);pieces.Remove(target);Destroy(target.gameObject);
            Step("Cut");Feedback(.38f);
        }
        void AddSnapSplinters(SiteObject piece,int axis,int sign)
        {
            var h=piece.Extents*.5f;
            for(int i=0;i<5;i++){
                // Short, non-colliding shards sit proud of a snapped face.
                var at=Vector3.zero;at[axis]=sign*h[axis];
                int along=axis==0?2:0;
                at[along]=(i-2)*h[along]*.36f;
                at.y=(i%2==0?.55f:-.42f)*h.y;
                var size=Vector3.one*.006f;size[axis]=Mathf.Min(.024f,h[axis]*.52f)*(1+i%3*.3f);
                size.y=Mathf.Min(h.y*.5f,.013f);
                var chip=Box("Broken grain",at,size,wood,piece.transform,false);
                var c=chip.GetComponent<Collider>();if(c)c.enabled=false;
                chip.transform.localRotation=Quaternion.Euler((i-2)*7,sign*(i-2)*12,(i-2)*9);
            }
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

        sealed class PlacedNail { public SiteObject Nail,Board,Backing; public bool ExplicitBacking; public Vector3 LocalPoint,LocalNormal,LocalDriveAxis; public int Strikes; public float DriveProgress; }
        readonly Dictionary<string,PlacedNail> placedNails=new();
        bool hammerHeadKnown; float nextHammerStrike;
        Vector3 lastRightStrike,lastLeftStrike,lastClaw,pullStart;
        SiteObject rightStriker,leftStriker,clawTool;
        PlacedNail clawNail;
        readonly HashSet<SiteObject> blockedSeating=new();
        bool CanTakeFastener(SiteObject item) => !placedNails.TryGetValue(item.Id,out var seat) ||
            (seat.Strikes==0 && seat.DriveProgress<=.001f);
        void DetachUndrivenFastener(SiteObject item)
        {
            if(!placedNails.TryGetValue(item.Id,out var seat) || seat.Strikes!=0 || seat.DriveProgress>.001f)return;
            placedNails.Remove(item.Id);blockedSeating.Add(item);crewRevision++;
        }
        bool TryGrabSeatedFastener(Transform hand,ref SiteObject slot)
        {
            if(CrewGuest || !hand)return false;
            SiteObject best=null;float nearest=.078f*.078f;
            foreach(var seat in placedNails.Values){
                if(!seat.Nail || !CanGrab(seat.Nail))continue;
                var head=FastenerHead(seat);
                float d=(head-hand.position).sqrMagnitude;
                if(d<nearest){nearest=d;best=seat.Nail;}
            }
            // A loose nail resting against timber competes with a much larger collider.
            // Give the fastener priority only inside its close pinch zone.
            float looseReach=Mathf.Min(nearest,.048f*.048f);
            foreach(var item in pieces){
                if(!item || (item.Stock!=StockKind.Nail && item.Stock!=StockKind.Screw) ||
                   placedNails.ContainsKey(item.Id) || item==carriedScrew || !CanGrab(item))continue;
                var near=hand.position-item.transform.position;
                if(near.sqrMagnitude>.12f*.12f)continue;
                var axis=item.transform.up;
                var onShank=item.transform.position+axis*Mathf.Clamp(Vector3.Dot(near,axis),-item.Extents.y*.5f,item.Extents.y*.5f);
                float d=(onShank-hand.position).sqrMagnitude;
                if(d<looseReach){looseReach=d;best=item;}
            }
            if(!best)return TryGrabMountedScrew(hand,ref slot);
            Take(best,ref slot);return true;
        }
        Vector3 FastenerAxis(PlacedNail nail)=>nail.Board.transform.TransformDirection(nail.LocalDriveAxis.sqrMagnitude>.5f?nail.LocalDriveAxis:nail.LocalNormal).normalized;
        Vector3 FastenerHead(PlacedNail nail)=>nail.Nail.transform.position+FastenerAxis(nail)*(nail.Nail.Extents.y*.5f);
        Vector3 NailFaceNormal(SiteObject board,Vector3 local)
        {
            var h=board.Extents*.5f;
            float dx=Mathf.Abs(Mathf.Abs(local.x)-h.x),dy=Mathf.Abs(Mathf.Abs(local.y)-h.y),dz=Mathf.Abs(Mathf.Abs(local.z)-h.z);
            float closest=Mathf.Min(dx,Mathf.Min(dy,dz));if(closest>.012f)return Vector3.zero;
            return closest==dx?new Vector3(Mathf.Sign(local.x),0,0):closest==dy?new Vector3(0,Mathf.Sign(local.y),0):new Vector3(0,0,Mathf.Sign(local.z));
        }
        void UpdatePlacedNailPose(PlacedNail nail)
        {
            var normal=FastenerAxis(nail);
            var mark=nail.Board.transform.TransformPoint(nail.LocalPoint);
            float length=nail.Nail.Extents.y, exposed=nail.Nail.Stock==StockKind.Screw?.001f:.008f;
            float progress=nail.Nail.Stock==StockKind.Screw?nail.DriveProgress:nail.Strikes/3f;
            float depth=Mathf.Lerp(.0025f,Mathf.Max(.003f,length-exposed),progress);
            nail.Nail.transform.SetPositionAndRotation(mark+normal*(length*.5f-depth),Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.AngleAxis(nail.DriveProgress*720f,Vector3.up));
        }
        bool TrySeatHeldNail(ref SiteObject slot)
        {
            var nail=slot;if(!nail || nail.IsTool || (nail.Stock!=StockKind.Nail && nail.Stock!=StockKind.Screw) || placedNails.ContainsKey(nail.Id))return false;
            var tip=nail.transform.position-nail.transform.up*(nail.Extents.y*.5f);
            if(nail.Stock==StockKind.Screw && FindBracketScrewSeat(tip,nail.transform.up,out var bracket,out var socket,out var axis)){
                if(blockedSeating.Contains(nail))return false;
                Release(ref slot);nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
                var seated=new PlacedNail{Nail=nail,Board=bracket,LocalPoint=socket,LocalNormal=axis,LocalDriveAxis=axis};
                placedNails.Add(nail.Id,seated);UpdatePlacedNailPose(seated);crewRevision++;Feedback(.12f);return true;
            }
            SiteObject best=null;Vector3 bestPoint=default,bestNormal=default,bestAxis=default;float nearest=float.PositiveInfinity;
            foreach(var board in pieces){
                if(!board || !board.gameObject.activeInHierarchy || !IsFastenerStock(board.Stock) || TouchesUncured(board))continue;
                var localTip=board.transform.InverseTransformPoint(tip);
                var outward=board.transform.InverseTransformDirection(nail.transform.up);
                if(!TryFastenerFace(board.Extents,localTip,outward,out var contact,out var normal,out float rank))continue;
                if(rank>=nearest)continue;
                // Circle and ordinary pencil marks are placement aids, not requirements.
                var point=contact;
                if(!SnapTargets(board.FastenerTargets,.024f,ref point))SnapTargets(board.Marks,.014f,ref point);
                if(Occupied(point))continue;
                nearest=rank;best=board;bestPoint=point;bestNormal=normal;bestAxis=outward.normalized;
                bool Occupied(Vector3 probe)=>placedNails.Values.Any(n=>n.Board==board &&
                    (n.LocalPoint-probe).sqrMagnitude<.016f*.016f);
                bool SnapTargets(IEnumerable<Vector3> targets,float radius,ref Vector3 selection)
                {
                    bool snapped=false;float bestDistance=radius*radius;
                    foreach(var mark in targets){
                        if(NailFaceNormal(board,mark)!=normal)continue;
                        var candidate=mark-normal*Vector3.Dot(mark-contact,normal);
                        float distance=(candidate-contact).sqrMagnitude;
                        if(distance>=bestDistance || Occupied(candidate))continue;
                        bestDistance=distance;selection=candidate;snapped=true;
                    }
                    return snapped;
                }
            }
            if(!best){blockedSeating.Remove(nail);return false;}
            if(blockedSeating.Contains(nail))return false;
            Release(ref slot);nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
            var placed=new PlacedNail{Nail=nail,Board=best,LocalPoint=bestPoint,LocalNormal=bestNormal,LocalDriveAxis=bestAxis};
            placedNails.Add(nail.Id,placed);UpdatePlacedNailPose(placed);crewRevision++;Feedback(.12f);return true;
        }
        static bool IsFastenerStock(StockKind kind)=>
            IsTimberStock(kind) || IsSteelStock(kind) || kind==StockKind.Drywall || kind==StockKind.Brick;

        // Test each face in stock-local space: alignment, tip distance and
        // face bounds are independent of how the panel was rotated in the world.
        static bool TryFastenerFace(Vector3 extents,Vector3 tip,Vector3 outward,out Vector3 contact,out Vector3 normal,out float rank)
        {
            contact=normal=default;rank=float.PositiveInfinity;
            var half=extents*.5f;
            for(int i=0;i<3;i++){
                float alignment=Mathf.Abs(outward[i]);if(alignment<.50f)continue;
                float sign=Mathf.Sign(outward[i]), face=half[i]*sign;
                float gap=(tip[i]-face)*sign;
                if(gap<-.009f || gap>.013f)continue;
                var probe=tip-outward*(gap/alignment);
                int j=(i+1)%3,k=(i+2)%3;
                if(Mathf.Abs(probe[j])>half[j]+.004f || Mathf.Abs(probe[k])>half[k]+.004f)continue;
                float cost=Mathf.Abs(gap)+.015f*(1f-alignment);
                if(cost>=rank)continue;
                rank=cost;normal=Vector3.zero;normal[i]=sign;
                contact=probe;contact[i]=face;
                contact[j]=Mathf.Clamp(contact[j],-half[j],half[j]);contact[k]=Mathf.Clamp(contact[k],-half[k],half[k]);
            }
            return rank<float.PositiveInfinity;
        }
        SiteObject NailBacking(PlacedNail nail)=>nail.Board.Stock==StockKind.AngleBracket ?
            FindAngleBracketBacking(nail.Board.transform.TransformPoint(nail.LocalPoint),FastenerAxis(nail),nail.Board) : FindFastenerBacking(nail.Board,nail.LocalPoint,nail.LocalNormal,nail.Nail.Stock==StockKind.Screw,nail.Nail.Extents.y,true,nail.LocalDriveAxis);
        SiteObject FindFastenerBacking(SiteObject a,Vector3 point,Vector3 normal,bool precise,float length,bool includeLinked=false,Vector3 driveAxis=default)
        {
            if(!a || TouchesUncured(a))return null;
            var h=a.Extents*.5f;
            var axis=driveAxis.sqrMagnitude>.5f?driveAxis.normalized:normal;
            float thickness=float.PositiveInfinity;
            for(int i=0;i<3;i++){
                if(Mathf.Abs(axis[i])<.0001f)continue;
                float from=point[i],far=-Mathf.Sign(axis[i])*h[i];
                float t=(from-far)/axis[i];
                if(t>=0)thickness=Mathf.Min(thickness,t);
            }
            if(thickness<.001f || thickness>length-(precise?.005f:.012f))return null;
            var underside=a.transform.TransformPoint(point-axis*(thickness+.003f));
            foreach(var b in pieces){
                if(!b || b==a || !b.gameObject.activeInHierarchy || !IsFastenerStock(b.Stock) || TouchesUncured(b) || (!includeLinked && joints.Any(j=>(j.A==a.Id&&j.B==b.Id)||(j.A==b.Id&&j.B==a.Id))))continue;
                var collider=b.GetComponentInChildren<Collider>();if(!collider || !collider.enabled)continue;
                float tolerance=precise?.007f:.009f;
                if((collider.ClosestPoint(underside)-underside).sqrMagnitude<tolerance*tolerance)return b;
            }
            return null;
        }
        void UpdatePhysicalNails(SiteObject right,SiteObject left)
        {
            if(CrewGuest){hammerHeadKnown=false;clawNail=null;return;}
            UpdateBracketAids();
            TrySeatHeldNail(ref held);TrySeatHeldNail(ref leftHeld);
            UpdateLooseDrillMagnet(right,left);
            foreach(var entry in placedNails.Values)if(entry.Board && entry.Nail)UpdatePlacedNailPose(entry);
            // Both hands can strike. Hard tool contacts are checked at the physical working face.
            if(!hammerHeadKnown){rightStriker=null;leftStriker=null;}
            hammerHeadKnown=true;
            CheckNailStrike(right,ref rightStriker,ref lastRightStrike);
            CheckNailStrike(left,ref leftStriker,ref lastLeftStrike);
            UpdateClaw(right && right.IsTool && right.Tool==ToolKind.Hammer ? right :
                left && left.IsTool && left.Tool==ToolKind.Hammer ? left:null);
        }
        Vector3 StrikePoint(SiteObject item,BoxCollider box)
        {
            if(item.IsTool){
                switch(item.Tool){
                    case ToolKind.Hammer:
                        var face=FindToolMarker(item,"FoundationHammerFace");
                        return face?face.position:item.transform.TransformPoint(box.center+Vector3.up*(box.size.y*.43f));
                    case ToolKind.Drill:return item.transform.TransformPoint(box.center-Vector3.up*(box.size.y*.5f));
                    case ToolKind.BrickTrowel:
                    case ToolKind.PlasteringFloat:
                    case ToolKind.Trowel:return item.transform.TransformPoint(box.center+new Vector3(0,-box.size.y*.44f,box.size.z*.20f));
                    case ToolKind.Screwdriver:
                    case ToolKind.Shovel:
                    case ToolKind.HandSaw:
                    case ToolKind.Welder:
                        return item.transform.TransformPoint(box.center+Vector3.forward*box.size.z*.44f);
                }
            }
            return box.transform.TransformPoint(box.center-Vector3.up*box.size.y*.5f);
        }
        static Transform FindToolMarker(SiteObject item,string name)
        {
            // Direct child markers share the fitted model's local coordinates.
            return item.transform.Find(name);
        }
        void CheckNailStrike(SiteObject item,ref SiteObject lastItem,ref Vector3 previous)
        {
            if(!item || (item.IsTool && (item.Tool==ToolKind.Pencil || item.Tool==ToolKind.Eraser || item.Tool==ToolKind.Paintbrush || item.Tool==ToolKind.ConcreteBucket || item.Tool==ToolKind.NailGun)) ||
                (!item.IsTool && !IsTimberStock(item.Stock) && item.Stock!=StockKind.Brick && item.Stock!=StockKind.Drywall && !IsSteelStock(item.Stock))){
                lastItem=null;return;
            }
            var box=item.GetComponentInChildren<BoxCollider>();
            if(!box){lastItem=null;return;}
            var head=StrikePoint(item,box);var from=previous;previous=head;
            if(lastItem!=item){lastItem=item;return;}
            var delta=head-from;
            if(Time.unscaledTime<nextHammerStrike || delta.sqrMagnitude>.45f*.45f || delta.sqrMagnitude<.008f*.008f)return;
            foreach(var nail in placedNails.Values){
                if(!nail.Board || !nail.Nail || item==nail.Board || nail.Nail.Stock!=StockKind.Nail || nail.Strikes>=3)continue;
                var axis=FastenerAxis(nail);var target=FastenerHead(nail);
                if(Vector3.Dot(delta,-axis)<.009f || Vector3.Dot(from-target,axis)<-.012f)continue;
                float along=Mathf.Clamp01(Vector3.Dot(target-from,delta)/delta.sqrMagnitude);
                if((from+along*delta-target).sqrMagnitude>.037f*.037f)continue;
                var backing=NailBacking(nail);if(backing && item==backing)continue;
                nail.Strikes++;UpdatePlacedNailPose(nail);crewRevision++;
                nextHammerStrike=Time.unscaledTime+.15f;PlayHammerImpact(target);Feedback(.30f);
                if(nail.Strikes==3){CompleteFastener(nail,backing);RecordWorkshopPractice("hammer");}
                return;
            }
        }
        void CompleteFastener(PlacedNail fastener,SiteObject backing)
        {
            fastener.ExplicitBacking=true;
            if(backing && (joints.Count<2000 || joints.Any(j=>SameFastenerPair(j,fastener.Board,backing)))){
                fastener.Backing=backing;
                if(fastener.Board.Stock==StockKind.AngleBracket)CommitBracketAid(fastener.Board,backing);
                EnsureFastenerJoint(fastener.Board,backing);
            }else fastener.Backing=null;
        }
        SiteObject AttachedFastenerBacking(PlacedNail fastener)=>
            fastener.ExplicitBacking?fastener.Backing:NailBacking(fastener);
        void EnsureFastenerJoint(SiteObject board,SiteObject backing)
        {
            if(!joints.Any(j=>SameFastenerPair(j,board,backing)))Link(board,backing);
        }
        static bool SameFastenerPair(JointData joint,SiteObject a,SiteObject b)=>
            (joint.A==a.Id && joint.B==b.Id)||(joint.A==b.Id && joint.B==a.Id);
        void UpdateClaw(SiteObject hammer)
        {
            var marker=hammer?FindToolMarker(hammer,"FoundationHammerClaw"):null;
            if(!marker){clawTool=null;clawNail=null;return;}
            var point=marker.position;
            if(clawTool!=hammer){clawTool=hammer;clawNail=null;lastClaw=point;return;}
            var advance=point-lastClaw;lastClaw=point;
            if(advance.sqrMagnitude>.30f*.30f){clawNail=null;return;}
            if(clawNail!=null){
                if(!clawNail.Nail || !clawNail.Board || !placedNails.ContainsKey(clawNail.Nail.Id)){clawNail=null;return;}
                var axis=FastenerAxis(clawNail);
                var pull=point-pullStart;
                var outward=Vector3.Dot(pull,axis);
                if((pull-outward*axis).sqrMagnitude>.042f*.042f || outward<-.025f){clawNail=null;return;}
                if(outward>.026f){var lifted=clawNail;clawNail=null;ExtractNail(lifted);}
                return;
            }
            float nearest=.026f*.026f;PlacedNail best=null;
            foreach(var nail in placedNails.Values){
                if(!nail.Nail || !nail.Board || nail.Nail.Stock!=StockKind.Nail || nail.Strikes==0)continue;
                var axis=FastenerAxis(nail);var target=FastenerHead(nail);
                var offset=point-target;float d=offset.sqrMagnitude;
                if(d<nearest && Vector3.Dot(offset,axis)<.018f && Mathf.Abs(Vector3.Dot(hammer.transform.up,axis))<.89f){best=nail;nearest=d;}
            }
            if(best!=null){clawNail=best;pullStart=point;Feedback(.10f);}
        }
        void ExtractNail(PlacedNail nail)
        {
            var b=AttachedFastenerBacking(nail);
            var axis=FastenerAxis(nail);var target=nail.Nail;
            placedNails.Remove(target.Id);
            if(nail.Strikes==3)RemoveLastFastenerJoint(nail,b);
            target.transform.position+=axis*.065f;
            target.Body.detectCollisions=true;target.Body.isKinematic=false;
            target.Body.linearVelocity=axis*.25f;
            crewRevision++;Feedback(.29f);
        }
        void RemoveLastFastenerJoint(PlacedNail removed,SiteObject backing)
        {
            var board=removed.Board;
            if(!board || !backing || placedNails.Values.Any(x=>x!=removed && x.Strikes==3 && x.Board && x.Nail &&
                ((x.Board==board && AttachedFastenerBacking(x)==backing) ||
                 (x.Board==backing && AttachedFastenerBacking(x)==board))))return;
            if(HasWeldSeam(board,backing))return;
            int index=joints.FindIndex(j=>SameFastenerPair(j,board,backing));
            if(index<0)return;
            var owner=joints[index].A==board.Id?board:backing;
            var mate=owner==board?backing:board;
            var joint=owner.GetComponents<FixedJoint>().FirstOrDefault(j=>j && j.connectedBody==mate.Body);
            if(joint){joint.connectedBody=null;Destroy(joint);}
            joints.RemoveAt(index);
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
                if(!board || !IsTimberStock(board.Stock) || board==held || board==leftHeld)continue;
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
            var bit=drill.WorkingTip?drill.WorkingTip.position:drill.transform.TransformPoint(box.center+Vector3.forward*(box.size.z*.50f));
            bool reverse=ToolAlternate(drill);
            var best=FindScrewContact(bit,drill.transform.forward,out var backing,reverse);
            ApplyScrewProgress(best,backing,(reverse?-1f:1f)*Mathf.Min(.05f,dt)/ScrewDriveSeconds,reverse);
        }

        PlacedNail FindScrewContact(Vector3 bit,Vector3 direction,out SiteObject backing,bool reverse=false)
        {
            PlacedNail best=null;backing=null;float nearest=.020f*.020f;
            foreach(var entry in placedNails.Values){
                if(!entry.Board || !entry.Nail || entry.Nail.Stock!=StockKind.Screw || (reverse?entry.DriveProgress<=0:entry.DriveProgress>=1))continue;
                var axis=FastenerAxis(entry);
                if(Vector3.Dot(direction,-axis)<.94f)continue;
                var head=entry.Nail.transform.position+axis*(entry.Nail.Extents.y*.5f);
                float distance=(bit-head).sqrMagnitude;
                if(distance>=nearest || Vector3.Dot(bit-head,axis)<-.006f)continue;
                var supports=reverse?AttachedFastenerBacking(entry):NailBacking(entry);
                if(!reverse && entry.Board.Stock==StockKind.AngleBracket && !supports)continue;
                best=entry;backing=supports;nearest=distance;
            }
            return best;
        }
        void ApplyScrewProgress(PlacedNail screw,SiteObject backing,float amount,bool reverse=false)
        {
            if(screw==null || !float.IsFinite(amount))return;
            if(!reverse && screw.Board.Stock==StockKind.AngleBracket &&
               (!backing || (joints.Count>=2000 && !joints.Any(j=>SameFastenerPair(j,screw.Board,backing)))))return;
            float progress=Mathf.Clamp01(screw.DriveProgress+amount);
            if(Mathf.Abs(progress-screw.DriveProgress)<.00001f)return;
            bool wasJoined=screw.Strikes>=3;
            screw.DriveProgress=progress;UpdatePlacedNailPose(screw);crewRevision++;
            if(reverse && amount<0){
                if(wasJoined){screw.Strikes=0;RemoveLastFastenerJoint(screw,backing);screw.Backing=null;screw.ExplicitBacking=true;}
                if(progress<=0){
                    var loose=screw.Nail;var axis=FastenerAxis(screw);
                    placedNails.Remove(loose.Id);
                    loose.transform.position+=axis*.018f;
                    loose.Body.detectCollisions=true;loose.Body.isKinematic=false;
                    loose.Body.linearVelocity=axis*.12f;
                    if(screw.Board.Stock==StockKind.AngleBracket)TryParkBracketPlacement(screw.Board);
                    lastMagnetScrew=loose;noMagnetUntil=Time.unscaledTime+.65f;
                    Feedback(.26f);
                }
                return;
            }
            if(screw.DriveProgress>=1){
                screw.Strikes=3;CompleteFastener(screw,backing);Feedback(.35f);
                RecordWorkshopPractice(manualDriver && manualScrew==screw?"screwdriver":"drill");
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
            if(weldContactGlow)weldContactGlow.SetActive(false);StopWeldArc();
        }
        readonly Collider[] weldContactHits=new Collider[64];
        bool WeldableSteel(SiteObject o)=>o && !o.IsTool && WeldableWorkshopStock(o.Stock) && o.gameObject.activeInHierarchy && pieces.Contains(o);
        void UpdatePhysicalWeld(SiteObject tool,bool powered,float dt)
        {
            if(!powered || !tool || !tool.IsTool || tool.Tool!=ToolKind.Welder || !tool.WorkingTip ||
               (CrewGuest && !CanPresentGuestMetalTool(tool))){ResetWeldContact();return;}
            var tip=tool.WorkingTip.position;
            if(!FinitePoint(tip) || !InSite(tip)){ResetWeldContact();return;}
            SiteObject first=null,second=null;
            Vector3 firstPoint=default,secondPoint=default;
            const float arcReach=.041f;
            float aDistance=arcReach*arcReach,bDistance=aDistance;
            int contactCount=Physics.OverlapSphereNonAlloc(tip,arcReach,weldContactHits,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Collider firstCollider=null;
            for(int i=0;i<contactCount;i++){
                var collider=weldContactHits[i];var p=collider.GetComponentInParent<SiteObject>();
                if(!WeldableSteel(p))continue;
                var point=collider.ClosestPoint(tip);
                float distance=(point-tip).sqrMagnitude;
                if(distance<aDistance){first=p;firstCollider=collider;firstPoint=point;aDistance=distance;}
            }
            if(!first){ResetWeldContact();return;}
            if(joints.Count<2000){
                for(int i=0;i<contactCount;i++){
                    var collider=weldContactHits[i];var p=collider.GetComponentInParent<SiteObject>();
                    if(p==first || !WeldableSteel(p) || HasWeldSeam(first,p))continue;
                    var point=collider.ClosestPoint(tip);
                    float distance=(point-tip).sqrMagnitude;
                    if(distance>=bDistance)continue;
                    // The actual surfaces must meet at the torch, not just be somewhere within the arc radius.
                    var contact=firstCollider.ClosestPoint(point);
                    if(!WeldContactCanJoin(contact,point,tip,arcReach) || (contact-firstPoint).sqrMagnitude>.024f*.024f)continue;
                    if((collider.ClosestPoint(contact)-contact).sqrMagnitude>WeldJoinGap*WeldJoinGap)continue;
                    second=p;secondPoint=(contact+point)*.5f;bDistance=distance;
                }
            }
            var seam=second?secondPoint:firstPoint;
            bool same=(first==weldA && second==weldB)||(first==weldB && second==weldA);
            weldContactSeconds=AccumulateWeldContact(weldContactSeconds,dt,same,true);weldA=first;weldB=second;
            if(!weldContactGlow){
                var metal=Mat(new Color(.95f,.44f,.10f),.10f);
                metal.EnableKeyword("_EMISSION");metal.SetColor("_EmissionColor",new Color(.35f,.13f,.02f));
                weldContactGlow=Box("Weld contact glow",seam,new(.014f,.014f,.014f),metal,null,false);
                var c=weldContactGlow.GetComponent<Collider>();if(c)c.enabled=false;
            }
            weldContactGlow.transform.position=seam;weldContactGlow.SetActive(true);
            UpdateWeldArc(seam,tool.transform.up);
            if(CrewGuest)return;
            if(!second){
                if(weldContactSeconds>=.085f && DrawSurfaceWeldBead(first,seam,tool.transform.forward))
                    RecordWorkshopPractice("weld");
                return;
            }
            if(weldContactSeconds<.72f)return;
            EnsureFastenerJoint(first,second);DrawWeldSeam(first,second,seam);
            ResetWeldContact();Feedback(.44f);RecordWorkshopPractice("weld");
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
            if(a.Stock==StockKind.Timber)Step("Join");
        }
        void Link(SiteObject a,SiteObject b)
        {
            StabilizeAssemblyBody(a.Body);StabilizeAssemblyBody(b.Body);
            var j=a.gameObject.AddComponent<FixedJoint>();j.connectedBody=b.Body;
            j.breakForce=float.PositiveInfinity;j.breakTorque=float.PositiveInfinity;
            // Do not use PhysX preprocessing to amplify contradictory constraints
            // in dense fastener loops; all pieces are already at their authored pose.
            j.enablePreprocessing=false;
            crewRevision++;j.enableCollision=false;joints.Add(new JointData{A=a.Id,B=b.Id});
        }
        WorldData CaptureWorkshop()
        {
            var w=new WorldData{Shutter=new ShutterData{Travel=shutterTravel},ShutterClosed=shutterPanel.activeSelf,TutorialStepPlusOne=tutorial+1,TutorialPaused=tutorialPaused,SignedOrders=signedOrders,OrderAccepted=orderAccepted,Joints=new(joints),SurveyLines=new(surveyLines),Excavations=new(digs),EarthworkVersion=1,SoilLegacyCuts=legacyEarthworkCuts,SoilDeposits=new(soilDeposits),ShovelLoad=shovelLoad};
            w.Hinges=new(workshopHinges);
            CaptureSurveyEarthwork(w);
            w.PlacedTools=tools.Where(t=>t && t.PaletteManaged && t.gameObject.activeSelf).Select(t=>new ToolPlacementData{Kind=t.Tool,Slot=PaletteSlotOf(t),Position=ToolInExpandedBelt(t)?t.HomePosition:t.transform.position,Rotation=ToolInExpandedBelt(t)?t.HomeRotation:t.transform.rotation}).ToList();
            w.Nails=placedNails.Values.Select(n=>new NailData{NailId=n.Nail.Id,BoardId=n.Board.Id,LocalPoint=n.LocalPoint,LocalNormal=n.LocalNormal,LocalDriveAxis=n.LocalDriveAxis,Strikes=n.Strikes,DriveProgress=n.DriveProgress,ExplicitBacking=n.ExplicitBacking,BackingId=n.Backing?n.Backing.Id:null}).ToList();
            w.Pieces=pieces.Select(x=>new PieceData
            {
                Id=x.Id,WasCut=x.WasCut,CutFootprint=x.CutFootprint,MetalCut=x.MetalCut,SupplyUnits=x.SupplyUnits,BucketSoil=x.BucketSoil,MortarUnits=x.MortarUnits,WheelbarrowSoil=WheelbarrowSoilForSave(x),WheelbarrowGravel=WheelbarrowGravelForSave(x),WorkshopMachineSoil=WorkshopMachineSoilForSave(x),DrywallScored=x.DrywallScored,DrywallScoreX=x.DrywallScoreX,Stock=x.Stock,Position=x.transform.position,Size=x.Extents,Rotation=x.transform.rotation,Marks=new(x.Marks),FastenerTargets=new(x.FastenerTargets),PaintColour=x.PaintColour,Paint=x.Paint.Count==0?null:new(x.Paint),Incisions=x.Incisions.Count==0?null:new(x.Incisions)
            }).ToList();
            if(RequiresVolumeWorkshopSchema(w))w.Schema=4;
            else if(w.Pieces.Any(NeedsCurrentWorkshopSchema))w.Schema=3;
            return w;
        }
        static bool NeedsMetalWorkshopSchema(PieceData p)=>p!=null && p.MetalCut!=null;
        static bool RequiresVolumeWorkshopSchema(WorldData w)
        {
            if(w.Pieces.Any(NeedsMetalWorkshopSchema))return true;
            if(!w.Pieces.Any(p=>p!=null && p.Stock==StockKind.AngleBracket))return false;
            var bracketIds=new HashSet<string>(w.Pieces.Where(p=>p!=null && p.Stock==StockKind.AngleBracket).Select(p=>p.Id));
            return w.Joints.Any(j=>j!=null && j.HasWeld && (bracketIds.Contains(j.A)||bracketIds.Contains(j.B)));
        }
        static bool NeedsCurrentWorkshopSchema(PieceData piece)=>piece!=null &&
            (HasCutFootprint(piece.CutFootprint) || piece.Stock is StockKind.MaterialBucket or StockKind.DirtPatch or StockKind.SandPatch
             or StockKind.WaterPatch or StockKind.TrafficCone or StockKind.StreetBarrier or StockKind.Scaffold);
        // Keep the serialized enum values stable. Old worlds keep their unrelated stock,
        // fasteners, joints and terrain; remove retired gameplay only in the loaded copy.
        static void RemoveRetiredWorkshopItems(WorldData world)
        {
            if(world==null)return;
            var retired=new HashSet<string>(StringComparer.Ordinal);
            world.Pieces?.RemoveAll(p=>{
                if(p==null || (p.Stock!=StockKind.Concrete && p.Stock!=StockKind.CementBag && p.Stock!=StockKind.WaterCan))return false;
                if(!string.IsNullOrEmpty(p.Id))retired.Add(p.Id);
                return true;
            });
            world.Joints?.RemoveAll(j=>j!=null && (retired.Contains(j.A) || retired.Contains(j.B)));
            world.PlacedTools?.RemoveAll(t=>t!=null && (t.Kind==ToolKind.ConcreteBucket || t.Kind==ToolKind.NailGun));
            if(world.SignedOrders==4)world.SignedOrders=3;
            if(world.SignedOrders>=3)world.OrderAccepted=false;
            world.Concrete=null;world.Mixer=null;
        }
        static void ValidateWorkshop(WorldData w)
        {
            if(w?.Shutter!=null && (!float.IsFinite(w.Shutter.Travel) || w.Shutter.Travel<0 || w.Shutter.Travel>1))throw new InvalidDataException("Invalid shutter position");
            if(w==null||w.Schema<1||w.Schema>4||w.SignedOrders<0||w.SignedOrders>Orders.Length||w.TutorialStepPlusOne<0||w.TutorialStepPlusOne>8||w.Pieces==null||w.Excavations==null||w.Joints==null||
                (w.Schema<3 && w.Pieces.Any(NeedsCurrentWorkshopSchema))||(w.Schema<4 && RequiresVolumeWorkshopSchema(w))||
                w.Pieces.Count(NeedsMetalWorkshopSchema)>MaxVolumeCutPieces||w.Pieces.Count>400||w.Pieces.Sum(p=>p?.Paint?.Count??0)>MaxWorldPaintTiles||w.Pieces.Sum(p=>p?.Incisions?.Count??0)>MaxWorldIncisions||w.Excavations.Count>MaxEarthworkRecords||w.Joints.Count>2000||!ValidEarthwork(w)||
                w.Pieces.Any(p=>p==null||string.IsNullOrEmpty(p.Id)||!Enum.IsDefined(typeof(StockKind),p.Stock)||!Finite(p.Size)||!Finite(p.Position)||
                (p.Stock==StockKind.CementBag && (p.SupplyUnits<0 || p.SupplyUnits>1 || !Resources.Load<GameObject>("WorkshopModels/cement_bag/Mesh")))||
                (p.Stock==StockKind.WaterCan && (p.SupplyUnits<0 || p.SupplyUnits>4 || !Resources.Load<GameObject>("WorkshopModels/watering_can_metal_01/Mesh")))||
                (p.Stock==StockKind.AggregateBucket && (!ValidAggregateUnits(p.SupplyUnits) ||
                  (p.Size-AggregateBucketSize).sqrMagnitude>.001f*.001f || !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh")))||
                (p.Stock==StockKind.MortarBucket && (p.SupplyUnits<0 || p.SupplyUnits>MortarBucketCapacity || (p.Size-MortarBucketSize).sqrMagnitude>.000001f || !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh")))||
                (p.MortarUnits<0 || p.MortarUnits>(p.Stock==StockKind.Brick?3:0))||
                (p.Stock==StockKind.GravelPatch && (p.SupplyUnits!=0 || (p.Size-GravelPatchSize).sqrMagnitude>.001f*.001f))||
                !ValidPaintPiece(p)||!ValidCarving(p)||!ValidCutFootprint(p)||(p.Stock==StockKind.PaintPot && !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh"))||
                !ValidMetalCut(p)||(p.MetalCut!=null && p.SupplyUnits!=0)||
                (p.MetalCut==null && p.Stock==StockKind.AngleBracket && (p.SupplyUnits!=0 || (p.Size-AngleBracketSize).sqrMagnitude>1e-6f))||
                (p.MetalCut==null && p.Stock==StockKind.SheetSteel && (p.SupplyUnits!=0 || !(ValidSheetSteelSize(p.Size) || ValidCutSheetSteel(p))))||
                (p.MetalCut==null && !ValidExpandedStock(p))||!ValidBulkCargo(p)||!ValidWheelbarrowCargo(p)||!ValidWorkshopMachineCargo(p)||
                (p.Stock==StockKind.SurveyStake && (p.SupplyUnits!=0 || (p.Size-StakeSize).sqrMagnitude>.001f*.001f || !InSite(p.Position) || !OutdoorDigCentre(p.Position) || Quaternion.Angle(p.Rotation,Quaternion.identity)>.5f))||
                ((p.Stock==StockKind.Nail || p.Stock==StockKind.Screw) && !ValidLooseFastenerSize(p.Stock,p.Size))||
                (p.DrywallScored && (p.Stock!=StockKind.Drywall || !float.IsFinite(p.DrywallScoreX) || Mathf.Abs(p.DrywallScoreX)>=p.Size.x*.5f-.075f))||
                p.Size.x<=0||p.Size.y<=0||p.Size.z<=0||p.Size.magnitude>10||p.Position.magnitude>200||!Finite(new(p.Rotation.x,p.Rotation.y,p.Rotation.z))||
                float.IsNaN(p.Rotation.w)||float.IsInfinity(p.Rotation.w)||Mathf.Abs(Quaternion.Dot(p.Rotation,p.Rotation)-1)>.05f||
                p.Marks==null||p.Marks.Count>200||p.Marks.Any(m=>!Finite(m))||(p.FastenerTargets!=null && (p.FastenerTargets.Count>100 || p.FastenerTargets.Any(m=>!Finite(m)))))||
                w.Pieces.Select(p=>p.Id).Distinct().Count()!=w.Pieces.Count||w.Excavations.Any(x=>!Finite(x)))
                throw new InvalidDataException("Invalid Foundation world.");
            if(w.PlacedTools!=null && (w.PlacedTools.Count>PaletteToolKinds.Length*TotalPaletteToolSlots ||
                w.PlacedTools.Any(t=>t==null || !PaletteToolKinds.Contains(t.Kind) || t.Slot<0 || t.Slot>=TotalPaletteToolSlots || !Finite(t.Position) || !InSite(t.Position) || !Unit(t.Rotation) ||
                    !ToolVisualSpec(t.Kind,out var asset,out _,out _,out _) || !Resources.Load<GameObject>("WorkshopModels/"+asset+"/Mesh")) ||
                w.PlacedTools.Select(t=>(t.Kind,t.Slot)).Distinct().Count()!=w.PlacedTools.Count))
                throw new InvalidDataException("Invalid placed tool data.");
            if(w.Nails!=null){
                if(w.Nails.Count>400 || w.Nails.Any(n=>n==null || string.IsNullOrEmpty(n.NailId) || string.IsNullOrEmpty(n.BoardId) || !Finite(n.LocalPoint) || !Finite(n.LocalNormal) || !Finite(n.LocalDriveAxis) || n.Strikes<0 || n.Strikes>3 || !float.IsFinite(n.DriveProgress) || n.DriveProgress<0 || n.DriveProgress>1) || w.Nails.Select(n=>n.NailId).Distinct().Count()!=w.Nails.Count)throw new InvalidDataException("Invalid nail data.");
                var piecesById=w.Pieces.ToDictionary(p=>p.Id);
                foreach(var n in w.Nails){
                    if(!piecesById.TryGetValue(n.NailId,out var nail) || (nail.Stock!=StockKind.Nail && nail.Stock!=StockKind.Screw) || !piecesById.TryGetValue(n.BoardId,out var board) || (!IsFastenerStock(board.Stock) && board.Stock!=StockKind.AngleBracket) ||
                       (n.LocalDriveAxis!=Vector3.zero && (Mathf.Abs(n.LocalDriveAxis.sqrMagnitude-1f)>.002f || Vector3.Dot(n.LocalDriveAxis,n.LocalNormal)<.499f)) ||
                       Mathf.Abs(n.LocalNormal.sqrMagnitude-1f)>.001f || Mathf.Abs(n.LocalNormal.x)+Mathf.Abs(n.LocalNormal.y)+Mathf.Abs(n.LocalNormal.z)>1.001f ||
                       Mathf.Abs(n.LocalPoint.x)>board.Size.x*.5f+.015f || Mathf.Abs(n.LocalPoint.y)>board.Size.y*.5f+.015f || Mathf.Abs(n.LocalPoint.z)>board.Size.z*.5f+.015f ||
                       (board.Stock==StockKind.AngleBracket ? (nail.Stock!=StockKind.Screw || !ValidBracketHole(n.LocalPoint,n.LocalNormal) || n.LocalDriveAxis!=n.LocalNormal || (n.Strikes==3 && string.IsNullOrEmpty(n.BackingId))) : (Mathf.Abs(Vector3.Dot(n.LocalPoint,n.LocalNormal)-Vector3.Dot(board.Size*.5f,new Vector3(Mathf.Abs(n.LocalNormal.x),Mathf.Abs(n.LocalNormal.y),Mathf.Abs(n.LocalNormal.z))))>.015f)) ||
                       (nail.Stock==StockKind.Nail ? n.DriveProgress!=0 : (n.Strikes!=0 && n.Strikes!=3) || (n.Strikes==3)!=(n.DriveProgress==1)) ||
                        (!string.IsNullOrEmpty(n.BackingId) && (!n.ExplicitBacking || n.Strikes!=3 ||
                         n.BackingId==n.BoardId || !piecesById.TryGetValue(n.BackingId,out var backing) || !IsFastenerStock(backing.Stock) || (board.Stock==StockKind.AngleBracket && !IsTimberStock(backing.Stock)) ||
                         !w.Joints.Any(j=>j!=null && ((j.A==n.BoardId && j.B==n.BackingId) || (j.B==n.BoardId && j.A==n.BackingId))))))throw new InvalidDataException("Invalid nail attachment.");
                }
            }
            if(w.Pieces.Count(p=>p.Stock==StockKind.WaterCan)>4 || w.Pieces.Count(p=>IsCargoBucket(p.Stock))>SoilBucketLimit)
                throw new InvalidDataException("Too many physical ingredient containers.");
            if(!ValidWorkshopHinges(w))throw new InvalidDataException("Invalid hinge attachment.");
            ValidateConcrete(w);ValidateSurvey(w);
            ValidateMixerPose(w.Mixer);
            var idSet=new HashSet<string>(w.Pieces.Select(p=>p.Id));
            if(w.Joints.Any(j=>j==null||j.A==j.B||!idSet.Contains(j.A)||!idSet.Contains(j.B)||!ValidWeldData(j)))
                throw new InvalidDataException("Invalid Foundation joint.");
            var weldableParts=new HashSet<string>(w.Pieces.Where(p=>WeldableWorkshopStock(p.Stock)).Select(p=>p.Id));
            if(w.Joints.Any(j=>j.HasWeld && (!weldableParts.Contains(j.A) || !weldableParts.Contains(j.B))))
                throw new InvalidDataException("A weld must join workshop metal.");
            var brackets=new HashSet<string>(w.Pieces.Where(p=>p.Stock==StockKind.AngleBracket).Select(p=>p.Id));
            if(brackets.Count>0 && w.Joints.Any(j=>!j.HasWeld && (brackets.Contains(j.A)||brackets.Contains(j.B)) &&
                (w.Nails==null || !w.Nails.Any(n=>n.Strikes==3 && brackets.Contains(n.BoardId) &&
                 ((n.BoardId==j.A && n.BackingId==j.B)||(n.BoardId==j.B && n.BackingId==j.A))))))
                throw new InvalidDataException("An angle-bracket joint requires a driven screw.");
            static bool Finite(Vector3 v)=>
                !float.IsNaN(v.x)&&!float.IsNaN(v.y)&&!float.IsNaN(v.z)&&!float.IsInfinity(v.x)&&!float.IsInfinity(v.y)&&!float.IsInfinity(v.z);
        }
        void RestoreWorkshop(WorldData w)
        {
            if(peerRackItem)DropPeerRack();
            ResetWorkshop();
            if(w.PlacedTools!=null)foreach(var saved in w.PlacedTools){
                var tool=PaletteToolAt(saved.Kind,saved.Slot,true);
                if(!tool)throw new InvalidDataException("Saved tool unavailable.");
                SetPaletteToolPose(tool,saved.Position,saved.Rotation);
            }
            var map=new Dictionary<string,SiteObject>();
            foreach(var p in w.Pieces)
            {
                var o=Spawn(p.Stock,p.Size,p.Position,p.Rotation,p.Id);ApplyCutFootprint(o,p.CutFootprint);ApplyMetalCut(o,p.MetalCut);map.Add(p.Id,o);o.SupplyUnits=p.SupplyUnits;o.BucketSoil=p.BucketSoil;o.MortarUnits=p.MortarUnits;RefreshMortarBucket(o);RefreshBrickMortar(o);RefreshAggregateFill(o);RestoreWheelbarrowCargo(o,p);RestoreWorkshopMachineCargo(o,p);o.PaintColour=p.PaintColour;RefreshPaintPot(o);RestorePaint(o,p.Paint);RestoreIncisions(o,p.Incisions);o.WasCut=p.WasCut;if(p.DrywallScored)SetDrywallScore(o,p.DrywallScoreX);if(o.WasCut)o.InspectionLabel+="   /   cut";
                foreach(var m in p.Marks)AddMark(o,m);
                if(p.FastenerTargets!=null)o.FastenerTargets.AddRange(p.FastenerTargets);
            }
            foreach(var j in w.Joints)if(map.TryGetValue(j.A,out var a)&&map.TryGetValue(j.B,out var b)&&a!=b){
                Link(a,b);
                if(j.HasWeld && WeldableWorkshopStock(a.Stock) && WeldableWorkshopStock(b.Stock)){
                    var restored=joints[joints.Count-1];
                    restored.HasWeld=true;restored.WeldPoint=j.WeldPoint;restored.WeldAlong=j.WeldAlong;
                    RestoreWeldSeam(restored,a);
                }
            }
            if(w.Nails!=null)foreach(var saved in w.Nails){
                var nail=map[saved.NailId];var board=map[saved.BoardId];nail.Body.isKinematic=true;nail.Body.detectCollisions=false;
                var entry=new PlacedNail{Nail=nail,Board=board,LocalPoint=saved.LocalPoint,LocalNormal=saved.LocalNormal,LocalDriveAxis=saved.LocalDriveAxis,Strikes=saved.Strikes,DriveProgress=saved.DriveProgress,ExplicitBacking=saved.ExplicitBacking,Backing=string.IsNullOrEmpty(saved.BackingId)?null:map[saved.BackingId]};
                placedNails.Add(nail.Id,entry);UpdatePlacedNailPose(entry);
            }
            RestoreWorkshopHinges(w,map);
            ReplayEarthwork(w);
            SetSurveyLines(w.SurveyLines);
            SetShutterTravel(w.Shutter!=null?w.Shutter.Travel:(w.ShutterClosed?1f:0f));

            tutorial=w.TutorialStepPlusOne-1;tutorialPaused=w.TutorialPaused;
            signedOrders=w.SignedOrders;orderAccepted=w.OrderAccepted && signedOrders<Orders.Length;
            crewRevision++;
        }

        bool TrySaveWorkshop()=>WriteWorkshopSlot(workshopSlot,worldSaveName,worldSaveIdentity,true);
        bool WriteWorkshopSlot(int slot,string name,string identity,bool announce)
        {
            if(CrewGuest){Tell("Only the host can save this world.");return false;}
            if(!CanWriteWorldSlot(slot)){Tell("Choose a writable save slot.");return false;}
            try {
                var w=CaptureWorkshop();
                w.DisplayName=name;w.SaveIdentity=identity;w.MultiplayerWorldId=EnsureMultiplayerWorldId();
                if(!tutorialPaused && tutorial==milestones.Length-1)w.TutorialStepPlusOne=milestones.Length+1;
                var path=SlotPath(slot);var temp=path+".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var content=JsonUtility.ToJson(w,true);
                if(System.Text.Encoding.UTF8.GetByteCount(content)>8_000_000)throw new InvalidDataException("Save exceeds size cap.");
                File.WriteAllText(temp,content);
                if(File.Exists(path))File.Replace(temp,path,restoredBackup && slot==workshopSlot?null:path+".bak");
                else File.Move(temp,path);
                if(announce){Tell("Saved to slot "+(slot+1)+".");Step("Save");}
                if(slot==workshopSlot)restoredBackup=false;
                return true;
            }
            catch(Exception e){Debug.LogWarning("Workshop save failed: "+e.Message);Tell("Save failed. Existing world file was kept.");return false;}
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
                RemoveRetiredWorkshopItems(w);
                ValidateWorkshop(w);
                RestoreWorkshop(w);
                SelectSlot(slot);restoredBackup=backup;ApplyLoadedWorldSave(slot,w,backup);
                Tell("World loaded: "+pieces.Count+" pieces.");return true;
            }
            catch(Exception e){Debug.LogWarning("Workshop load failed: "+e.Message);Tell("Could not load this file. Try Load backup on the world selection screen.");return false;}

        }
    }
}
