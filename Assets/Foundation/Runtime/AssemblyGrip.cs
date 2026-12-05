using System.Collections.Generic;
using UnityEngine;
namespace Freezer.Foundation
{
 public sealed partial class FoundationWorld
 {
  static bool IsTimberStock(StockKind k)=>k==StockKind.Timber || k==StockKind.Plywood || k==StockKind.OSB;
  readonly Dictionary<SiteObject,List<(SiteObject item,Vector3 offset,Quaternion rot,bool collisions,RigidbodyInterpolation interpolation)>> assemblies=new();
  bool IsAssemblyFollower(SiteObject o)
  {
   foreach(var list in assemblies.Values)foreach(var p in list)if(p.item==o)return true;
   return false;
  }
  void BeginAssemblyCarry(SiteObject root)
  {
   if(!TryCollectAssembly(root,out var nodes,CrewGuest,CrewGuest?RemoteCarryMemberLimit:400)||nodes.Count<2)return;
   var parts=new List<(SiteObject,Vector3,Quaternion,bool,RigidbodyInterpolation)>();
   foreach(var node in nodes){
    if(node==root)continue;
    var b=node.Body;parts.Add((node,root.transform.InverseTransformPoint(node.transform.position),Quaternion.Inverse(root.transform.rotation)*node.transform.rotation,b.detectCollisions,b.interpolation));
    if(!b.isKinematic){b.linearVelocity=Vector3.zero;b.angularVelocity=Vector3.zero;}
   }
   root.Body.interpolation=RigidbodyInterpolation.None;assemblies[root]=parts;
  }
  void UpdateAssemblyCarry(SiteObject root)
  {
   if(!root||!assemblies.TryGetValue(root,out var parts))return;
   foreach(var p in parts)if(p.item)p.item.transform.SetPositionAndRotation(root.transform.TransformPoint(p.offset),root.transform.rotation*p.rot);
  }
  void EndAssemblyCarry(SiteObject root)
  {
   if(!root||!assemblies.TryGetValue(root,out var parts))return;
   if (CrewGuest)
   {
    // Guest members are render/interaction replicas. Only the host restores
    // dynamic bodies and resolves the real assembly against the ground.
    assemblies.Remove(root);
    foreach(var p in parts)if(p.item && p.item.Body){
     p.item.Body.detectCollisions=p.collisions;p.item.Body.interpolation=p.interpolation;
    }
    root.Body.interpolation=RigidbodyInterpolation.Interpolate;
    return;
   }
   // Resolve the release as one rigid body before bringing constraints and collisions
   // back into the solver. Moving only one member stretches fixed joints on the next tick.
   UpdateAssemblyCarry(root);
   Physics.SyncTransforms();
   float lift=AssemblyReleaseLift(root,true);
   foreach(var p in parts)if(p.item)lift=Mathf.Max(lift,AssemblyReleaseLift(p.item,true));
   if(lift>0){
    root.transform.position+=Vector3.up*lift;UpdateAssemblyCarry(root);Physics.SyncTransforms();
   }
   assemblies.Remove(root);
   StabilizeAssemblyBody(root.Body);
   foreach(var p in parts)if(p.item && p.item.Body){
    var body=p.item.Body;
    body.isKinematic=false;StabilizeAssemblyBody(body);
    body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
    body.detectCollisions=p.collisions;body.interpolation=p.interpolation;
   }
   root.Body.interpolation=RigidbodyInterpolation.Interpolate;
  }

  static bool UsesContactCarry(SiteObject item)=>item &&
      (item.IsTool?item.Tool==ToolKind.Shovel:IsTimberStock(item.Stock)||IsSteelStock(item.Stock)||item.Stock==StockKind.MetalPipe || item.Stock==StockKind.Drywall);

  bool TryUpdateContactCarry(SiteObject item,Transform aim)
  {
   if(!item.HasFreeGrabPoint || !UsesContactCarry(item))return false;
   bool timber=!item.IsTool && IsTimberStock(item.Stock);
   var grip=aim==leftAnchor?leftSheetGrip:rightSheetGrip;
   if(grip.Item!=item){
    grip.Item=item;
    grip.LocalContact=item.FreeGrabLocal;
    grip.HandLocalContact=aim.InverseTransformPoint(item.transform.TransformPoint(grip.LocalContact));
    grip.RelativeRotation=Quaternion.Inverse(aim.rotation)*item.transform.rotation;
   }
   var desiredRotation=aim.rotation*grip.RelativeRotation;
   var offset=desiredRotation*Vector3.Scale(grip.LocalContact,item.transform.lossyScale);
   if(timber){
    // The board is latched at the contact point, not re-centred to a generic palm pose.
    // Preserving the initial hand-space gap also avoids a visible first-frame jump.
    var timberPosition=aim.TransformPoint(grip.HandLocalContact)-offset;
    if(!CrewGuest)AssistWoodToBracketGrip(item,ref timberPosition,ref desiredRotation);
    item.transform.SetPositionAndRotation(timberPosition,desiredRotation);
    UpdateAssemblyCarry(item);
    return true;
   }
   var desiredPosition=aim.TransformPoint(grip.HandLocalContact)-offset;
   float dt=Mathf.Min(.04f,Time.unscaledDeltaTime);
   // Small mass-dependent inertia with no accumulated spring energy or throw on release.
   float rate=item.IsTool?37f:Mathf.Lerp(29f,20f,Mathf.Clamp01(item.Body.mass/20f));
   float blend=1f-Mathf.Exp(-rate*dt);
   var position=Vector3.Lerp(item.transform.position,desiredPosition,blend);
   var rotation=Quaternion.Slerp(item.transform.rotation,desiredRotation,blend);

   item.transform.SetPositionAndRotation(position,rotation);
   UpdateAssemblyCarry(item);
   return true;
  }

  readonly List<Collider> earthItemColliders=new(16);
  int floorRecoveryCursor;
  float earthworkSettleAt=-1;

  bool TryItemBounds(SiteObject item,out Bounds bounds)
  {
   bounds=default;
   earthItemColliders.Clear();
   item.GetComponentsInChildren(false,earthItemColliders);
   bool found=false;
   foreach(var collider in earthItemColliders){
    if(!collider || !collider.enabled || collider.isTrigger || collider.attachedRigidbody!=item.Body)continue;
    var part=collider.bounds;
    if(part.size.sqrMagnitude<1e-8f)continue;
    if(found)bounds.Encapsulate(part);else{bounds=part;found=true;}
   }
   return found;
  }

  bool LooseGroundItem(SiteObject item)=>item && item.Body && item.gameObject.activeInHierarchy &&
      item!=held && item!=leftHeld && item!=peerSaw && item!=peerRackItem && item.Body.detectCollisions &&
      (item.BuriedByEarthwork || !item.Body.isKinematic) &&
      (item.IsTool || (item.Stock!=StockKind.SurveyStake && !IsLooseBulkPatch(item.Stock) && item.Stock!=StockKind.Concrete));

  static bool GarageFloorContains(Vector3 p)=>Mathf.Abs(p.x)<=4.20f && p.z>=-.15f && p.z<=7.35f;
  bool TryGroundFloor(Vector3 at,out float height)
  {
   height=0;
   if(GarageFloorContains(at)){height=.12f;return true;}
   if(!SoilCoordinates(at,out _,out _))return false;
   height=SoilElevation(at);
   return true;
  }

  // Centre and four inset corners test a footprint, not the largest hill nearby.
  // Edge support stays with the physical terrain collider: a wide plank bridges a trench automatically.
  static Vector3 SoilFootprintSample(Bounds body,int index)
  {
   if(index==0)return body.center;
   var ext=body.extents;
   return body.center+new Vector3(index%2==0?ext.x*.72f:-ext.x*.72f,0,index<=2?-ext.z*.72f:ext.z*.72f);
  }
  bool TryFloorBeneath(Bounds body,out float lowest)
  {
   lowest=float.PositiveInfinity;
   for(int i=0;i<5;i++){
    if(!TryGroundFloor(SoilFootprintSample(body,i),out float height))return false;
    lowest=Mathf.Min(height,lowest);
   }
   return true;
  }

  static void StabilizeAssemblyBody(Rigidbody body)
  {
   body.maxDepenetrationVelocity=Mathf.Min(body.maxDepenetrationVelocity,2.2f);
   body.solverIterations=Mathf.Max(body.solverIterations,12);
   body.solverVelocityIterations=Mathf.Max(body.solverVelocityIterations,4);
   if(!body.isKinematic)body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
  }

  float AssemblyReleaseLift(SiteObject item,bool releasing)
  {
   if(!item || !item.Body || item.BuriedByEarthwork)return 0;
   if(!TryItemBounds(item,out var bounds)){
    if(!releasing)return 0;
    // A held item has collision detection disabled. On backends that return an
    // empty collider bounds for it, enclose its saved dimensions in world space.
    var x=item.transform.right*item.Extents.x;
    var y=item.transform.up*item.Extents.y;
    var z=item.transform.forward*item.Extents.z;
    var size=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                         Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),
                         Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
    bounds=new Bounds(item.transform.position,size);
   }
   if(!TryFloorBeneath(bounds,out float floor))return 0;
   // A slight overlap can be removed at release; the periodic path runs only
   // for actual tunnelling and leaves planks spanning a trench alone.
   if((releasing?bounds.min.y:bounds.max.y)>=floor-.024f)return 0;
   return floor-bounds.min.y+.022f;
  }

  void RecoverJoinedStockBelowFloor(SiteObject item)
  {
   if(AssemblyReleaseLift(item,false)<=0 || !TryCollectAssembly(item,out var group) || group.Count<2)return;
   float lift=0;
   foreach(var member in group)lift=Mathf.Max(lift,AssemblyReleaseLift(member,false));
   if(lift<=0)return;
   foreach(var member in group){
    var body=member.Body;
    body.position+=Vector3.up*lift;
    body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
    body.WakeUp();
   }
   crewRevision++;
  }

  void CorrectReleasedItemBelowFloor(SiteObject item,bool justReleased=false)
  {
   if((!justReleased && !LooseGroundItem(item)) || !item || !item.Body || item.BuriedByEarthwork || !TryItemBounds(item,out var bounds) ||
      !TryGroundFloor(bounds.center,out var centreFloor) || bounds.max.y>=centreFloor-.024f ||
      !TryFloorBeneath(bounds,out var floor) || bounds.max.y>=floor-.024f)return;
   if(!EarthworkJointFree(item)){
    if(!justReleased)RecoverJoinedStockBelowFloor(item);
    return;
   }
   var velocity=item.Body.linearVelocity;
   item.Body.position=item.transform.position+Vector3.up*(floor-bounds.min.y+.022f);
   item.Body.linearVelocity=new Vector3(velocity.x,0,velocity.z)*.25f;
   item.Body.angularVelocity=Vector3.zero;
   item.Body.WakeUp();
   crewRevision++;
  }

  bool CoveredByGround(Bounds bounds,float fraction)
  {
   int covered=0;
   float cover=fraction<.1f?Mathf.Clamp(bounds.size.y*fraction,.003f,.012f):Mathf.Max(.003f,bounds.size.y*fraction);
   float threshold=bounds.min.y+cover;
   for(int i=0;i<5;i++){
    var sample=SoilFootprintSample(bounds,i);
    bool hit=OutdoorDigCentre(sample) && SoilCoordinates(sample,out _,out _) && SoilElevation(sample)>threshold;
    if(i==0 && !hit)return false;
    if(hit)covered++;
   }
   return covered>=3;
  }

  bool CanTakeFromSoil(SiteObject item)=>!item.BuriedByEarthwork ||
      (TryItemBounds(item,out var bounds) && !CoveredByGround(bounds,.70f));

  void SetSoilCovered(SiteObject item,bool value)
  {
   if(item.BuriedByEarthwork==value)return;
   var body=item.Body;
   if(value){
    if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
    body.isKinematic=true;
   }else{
    body.isKinematic=false;
    body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
    body.maxDepenetrationVelocity=2.2f;body.WakeUp();
   }
   item.BuriedByEarthwork=value;
  }

  void UpdateEarthworkBody(SiteObject item,Vector3 editCentre,bool deposited)
  {
   bool parkedTool=item && item.IsTool && item.PaletteManaged && item.Body && item.Body.isKinematic &&
        !item.BuriedByEarthwork && item.gameObject.activeInHierarchy && item.Body.detectCollisions &&
        item!=held && item!=leftHeld && item!=peerSaw && !ToolInExpandedBelt(item);
   if(!parkedTool && !LooseGroundItem(item))return;
   // Reject safely beyond the brush before collecting collider bounds.
   var p=item.transform.position;
   float rough=Mathf.Max(1.6f,item.Extents.magnitude+1.35f);
   if(Mathf.Abs(p.x-editCentre.x)>rough || Mathf.Abs(p.z-editCentre.z)>rough || !TryItemBounds(item,out var bounds))return;
   var nearest=bounds.ClosestPoint(new Vector3(editCentre.x,bounds.center.y,editCentre.z));
   if(new Vector2(nearest.x-editCentre.x,nearest.z-editCentre.z).sqrMagnitude>1.0f)return;
   if(deposited){
    if(!item.BuriedByEarthwork && CoveredByGround(bounds,.025f) && EarthworkJointFree(item))
     SetSoilCovered(item,true);
   }else if(item.BuriedByEarthwork && !CoveredByGround(bounds,.015f))SetSoilCovered(item,false);
   if(parkedTool && !deposited && TryFloorBeneath(bounds,out float floor) &&
     bounds.min.y-floor<.20f && bounds.min.y<=editCentre.y+.075f)
   {
    item.Body.isKinematic=false;
    item.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
    item.Body.maxDepenetrationVelocity=2.2f;
   }
   if(!item.Body.isKinematic)item.Body.WakeUp();
  }

  bool EarthworkJointFree(SiteObject item)
  {
   if(item.IsTool)return true;
   foreach(var joint in joints)if(joint.A==item.Id || joint.B==item.Id)return false;
   return true;
  }

  void OnLocalGroundChanged(Vector3 point,bool deposited)
  {
   if(CrewGuest)return;
   foreach(var p in pieces)UpdateEarthworkBody(p,point,deposited);
   foreach(var t in tools)UpdateEarthworkBody(t,point,deposited);
   earthworkSettleAt=Time.time+.52f;
  }

  void SaveSoilCover(WorldData world)
  {
   foreach(var item in pieces)if(item && item.BuriedByEarthwork)
    (world.BuriedPieceIds??=new()).Add(item.Id);
   foreach(var tool in tools)if(tool && tool.PaletteManaged && tool.BuriedByEarthwork)
    (world.BuriedToolKinds??=new()).Add(tool.Tool);
  }

  static bool ValidSavedSoilCover(WorldData world)
  {
   if(world.BuriedPieceIds!=null){
    if(world.Pieces==null || world.BuriedPieceIds.Count>world.Pieces.Count)return false;
    var eligible=new HashSet<string>();
    foreach(var p in world.Pieces)if(p!=null && p.Stock!=StockKind.Concrete &&
        !IsLooseBulkPatch(p.Stock) && p.Stock!=StockKind.SurveyStake && !string.IsNullOrEmpty(p.Id))
     eligible.Add(p.Id);
    foreach(var id in world.BuriedPieceIds)if(!eligible.Remove(id))return false;
   }
   if(world.BuriedToolKinds!=null){
    if(world.PlacedTools==null || world.BuriedToolKinds.Count>world.PlacedTools.Count)return false;
    var eligible=new HashSet<ToolKind>();
    foreach(var tool in world.PlacedTools)if(tool!=null)eligible.Add(tool.Kind);
    foreach(var kind in world.BuriedToolKinds)if(!eligible.Remove(kind))return false;
   }
   return true;
  }

  void RestoreSoilCover(WorldData world)
  {
   if(CrewGuest || (world.BuriedPieceIds==null && world.BuriedToolKinds==null))return;
   Physics.SyncTransforms();
   if(world.BuriedPieceIds!=null){
    var ids=new HashSet<string>(world.BuriedPieceIds);
    foreach(var item in pieces)if(item && ids.Contains(item.Id))RestoreItemCover(item);
   }
   if(world.BuriedToolKinds!=null){
    var kinds=new HashSet<ToolKind>(world.BuriedToolKinds);
    foreach(var tool in tools)if(tool && tool.PaletteManaged && kinds.Contains(tool.Tool))RestoreItemCover(tool);
   }
  }
  void RestoreItemCover(SiteObject item)
  {
   if(!item.Body || !item.Body.detectCollisions || !item.gameObject.activeInHierarchy ||
      !TryItemBounds(item,out var bounds) || !CoveredByGround(bounds,.015f) || !EarthworkJointFree(item))return;
   item.Body.isKinematic=false;
   SetSoilCovered(item,true);
  }

  void FixedUpdate()
  {
   if(!soil || CrewGuest || atTitle)return;
   if(earthworkSettleAt>=0 && Time.time>=earthworkSettleAt){earthworkSettleAt=-1;crewRevision++;}
   int count=pieces.Count+tools.Count;
   if(count==0)return;
   for(int i=0;i<Mathf.Min(8,count);i++)
   {
    floorRecoveryCursor%=count;
    int index=floorRecoveryCursor++;
    var item=index<pieces.Count?pieces[index]:tools[index-pieces.Count];
    CorrectReleasedItemBelowFloor(item);
   }
  }

 }
}
