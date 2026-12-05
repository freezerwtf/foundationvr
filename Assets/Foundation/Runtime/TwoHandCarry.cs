using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // One rigid body and one owning hand; the supporting hand is not an extra held item.
        // Tool interactions therefore keep a single driver and transfers never release to physics.
        SiteObject pairedCarry;
        ElasticMetalVisual pairedElastic;
        bool pairedPrimaryLeft;
        Vector3 pairedLocalA, pairedLocalB, pairedHandA, pairedHandB;
        Quaternion pairedRelativeRotation;

        // Carry contact must not depend on the rigidbody's collision participation.
        static Vector3 GrabPointOnShape(Collider shape, Vector3 worldPosition)
        {
            if (shape is BoxCollider box)
            {
                Vector3 p=box.transform.InverseTransformPoint(worldPosition)-box.center;
                Vector3 half=box.size*.5f;
                p=new Vector3(Mathf.Clamp(p.x,-half.x,half.x),Mathf.Clamp(p.y,-half.y,half.y),Mathf.Clamp(p.z,-half.z,half.z));
                return box.transform.TransformPoint(box.center+p);
            }
            return shape.ClosestPoint(worldPosition);
        }

        static bool TryFindCarryContact(SiteObject item, Vector3 worldPosition, float radius, out Vector3 nearest)
        {
            nearest=default;
            if (!item || !item.Body) return false;
            bool found=false;
            float best=radius*radius;
            foreach(var shape in item.GetComponentsInChildren<Collider>())
            {
                if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody!=item.Body ||
                    (shape is MeshCollider mesh && !mesh.convex)) continue;
                var point=GrabPointOnShape(shape,worldPosition);
                float distance=(point-worldPosition).sqrMagnitude;
                if (distance>best) continue;
                best=distance;
                nearest=point;
                found=true;
            }
            return found;
        }

        bool TryFindSupportContact(SiteObject item, Vector3 hand, out Vector3 nearest,float radius=.18f)
        {
            // Shared hand contacts may land on any carried assembly member.
            bool found=TryFindCarryContact(item,hand,radius,out nearest);
            if(found)radius=(nearest-hand).magnitude;
            if(assemblies.TryGetValue(item,out var parts))
            {
                foreach(var part in parts)
                {
                    if(!TryFindCarryContact(part.item,hand,radius,out var point))continue;
                    found=true;nearest=point;radius=(point-hand).magnitude;
                }
            }
            return found;
        }

        bool TryBeginTwoHandCarry(bool supportLeft, Transform support)
        {
            if (!hardwareXR || pairedCarry || (supportLeft ? leftHeld : held)) return false;
            var item=supportLeft ? held : leftHeld;
            var primary=supportLeft ? rightAnchor : leftAnchor;
            if (!item || !UsesContactCarry(item) || !primary || !support ||
                (CrewGuest && item.Id!=guestRackItem) ||
                !TryFindSupportContact(item,support.position,out var nearest)) return false;
            if (!item.HasFreeGrabPoint)
            {
                if (!TryFindCarryContact(item,primary.position,.19f,out var contact)) return false;
                item.FreeGrabLocal=item.transform.InverseTransformPoint(contact);
                item.HasFreeGrabPoint=true;
            }
            var first=item.transform.TransformPoint(item.FreeGrabLocal);
            if ((nearest-first).sqrMagnitude < .07f*.07f) return false;
            pairedCarry=item;
            pairedElastic=null;
            pairedPrimaryLeft=!supportLeft;
            pairedLocalA=item.FreeGrabLocal;
            pairedLocalB=item.transform.InverseTransformPoint(nearest);
            pairedHandA=primary.InverseTransformPoint(first);
            pairedHandB=support.InverseTransformPoint(nearest);
            pairedRelativeRotation=Quaternion.Inverse(primary.rotation)*item.transform.rotation;
            return true;
        }

        void UpdateTwoHandCarryInputs(bool rightDown, bool leftDown)
        {
            if (!pairedCarry) return;
            var owned = pairedPrimaryLeft ? leftHeld : held;
            if (owned != pairedCarry)
            {
                pairedCarry = null;
                return;
            }
            bool primaryDown = pairedPrimaryLeft ? leftDown : rightDown;
            bool supportDown = pairedPrimaryLeft ? rightDown : leftDown;
            if (primaryDown && supportDown) return;

            var item = pairedCarry;
            pairedCarry = null;
            if (!(primaryDown || supportDown)) return; // Regular release owns all physics and assembly cleanup.
            bool remainingLeft = primaryDown ? pairedPrimaryLeft : !pairedPrimaryLeft;
            if (!primaryDown)
            {
                if (remainingLeft) { leftHeld = item; held = null; }
                else { held = item; leftHeld = null; }
                if (CrewGuest && item.Id==guestRackItem) guestRackLeft=remainingLeft;
            }
            rightSheetGrip.Item = null;
            leftSheetGrip.Item = null;
            var hand = remainingLeft ? leftAnchor : rightAnchor;
            var grip = remainingLeft ? leftSheetGrip : rightSheetGrip;
            item.HasFreeGrabPoint = true;
            grip.LocalContact = item.FreeGrabLocal = primaryDown ? pairedLocalA : pairedLocalB;
            grip.HandLocalContact = hand.InverseTransformPoint(item.transform.TransformPoint(grip.LocalContact));
            grip.RelativeRotation = Quaternion.Inverse(hand.rotation) * item.transform.rotation;
            grip.Item = item;
        }

        bool TryUpdateTwoHandCarry(SiteObject item, Transform aim)
        {
            if (!item || pairedCarry != item || aim != (pairedPrimaryLeft ? leftAnchor : rightAnchor)) return false;
            var support = pairedPrimaryLeft ? rightAnchor : leftAnchor;
            var worldA = aim.TransformPoint(pairedHandA);
            var worldB = support.TransformPoint(pairedHandB);
            var guide = aim.rotation * pairedRelativeRotation;
            var scale = item.transform.lossyScale;
            var localA = Vector3.Scale(pairedLocalA, scale);
            var localB = Vector3.Scale(pairedLocalB, scale);
            var span = worldB - worldA;
            var expected = guide * (localB - localA);
            if (span.sqrMagnitude < .026f * .026f || span.sqrMagnitude > 9f || expected.sqrMagnitude < .001f) return true;
            // Use primary wrist for roll; align the rigid span to the two actual contacts.
            var desiredRotation = Quaternion.FromToRotation(expected, span) * guide;
            var desiredPosition = (worldA + worldB) * .5f - desiredRotation * ((localA + localB) * .5f);
            float dt = Mathf.Min(Time.unscaledDeltaTime, .04f);
            if (dt <= 0f) return true;
            float blend = 1f-Mathf.Exp(-32f*dt);
            var position = Vector3.Lerp(item.transform.position, desiredPosition, blend);
            var rotation = Quaternion.Slerp(item.transform.rotation, desiredRotation, blend);
            if (!CrewGuest && !item.IsTool && IsTimberStock(item.Stock)) AssistWoodToBracketGrip(item, ref position, ref rotation);
            item.transform.SetPositionAndRotation(position, rotation);
            UpdateAssemblyCarry(item);
            if (!item.IsTool && IsTimberStock(item.Stock))
                UpdateTwoHandTimberPressure(item, span.normalized * (span.magnitude-expected.magnitude), dt);
            else if (!item.IsTool && (IsSteelStock(item.Stock) || item.Stock==StockKind.MetalPipe) &&
                EarthworkJointFree(item) && !HasWorkshopHinge(item) && !IsAssemblyFollower(item))
            {
                var compression = Mathf.Max(0f,expected.magnitude-span.magnitude-.018f);
                var wristOffset = Vector3.Dot(span.normalized-expected.normalized,guide*Vector3.up);
                float softLimit = Mathf.Min(.008f,expected.magnitude*.016f);
                var displacement = Mathf.Clamp(compression*.045f + wristOffset*.007f,-softLimit,softLimit);
                if (!pairedElastic && Mathf.Abs(displacement) >= .0002f &&
                    !item.TryGetComponent(out pairedElastic))
                    pairedElastic = item.gameObject.AddComponent<ElasticMetalVisual>();
                if (pairedElastic) pairedElastic.Sample(pairedLocalA,pairedLocalB,displacement);
            }
            return true;
        }

#if FOUNDATION_CREW_TEST
        System.Collections.IEnumerator TwoHandCarrySmoke()
        {
            Require(ElasticMetalVisual.FlexProfile(-.2f)==0f &&
                ElasticMetalVisual.FlexProfile(1.2f)==0f &&
                ElasticMetalVisual.FlexProfile(0f)==0f &&
                ElasticMetalVisual.FlexProfile(1f)==0f &&
                ElasticMetalVisual.FlexProfile(.5f)==1f &&
                Mathf.Abs(ElasticMetalVisual.FlexProfile(.25f)-ElasticMetalVisual.FlexProfile(.75f))<1e-7f,
                "Metal bow profile did not keep both grips pinned");
            ResetWorkshop();
            yield return null;
            bool xr = hardwareXR;
            hardwareXR = true;
            var originalRight = rightAnchor.position;
            var originalLeft = leftAnchor.position;
            var originalRightRotation = rightAnchor.rotation;
            var originalLeftRotation = leftAnchor.rotation;
            try
            {
                var origin = new Vector3(8.8f, 1.5f, -6f);
                var stock = Spawn(StockKind.Timber, new Vector3(1.2f,.065f,.19f), origin, Quaternion.identity);
                rightAnchor.SetPositionAndRotation(origin - Vector3.right * .36f, Quaternion.identity);
                leftAnchor.SetPositionAndRotation(origin + Vector3.right * .36f, Quaternion.identity);
                Take(stock, ref held, rightAnchor.position);
                Physics.SyncTransforms();
                Require(!stock.Body.detectCollisions && TryFindCarryContact(stock,leftAnchor.position,.18f,out _),
                    "Supporting hand cannot see the held timber once physics participation is disabled");
                Require(!TryFindCarryContact(stock,origin+Vector3.up*.5f,.18f,out _),
                    "Supporting hand accepted an out-of-reach contact");
                Require(TryBeginTwoHandCarry(true,leftAnchor) && held == stock && !leftHeld,
                    "Supporting timber grip failed or took independent ownership");
                Require(TryUpdateTwoHandCarry(stock,rightAnchor), "Primary two-hand carry did not drive timber");
                Require((stock.transform.position-origin).sqrMagnitude < .000004f, "Adding a second grip jumped the item");
                leftAnchor.position += Vector3.up * .32f;
                Require(TryUpdateTwoHandCarry(stock,rightAnchor), "Could not update the supported timber");
                var before = stock.transform.position;
                var rotation = stock.transform.rotation;
                UpdateTwoHandCarryInputs(false,true);
                Require(!held && leftHeld == stock && stock.Body.isKinematic && !stock.Body.detectCollisions,
                    "Releasing primary grip dropped the item or enabled collisions");
                UpdateGrip(stock,leftAnchor,.048f);
                Require((stock.transform.position-before).sqrMagnitude < .000004f &&
                    Quaternion.Angle(stock.transform.rotation,rotation) < .15f, "Ownership transfer shifted the item's pose");
                Release(ref leftHeld);
                Require(!leftHeld && !stock.Body.isKinematic && stock.Body.detectCollisions,
                    "Releasing final grip did not return the item to ordinary physics");
                GuestAssemblyLeaseSmoke();
            }
            finally
            {
                hardwareXR = xr;
                pairedCarry = null;
                rightAnchor.SetPositionAndRotation(originalRight,originalRightRotation);
                leftAnchor.SetPositionAndRotation(originalLeft,originalLeftRotation);
            }
        }
        void GuestAssemblyLeaseSmoke()
        {
            var centre=new Vector3(-15f,2f,-14f);
            var stock=Spawn(StockKind.Timber,new Vector3(1.2f,.065f,.15f),centre,Quaternion.identity);
            var mate=Spawn(StockKind.Timber,new Vector3(1.2f,.065f,.15f),centre+Vector3.forward*.145f,Quaternion.identity);
            Link(stock,mate);
            bool savedHost=relayHost,savedAuth=authenticated,savedRole=crewEditor,savedPose=hasPose;
            bool savedRightTracked=peerRackRightTracked,savedLeftTracked=peerRackLeftTracked;
            var savedHead=peerHead;var savedRight=peerRackRight;var savedLeft=peerRackLeft;
            float savedTime=peerRackPoseTime;
            var req=System.Guid.NewGuid().ToString("N");
            GameObject obstacle=null;
            try
            {
                relayHost=authenticated=hasPose=peerRackRightTracked=peerRackLeftTracked=true;
                crewEditor=false;peerHead=centre+Vector3.up*.65f;
                peerRackRight=centre-Vector3.right*.44f;
                peerRackLeft=mate.transform.position+Vector3.right*.44f;
                peerRackPoseTime=CrewTime;
                var grab=new Packet{kind="edit",tool="rackGrab",version=4,code=req,token=stock.Id,epoch=crewEpoch,point=peerRackRight};
                Physics.SyncTransforms();
                ReceiveRackCommand(grab);Require(!peerRackItem,"Viewer received an assembly lease");
                crewEditor=true;ReceiveRackCommand(grab);
                Require(peerRackItem==stock && IsAssemblyFollower(mate) && mate.Body.isKinematic && !mate.Body.detectCollisions,
                    "Editor did not lease a joined rigid group");
                var shift=Vector3.up*.05f;
                peerRackLeft+=shift;
                var move=new Packet{kind="edit",tool="rackCarry",version=4,code=req,epoch=crewEpoch,left=true,
                    rh=peerRackLeft,point=centre+shift,rotation=Quaternion.identity};
                ReceiveRackCommand(move);
                Require(peerRackUsingLeft && (stock.transform.position-move.point).sqrMagnitude<.00001f &&
                    (mate.transform.position-(move.point+Vector3.forward*.145f)).sqrMagnitude<.00001f,
                    "Joined group did not follow an accepted end-grip handoff on the follower");
                var before=stock.transform.position;
                obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);
                obstacle.transform.localScale=new Vector3(.08f,.08f,.08f);
                obstacle.transform.position=mate.transform.position+Vector3.up*.12f;
                peerRackLeft+=Vector3.up*.12f;move.rh=peerRackLeft;move.point+=Vector3.up*.12f;
                Physics.SyncTransforms();ReceiveRackCommand(move);
                Require((stock.transform.position-before).sqrMagnitude<.00001f,"A follower passed through an obstacle");
                obstacle.GetComponent<Collider>().enabled=false;
                ReceiveRackCommand(new Packet{kind="edit",tool="rackDrop",code=req,epoch=crewEpoch});
                Require(!peerRackItem && !IsAssemblyFollower(mate) && !stock.Body.isKinematic && !mate.Body.isKinematic && mate.Body.detectCollisions,
                    "Host did not restore assembly physics on drop");
            }
            finally
            {
                if(obstacle)Destroy(obstacle);
                if(peerRackItem==stock)DropPeerRack();
                seenRackRequests.Remove(req);pendingRackGrant="";pendingRackRevoke="";
                relayHost=savedHost;authenticated=savedAuth;crewEditor=savedRole;hasPose=savedPose;
                peerRackRightTracked=savedRightTracked;peerRackLeftTracked=savedLeftTracked;
                peerHead=savedHead;peerRackRight=savedRight;peerRackLeft=savedLeft;peerRackPoseTime=savedTime;
            }
        }

#endif
    }
}
