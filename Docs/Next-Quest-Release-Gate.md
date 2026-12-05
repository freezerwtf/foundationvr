# Next Foundation Quest update: release gate

Keep the next version in source until all requested features are in place. Daniel's Staff-only approval applied to 0.10.3 code 24, not this update. Do not start a new APK, publish, deploy or change testers based on that approval. The current Staff build is a separate multiplayer test; Beta and Production are unchanged.

## Quest play checks after build approval

- With either hand first, then both hands, pick up tools and stock, change grip and release without snapping to centre or launching the object. Try loose and joined builds as solo, host and visiting editor; viewers must not move shared stock. Confirm the host and second Quest see the same pose, including when changing hands and reconnecting.
- Try normal ladders at their short and extended height, ascend a scaffold using physical rungs and step onto its platform. Ladders and scaffolding are now free for everyone. Existing saves must still load and work.
- Scoop and pour dirt, sand, gravel and water from different angles and onto open ground, into trenches, against an obstruction, and into the truck. Check visible individual falling grains, small gravel, lower gaps, settled volume, repeat load/save and performance under several pours. Do not describe the batched, settled simulation as unlimited, persistent per-grain physics.
- Check that the models on Quest are the actual articulated excavator and dump truck, not the fallback blocks. Drive, excavate, tip wet/dry cargo, save/reopen and play with another client. Confirm the cone is upright, recognisable and around knee height.
- Weld all constructed metal types at any angle on a single piece or across a contact. Cut pipe in multiple directions, including along its length; test metal sheets, solid metal, hinges, brackets and joined structures. Verify a cut can separate a built assembly while preserving connections on the appropriate surviving pieces, with no fabricated collisions, duplicated materials or damage to the garage.
- Validate current username and join code services over two actual Quests on different networks; test real shared edits, reconnect, regeneration, retained code and permissions. Capture results, not just endpoint responses.

## Accounts and free-content gate

- Match CraftzVR and Ghostinthelens_vr to independently verified Foundation app-scoped Meta account IDs using Meta's fresh proof, not their handles or a client-asserted ID. Verify only those approved accounts get Owner/Staff badges, and that only authenticated Owner can claim freezer.wtf. A normal account and a forged/mismatched proof get no role. All gameplay content and wardrobe items are available to ordinary players without a role. No production identity deployment without separate approval.
- No Shop button, checkout, Plus/paid labels, membership setup or separate add-on download. Check a fresh account can equip all clothing and glove variants, use the toolbelt and former Plus features, spawn formerly paid materials and scaffolding, and access all former workshop perks. Guest Editors get the same workshop stock but Visitors retain read-only permissions. Prior saves and settings must still open. There is no Meta payout requirement for this free in-game content, and this iteration does not change the base game price or submit/delete dashboard drafts.
- Package Quest builds with Android target API 34 and verify the final APK/manifest, arm64 and release signature. Native SDK, and account linking must be checked in a real entitled Quest installation; simulator, source compilation and relay tests cannot prove them.

Report precisely what is implemented, what was exercised on Quest, and what is still blocked. Do not call the update complete if any item is missing or if a package merely compiles.

## Multiplayer feel and avatar regression (5 December, 0.10.4)

- With two physical Quests on different networks, hold still, turn, look up/down, tilt, walk, crouch, jump, and move both hands. Compare from both ends. Verify neutral head alignment, natural limits, planted feet while crouching, and visibly different normal standing leg lengths after calibrating at two heights. Look for stutter during joining, save/world transfer, and shared-object manipulation; reconnect and verify the avatar does not show an obsolete pose.
- Source changes use compact pose packets at 15 Hz and render interpolation with a short jitter buffer. Interactive authority still uses the newest packet. This targets remote-avatar jitter; shared-object timing and network-wide buffering still need on-device observation.
- Verified locally: all 89 runtime files compile against Unity references with crew fixtures, eight isolated interpolation cases pass, 16 isolated relay tests and the relay smoke pass, and public health responds for protocol 1 and 2. Rig fixture compiled but not run in Unity. The Quest was connected over USB; no 0.10.4 APK was built, installed or published as part of these checks.
