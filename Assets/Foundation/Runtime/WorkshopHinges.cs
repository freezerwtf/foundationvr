using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public sealed class WorkshopHingeSave
    {
        public string Hardware,Base,Door;
        public Vector3 BaseAnchor,DoorAnchor,DoorAxis;
    }

    public sealed partial class FoundationWorld
    {
        const int MaxWorkshopHinges=80;
        readonly List<WorkshopHingeSave> workshopHinges=new();
        SiteObject hingeHeld,hingeBase;
        Vector3 hingeBaseAnchor,hingeBaseAxis;
        static bool HingeBoard(StockKind stock)=>stock==StockKind.Timber || stock==StockKind.Plywood ||
            stock==StockKind.Steel || stock==StockKind.SheetSteel;
        bool HasWorkshopHinge(SiteObject item)=>workshopHinges.Any(x=>x.Hardware==item.Id || x.Base==item.Id || x.Door==item.Id);
        bool TryUseWorkshopHinge(SiteObject target,RaycastHit hit)
        {
            SiteObject hardware=held && held.Stock==StockKind.Hinge && held.MetalCut==null && !held.IsTool?held:
                leftHeld && leftHeld.Stock==StockKind.Hinge && leftHeld.MetalCut==null && !leftHeld.IsTool?leftHeld:null;
            if(!hardware || CrewGuest){hingeHeld=null;hingeBase=null;return false;}
            if(hingeHeld!=hardware){hingeHeld=hardware;hingeBase=null;}
            if(!target || target==held || target==leftHeld || target.IsTool || !HingeBoard(target.Stock) ||
                !pieces.Contains(target) || (hardware.transform.position-hit.point).sqrMagnitude>(hardwareXR?.20f:.95f)*(hardwareXR?.20f:.95f)){
                Tell("Hold the hinge near an edge and aim at the timber or metal.");return true;
            }
            if(workshopHinges.Count>=MaxWorkshopHinges){Tell("This world has reached its hinge limit.");return true;}
            if(!hingeBase || hingeBase==target || !pieces.Contains(hingeBase)){
                hingeBase=target;
                hingeBaseAnchor=target.transform.InverseTransformPoint(hit.point);
                hingeBaseAxis=target.transform.InverseTransformDirection(hardware.transform.up).normalized;
                Tell("First leaf selected. Pull trigger on the adjacent piece.");Feedback(.10f);return true;
            }
            var anchor=hingeBase.transform.TransformPoint(hingeBaseAnchor);
            if((hit.point-anchor).sqrMagnitude>.14f*.14f){
                Tell("Put the pieces closer together or reselect the first leaf.");return true;
            }
            if((target.Body.linearVelocity-hingeBase.Body.linearVelocity).sqrMagnitude>.18f ||
                joints.Any(j=>(j.A==hingeBase.Id && j.B==target.Id)||(j.B==hingeBase.Id && j.A==target.Id))){
                Tell("Use two loose, steady pieces for a hinge.");return true;
            }
            if(workshopHinges.Any(x=>x.Door==target.Id || x.Hardware==hardware.Id ||
                (x.Base==target.Id && x.Door==hingeBase.Id))){
                Tell("That piece already uses a hinge.");return true;
            }
            var axis=hingeBase.transform.TransformDirection(hingeBaseAxis);
            Vector3 forward=Vector3.ProjectOnPlane(hit.normal,axis).normalized;
            if(forward.sqrMagnitude<.5f)forward=Vector3.ProjectOnPlane(target.transform.forward,axis).normalized;
            if(forward.sqrMagnitude<.5f)forward=Vector3.Cross(axis,target.transform.right).normalized;
            if(hardware==held)Release(ref held);else Release(ref leftHeld);
            hardware.transform.SetPositionAndRotation(anchor,Quaternion.LookRotation(forward,axis));
            var save=new WorkshopHingeSave{
                Hardware=hardware.Id,Base=hingeBase.Id,Door=target.Id,BaseAnchor=hingeBaseAnchor,
                DoorAnchor=target.transform.InverseTransformPoint(anchor),DoorAxis=target.transform.InverseTransformDirection(axis).normalized
            };
            AddWorkshopHinge(hardware,hingeBase,target,save);
            hingeHeld=null;hingeBase=null;
            Tell("Hinge fitted. Grab the second piece to swing it.");Feedback(.20f);return true;
        }
        void AddWorkshopHinge(SiteObject hardware,SiteObject baseStock,SiteObject door,WorkshopHingeSave save)
        {
            var leaf=hardware.gameObject.AddComponent<FixedJoint>();leaf.connectedBody=baseStock.Body;
            leaf.enableCollision=false;
            var joint=door.gameObject.AddComponent<HingeJoint>();
            joint.connectedBody=baseStock.Body;joint.autoConfigureConnectedAnchor=false;
            joint.anchor=save.DoorAnchor;joint.connectedAnchor=save.BaseAnchor;joint.axis=save.DoorAxis;
            joint.enableCollision=false;joint.useLimits=true;
            var limits=joint.limits;limits.min=-125;limits.max=125;limits.bounciness=0;limits.contactDistance=2;joint.limits=limits;
            workshopHinges.Add(save);crewRevision++;
        }
        bool TryUpdateWorkshopHingeGrip(SiteObject part,Vector3 handPosition)
        {
            if(!part || part.IsTool || !workshopHinges.Any(x=>x.Door==part.Id))return false;
            var joint=part.GetComponent<HingeJoint>();if(!joint || !joint.connectedBody)return false;
            Vector3 baseAnchor=joint.connectedBody.transform.TransformPoint(joint.connectedAnchor);
            Vector3 axis=part.transform.TransformDirection(joint.axis).normalized;
            var gripLocal=part.HasFreeGrabPoint?part.FreeGrabLocal:Vector3.zero;
            Vector3 current=Vector3.ProjectOnPlane(part.transform.TransformPoint(gripLocal)-baseAnchor,axis);
            Vector3 desired=Vector3.ProjectOnPlane(handPosition-baseAnchor,axis);
            if(current.sqrMagnitude<.0004f || desired.sqrMagnitude<.0004f)return true;
            float delta=Vector3.SignedAngle(current,desired,axis);
            delta=Mathf.Clamp(delta,-Mathf.Min(7f,240*Time.deltaTime),Mathf.Min(7f,240*Time.deltaTime));
            var turn=Quaternion.AngleAxis(delta,axis);
            var rotation=turn*part.transform.rotation;
            var position=baseAnchor-rotation*joint.anchor;
            part.transform.SetPositionAndRotation(position,rotation);UpdateAssemblyCarry(part);return true;
        }
        void ClearWorkshopHinges()
        {
            workshopHinges.Clear();hingeHeld=null;hingeBase=null;
        }
        static bool ValidWorkshopHinges(WorldData world)
        {
            if(world.Hinges==null || world.Hinges.Count==0)return true;
            if(world.Hinges.Count>MaxWorkshopHinges)return false;
            var parts=world.Pieces.ToDictionary(x=>x.Id);
            var usedHardware=new HashSet<string>();var usedDoor=new HashSet<string>();
            foreach(var h in world.Hinges){
                if(h==null || string.IsNullOrEmpty(h.Hardware) || string.IsNullOrEmpty(h.Base) || string.IsNullOrEmpty(h.Door) || h.Base==h.Door ||
                   !parts.TryGetValue(h.Hardware,out var mount)||mount.Stock!=StockKind.Hinge||mount.MetalCut!=null||
                   !parts.TryGetValue(h.Base,out var a)||!HingeBoard(a.Stock)||!parts.TryGetValue(h.Door,out var b)||!HingeBoard(b.Stock)||
                   !ValidHingeLocal(h.BaseAnchor,a.Size,.05f)||!ValidHingeLocal(h.DoorAnchor,b.Size,.16f)||
                   !ValidHingeLocal(h.DoorAxis,new(2f,2f,2f),.001f)||Mathf.Abs(h.DoorAxis.sqrMagnitude-1f)>.01f||
                   !usedHardware.Add(h.Hardware)||!usedDoor.Add(h.Door))return false;
            }
            return true;
        }
        static bool ValidHingeLocal(Vector3 local,Vector3 dimensions,float margin)=>FinitePoint(local) &&
            Mathf.Abs(local.x)<=dimensions.x*.5f+margin && Mathf.Abs(local.y)<=dimensions.y*.5f+margin &&
            Mathf.Abs(local.z)<=dimensions.z*.5f+margin;
        void RestoreWorkshopHinges(WorldData world,Dictionary<string,SiteObject> objects)
        {
            if(world.Hinges==null)return;
            foreach(var h in world.Hinges)AddWorkshopHinge(objects[h.Hardware],objects[h.Base],objects[h.Door],h);
        }
    }
}
