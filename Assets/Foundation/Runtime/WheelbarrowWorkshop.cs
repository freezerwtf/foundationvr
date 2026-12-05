using UnityEngine;

namespace Freezer.Foundation
{
    public sealed class WheelbarrowCargo : MonoBehaviour
    {
        public Transform Wheel,Fill;
        public float Soil,TipUntil,LastLoadAttempt;
        public int Gravel;
    }

    public sealed partial class FoundationWorld
    {
        const int WheelbarrowMaterialId=23,WheelbarrowGravelCapacity=6;
        const float WheelbarrowSoilCapacity=MaxShovelLoad*3f;
        static readonly Vector3 WheelbarrowSize=new(.54f,.60f,1.78f);
        static readonly Vector3 BarrowAxle=new(0,-.105f,.70f);
        static readonly Vector3 BarrowTrough=new(0,.23f,.13f);
        Material wheelbarrowEnamel;
        readonly RaycastHit[] barrowSweepHits=new RaycastHit[16];
        bool BuildWheelbarrow(Transform root,Vector3 size,bool collision)
        {
            if(!PlaceImported("wheelbarrow_cc0",root,Vector3.zero,size,Quaternion.identity,out _,true))return false;
            wheelbarrowEnamel??=Shaded("Wheelbarrow green enamel",new Color(.18f,.35f,.22f),.34f);
            Transform wheel=null;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true)){
                if(renderer.name.Contains("Barrow_Wheel")){renderer.sharedMaterial=dark;wheel=renderer.transform;}
                else if(renderer.name.Contains("Barrow_Grip"))renderer.sharedMaterial=dark;
                else if(renderer.name.Contains("Barrow_Tray"))renderer.sharedMaterial=wheelbarrowEnamel;
                else renderer.sharedMaterial=steel;
            }
            if(!collision)return true;
            ExpandedCollider(root,BarrowTrough+Vector3.down*.15f,new(.50f,.18f,.70f));
            ExpandedCollider(root,BarrowAxle,new(.082f,.38f,.38f));
            ExpandedCollider(root,new(-.193f,-.105f,-.29f),new(.033f,.38f,.070f));
            ExpandedCollider(root,new(.193f,-.105f,-.29f),new(.033f,.38f,.070f));
            ExpandedCollider(root,new(-.188f,.020f,-.50f),new(.055f,.075f,.71f));
            ExpandedCollider(root,new(.188f,.020f,-.50f),new(.055f,.075f,.71f));
            var state=root.gameObject.AddComponent<WheelbarrowCargo>();state.Wheel=wheel;
            var fill=GameObject.CreatePrimitive(PrimitiveType.Sphere);fill.name="Wheelbarrow load";
            fill.transform.SetParent(root,false);var collider=fill.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            state.Fill=fill.transform;fill.SetActive(false);
            return true;
        }
        static WheelbarrowCargo FindBarrow(SiteObject item)=>item && !item.IsTool && item.Stock==StockKind.Wheelbarrow?
            item.GetComponent<WheelbarrowCargo>():null;
        static bool ValidWheelbarrowCargo(PieceData item)
        {
            if(item.Stock!=StockKind.Wheelbarrow)return item.WheelbarrowSoil==0f && item.WheelbarrowGravel==0;
            return item.SupplyUnits==0 && (item.Size-WheelbarrowSize).sqrMagnitude<1e-6f &&
                float.IsFinite(item.WheelbarrowSoil) && item.WheelbarrowSoil>=0 && item.WheelbarrowSoil<=WheelbarrowSoilCapacity &&
                item.WheelbarrowGravel>=0 && item.WheelbarrowGravel<=WheelbarrowGravelCapacity &&
                (item.WheelbarrowSoil==0f || item.WheelbarrowGravel==0) &&
                Resources.Load<GameObject>("WorkshopModels/wheelbarrow_cc0/Mesh");
        }
        float WheelbarrowSoilForSave(SiteObject item)=>FindBarrow(item) is WheelbarrowCargo barrow?barrow.Soil:0f;
        int WheelbarrowGravelForSave(SiteObject item)=>FindBarrow(item) is WheelbarrowCargo barrow?barrow.Gravel:0;
        void RestoreWheelbarrowCargo(SiteObject item,PieceData save)
        {
            var state=FindBarrow(item);if(!state)return;
            state.Soil=save.WheelbarrowSoil;state.Gravel=save.WheelbarrowGravel;
            RefreshWheelbarrow(item,state);
        }
        void RefreshWheelbarrow(SiteObject item,WheelbarrowCargo state)
        {
            if(!state.Fill)return;
            float fraction=state.Gravel>0?state.Gravel/(float)WheelbarrowGravelCapacity:state.Soil/WheelbarrowSoilCapacity;
            bool loaded=fraction>.001f;
            state.Fill.gameObject.SetActive(loaded);
            if(loaded){
                state.Fill.localPosition=BarrowTrough+Vector3.down*Mathf.Lerp(.095f,.040f,fraction);
                state.Fill.localScale=new Vector3(Mathf.Lerp(.28f,.43f,fraction),Mathf.Lerp(.045f,.13f,fraction),Mathf.Lerp(.42f,.63f,fraction));
                state.Fill.GetComponent<Renderer>().sharedMaterial=state.Gravel>0?
                    Surface("garage_floor",new Color(.38f,.37f,.33f),.04f,0,Vector2.one):dirt;
            }
            if(!item.Body.isKinematic)item.Body.mass=19f+fraction*19f;
        }
        bool TryLoadWheelbarrow(Vector3 scoop,SiteObject shovel)
        {
            if(CrewGuest || !shovel || shovelLoad<=SoilNoiseEpsilon)return false;
            foreach(var item in pieces){
                var state=FindBarrow(item);
                if(!state || item==held || item==leftHeld || !item.gameObject.activeInHierarchy || item.BuriedByEarthwork)continue;
                Vector3 local=item.transform.InverseTransformPoint(scoop)-BarrowTrough;
                if(Mathf.Abs(local.x)>.245f || Mathf.Abs(local.z)>.34f || local.y<-.10f || local.y>.30f)continue;
                if(Time.unscaledTime<state.LastLoadAttempt)return true;
                state.LastLoadAttempt=Time.unscaledTime+.45f;
                if(shovelGravelScoops>0){
                    if(state.Soil>SoilNoiseEpsilon || state.Gravel>=WheelbarrowGravelCapacity){Tell("This wheelbarrow cannot take another gravel scoop.");return true;}
                    int moved=Mathf.Min(shovelGravelScoops,WheelbarrowGravelCapacity-state.Gravel);
                    state.Gravel+=moved;shovelGravelScoops-=moved;
                    SetShovelLoad(shovelGravelScoops*GravelScoopLoad,shovelGravelScoops,shovel);
                }else{
                    if(state.Gravel>0 || WheelbarrowSoilCapacity-state.Soil<=SoilNoiseEpsilon){Tell("This wheelbarrow cannot take another soil scoop.");return true;}
                    float moved=Mathf.Min(shovelLoad,WheelbarrowSoilCapacity-state.Soil);
                    state.Soil=Mathf.Min(WheelbarrowSoilCapacity,state.Soil+moved);
                    SetShovelLoad(shovelLoad-moved,shovelScoops,shovel);
                }
                soilDumpArmed=false;digArmed=haveDigSample=false;nextBladeDig=Time.unscaledTime+.18f;
                RefreshWheelbarrow(item,state);PlayWorkshopCue(state.Gravel>0?WorkshopCue.GravelDump:WorkshopCue.SoilDump,scoop);
                Tell(state.Gravel>0?"Gravel loaded into wheelbarrow.":"Soil loaded into wheelbarrow.");Feedback(.17f);crewRevision++;return true;
            }
            return false;
        }
        bool TryUseWheelbarrow(RaycastHit hit)
        {
            if(!hardwareXR && held && held.IsTool && held.Tool==ToolKind.Shovel){
                var target=hit.collider.GetComponentInParent<SiteObject>();
                if(FindBarrow(target))return TryLoadWheelbarrow(target.transform.TransformPoint(BarrowTrough),held);
            }
            var item=FindBarrow(held)?held:!held && FindBarrow(leftHeld)?leftHeld:null;
            var state=FindBarrow(item);if(!state || CrewGuest)return false;
            if(state.Soil<=SoilNoiseEpsilon && state.Gravel==0){Tell("Wheelbarrow is empty. Tip a loaded shovel into the tray.");return true;}
            if(Time.unscaledTime<state.TipUntil)return true;
            var point=hit.point;var near=item.transform.TransformPoint(BarrowAxle);var delta=Vector3.ProjectOnPlane(point-near,Vector3.up);
            if(!(hit.collider is TerrainCollider) || !OutdoorDigCentre(point) || delta.sqrMagnitude>1.45f*1.45f ||
                 Vector3.Dot(delta,Facing(item.transform.rotation))<-.10f){
                Tell("Aim at clear outdoor ground in front of the wheel.");return true;
            }
            bool gravel=state.Gravel>0;
            if(gravel){
                if(!TrySpreadGravel(point+Vector3.up*.24f)){Tell("Gravel needs a clear patch of dirt.");return true;}
                state.Gravel--;
            }else{
                float amount=Mathf.Min(MaxShovelLoad,state.Soil);
                float deposited=DepositSoil(point,amount,true);
                if(deposited<=SoilNoiseEpsilon){Tell("Soil needs a clear patch of dirt.");return true;}
                state.Soil-=deposited;if(state.Soil<SoilNoiseEpsilon)state.Soil=0;
            }
            state.TipUntil=Time.unscaledTime+.55f;
            RefreshWheelbarrow(item,state);crewRevision++;
            PlayWorkshopCue(gravel?WorkshopCue.GravelDump:WorkshopCue.SoilDump,point);Feedback(.20f);
            Tell((state.Soil>SoilNoiseEpsilon || state.Gravel>0)?"Load tipped. Pull trigger again to empty the rest.":"Wheelbarrow emptied.");return true;
        }
        bool TryRollWheelbarrow(SiteObject item,Transform hand,Vector3 handPoint)
        {
            var state=FindBarrow(item);if(!state)return false;
            Vector3 heading=Facing(eyes.rotation);
            Quaternion turn=Quaternion.LookRotation(heading);
            bool left=hand==leftAnchor;
            float lateral=hardwareXR?(left?-.187f:.187f):0;
            var handle=new Vector3(lateral,.025f,-.81f);
            if(!hardwareXR)handPoint=eyes.position+heading*.48f-Vector3.up*.74f;
            var wanted=handPoint-turn*handle;
            var wheelPoint=wanted+turn*BarrowAxle;
            if(!TryGroundFloor(wheelPoint,out float floor))return true;
            wanted.y=floor+.30f;
            float frame=Mathf.Min(Time.unscaledDeltaTime,.035f);
            Vector3 prior=item.transform.position;
            var next=Vector3.MoveTowards(prior,wanted,Mathf.Max(.035f,frame*2.65f));
            if(Mathf.Abs(next.y-prior.y)>.28f)return true;
            var motion=Vector3.ProjectOnPlane(next-prior,Vector3.up);
            if(motion.sqrMagnitude>1e-6f){
                int hits=Physics.BoxCastNonAlloc(prior+turn*new Vector3(0,.13f,.10f),new(.245f,.15f,.63f),
                    motion.normalized,barrowSweepHits,turn,motion.magnitude+.008f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<hits;i++){
                    var hit=barrowSweepHits[i];
                    if(hit.collider && hit.collider!=walker && !hit.collider.transform.IsChildOf(item.transform) &&
                       !hit.collider.transform.IsChildOf(workMenu) && !(hit.collider is TerrainCollider) && Mathf.Abs(hit.normal.y)<.57f){
                        next.x=prior.x;next.z=prior.z;break;
                    }
                }
            }
            float remaining=state.TipUntil-Time.unscaledTime;
            if(remaining>0){
                float pitch=Mathf.Sin(Mathf.Clamp01(remaining/.55f)*Mathf.PI)*34f;
                Vector3 axle=next+turn*BarrowAxle;
                turn*=Quaternion.Euler(pitch,0,0);
                next=axle-turn*BarrowAxle;
            }
            item.transform.SetPositionAndRotation(next,turn);
            if(state.Wheel){
                float forward=Vector3.Dot(next-prior,heading);
                state.Wheel.RotateAround(item.transform.TransformPoint(BarrowAxle),item.transform.right,forward/.19f*Mathf.Rad2Deg);
            }
            return true;
        }
    }
}
