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
        IEnumerator CementSupplySmoke()
        {
            EnterTestWorld();ResetWorkshop();yield return null;
            Spawn(StockKind.CementBag,new Vector3(.45f,.16f,.30f),eyes.position+Facing(eyes.rotation),Quaternion.identity);
            var bag=pieces.Single(p=>p.Stock==StockKind.CementBag);
            Require(bag.SupplyUnits==1 && bag.GetComponent<Collider>() && bag.GetComponentsInChildren<MeshFilter>().Length>0,"Cement bag missing finite content or sourced mesh");
            Take(bag,ref held);
            var mouth=mixerYoke.position+Vector3.up*.25f+mixerFrame.forward*.13f;
            void PositionBag(Quaternion rotation,Vector3 lip){bag.transform.SetPositionAndRotation(lip-rotation*(Vector3.up*bag.Extents.y*.5f),rotation);}
            PositionBag(Quaternion.identity,mouth);for(int i=0;i<8;i++)UpdatePhysicalCement(bag,null,.1f);
            Require(cementScoops==0 && bag.SupplyUnits==1,"Upright cement bag poured");
            PositionBag(Quaternion.Euler(180,0,0),mouth+Vector3.right);for(int i=0;i<8;i++)UpdatePhysicalCement(bag,null,.1f);
            Require(cementScoops==0 && bag.SupplyUnits==1,"Distant cement bag poured");
            PositionBag(Quaternion.Euler(180,0,0),mouth);for(int i=0;i<8;i++)UpdatePhysicalCement(bag,null,.1f);
            Require(cementScoops==1 && bag.SupplyUnits==0,"Tipped bag failed to transfer exactly one measure");
            for(int i=0;i<12;i++)UpdatePhysicalCement(bag,null,.1f);
            Require(cementScoops==1 && bag.SupplyUnits==0,"Empty bag created extra cement");
            bag.SupplyUnits=1;cementScoops=2;
            for(int i=0;i<8;i++)UpdatePhysicalCement(bag,null,.1f);
            Require(cementScoops==2 && bag.SupplyUnits==1,"Full mixer consumed a cement bag");
            cementScoops=1;bag.SupplyUnits=0;
            Release(ref held);string bagId=bag.Id;
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Cement supply save/reload failed");
            bag=pieces.Single(p=>p.Id==bagId);Require(bag.SupplyUnits==0 && cementScoops==1,"Cement amount changed across save/reload");
            int beforeCan=pieces.Count;CloseMenuUI();OpenSpawnPalette();Press("MATERIAL 6");
            Require(spawnSelected && spawnGhostStock==StockKind.WaterCan && pieces.Count==beforeCan,"Water preview was unavailable or mutated the world");CloseSpawnPalette();
            var can=Spawn(StockKind.WaterCan,new Vector3(.26f,.26f,.50f),mouth,Quaternion.identity);
            Require(can.SupplyUnits==4 && can.GetComponent<BoxCollider>() && can.GetComponentsInChildren<MeshFilter>().Length>0,"Water can is not a finite imported item");
            var canBox=can.GetComponent<BoxCollider>();var spoutOffset=canBox.center+new Vector3(0,canBox.size.y*.37f,canBox.size.z*.49f);
            void PositionCan(Quaternion rotation,Vector3 outlet){can.transform.SetPositionAndRotation(outlet-rotation*spoutOffset,rotation);}
            Take(can,ref held);
            PositionCan(Quaternion.identity,mouth);for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);
            Require(waterMeasures==0 && can.SupplyUnits==4,"Upright can poured");
            var tipped=Quaternion.Euler(60,0,0);PositionCan(tipped,mouth+Vector3.right);for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);
            Require(waterMeasures==0 && can.SupplyUnits==4,"Distant can poured");
            PositionCan(tipped,mouth);for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);
            Require(waterMeasures==1 && can.SupplyUnits==3,"Can transfer failed conservation");
            can.SupplyUnits=0;for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);
            Require(waterMeasures==1 && can.SupplyUnits==0,"Empty can created water");
            can.SupplyUnits=3;waterMeasures=4;for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);
            Require(waterMeasures==4 && can.SupplyUnits==3,"Full mixer consumed water");waterMeasures=1;
            ownSite=new WorldData();for(int i=0;i<8;i++)UpdatePhysicalWater(held,null,.1f);ownSite=null;
            Require(waterMeasures==1 && can.SupplyUnits==3,"Guest transferred water");
            string canId=can.Id;Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Water can save/reload failed");
            can=pieces.Single(p=>p.Id==canId);Require(can.SupplyUnits==3 && waterMeasures==1,"Water volume changed across save/reload");
            CloseMenuUI();OpenSpawnPalette();Press("MATERIAL 8");
            Require(spawnSelected && spawnGhostStock==StockKind.AggregateBucket,"Gravel bucket not available in the wrist palette");
            CloseSpawnPalette();
            var ballast=Spawn(StockKind.AggregateBucket,AggregateBucketSize,mouth,Quaternion.identity);
            var ballastId=ballast.Id;var gravelBox=ballast.GetComponent<BoxCollider>();
            var rimOffset=gravelBox.center+Vector3.up*gravelBox.size.y*.5f;
            var inversion=Quaternion.Euler(180,0,0);
            void PositionBallast(Quaternion pose,Vector3 rim)=>ballast.transform.SetPositionAndRotation(rim-pose*rimOffset,pose);
            void PourBallast(){for(int i=0;i<8;i++)UpdatePhysicalAggregate(held,null,.1f);}
            Take(ballast,ref held);PositionBallast(Quaternion.identity,mouth);PourBallast();
            Require(aggregateScoops==0 && ballast.SupplyUnits==2,"Upright gravel bucket drained");
            PositionBallast(inversion,mouth);PourBallast();
            Require(aggregateScoops==1 && ballast.SupplyUnits==1,"Tipped gravel bucket did not give one portion");
            aggregateScoops=4;PourBallast();Require(aggregateScoops==4 && ballast.SupplyUnits==1,"Full mixer consumed gravel");
            aggregateScoops=1;
            var outdoor=new Vector3(-7,0,-5);outdoor.y=SoilElevation(outdoor)+.24f;
            PositionBallast(inversion,outdoor);ownSite=new WorldData();PourBallast();ownSite=null;
            Require(ballast.SupplyUnits==1 && !pieces.Any(p=>p.Stock==StockKind.GravelPatch),"Guest spawned a gravel patch");
            PositionBallast(inversion,outdoor);Physics.SyncTransforms();PourBallast();
            Require(ballast.SupplyUnits==0 && pieces.Count(p=>p.Stock==StockKind.GravelPatch)==1 && aggregateScoops==1,"Outdoor placement failed to conserve aggregate");
            PourBallast();Require(pieces.Count(p=>p.Stock==StockKind.GravelPatch)==1,"Empty bucket produced extra gravel");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) &&
                pieces.Single(p=>p.Id==ballastId).SupplyUnits==0 && pieces.Count(p=>p.Stock==StockKind.GravelPatch)==1,
                "Gravel stock or patch failed save/reload");
            Debug.Log("[Foundation] Cement, water and aggregate physical supply fixtures passed.");
        }
        IEnumerator BucketSupplySmoke()
        {
            EnterTestWorld();ResetWorkshop();yield return null;
            var bucket=tools.Single(t=>t.Tool==ToolKind.ConcreteBucket);
            Require(bucket.PaletteManaged && !bucket.gameObject.activeSelf && bucket.GetComponentsInChildren<MeshFilter>(true).Length>0 && tools.Count(t=>t && t.Tool==ToolKind.ConcreteBucket)==1,"Sourced bucket is not a single palette-managed instance");
            var display=GameObject.Find("ConcreteBucket display");Require(display && !display.GetComponentInChildren<Collider>() && !display.GetComponentInChildren<Rigidbody>() && !display.GetComponentInChildren<SiteObject>(),"Bucket display is interactive");
            CloseMenuUI();OpenSpawnPalette();Press("TOOLS");Press("TOOL CONCRETEBUCKET");Require(spawnSelected && spawnGhostIsTool,"Bucket palette selection failed");
            var surface=GameObject.CreatePrimitive(PrimitiveType.Cube);surface.transform.localScale=new Vector3(.8f,.1f,.8f);
            RaycastHit placement=default;bool located=false;
            foreach(float angle in new[]{0f,45f,-45f,90f,-90f,135f,-135f,180f}){
                surface.transform.position=eyes.position+Quaternion.Euler(0,angle,0)*Facing(eyes.rotation)*1.5f+Vector3.down*.75f;Physics.SyncTransforms();
                if(Physics.Raycast(new Ray(surface.transform.position+Vector3.up*.5f,Vector3.down),out placement,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && placement.collider.gameObject==surface && SpawnPlacement(placement,out _)){located=true;break;}
            }
            Require(located,"Bucket placement surface obstructed");UpdateSpawnGhost(placement);var predicted=spawnGhostPosition-spawnGhostOffset;CommitSpawnGhost(placement);
            Require(bucket.gameObject.activeSelf && Vector3.Distance(bucket.transform.position,predicted)<.001f,"Bucket did not match its preview");
            var bounds=bucket.GetComponent<BoxCollider>();Require(bounds && Vector3.Distance(BucketAperture(bucket),bucket.transform.TransformPoint(bounds.center+Vector3.up*bounds.size.y*.5f))<.001f,"Bucket opening is not at the fitted upper edge");
            surface.GetComponent<Collider>().enabled=false;Destroy(surface);Physics.SyncTransforms();
            var wheel=MixerControlFor("pour");var hand=new GameObject("Test tilt hand").transform;
            hand.position=wheel.position;bool wasHardware=hardwareXR;hardwareXR=true;
            Require(TryMixerTiltGrip(true,hand) && mixerTiltGrip,"Mixer tilt grip failed");
            hand.position+=Vector3.down*.30f;UpdateMixerTiltGrip(hand);
            Require(manualMixerTilt>40f,"Mixer tilt did not follow the hand");tiltAngle=manualMixerTilt;
            hardwareXR=wasHardware;Take(bucket,ref held);readyCharges=2;
            bucket.transform.SetPositionAndRotation(MixerSpout+Vector3.right,Quaternion.identity);
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==0 && readyCharges==2,"Distant bucket received concrete");
            mixerTiltGrip=false;bucket.transform.SetPositionAndRotation(MixerSpout-Vector3.up*.25f,Quaternion.identity);
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==0 && readyCharges==2,"Untiltted mixer filled bucket");
            mixerTiltGrip=true;
            bucket.transform.SetPositionAndRotation(MixerSpout-Vector3.up*.25f,Quaternion.identity);
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==1 && readyCharges==1,"Mixer-to-bucket transfer did not conserve one charge");
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==1 && readyCharges==1,"Full bucket consumed an extra charge");
            EndMixerTiltGrip(true);Release(ref held);
            var legacyBucket=CaptureWorkshop();legacyBucket.PlacedTools.RemoveAll(t=>t.Kind==ToolKind.ConcreteBucket);RestoreWorkshop(legacyBucket);
            bucket=tools.Single(t=>t.Tool==ToolKind.ConcreteBucket);Require(bucket.gameObject.activeSelf && bucketCharges==1 && readyCharges==1,"Legacy filled bucket was lost during migration");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && bucketCharges==1 && readyCharges==1,"Filled bucket did not survive save/reload");
            bucket=tools.Single(t=>t.Tool==ToolKind.ConcreteBucket);Take(bucket,ref held);
            var rim=new Vector3(-5,1,-3);var inverted=Quaternion.Euler(180,0,0);
            bucket.transform.SetPositionAndRotation(rim-inverted*(Vector3.up*.125f),inverted);
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==1 && pouredFootings.Count==0,"Undug pour lost bucket contents");
            var dig=new Vector3(-5,SoilElevation(rim),-3);Require(Excavate(dig),"Bucket fixture could not dig");
            for(int i=0;i<7;i++)UpdatePhysicalBucket(bucket,null,.1f);
            Require(bucketCharges==0 && pouredFootings.Count==1 && readyCharges==1,"Bucket pour failed to create one wet footing");
            var footing=pouredFootings.Values.Single();Require(!BearingFooting(footing.Piece.Id),"Wet bucket footing accepted load");
            Release(ref held);
            var trowel=tools.Single(t=>t.Tool==ToolKind.Trowel);trowel.gameObject.SetActive(true);Take(trowel,ref held);
            var blade=trowel.GetComponent<BoxCollider>();var tipOffset=blade.center+Vector3.forward*(blade.size.z*.35f);
            void TrowelTip(float x,float z,float y=0){var top=footing.Piece.transform.TransformPoint(new Vector3(x,footing.Piece.Extents.y*.5f+y,z));trowel.transform.SetPositionAndRotation(top-tipOffset,Quaternion.identity);}
            TrowelTip(0,0,.30f);UpdatePhysicalTrowel(held,null);Require(footing.TrowelFinish==0,"Distant trowel affected concrete");
            TrowelTip(-.12f,0);UpdatePhysicalTrowel(held,null);UpdatePhysicalTrowel(held,null);Require(footing.TrowelFinish==0,"Stationary trowel finished concrete");
            TrowelTip(-.07f,0);UpdatePhysicalTrowel(held,null);TrowelTip(-.02f,0);UpdatePhysicalTrowel(held,null);
            Require(footing.TrowelFinish>0 && readyCharges==1 && bucketCharges==0,"Trowel stroke failed or altered concrete charges");
            float finish=footing.TrowelFinish;ownSite=new WorldData();TrowelTip(.03f,0);UpdatePhysicalTrowel(held,null);ownSite=null;
            Require(footing.TrowelFinish==finish,"Guest modified the host footing");
            footing.Age=SetSeconds;TrowelTip(.08f,0);UpdatePhysicalTrowel(held,null);Require(footing.TrowelFinish==finish,"Setting concrete accepted finishing");footing.Age=0;
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Bucket footing save/reload failed");
            Require(Mathf.Abs(pouredFootings.Values.Single().TrowelFinish-finish)<.0001f,"Trowel finish did not survive save/reload");
            Require(bucketCharges==0 && pouredFootings.Count==1 && !BearingFooting(pouredFootings.Values.Single().Piece.Id),"Reload lost wet footing or duplicated bucket content");
            bucket=tools.Single(t=>t.Tool==ToolKind.ConcreteBucket);
            trowel=tools.Single(t=>t.Tool==ToolKind.Trowel);Take(trowel,ref held);
            var bucketBox=bucket.GetComponent<BoxCollider>();blade=trowel.GetComponent<BoxCollider>();
            tipOffset=blade.center+Vector3.forward*(blade.size.z*.35f);
            var bucketAt=new Vector3(-6,1,-3);
            bucket.transform.SetPositionAndRotation(bucketAt,Quaternion.identity);
            bucketCharges=1;
            var inside=bucketAt+bucketBox.center+Vector3.up*(bucketBox.size.y*.5f*.43f);
            void PositionTrowel(Vector3 tip,Quaternion pose)=>trowel.transform.SetPositionAndRotation(tip-pose*tipOffset,pose);
            PositionTrowel(inside+Vector3.up*.3f,Quaternion.identity);UpdatePhysicalTrowel(held,null);
            Require(!trowelLoaded && bucketScoopsRemoved==0,"Distant trowel consumed concrete");
            PositionTrowel(inside-Vector3.right*.018f,Quaternion.identity);UpdatePhysicalTrowel(held,null);UpdatePhysicalTrowel(held,null);
            Require(!trowelLoaded,"Stationary blade scooped concrete");
            PositionTrowel(inside+Vector3.right*.018f,Quaternion.identity);UpdatePhysicalTrowel(held,null);
            Require(trowelLoaded && bucketScoopsRemoved==1 && Mathf.Abs(BucketFillFraction-15f/16f)<.001f,"Scoop did not subtract exactly one portion");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && trowelLoaded && bucketScoopsRemoved==1,"Partial bucket or trowel load lost during save/reload");
            trowel=tools.Single(t=>t.Tool==ToolKind.Trowel);Take(trowel,ref held);blade=trowel.GetComponent<BoxCollider>();
            tipOffset=blade.center+Vector3.forward*(blade.size.z*.35f);
            var patchSite=new Vector3(-7,SoilElevation(new Vector3(-7,0,-3)),-3);var tipped=Quaternion.Euler(65,0,0);
            PositionTrowel(patchSite,tipped);UpdatePhysicalTrowel(held,null);
            Require(trowelLoaded && pouredFootings.Count==1,"Invalid trowel deposit lost carried mix");
            Require(Excavate(patchSite),"Trowel fixture could not dig");patchSite.y=SoilElevation(patchSite)+.03f;
            PositionTrowel(patchSite,tipped);UpdatePhysicalTrowel(held,null);
            Require(!trowelLoaded && pouredFootings.Count==2 && bucketScoopsRemoved==1,"Valid trowel deposit failed or duplicated mix");
            Release(ref held);
            Destroy(hand.gameObject);Debug.Log("[Foundation] Bucket and trowel transfer, conservation, invalid deposits, wet footing and save/reload passed.");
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