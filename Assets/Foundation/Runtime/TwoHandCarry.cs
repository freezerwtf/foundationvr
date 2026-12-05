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

        bool TryBeginTwoHandCarry(bool supportLeft, Transform support)
        {
            if (!hardwareXR || CrewGuest || pairedCarry || (supportLeft ? leftHeld : held)) return false;
            var item = supportLeft ? held : leftHeld;
            var primary = supportLeft ? rightAnchor : leftAnchor;
            if (!item || !item.Body || !UsesContactCarry(item) || !item.HasFreeGrabPoint || !primary || !support) return false;
            var nearest = Vector3.zero;
            bool found = false;
            float best = .11f * .11f;
            foreach (var shape in item.GetComponentsInChildren<Collider>())
            {
                if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody != item.Body) continue;
                if (shape is MeshCollider mesh && !mesh.convex) continue;
                var point = shape.ClosestPoint(support.position);
                var distance = (point - support.position).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = point;
                found = true;
            }
            if (!found) return false;
            var first = item.transform.TransformPoint(item.FreeGrabLocal);
            if ((nearest - first).sqrMagnitude < .09f * .09f) return false;
            pairedCarry = item;
            pairedElastic = null;
            pairedPrimaryLeft = !supportLeft;
            pairedLocalA = item.FreeGrabLocal;
            pairedLocalB = item.transform.InverseTransformPoint(nearest);
            pairedHandA = primary.InverseTransformPoint(first);
            pairedHandB = support.InverseTransformPoint(nearest);
            pairedRelativeRotation = Quaternion.Inverse(primary.rotation) * item.transform.rotation;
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
            if (!item.IsTool && IsTimberStock(item.Stock)) AssistWoodToBracketGrip(item, ref position, ref rotation);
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
            }
            finally
            {
                hardwareXR = xr;
                pairedCarry = null;
                rightAnchor.SetPositionAndRotation(originalRight,originalRightRotation);
                leftAnchor.SetPositionAndRotation(originalLeft,originalLeftRotation);
            }
        }
#endif
    }
}
