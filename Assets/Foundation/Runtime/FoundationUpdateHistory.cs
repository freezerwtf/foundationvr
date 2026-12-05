using System;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int UpdateHistoryPage = 30;
        const float HistoryViewportHeight = 304;
        RectTransform historyContent, historyIndicator;
        float historyOffset, historyMaximum;

        sealed class HistoryRelease
        {
            public readonly string Version, Note;
            public readonly string[] Sections;
            public HistoryRelease(string version, string note, string added, string removed, string changed, string fixedItems)
            { Version=version; Note=note; Sections=new[]{added,removed,changed,fixedItems}; }
        }

        // Match recorded builds. An internal build is not a public or private-beta release.
        static readonly HistoryRelease[] FoundationHistory={
            new("0.10.4","A free workshop for everyone", "All clothing, gloves, tools, materials and former Plus workshop features are now available to every player.", "The in-game shop, add-on purchases and Plus restrictions.", "More detailed excavator and dump truck models, properly sized cones, extendable ladders, climbable scaffolding, finer gravel and more natural bucket pouring.", "Two-handed carrying in solo and multiplayer, and cutting and welding metal at more angles, including work on joined builds."),
            new("0.10.3","Workshop and vehicles", "Two-hand carrying for loose workshop stock and shovels; gravel, sand, water and dirt buckets; traffic cones, site barriers and scaffolding; an extendable ladder.", "New wheelbarrow spawns, the fixed startup splash, the Play offline shortcut, and routine fastening/cutting popups. Existing wheelbarrows are kept in saves.", "Larger shovel scoops, progressive saw and grinder cuts, articulated excavation controls, vehicle sound and soil-textured loads. The shop has larger cards and fabric previews.", "Joined parts follow as one assembly during grabs; floor recovery moves the whole assembly instead of one piece. Bracket alignment, close fastener pickup, and networking and username errors are clearer."),
            new("0.10.2","Quest playtest", "A 3D workshop backdrop for startup menus and complimentary in-game extras for approved Staff accounts.",
                "The experimental shed and the startup studio-code prompt.",
                "Grinding and welding can leave marks on a single piece of metal. The shop shows a catalogue preview when checkout is not enabled.",
                "Clearer connection errors and recovery for a username already registered on this headset."),
            new("0.10.1","", "Wheelbarrow, excavator, dump truck, OSB, spirit level, and a Vehicles tab.", "Automatic join-code expiry and the oversized no-dig boundary.", "Up to two of each tool per player; workshop-only Plus sharing; smaller shovel scoops and deeper terrain.", "Controller beams stop at menu surfaces. Place and preview stacks directly on supported pieces. Clearer feedback when a world is offline."),
            new("0.10.0","Internal build", "Ladders, hinges, cinder blocks, metal pipes, measuring tape, angle grinder, more stock sizes, illustrated tutorial, bug reports, Update Logs, a new app icon and 13 spatial sound effects.",
                "The old Shift Book link and in-game Join option.",
                "Stationary start and height menus, compact pause with version, automatic six-character room codes, unique profiles, whole-brick mortar and smaller shovel scoops.",
                "Drill reverse, retractable knife, corrected grip orientations, tool contacts and recovery, support over holes, burying, stacking and welding feedback."),
            new("0.9.9","Private beta", "10 named save slots, optional autosave, longer nails, and 90-degree brackets.",
                "Automatic saving on return to the main menu.", "Fasteners can be placed at an angle without a pencil mark, including on plywood or plasterboard.",
                "The spawn pointer stops at the panel; corrected saw grip and cutting."),
            new("0.9.8","Internal build", "", "", "Packaged the multiplayer relay address in the Quest build.", ""),
            new("0.9.7","Private beta", "Internet rooms through the online relay.", "Same-Wi-Fi-only multiplayer requirement.", "", ""),
            new("0.9.6","Internal build", "Crouching and jumping.", "", "Updated tool interactions and title navigation.", ""),
            new("0.9.5","Internal build", "", "Concrete, the cement mixer and the nail gun.", "Dirt can be reused to fill excavations.", ""),
            new("0.9.4","Internal build", "", "", "Garage layout, textured dirt, distant grass and a new sky.", ""),
            new("0.9.3","Quest playtest", "", "", "Local avatar visibility.", "Quest startup and inventory fixes."),
            new("0.9.2","Quest playtest", "Garage reference model, photo-based sky and new drill model.", "", "More detailed earthwork and plasterboard.", ""),
            new("0.9.1","Quest playtest", "Paint, survey stakes, wood carving and new workshop tool models.", "", "Title screen and controller interaction updates.", ""),
            new("0.8.1","Quest playtest", "", "", "", "Quest startup fixes."),
            new("0.8.0","Development build", "Concrete mixing, pouring and curing.", "", "Mixer steering and parking.", ""),
            new("0.7.0","Development build", "", "", "Workshop presentation and job sheets.", ""),
            new("0.6.0","Development build", "Teleport-only movement option.", "", "Faster footing inspections.", "Tutorial progress restored with saves."),
            new("0.5.0","Development build", "Local multiplayer with Admin, Editor and Viewer roles.", "", "", ""),
            new("0.4.0","Development build", "Workshop jobs, free build and save recovery.", "", "", ""),
            new("0.3.1","Development build", "", "", "", "Headset rotation correction for testing."),
            new("0.3.0","Quest playtest", "Visible body and standing/seated height calibration.", "", "", ""),
            new("0.2.0","Quest playtest", "", "", "Early workshop and bare-hand controls.", ""),
        };
        static readonly string[] HistorySectionNames={"Added","Removed","Changed","Fixed"};

        void OpenUpdateHistory()
        {
            historyOffset=0;menuTab=UpdateHistoryPage;DrawMenuPage();
        }

        void DrawUpdateHistory()
        {
            Fill(menuPage,"History panel",0,0,800,438,UiInk);
            Label(menuPage,"History title","Update Logs",25,14,580,50,36,UiCream,FontStyle.Bold);
            Label(menuPage,"History subtitle","Version history  /  Newest first",26,63,580,25,16,UiMute);
            UiButton(menuPage,"BACK",649,22,125,40,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            Fill(menuPage,"History viewport background",25,95,705,HistoryViewportHeight,UiSurface);
            var clip=UiRect(menuPage,"Clipped release feed",25,95,705,HistoryViewportHeight);
            clip.gameObject.AddComponent<RectMask2D>();
            historyContent=UiRect(clip,"Release feed",0,0,705,1);
            float y=12;
            foreach(var entry in FoundationHistory){
                if(new Version(entry.Version).CompareTo(HistoryGameVersion())>0)continue;
                Label(historyContent,"Version "+entry.Version,"v"+entry.Version,17,y,420,40,30,UiCream,FontStyle.Bold);
                Label(historyContent,"Build status",entry.Note,480,y,206,40,15,UiMute,FontStyle.Normal,TextAnchor.MiddleRight);
                y+=43;
                for(int i=0;i<HistorySectionNames.Length;i++){
                    // Show only sections with documented changes, rather than filling older entries with guesses.
                    var copy=entry.Sections[i];
                    if(string.IsNullOrEmpty(copy))continue;
                    Label(historyContent,HistorySectionNames[i],HistorySectionNames[i],19,y,135,23,17,UiGold,FontStyle.Bold);
                    y+=24;
                    int rows=Mathf.Max(1,Mathf.CeilToInt(copy.Length/72f));
                    float h=24f*rows+2;
                    Label(historyContent,"Change details",copy,20,y,654,h,18,UiCream,FontStyle.Normal,TextAnchor.UpperLeft);
                    y+=h+10;
                }
                Fill(historyContent,"Release divider",18,y+4,668,1,UiLine);
                y+=25;
            }
            historyMaximum=Mathf.Max(0,y-HistoryViewportHeight);
            historyContent.sizeDelta=new Vector2(705,y);
            Fill(menuPage,"Scroll track",748,146,13,196,UiLine);
            historyIndicator=Fill(menuPage,"Scroll position",748,146,13,38,UiGold).rectTransform;
            UiButton(menuPage,"HISTORY UP",733,95,49,43,()=>MoveUpdateHistory(-215),display:"Up");
            UiButton(menuPage,"HISTORY DOWN",733,355,49,43,()=>MoveUpdateHistory(215),display:"Dn");
            Label(menuPage,"Scroll hint","Scroll with the left stick or use Up / Down.",26,407,730,23,16,UiMute);
            MoveUpdateHistory(0);
        }

        static Version HistoryGameVersion()
        {
            return Version.TryParse(Application.version,out var v)?v:new Version(0,9,9);
        }

        void MoveUpdateHistory(float pixels)
        {
            if(!historyContent)return;
            historyOffset=Mathf.Clamp(historyOffset+pixels,0,historyMaximum);
            historyContent.anchoredPosition=new Vector2(0,historyOffset);
            if(historyIndicator)historyIndicator.anchoredPosition=new Vector2(748,
                -(146+(historyMaximum>0?historyOffset/historyMaximum:0)*158));
        }

        void ScrollUpdateHistory(Vector2 move)
        {
            if(menuTab!=UpdateHistoryPage||!IsMainMenuOpen())return;
            if(Mathf.Abs(move.y)>.16f)MoveUpdateHistory(-move.y*590f*Time.unscaledDeltaTime);
            if(!hardwareXR && UnityEngine.InputSystem.Mouse.current!=null){
                float wheel=UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y;
                if(Mathf.Abs(wheel)>.01f)MoveUpdateHistory(-wheel*.57f);
            }
        }
    }
}