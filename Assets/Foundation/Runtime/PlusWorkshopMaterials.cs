using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // Material IDs and dimensions are kept stable for existing worlds and presets.
        const int FirstPlusWorkshopStock=32,LastPlusWorkshopStock=34,MaxWorkshopAccessMs=12000;
        bool sharedQuickNeedsRedraw;
        static bool IsPlusWorkshopStock(int kind)=>kind>=FirstPlusWorkshopStock && kind<=LastPlusWorkshopStock;
        static int PlusWorkshopStockOptionCount(int kind)=>IsPlusWorkshopStock(kind)?2:0;
        static string PlusWorkshopStockLabel(int kind)=>kind switch{
            32=>"Heavy timber beam",33=>"Thick plywood panel",34=>"Wide steel billet",_=>""
        };
        static string[] PlusWorkshopStockOptions(int kind)=>kind switch{
            32=>PlusWorkshopBeamLabels,33=>PlusWorkshopPanelLabels,34=>PlusWorkshopSteelLabels,_=>System.Array.Empty<string>()
        };
        static readonly string[] PlusWorkshopBeamLabels={"1.2 m / 140 mm","2.4 m / 140 mm"};
        static readonly string[] PlusWorkshopPanelLabels={"1.22 m / 32 mm","2.44 m / 32 mm"};
        static readonly string[] PlusWorkshopSteelLabels={"1.2 m / 100 mm","2.4 m / 100 mm"};
        static bool ResolvePlusWorkshopStock(int kind,int variant,out StockKind stock,out Vector3 size)
        {
            stock=StockKind.Timber;size=default;
            if(!IsPlusWorkshopStock(kind) || variant<0 || variant>=2)return false;
            float length=variant==0?1.2f:2.4f;
            if(kind==32){size=new Vector3(length,.14f,.14f);return true;}
            if(kind==33){stock=StockKind.Plywood;size=variant==0?new Vector3(1.22f,.032f,.61f):new Vector3(2.44f,.032f,1.22f);return true;}
            stock=StockKind.Steel;size=new Vector3(length,.06f,.10f);return true;
        }
        // Guest access follows the Editor/session gate, never the host account or a purchase.
        bool HasRemoteWorkshopMaterialAccess=>GuestPaletteReady;
        bool HasThisWorkshopMaterialAccess=>!CrewGuest || GuestPaletteReady;
        bool CanUseWorkshopStock(int kind)=>!CrewGuest || GuestPaletteReady;
        static bool CanCrewPlaceSharedStock(int kind,int variant,bool legacyWorkshopAccess)=>
            CrewMaterialAllowed(kind,variant);
        void ApplyRemoteWorkshopMaterialAccess(int legacyDurationMs)
        {
            // Protocol v2 still sends the compatibility field. It no longer unlocks paid content.
            if(!SpawnPaletteOpen)return;
            TickRemoteWorkshopMaterialAccess();
        }
        void ClearRemoteWorkshopMaterialAccess()
        {
            sharedQuickNeedsRedraw|=ClearSharedQuickConveniences();
        }
        void TickRemoteWorkshopMaterialAccess()
        {
            bool redrawShared=sharedQuickNeedsRedraw;sharedQuickNeedsRedraw=false;
            if(!HasRemoteWorkshopMaterialAccess)redrawShared|=ClearSharedQuickConveniences();
            if(SpawnPaletteOpen && redrawShared)DrawMenuPage();
        }
    }
}
