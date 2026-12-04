using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public enum StockKind { Timber, Steel, Brick, Concrete, Drywall }
    public enum ToolKind { Hammer, Pencil, HandSaw, Shovel, Drill, Welder, Trowel, NailGun, ConcreteBucket, UtilityKnife }
    public sealed class SiteObject : MonoBehaviour
    {
        public Rigidbody Body;
        public GraphiteMarkBatch MarkBatch;
        public string InspectionLabel;
        public StockKind Stock;
        public ToolKind Tool;
        public bool IsTool,WasCut;
        public bool DrywallScored; public float DrywallScoreX;
        public string Id;
        public Vector3 Extents, HomePosition;
        public Quaternion HomeRotation;
        public readonly List<Vector3> Marks = new();
    }
    public sealed class RackPickup : MonoBehaviour
    {
        public StockKind Stock;
        public Vector3 Size;
        public int Slot;
    }
    public sealed class SiteAction : MonoBehaviour
    {
        public string Caption;
        public Action Run;
    }
    [Serializable] public sealed class WorldData
    {
        public int Schema = 2;
        public ConcreteData Concrete;
        public MixerPoseData Mixer;
        public int SignedOrders, TutorialStepPlusOne;
        public bool TutorialPaused;
        public bool ShutterClosed;
        public ShutterData Shutter;
        public bool OrderAccepted;
        public List<PieceData> Pieces = new();
        public List<JointData> Joints = new();
        public List<Vector3> Excavations = new();
    }
    [Serializable] public sealed class ShutterData { public float Travel; }
    [Serializable] public sealed class PieceData
    {
        public string Id;
        public StockKind Stock;
        public bool WasCut;
        public bool DrywallScored; public float DrywallScoreX;
        public Vector3 Position, Size;
        public Quaternion Rotation;
        public List<Vector3> Marks = new();
    }
    [Serializable] public sealed class JointData
    {
        public string A, B;
    }
}
