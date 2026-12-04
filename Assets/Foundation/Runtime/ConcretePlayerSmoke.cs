#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // Exercise player-visible colliders via the same Aim, grab, Use and menu paths as the desktop player.
        RaycastHit StandingHit(Vector3 target,Func<RaycastHit,bool> matches,string label)
        {
            Physics.SyncTransforms();
            foreach(float radius in new[]{1.28f,1.60f,.93f,1.92f}){
                for(int i=0;i<24;i++){
                    var offset=Quaternion.Euler(0,i*15,0)*Vector3.back*radius;
                    var foot=target+offset;
                    foot.y=soil!=null?SoilElevation(foot):0;
                    if(foot.z>-.12f&&foot.z<7.13f&&Mathf.Abs(foot.x)<4.08f)foot.y=.12f;
                    LookFrom(foot,target);
                    Physics.SyncTransforms();
                    var hit=Aim(new Ray(eyes.position,(target-eyes.position).normalized));
                    if(hit.HasValue && matches(hit.Value))return hit.Value;
                }
            }
            throw new Exception("No player ray to "+label+" at "+target);
        }

        void CheckFootingReadout(SiteObject footing,string stage)
        {
            var hit=StandingHit(footing.transform.position,h=>h.collider.GetComponentInParent<SiteObject>()==footing,stage+" footing");
            Require(CanInspectPour(hit),"Empty-hand inspection unavailable.");
            Use(hit);
            Require(notice.StartsWith(stage) && notice.Contains(stage=="Cured"?"Ready to build.":"s of workshop time."),
                "Incorrect deliberate footing readout: "+notice);
        }
        void DrillFooting(SiteObject footing)
        {
            var drill=tools.Single(t=>t.Tool==ToolKind.Drill);
            var grip=drill.GetComponentsInChildren<Collider>().First(c=>c.enabled);
            var pickup=StandingHit(grip.bounds.center,h=>h.collider.GetComponentInParent<SiteObject>()==drill,"drill");
            TryNearGrab(rightAnchor,pickup,ref held);
            Require(held==drill,"Drill pickup failed.");
            var edge=footing.transform.position+new Vector3(0,footing.Extents.y*.5f-.002f,.19f);
            var target=StandingHit(edge,h=>h.collider.GetComponentInParent<SiteObject>()==footing,"exposed footing");
            Use(target);
        }
        void ClickBatchControl(string key)
        {
            var control=MixerControlFor(key);
            Require(control,"Missing physical mixer control "+key);
            var hit=StandingHit(control.position,h=>h.collider.transform==control || h.collider.transform.IsChildOf(control),key);
            Use(hit);
        }
        void DigForPour(Vector3 point)
        {
            var soilCollider=FindFirstObjectByType<TerrainCollider>();
            point.y=SoilElevation(point);
            var hit=StandingHit(point,h=>h.collider==soilCollider && Vector2.Distance(new Vector2(point.x,point.z),
                new Vector2(h.point.x,h.point.z))<.15f,"excavation");
            int before=digs.Count;Use(hit);
            Require(digs.Count==before+1,"Shovel did not dig the intended hole.");
        }
        void RollTestMixer(Vector3 target)
        {
            int attempts=0;
            while((new Vector2(target.x-MixerPosition.x,target.z-MixerPosition.z)).sqrMagnitude>.001f && attempts++<100){
                var next=Vector3.MoveTowards(MixerPosition,new Vector3(target.x,MixerPosition.y,target.z),.06f);
                Require(TryMoveMixer(next,MixerHeading),"Roll obstructed on open soil from "+MixerPosition+" to "+next);
                Physics.SyncTransforms();
            }
            Require(attempts<100,"Mixer failed to advance.");
        }
        IEnumerator ConcretePlayerSmoke()
        {
            Require(!hardwareXR && !CrewGuest && pieces.Count==0,"Concrete playtest requires an empty desktop site.");
            if(menuTab!=0)Press("PLAY");
            Press("FOOTING GUIDE");
            Require(menuTab==11 && workMenu.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text.Contains("40 kg ballast")),"Pour guide not reachable.");
            yield return null;yield return new WaitForEndOfFrame();CaptureView("Footing-guide");
            Press("START POUR GUIDE");Require(concreteGuideStep==1 && !IsMainMenuOpen(),"Practice did not start.");
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("FREE BUILD");
            Require(concreteGuideStep==0,"Free build retained guided cues.");
            signedOrders=3; // Fixture: first three shop jobs were already signed in a legacy site.
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");
            Press("WORK ORDERS");Press("ACCEPT ORDER");
            Require(orderAccepted && !IsMainMenuOpen(),"Could not enter the fourth work order.");

            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("FOOTING GUIDE");Press("START POUR GUIDE");
            var shovel=tools.Single(t=>t.Tool==ToolKind.Shovel);
            var shovelBox=shovel.GetComponentsInChildren<Collider>().First(c=>c.enabled);
            var pickup=StandingHit(shovelBox.bounds.center,h=>h.collider.GetComponentInParent<SiteObject>()==shovel,"shovel");
            TryNearGrab(rightAnchor,pickup,ref held);
            Require(held==shovel,"Shovel pickup failed.");
            var home=MixerPosition;var outlet=MixerSpout;
            var spacing=Vector3.left*1.32f;
            for(int i=1;i<=3;i++)DigForPour(outlet+spacing*i);
            Require(concreteGuideStep==2,"Shovel use did not advance footing practice.");
            Release(ref held);Recall();

            ClickBatchControl("cement");ClickBatchControl("washout");
            Require(cementScoops==1,"Accidental washout discarded a batch without confirmation.");
            ClickBatchControl("washout");Require(cementScoops==0,"Confirmed washout left cement in drum.");
            ClickBatchControl("mix");Require(!MixerRunning,"Empty drum started.");
            ClickBatchControl("cement");
            for(int i=0;i<2;i++)ClickBatchControl("aggregate");
            for(int i=0;i<3;i++)ClickBatchControl("water");
            ClickBatchControl("mix");
            Require(!MixerRunning && MixerFeedback.Contains("cement"),"Overwatered batch did not give a recoverable recipe.");
            ClickBatchControl("cement");ClickBatchControl("aggregate");ClickBatchControl("aggregate");ClickBatchControl("water");
            ClickBatchControl("water");Require(waterMeasures==4,"Water measure exceeded the capacity of two batches.");
            ClickBatchControl("mix");Require(MixerRunning,"Balanced recovered batch did not start.");
            ClickBatchControl("pour");Require(pieces.Count==0,"Unmixed batch poured.");
            yield return new WaitForSeconds(.6f);
            float prior=mixRemaining;
            Require(prior>0 && TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && Mathf.Abs(mixRemaining-prior)<.05f,
                "Active mix clock did not round-trip through the workshop save.");
            yield return new WaitForSeconds(.3f);
            LookFrom(MixerPosition+new Vector3(-1.3f,0,-1.78f),MixerPosition+new Vector3(0,.74f,.15f));
            yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Mixer-running");
            yield return Await(()=>readyCharges==2,"two finished charges");
            ClickBatchControl("pour");Require(readyCharges==2 && pieces.Count==0,"An undug pour consumed concrete.");
            Debug.Log("[Foundation] Physical controls rejected empty, wet-ratio and undug pours. Confirmed washout and balanced two-charge recovery passed.");

            RollTestMixer(home+spacing);
            ClickBatchControl("pour");
            Require(pouredFootings.Count==1 && readyCharges==1 && MixerTipped,"First tip failed.");
            var first=pouredFootings.Values.Single();var centre=first.Piece.transform.position;
            LookFrom(MixerPosition+new Vector3(-1.68f,0,1.12f),MixerPosition+new Vector3(0,.49f,.29f));
            yield return new WaitForSeconds(.64f);yield return new WaitForEndOfFrame();CaptureView("Mixer-pouring");
            CheckFootingReadout(first.Piece,"Wet");
            var timberSize=new Vector3(.82f,.075f,.11f);
            var postA=Spawn(StockKind.Timber,timberSize,centre+Vector3.up*.10f,Quaternion.identity);
            var postB=Spawn(StockKind.Timber,timberSize,postA.transform.position+Vector3.right*.30f,Quaternion.identity);
            Physics.SyncTransforms();JoinNear(postA);
            Require(joints.Count==0 && notice.Contains("cure"),"Fasteners took load on a wet footing.");
            DrillFooting(first.Piece);
            Require(joints.Count==0 && notice.Contains("cure"),"Wet footing accepted a drill anchor.");
            Recall();
            string timberA=postA.Id,timberB=postB.Id;
            // Stage the loose test timbers on clear ground until their footing cures.
            postA.Body.position=home+new Vector3(0,.1f,-3f);
            postB.Body.position=postA.Body.position+Vector3.right*.88f;
            Require(!BearingFooting(first.Piece.Id) && OverUncuredFooting(centre) && first.Piece.InspectionLabel.StartsWith("Wet"),
                "Wet footing immediately became buildable.");
            Require(!Excavate(centre),"Freshly poured hole was excavated again.");
            int marks=digs.Count;

            yield return Await(()=>!MixerTipped,"drum return");
            ClickBatchControl("pour");Require(readyCharges==1 && pouredFootings.Count==1,"Duplicate pour consumed a charge.");
            RollTestMixer(home+spacing*2);ClickBatchControl("pour");
            Require(readyCharges==0 && pouredFootings.Count==2,"Second measured discharge failed.");
            yield return Await(()=>!MixerTipped,"drum return after second pour");
            ClickBatchControl("cement");ClickBatchControl("aggregate");ClickBatchControl("aggregate");
            ClickBatchControl("water");ClickBatchControl("water");ClickBatchControl("mix");
            yield return Await(()=>readyCharges==1,"single batch");
            RollTestMixer(home+spacing*3);ClickBatchControl("pour");
            Require(pouredFootings.Count==3 && !InspectOrder(),"Wet foundations passed sign-off.");
            var third=pouredFootings.Values.OrderBy(f=>f.Age).First();string thirdId=third.Piece.Id;
            float wetAge=third.Age;
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pouredFootings.Count==3 &&
                digs.Count==marks && pouredFootings.TryGetValue(thirdId,out var restored) && Mathf.Abs(restored.Age-wetAge)<.05f,
                "Wet pour, elapsed time or excavations were lost on reload.");
            third=pouredFootings[thirdId];
            var wet=third.Face.sharedMaterial;
            yield return new WaitUntil(()=>third.Age>=SetSeconds);
            var setting=third.Face.sharedMaterial;
            CheckFootingReadout(third.Piece,"Setting");
            Require(setting!=wet && third.Piece.InspectionLabel.StartsWith("Setting") && !BearingFooting(thirdId),
                "Setting footing lost its separate finish or structural gate.");
            var pos=third.Piece.transform.position;
            LookFrom(pos+new Vector3(-1.18f,0,.52f),pos+Vector3.up*.04f);
            yield return null;yield return new WaitForEndOfFrame();CaptureView("Footing-setting");
            yield return new WaitForSeconds(CureSeconds-SetSeconds+.2f);
            Require(pouredFootings.Values.All(f=>BearingFooting(f.Piece.Id)) && !OverUncuredFooting(pos) &&
                third.Face.sharedMaterial!=setting && third.Piece.InspectionLabel.StartsWith("Cured"),"Cure did not unlock construction.");
            LookFrom(pos+new Vector3(-1.18f,0,.52f),pos+Vector3.up*.04f);
            yield return null;yield return new WaitForEndOfFrame();CaptureView("Footing-cured");
            CheckFootingReadout(third.Piece,"Cured");
            var stockA=pieces.Single(x=>x.Id==timberA);
            var stockB=pieces.Single(x=>x.Id==timberB);
            var bearingPoint=pos+Vector3.up*(third.Piece.Extents.y*.5f);
            Take(stockA,ref held);
            stockA.transform.SetPositionAndRotation(bearingPoint+Vector3.up*(timberSize.y*.5f+.005f),Quaternion.identity);
            Physics.SyncTransforms();Release(ref held);
            yield return new WaitForSeconds(.24f);
            var baseBox=stockA.GetComponentInChildren<Collider>();
            Require(Mathf.Abs(baseBox.bounds.min.y-bearingPoint.y)<.025f,
                "Stock settled away from footing: bounds="+baseBox.bounds+" pad top="+bearingPoint);
            Take(stockB,ref held);
            stockB.transform.SetPositionAndRotation(stockA.transform.position+Vector3.up*((timberSize.x+timberSize.y)*.5f+.002f)+Vector3.right*.13f,Quaternion.Euler(0,0,90));
            Physics.SyncTransforms();Release(ref held);
            yield return new WaitForSeconds(.15f);
            JoinNear(stockA);
            Require(joints.Count==1,"Cured footing still blocked fastening.");
            DrillFooting(third.Piece);
            Require(joints.Count==2 && stockA.GetComponents<FixedJoint>().Any(j=>j.connectedBody==third.Piece.Body),
                "Drill failed: notice="+notice+" links="+joints.Count+" base="+baseBox.bounds+" pad="+third.Piece.GetComponentInChildren<Collider>().bounds);
            var sameBase=StandingHit(bearingPoint+new Vector3(0,-.002f,.19f),h=>h.collider.GetComponentInParent<SiteObject>()==third.Piece,"base anchor");
            Use(sameBase);Require(joints.Count==2,"Repeated drill trigger duplicated the base anchor.");
            LookFrom(pos+new Vector3(-1.4f,0,-1.52f),pos+Vector3.up*.35f);
            yield return null;yield return new WaitForEndOfFrame();CaptureView("Footing-anchor");
            Recall();
            Require(InspectOrder(),"Three separated cured footings failed the actual inspection.");
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("WORK ORDERS");Press("REQUEST INSPECTION");
            Require(signedOrders==4 && ReadWorkshop(workshopSlot,false) && signedOrders==4 && pouredFootings.Count==3,
                "Fourth work order did not sign and persist.");
            Require(concreteGuideStep==0,"Anchoring left footing tutorial cues running.");
            var loadedBase=pieces.Single(x=>x.Id==timberA);
            Require(loadedBase.GetComponents<FixedJoint>().Any(j=>j.connectedBody==pouredFootings[thirdId].Piece.Body),
                "Reload lost the actual kinematic footing anchor.");
            var saved=CaptureWorkshop();saved.Concrete.Footings[0].Age=float.NaN;
            bool invalid=false;try{ValidateWorkshop(saved);}catch(InvalidDataException){invalid=true;}
            Require(invalid,"Invalid cure time passed save/replica validation.");
            saved=CaptureWorkshop();saved.Concrete.Footings.Add(saved.Concrete.Footings[0]);
            invalid=false;try{ValidateWorkshop(saved);}catch(InvalidDataException){invalid=true;}
            Require(invalid,"Duplicate pour record passed validation.");
            saved=CaptureWorkshop();saved.Concrete=null;ValidateWorkshop(saved);RestoreWorkshop(saved);
            signedOrders=3;
            Require(pouredFootings.Count==0 && InspectOrder(),"Existing pre-mixer pads no longer qualify.");
            Debug.Log("[Foundation] Three excavations received measured pours. Discharge rejected bare soil and duplicate pours, wet/setting/cured finishes and gates differed, and fourth-order sign-off, save restore, legacy pads and corrupt-data checks passed.");
        }
    }
}
#endif