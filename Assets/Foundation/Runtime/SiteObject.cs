using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public enum StockKind { Timber, Steel, Brick, Concrete, Drywall, CementBag, Nail, WaterCan, Screw, AggregateBucket, GravelPatch, SurveyStake, SheetSteel, PaintPot, MortarBucket, Plywood, AngleBracket, CinderBlock, MetalPipe, Ladder, Hinge, Wheelbarrow, OSB, Excavator, DumpTruck, TrafficCone=29, StreetBarrier=30, Scaffold=31, MaterialBucket=25, SandPatch=26, WaterPatch=27, DirtPatch=28 }
    public enum ToolKind { Hammer, Pencil, HandSaw, Shovel, Drill, Welder, Trowel, NailGun, ConcreteBucket, UtilityKnife, Screwdriver, Paintbrush, BrickTrowel, PlasteringFloat, Eraser, MeasuringTape, AngleGrinder, SpiritLevel }
    public sealed class SiteObject : MonoBehaviour
    {
        public Rigidbody Body;
        public GraphiteMarkBatch MarkBatch;
        public string InspectionLabel;
        public StockKind Stock;
        public ToolKind Tool;
        public bool IsTool,WasCut,PaletteManaged;
        public bool DrywallScored; public float DrywallScoreX;
        public int SupplyUnits, MortarUnits;
        public float BucketSoil;
        public string Id;
        public Vector3 Extents, HomePosition;
        [NonSerialized] public Vector2[] CutFootprint;
        [NonSerialized] public MetalCutShape MetalCut;
        [NonSerialized] public List<Mesh> GeneratedMetalMeshes;
        void OnDestroy()
        {
            if(GeneratedMetalMeshes!=null)foreach(var mesh in GeneratedMetalMeshes)if(mesh)Destroy(mesh);
        }
        public Quaternion HomeRotation;
        public bool HasPencilTip;
        public Vector3 PencilTip, PencilAxis;
        public bool HasScrewdriverTip;
        public Vector3 ScrewdriverTip,ScrewdriverAxis;
        public Transform WorkingTip, MortarVisual;
        public bool HasGripLocal; public Vector3 GripLocal;
        [NonSerialized] public bool HasFreeGrabPoint, BuriedByEarthwork;
        [NonSerialized] public Vector3 FreeGrabLocal;
        public Transform AggregateFill,PaintFill,BulkFill;
        public int PaintColour,PaintCharge;
        public Mesh PaintMesh,IncisionMesh;
        public readonly List<TimberIncision> Incisions=new();
        public readonly List<PaintTile> Paint=new();
        public readonly List<Vector3> Marks = new();
        public readonly List<Vector3> FastenerTargets = new();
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
        public string DisplayName, SaveIdentity, MultiplayerWorldId;
        public ConcreteData Concrete;
        public MixerPoseData Mixer;
        public int SignedOrders, TutorialStepPlusOne;
        public bool TutorialPaused;
        public bool ShutterClosed;
        public ShutterData Shutter;
        public bool OrderAccepted;
        public List<ToolPlacementData> PlacedTools = new();
        public List<NailData> Nails = new();
        public List<PieceData> Pieces = new();
        public List<JointData> Joints = new();
        public List<WorkshopHingeSave> Hinges = new();
        public List<SurveyLineData> SurveyLines = new();
        public List<Vector3> Excavations = new();
        public List<SoilDepositData> SoilDeposits;
        public int EarthworkVersion, SoilLegacyCuts, SmallSoilScoopsFromPlusOne;
        public float ShovelLoad;
        public int ShovelScoops, ShovelGravelScoops;
        public List<SurveyCutData> SurveyCuts;
        public List<string> BuriedPieceIds;
        public List<ToolKind> BuriedToolKinds;
    }
    [Serializable] public struct SoilDepositData
    {
        public Vector3 Point;
        public int AfterExcavations;
        public float ShovelAmount; public int SampleMask;
    }
    [Serializable] public sealed class NailData { public string NailId, BoardId, BackingId; public bool ExplicitBacking; public Vector3 LocalPoint, LocalNormal, LocalDriveAxis; public int Strikes; public float DriveProgress; }
    [Serializable] public sealed class ToolPlacementData { public ToolKind Kind; public int Slot; public Vector3 Position; public Quaternion Rotation; }
    [Serializable] public sealed class ShutterData { public float Travel; }
    [Serializable] public sealed class PieceData
    {
        public string Id;
        public StockKind Stock;
        public bool WasCut;
        public bool DrywallScored; public float DrywallScoreX;
        public int SupplyUnits, MortarUnits;
        public float BucketSoil;
        public float WheelbarrowSoil;
        public int WheelbarrowGravel;
        public float WorkshopMachineSoil;
        public Vector3 Position, Size;
        public Vector2[] CutFootprint;
        public MetalCutShape MetalCut;
        public Quaternion Rotation;
        public List<Vector3> Marks = new();
        public List<Vector3> FastenerTargets = new();
        public int PaintColour;
        public List<PaintTile> Paint;
        public List<TimberIncision> Incisions;
    }
    [Serializable] public sealed class JointData
    {
        public string A, B;
        public bool HasWeld;
        public Vector3 WeldPoint,WeldAlong;
    }
}
