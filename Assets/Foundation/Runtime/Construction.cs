using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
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
            var shape=Box(stock+" mesh",Vector3.zero,size,stock==StockKind.Timber?wood:stock==StockKind.Steel?steel:stock==StockKind.Concrete?concrete:stock==StockKind.Drywall?porcelain:brick,o.transform);
            if(stock==StockKind.Timber)FitStockGrain(shape,size,x.Id);
            x.Body=o.AddComponent<Rigidbody>();
            x.Body.mass=Mathf.Clamp(size.x*size.y*size.z*(stock==StockKind.Timber?540:stock==StockKind.Steel?4900:stock==StockKind.Drywall?800:1700),.08f,50);
            x.Body.interpolation=RigidbodyInterpolation.Interpolate;
            x.Body.maxAngularVelocity=16f;
            x.Body.solverIterations=9;
            x.Body.solverVelocityIterations=3;
            x.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            if(stock==StockKind.Concrete)x.Body.isKinematic=true;
            pieces.Add(x);crewRevision++; return x;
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
            a.Body.linearVelocity=target.Body.linearVelocity;b.Body.linearVelocity=target.Body.linearVelocity;
            target.gameObject.SetActive(false);pieces.Remove(target);Destroy(target.gameObject);
            Tell(target.Stock==StockKind.Drywall?"Plasterboard snapped into two pieces.":"Timber cut into two pieces.");Step("Cut");Feedback(.38f);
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
        bool Excavate(Vector3 hit,bool record=true,bool replay=false)
        {
            if((hit.z>-.3f&&hit.z<7.4f&&Mathf.Abs(hit.x)<4.4f)||digs.Count>=600)return false;
            if(!replay && FootingOccupies(hit,.16f))return false;
            var local=hit-groundOrigin;
            int max=soil.heightmapResolution-1;
            int x=Mathf.RoundToInt(local.x*max/soil.size.x);
            int z=Mathf.RoundToInt(local.z*max/soil.size.z);
            if(x<2||x>max-2||z<2||z>max-2)return false;
            var h=soil.GetHeights(x-2,z-2,5,5);
            for(int i=0;i<5;i++)for(int j=0;j<5;j++)
            {
                float d=Mathf.Sqrt((i-2)*(i-2)+(j-2)*(j-2));
                h[i,j]=Mathf.Max(.08f,h[i,j]-.045f*Mathf.Clamp01(1-d/2.25f));
            }
            soil.SetHeights(x-2,z-2,h);
            if(record){digs.Add(hit);crewRevision++;if(!replay && concreteGuideStep==1)concreteGuideStep=2;}return true;
        }
        WorldData CaptureWorkshop()
        {
            var w=new WorldData{Shutter=new ShutterData{Travel=shutterTravel},ShutterClosed=shutterPanel.activeSelf,Concrete=CaptureConcrete(),Mixer=CaptureMixerPose(),TutorialStepPlusOne=tutorial+1,TutorialPaused=tutorialPaused,SignedOrders=signedOrders,OrderAccepted=orderAccepted,Joints=new(joints),Excavations=new(digs)};
            w.Pieces=pieces.Select(x=>new PieceData
            {
                Id=x.Id,WasCut=x.WasCut,DrywallScored=x.DrywallScored,DrywallScoreX=x.DrywallScoreX,Stock=x.Stock,Position=x.transform.position,Size=x.Extents,Rotation=x.transform.rotation,Marks=new(x.Marks)
            }).ToList();
            return w;
        }
        static void ValidateWorkshop(WorldData w)
        {
            if(w?.Shutter!=null && (!float.IsFinite(w.Shutter.Travel) || w.Shutter.Travel<0 || w.Shutter.Travel>1))throw new InvalidDataException("Invalid shutter position");
            if(w==null||(w.Schema!=1 && w.Schema!=2)||w.SignedOrders<0||w.SignedOrders>Orders.Length||w.TutorialStepPlusOne<0||w.TutorialStepPlusOne>8||w.Pieces==null||w.Excavations==null||w.Joints==null||
                w.Pieces.Count>400||w.Excavations.Count>600||w.Joints.Count>2000||
                w.Pieces.Any(p=>p==null||string.IsNullOrEmpty(p.Id)||!Enum.IsDefined(typeof(StockKind),p.Stock)||!Finite(p.Size)||!Finite(p.Position)||
                (p.DrywallScored && (p.Stock!=StockKind.Drywall || !float.IsFinite(p.DrywallScoreX) || Mathf.Abs(p.DrywallScoreX)>=p.Size.x*.5f-.075f))||
                p.Size.x<=0||p.Size.y<=0||p.Size.z<=0||p.Size.magnitude>10||p.Position.magnitude>200||!Finite(new(p.Rotation.x,p.Rotation.y,p.Rotation.z))||
                float.IsNaN(p.Rotation.w)||float.IsInfinity(p.Rotation.w)||Mathf.Abs(Quaternion.Dot(p.Rotation,p.Rotation)-1)>.05f||
                p.Marks==null||p.Marks.Count>200||p.Marks.Any(m=>!Finite(m)))||
                w.Pieces.Select(p=>p.Id).Distinct().Count()!=w.Pieces.Count||w.Excavations.Any(x=>!Finite(x)))
                throw new InvalidDataException("Invalid Foundation world.");
            ValidateConcrete(w);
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
            var map=new Dictionary<string,SiteObject>();
            foreach(var p in w.Pieces)
            {
                var o=Spawn(p.Stock,p.Size,p.Position,p.Rotation,p.Id);map.Add(p.Id,o);o.WasCut=p.WasCut;if(p.DrywallScored)SetDrywallScore(o,p.DrywallScoreX);if(o.WasCut)o.InspectionLabel+="   /   cut";
                foreach(var m in p.Marks)AddMark(o,m);
            }
            foreach(var j in w.Joints)if(map.TryGetValue(j.A,out var a)&&map.TryGetValue(j.B,out var b)&&a!=b)Link(a,b);
            foreach(var d in w.Excavations)Excavate(d,true,true);
            RestoreConcrete(w.Concrete);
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
            catch(Exception e){Debug.LogWarning("Workshop load failed: "+e.Message);Tell("Could not load this file. Try the backup under Workshops.");return false;}

        }
    }
}
