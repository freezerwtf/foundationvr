using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        sealed class ToolSwitch
        {
            public Transform Lever, Blade;
            public Renderer LeverRenderer;
            public Vector3 BladeRest;
            public bool Alternate;
        }
        readonly Dictionary<SiteObject,ToolSwitch> toolSwitches=new();
        bool rightToolModeWasPressed,leftToolModeWasPressed,toolModeConsumesRecall,toolLeftTriggerWasDown;
        Material toolSwitchForward,toolSwitchAlternate,toolBladeSteel;

        bool ToolCanSwitch(SiteObject item)=>item && item.IsTool &&
            (item.Tool==ToolKind.Drill || item.Tool==ToolKind.UtilityKnife);
        bool ToolAlternate(SiteObject item)=>item && toolSwitches.TryGetValue(item,out var state) && state.Alternate;
        bool KnifeExtended(SiteObject knife)=>ToolAlternate(knife);

        void ConfigureToolSwitch(SiteObject tool,Bounds shape)
        {
            if(!ToolCanSwitch(tool))return;
            var state=new ToolSwitch();
            toolSwitches[tool]=state;
            toolSwitchForward??=Shaded("Tool mode amber",new Color(.96f,.61f,.14f),.3f);
            toolSwitchAlternate??=Shaded("Tool mode blue",new Color(.13f,.66f,.90f),.33f);
            bool knife=tool.Tool==ToolKind.UtilityKnife;
            Vector3 switchPosition=knife
                ?new Vector3(shape.center.x,shape.max.y+.002f,shape.center.z)
                :new Vector3(shape.max.x+.002f,shape.center.y,tool.GripLocal.z);
            var lever=Box(knife?"Blade slider":"Forward/reverse rocker",switchPosition,
                knife?new Vector3(.022f,.006f,.013f):new Vector3(.009f,.014f,.026f),
                toolSwitchForward,tool.transform,false);
            state.Lever=lever.transform;state.LeverRenderer=lever.GetComponent<Renderer>();
            if(!knife)return;

            // The sourced model shows the retracted knife. Extend a thin beveled section from its outlet.
            var blade=new GameObject("Retractable utility blade");blade.transform.SetParent(tool.transform,false);
            state.Blade=blade.transform;
            state.BladeRest=new Vector3(shape.max.x-.034f,Mathf.Lerp(shape.min.y,shape.max.y,.42f),shape.center.z);
            var mesh=new Mesh{name="Utility blade bevel"};
            mesh.vertices=new[]{new Vector3(-.023f,-.010f,-.0012f),new Vector3(.031f,-.010f,-.0012f),new Vector3(.018f,.008f,-.0012f),new Vector3(-.023f,.008f,-.0012f),
                new Vector3(-.023f,-.010f,.0012f),new Vector3(.031f,-.010f,.0012f),new Vector3(.018f,.008f,.0012f),new Vector3(-.023f,.008f,.0012f)};
            mesh.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7};
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            blade.AddComponent<MeshFilter>().sharedMesh=mesh;
            toolBladeSteel??=Shaded("Honed utility steel",new Color(.64f,.68f,.72f),.62f);
            blade.AddComponent<MeshRenderer>().sharedMaterial=toolBladeSteel;
            SyncToolSwitch(tool,state);
        }

        void SyncToolSwitch(SiteObject tool,ToolSwitch state)
        {
            if(state.Lever){
                state.Lever.localRotation=state.Alternate?Quaternion.Euler(0,0,16):Quaternion.Euler(0,0,-16);
                state.LeverRenderer.sharedMaterial=state.Alternate?toolSwitchAlternate:toolSwitchForward;
            }
            if(!state.Blade)return;
            state.Blade.gameObject.SetActive(state.Alternate);
            state.Blade.localPosition=state.BladeRest+(state.Alternate?Vector3.right*.032f:Vector3.zero);
            if(tool.WorkingTip)tool.WorkingTip.localPosition=state.Blade.localPosition+new Vector3(.029f,-.010f,0);
        }

        void ToggleToolSwitch(SiteObject item)
        {
            if(!ToolCanSwitch(item)|| !toolSwitches.TryGetValue(item,out var state))return;
            state.Alternate=!state.Alternate;SyncToolSwitch(item,state);drillSeats.Remove(item);
            if(item==carryingDrill && state.Alternate && carriedScrew){
                carriedScrew.Body.detectCollisions=true;carriedScrew.Body.isKinematic=false;
                lastMagnetScrew=carriedScrew;noMagnetUntil=Time.unscaledTime+.65f;
                carriedScrew=null;carryingDrill=null;
            }
            Feedback(.13f);
            var cue=item.Tool==ToolKind.Drill
                ?(state.Alternate?WorkshopCue.DrillReverse:WorkshopCue.DrillForward)
                :(state.Alternate?WorkshopCue.BladeOut:WorkshopCue.BladeIn);
            PlayWorkshopCue(cue,state.Lever?state.Lever.position:item.transform.position);
            if(item.Tool==ToolKind.Drill && state.Alternate)RecordWorkshopPractice("drill-reverse");
            Tell(item.Tool==ToolKind.Drill
                ?state.Alternate?"Drill: reverse":"Drill: forward"
                :state.Alternate?"Blade extended":"Blade retracted");
        }

        void ResetToolModes()
        {
            foreach(var entry in toolSwitches)
                if(entry.Key){entry.Value.Alternate=false;SyncToolSwitch(entry.Key,entry.Value);}
            rightToolModeWasPressed=leftToolModeWasPressed=toolModeConsumesRecall=toolLeftTriggerWasDown=false;
        }

        // B toggles the held tool on the right; Y on the left. The opposite free
        // hand can also tap the rocker/slider with its trigger up close.
        bool UpdateToolModeInputs(bool enabled,bool rightButton,bool leftButton,bool rightUseEdge,bool leftUseEdge)
        {
            if(!rightButton)toolModeConsumesRecall=false;
            if(enabled){
                if(rightButton && !rightToolModeWasPressed && ToolCanSwitch(held)){
                    ToggleToolSwitch(held);toolModeConsumesRecall=true;
                }
                if(leftButton && !leftToolModeWasPressed && ToolCanSwitch(leftHeld))ToggleToolSwitch(leftHeld);
                if(hardwareXR){
                    void Tap(SiteObject tool,SiteObject freeHandItem,Transform hand,bool press)
                    {
                        if(!press||freeHandItem||!ToolCanSwitch(tool)||!toolSwitches.TryGetValue(tool,out var state)||!state.Lever)return;
                        if((hand.position-state.Lever.position).sqrMagnitude<.092f*.092f)ToggleToolSwitch(tool);
                    }
                    Tap(held,leftHeld,leftAnchor,leftUseEdge);
                    Tap(leftHeld,held,rightAnchor,rightUseEdge);
                }
            }
            rightToolModeWasPressed=rightButton;leftToolModeWasPressed=leftButton;
            return toolModeConsumesRecall;
        }

        static Quaternion AlignToolFrame(Vector3 localForward,Vector3 localUp)
        {
            if(localForward.sqrMagnitude<.5f || localUp.sqrMagnitude<.5f ||
                Vector3.Cross(localForward,localUp).sqrMagnitude<.25f)return Quaternion.identity;
            return Quaternion.Inverse(Quaternion.LookRotation(localForward,localUp));
        }

        Quaternion HardwareToolOrientation(SiteObject tool)
        {
            if(tool.Tool==ToolKind.HandSaw){
                var box=tool.GetComponent<BoxCollider>();
                var geometry=box?FittedSawGeometry(tool,box):default;
                // Use the actual blade side, not the hand or headset yaw, as forward.
                // The visible teeth remain on the bottom and the grip remains at the handle.
                float direction=box && geometry.EdgeMid.x<geometry.Handle.x?-1f:1f;
                return AlignToolFrame(Vector3.right*direction,Vector3.up);
            }
            if(tool.Tool==ToolKind.Hammer){
                var face=FindToolMarker(tool,"FoundationHammerFace");
                var claw=FindToolMarker(tool,"FoundationHammerClaw");
                var grip=FindToolMarker(tool,"FoundationHammerGrip");
                Vector3 head=Vector3.up,strike=Vector3.right;
                if(face && claw && grip){
                    var span=face.localPosition-claw.localPosition;
                    // Keep the striking axis perpendicular to the shaft. The curved claw is lower.
                    span.y=0;
                    if(span.sqrMagnitude>.0001f)strike=span.normalized;
                    var shaft=(face.localPosition+claw.localPosition)*.5f-grip.localPosition;
                    shaft=Vector3.ProjectOnPlane(shaft,strike);
                    if(shaft.sqrMagnitude>.0001f)head=shaft.normalized;
                }
                // Fingers hold the shaft pointed forward, not the head.
                // A downward swing meets the nail with the flat face, not the claw.
                return AlignToolFrame(head,-strike);
            }
            if(tool.Tool==ToolKind.UtilityKnife)return Quaternion.Euler(0,-90,0);
            return Quaternion.identity;
        }
    }
}
