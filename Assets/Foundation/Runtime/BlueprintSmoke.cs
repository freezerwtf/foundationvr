#if FOUNDATION_CREW_TEST
using System;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // Pure blueprint geometry and validation used by the desktop smoke entry point.
        void RunBlueprintSmoke()
        {
            void Check(bool ok,string detail){if(!ok)throw new InvalidOperationException("Blueprint smoke: "+detail);}
            var part=new BlueprintPart{
                stock=StockKind.Timber,position=new Vector3(.36f,.0275f,0),
                size=new Vector3(.60f,.055f,.135f),rotation=Quaternion.identity};
            var partTwo=new BlueprintPart{
                stock=StockKind.Plywood,position=new Vector3(-.05f,.0675f,0),
                size=new Vector3(.20f,.024f,.28f),rotation=Quaternion.identity};
            var blueprint=new WorkshopBlueprint{id=Guid.NewGuid().ToString("N"),label="Test corner",folder="House",tags="deck,sketch"};
            blueprint.parts.Add(part);blueprint.parts.Add(partTwo);blueprint.links.Add(new BlueprintLink{a=0,b=1});
            Check(ValidBlueprint(blueprint),"valid two-part connected assembly");
            var json=JsonUtility.ToJson(blueprint);
            var restored=JsonUtility.FromJson<WorkshopBlueprint>(json);
            Check(ValidBlueprint(restored) && restored.id==blueprint.id && restored.links.Count==1,"strict JSON round trip");
            var pivot=new Vector3(6f,.30f,3f);
            BlueprintPose(part,pivot,1,false,out var p0,out var r0);
            BlueprintPose(part,pivot,1,true,out var p1,out var r1);
            Check((p0-(pivot-new Vector3(0,0,.36f)+Vector3.up*.0275f)).sqrMagnitude<1e-6f,"quarter-turn preserves the pivot and height");
            Check((p1-(pivot+new Vector3(0,.0275f,.36f))).sqrMagnitude<1e-6f,"mirror flips local X before rotation");
            Check(Quaternion.Angle(r0,r1)<.05f,"axis-aligned box mirror keeps proper orientation");
            var arbitrary=Quaternion.Euler(26,38,-18);
            var mirror=MirrorBlueprintRotation(arbitrary);
            Check(Unit(mirror) && Quaternion.Angle(MirrorBlueprintRotation(mirror),arbitrary)<.15f,"reflection is proper and reversible");
            var scale=BlueprintHalfBounds(part.size,Quaternion.Euler(0,90,0));
            Check(Vector3.Distance(scale,new Vector3(.0675f,.0275f,.30f))<.0001f,"oriented bounds cover transformed stock");
            restored.links.Clear();
            Check(!ValidBlueprint(restored),"reject detached geometry");
            restored.links.Add(new BlueprintLink{a=0,b=1});restored.links.Add(new BlueprintLink{a=0,b=1});
            Check(!ValidBlueprint(restored),"reject duplicate links");
            restored.links.RemoveAt(1);restored.parts[1].stock=StockKind.Hinge;
            Check(!ValidBlueprint(restored),"reject unsupported hardware");
            restored.parts[1].stock=StockKind.Plywood;restored.parts[1].size=new Vector3(float.NaN,.03f,.25f);
            Check(!ValidBlueprint(restored),"reject non-finite dimensions");
            Check(CleanBlueprintField("  Test/../Folder  ",18)=="TestFolder","metadata removes path punctuation");
            Debug.Log("[Foundation] Blueprint geometry and validation checks passed.");
        }
    }
}
#endif
