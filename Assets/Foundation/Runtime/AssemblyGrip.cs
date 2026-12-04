using System.Collections.Generic;
using UnityEngine;
namespace Freezer.Foundation
{
 public sealed partial class FoundationWorld
 {
  static bool IsTimberStock(StockKind k)=>k==StockKind.Timber || k==StockKind.Plywood;
  readonly Dictionary<SiteObject,List<(SiteObject item,Vector3 offset,Quaternion rot,bool collisions,RigidbodyInterpolation interpolation)>> assemblies=new();
  bool IsAssemblyFollower(SiteObject o)
  {
   foreach(var list in assemblies.Values)foreach(var p in list)if(p.item==o)return true;
   return false;
  }
  void BeginAssemblyCarry(SiteObject root)
  {
   if(!TryCollectAssembly(root,out var nodes)||nodes.Count<2)return;
   var parts=new List<(SiteObject,Vector3,Quaternion,bool,RigidbodyInterpolation)>();
   foreach(var node in nodes){
    if(node==root)continue;
    var b=node.Body;parts.Add((node,root.transform.InverseTransformPoint(node.transform.position),Quaternion.Inverse(root.transform.rotation)*node.transform.rotation,b.detectCollisions,b.interpolation));
    b.linearVelocity=Vector3.zero;b.angularVelocity=Vector3.zero;b.isKinematic=true;b.detectCollisions=false;b.interpolation=RigidbodyInterpolation.None;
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
   UpdateAssemblyCarry(root);assemblies.Remove(root);
   foreach(var p in parts)if(p.item&&p.item.Body){p.item.Body.detectCollisions=p.collisions;p.item.Body.isKinematic=false;p.item.Body.interpolation=p.interpolation;}
   root.Body.interpolation=RigidbodyInterpolation.Interpolate;
  }
 }
}
