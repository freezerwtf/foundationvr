#if FOUNDATION_CREW_TEST
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        IEnumerator CrewProfileFixture(string name)
        {
            if(!introComplete){introComplete=true;DrawMenuPage();}
            OpenCrewProfilePage();foreach(char c in name.ToUpperInvariant())Press("PROFILE KEY "+c);
            Press("SAVE PROFILE");
            yield return Await(()=>crewPlayerName==name && crewPlayerKey.Length>0 && menuTab==0,"profile saved");
            Require(!IsVerifiedFoundationOwner,"Normal test account was granted Owner");
        }
        IEnumerator RelayV2HostSmoke()
        {
            yield return CrewProfileFixture("relayv2host");
            Press("NEW WORLD");
            Require(!atTitle,"Expected the world to open from New World");
            yield return Await(()=>CanRegenerateCrewJoinCode,"world automatically received a code");
            Require(Regex.IsMatch(crewCode,@"^(?=.*[A-Z])(?=.*[2-9])[A-Z2-9]{6}$"),"Expected a mixed six-character join code");
            string invite=Path.Combine(crewTestRoom,"v2invite");
            File.WriteAllText(invite+".tmp",crewCode);File.Move(invite+".tmp",invite);
            yield return Await(()=>authenticated && hasPose,"guest connected with avatar");
            Require(remotePlayerName=="relayv2guest" && !remoteOwnerBadge,"Authenticated guest name or badge was wrong");
            OpenOnlineTest();
            Require(!workMenu.GetComponentsInChildren<SiteAction>().Any(x=>x.Caption=="JOIN ONLINE"),"Join button was available from Pause");
            string old=crewCode;Press("ROTATE CODE");
            yield return Await(()=>crewCode!=old && crewCode.Length==6,"regenerated six-character code");
            Press("KICK");
            yield return Await(()=>!authenticated,"guest kicked from Players");
            Debug.Log("[Foundation] relay v2 host verified automatic room creation, validated guest profile, rotate and kick.");
        }
        IEnumerator RelayV2GuestSmoke()
        {
            yield return CrewProfileFixture("relayv2guest");
            string invite=Path.Combine(crewTestRoom,"v2invite");
            yield return Await(()=>File.Exists(invite),"host short code");
            Press("ONLINE");foreach(char c in File.ReadAllText(invite))Press(c.ToString());Press("JOIN ONLINE");
            yield return Await(()=>authenticated && !atTitle && remoteBody,"joined through title and title closed");
            Require(remotePlayerName=="relayv2host" && crewTag.text.Contains(remotePlayerName),
                "Host name is not present on the rendered nametag");
            yield return Await(()=>relay==null,"host kick reached guest");
            Debug.Log("[Foundation] relay v2 guest verified title-only join and host nametag.");
        }
    }
}
#endif
