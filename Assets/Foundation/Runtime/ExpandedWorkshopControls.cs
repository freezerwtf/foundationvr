using System;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        bool deletingExpansionItem;
        SiteObject deleteExpansionTarget;
        float deleteExpansionDeadline;
        void StartDeletePlacement()
        {
            if(CrewGuest || atTitle)return;
            deletingExpansionItem=true;deleteExpansionTarget=null;deleteExpansionDeadline=Time.unscaledTime+18f;
            CloseMenuUI();Tell("Remove: aim at your placed item and pull the trigger.");
        }
        bool TryDeleteExpandedPlacement(SiteObject target)
        {
            if(!deletingExpansionItem)return false;
            if(atTitle || CrewGuest || Time.unscaledTime>deleteExpansionDeadline){
                deletingExpansionItem=false;deleteExpansionTarget=null;return false;
            }
            bool removableTool=target && target.IsTool && target.PaletteManaged && target!=held && target!=leftHeld && target!=peerSaw && !ToolInExpandedBelt(target);
            bool removable=target && !target.IsTool && target!=held && target!=leftHeld &&
                target!=peerRackItem && pieces.Contains(target) && !IsLooseBulkPatch(target.Stock) &&
                target.Stock!=StockKind.Concrete && target.Stock!=StockKind.SurveyStake &&
                WheelbarrowSoilForSave(target)<=SoilNoiseEpsilon && WheelbarrowGravelForSave(target)==0 && WorkshopMachineSoilForSave(target)<=SoilNoiseEpsilon &&
                !joints.Any(j=>j.A==target.Id || j.B==target.Id) &&
                !placedNails.Values.Any(n=>n.Nail==target || n.Board==target || n.Backing==target) &&
                !HasWorkshopHinge(target);
            if(!removable && !removableTool){deleteExpansionTarget=null;Tell("Only loose placed items can be removed.");return true;}
            if(target!=deleteExpansionTarget){
                deleteExpansionTarget=target;deleteExpansionDeadline=Time.unscaledTime+6f;
                Tell("Pull the trigger again on the same item to remove it.");return true;
            }
            deleteExpansionTarget=null;deletingExpansionItem=false;
            target.gameObject.SetActive(false);
            if(removableTool){target.PaintCharge=0;}else{pieces.Remove(target);Destroy(target.gameObject);}
            crewRevision++;
            Feedback(.19f);Tell("Placed item removed.");return true;
        }

        readonly SiteObject[] expandedBelt=new SiteObject[4];
        int ExpandedBeltOffset=>Mathf.Clamp(PlayerPrefs.GetInt("Foundation.beltOffset",0),-1,1);
        string ExpandedBeltPositionLabel=>ExpandedBeltOffset<0?"Shifted left":ExpandedBeltOffset>0?"Shifted right":"Centred";
        void CycleExpandedBeltPosition(){PlayerPrefs.SetInt("Foundation.beltOffset",ExpandedBeltOffset==1?-1:ExpandedBeltOffset+1);PlayerPrefs.Save();DrawMenuPage();}
        void SwapExpandedBeltSide(int side){if(side>=0 && side<=1){int first=side*2;var item=expandedBelt[first];expandedBelt[first]=expandedBelt[first+1];expandedBelt[first+1]=item;DrawMenuPage();}}
        string ExpandedBeltSlotLabel(int index)=>index>=0 && index<expandedBelt.Length && expandedBelt[index]?expandedBelt[index].Tool.ToString():"Empty";
        Vector3 ExpandedBeltPoint(int slot)
        {
            var forward=Facing(eyes.rotation);var right=Vector3.Cross(Vector3.up,forward);
            float waist=Mathf.Clamp(eyes.position.y-walker.transform.position.y,.45f,2.2f)*.52f;
            return new Vector3(eyes.position.x,walker.transform.position.y+waist,eyes.position.z)
                +right*((slot<2?-1f:1f)*(.28f+(slot%2)*.11f)+ExpandedBeltOffset*.08f)
                +forward*(.12f-(slot%2)*.11f);
        }
        bool TryStoreExpandedBelt(SiteObject tool,Transform hand)
        {
            if(!tool || !tool.IsTool || !tool.PaletteManaged || tool.Tool==ToolKind.Shovel ||
                !hardwareXR || CrewGuest || atTitle || IsMainMenuOpen() || !hand)return false;
            int closest=ClosestBeltSlot(hand.position,false);
            if(closest>=0){
                expandedBelt[closest]=tool;
                tool.Body.isKinematic=true;tool.Body.detectCollisions=false;tool.gameObject.SetActive(true);
                Tell("Tool stowed. Grip your belt at this hip to grab it.");Feedback(.14f);RecordWorkshopPractice("belt");return true;
            }
            return false;
        }
        bool TryGrabExpandedBelt(Transform hand,ref SiteObject slot)
        {
            if(slot || !hardwareXR || CrewGuest || atTitle || !hand)return false;
            int closest=ClosestBeltSlot(hand.position,true);
            if(closest>=0){
                var tool=expandedBelt[closest];expandedBelt[closest]=null;Take(tool,ref slot);Feedback(.12f);return true;
            }
            return false;
        }
        int ClosestBeltSlot(Vector3 point,bool occupied){
            int closest=-1;float distance=.155f*.155f;
            for(int i=0;i<expandedBelt.Length;i++){
                if((expandedBelt[i]!=null)!=occupied)continue;
                float delta=(point-ExpandedBeltPoint(i)).sqrMagnitude;
                if(delta<distance){distance=delta;closest=i;}
            }
            return closest;
        }
        void UpdateExpandedBelt()
        {
            if(atTitle || CrewGuest || !hardwareXR){ClearExpandedBelt();return;}
            for(int i=0;i<expandedBelt.Length;i++)if(expandedBelt[i]){
                var tool=expandedBelt[i];
                tool.transform.SetPositionAndRotation(ExpandedBeltPoint(i),Quaternion.LookRotation(Facing(eyes.rotation))*Quaternion.Euler(52,0,-15));
            }
        }
        bool ToolInExpandedBelt(SiteObject tool)=>expandedBelt.Contains(tool);
        void ClearExpandedBelt()
        {
            for(int i=0;i<expandedBelt.Length;i++){
                var tool=expandedBelt[i];expandedBelt[i]=null;
                if(!tool)continue;
                tool.Body.detectCollisions=true;tool.Body.isKinematic=true;
                tool.transform.SetPositionAndRotation(tool.HomePosition,tool.HomeRotation);
            }
        }
        void ResetExpandedWorkshopControls(){ClearExpandedBelt();ladderGrab=null;ladderGrabHand=null;
            deletingExpansionItem=false;deleteExpansionTarget=null;tapeStart=null;
        }

        static float LadderRungY(float height,int index)=>height*(-.4387f+.10755f*index);
        SiteObject ladderGrab;
        Transform ladderGrabHand;
        float ladderHandY;
        bool LadderStillClimbable(SiteObject ladder,Transform hand)
        {
            if(!ladder || !hand || !ladder.gameObject.activeInHierarchy || ladder==held || ladder==leftHeld ||
               ladder.Body.linearVelocity.sqrMagnitude>.09f || Mathf.Abs(ladder.transform.up.y)<.65f)return false;
            var point=ladder.transform.InverseTransformPoint(hand.position);
            var size=ladder.Extents;
            if(ladder.Stock==StockKind.Scaffold){
                point=Quaternion.Inverse(ScaffoldLadderFacing)*(point-ScaffoldLadderCentre);
                size=ScaffoldLadderSize;
            }
            return Mathf.Abs(point.x)<size.x*.60f && Mathf.Abs(point.z)<size.z*.5f+.23f &&
                Mathf.Abs(point.y)<size.y*.5f+.18f && Vector3.ProjectOnPlane(hand.position-eyes.position,Vector3.up).sqrMagnitude<.80f*.80f;
        }
        bool TryBeginLadderGrab(Transform hand)
        {
            if(ladderGrabHand==hand)return true;
            foreach(var item in pieces){
                if(!item || item.IsTool || (item.Stock!=StockKind.Ladder && item.Stock!=StockKind.Scaffold) ||
                   !LadderStillClimbable(item,hand))continue;
                var local=item.transform.InverseTransformPoint(hand.position);
                if(!OnExtendableLadderRung(item,local))continue;
                ladderGrab=item;ladderGrabHand=hand;ladderHandY=walker.transform.InverseTransformPoint(hand.position).y;Feedback(.12f);
                PlayWorkshopCue(WorkshopCue.LadderRung,hand.position);return true;
            }
            return false;
        }
        bool TryClimbExpandedLadder(bool gripRight,bool gripLeft)
        {
            if(!hardwareXR || atTitle || IsMainMenuOpen()){
                ladderGrab=null;ladderGrabHand=null;return false;
            }
            if((ladderGrabHand==rightAnchor && (!gripRight || held || !rightTracked)) ||
               (ladderGrabHand==leftAnchor && (!gripLeft || leftHeld || !leftTracked)) ||
                !LadderStillClimbable(ladderGrab,ladderGrabHand)){
                ladderGrab=null;ladderGrabHand=null;
            }
            if(gripRight&&!rightGrip&&!held&&rightTracked)TryBeginLadderGrab(rightAnchor);
            if(gripLeft&&!leftGrip&&!leftHeld&&leftTracked)TryBeginLadderGrab(leftAnchor);
            if(!ladderGrab)return false;
            verticalVelocity=0;walkingVelocity=Vector3.zero;
            var relative=walker.transform.InverseTransformPoint(ladderGrabHand.position).y;
            float climb=Mathf.Clamp(ladderHandY-relative,-1.8f*Time.deltaTime,1.8f*Time.deltaTime);
            ladderHandY=relative;
            if(Mathf.Abs(climb)>.0005f){
                var isScaffold=ladderGrab.Stock==StockKind.Scaffold;
                var top=ladderGrab.transform.TransformPoint(Vector3.up*(isScaffold?ScaffoldDeckY+.0425f:ladderGrab.Extents.y*.5f)).y;
                if(climb<0 || walker.transform.position.y<top+.12f)walker.Move(Vector3.up*climb);
                if(isScaffold && climb>0 && walker.transform.position.y>top+.025f){
                    // Let the player step onto the deck from the outside access lane.
                    var side=ladderGrab.transform.right;
                    var current=ladderGrab.transform.InverseTransformPoint(walker.transform.position);
                    if(current.x>ScaffoldSize.x*.35f)walker.Move(-side*Mathf.Min(.16f,climb*1.15f));
                }
                if(climb>0)RecordWorkshopPractice("ladder");
            }
            return true;
        }

        bool TryMeasureExpandedTape(RaycastHit hit)
        {
            if(!held || held.Tool!=ToolKind.MeasuringTape)return false;
            if(!tapeStart.HasValue){
                tapeStart=hit.point;Tell("Tape start set. Point to the end and pull trigger.");Feedback(.10f);return true;
            }
            float length=Vector3.Distance(tapeStart.Value,hit.point);
            tapeStart=null;
            Tell(length>5.01f?"Tape range is 5 metres.":"Measured "+length.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" m");
            if(length<=5.01f){Feedback(.17f);RecordWorkshopPractice("tape");RecordWorkshopMeasurement(length);}return true;
        }
        Vector3? tapeStart;
        LineRenderer expandedTapeLine;
        void DrawExpandedTape(RaycastHit? hit)
        {
            if(!held || held.Tool!=ToolKind.MeasuringTape || IsMainMenuOpen()){tapeStart=null;if(expandedTapeLine)expandedTapeLine.enabled=false;return;}
            if(!tapeStart.HasValue || !hit.HasValue){if(expandedTapeLine)expandedTapeLine.enabled=false;return;}
            if(!expandedTapeLine){
                var tape=new GameObject("Measuring tape strip");tape.transform.SetParent(transform,false);
                expandedTapeLine=tape.AddComponent<LineRenderer>();expandedTapeLine.useWorldSpace=true;
                expandedTapeLine.positionCount=2;expandedTapeLine.startWidth=.018f;expandedTapeLine.endWidth=.018f;
                expandedTapeLine.material=new Material(Shader.Find("Sprites/Default"));
                expandedTapeLine.startColor=expandedTapeLine.endColor=new Color(1,.79f,.16f,.95f);
            }
            expandedTapeLine.enabled=true;expandedTapeLine.SetPosition(0,tapeStart.Value);
            expandedTapeLine.SetPosition(1,tapeStart.Value+Vector3.ClampMagnitude(hit.Value.point-tapeStart.Value,5f));
        }
    }
}
