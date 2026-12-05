# Foundation wardrobe and verified crew roles

Foundation has no in-game shop, paid outfits, or Plus membership tiers. All workshop content and improvements to the wardrobe, toolbelt, Quick Picks, materials, scaffolding, blueprints, measurement history, pinned tutorials, all 30 world slots, and restore points are free. Gameplay reach, editing, guest roles, save safety, and device-local privacy checks remain in effect. Existing saved worlds, clothing choices and outfit presets use the original keys and schemas.

## Meta account linking

Foundation still uses the official pinned Meta Core and Platform Unity SDKs solely for account linking. The mobile app ID is public; the relay privately verifies the one-time proof for the current headset account with Meta. The client never accepts a displayed name or local preference as evidence of Owner or Staff roles. These badges are independent of content access. Never put a Meta app secret, in-memory proof, or roster IDs into Unity or a client build.

The app has a "Link Meta account" button during profile creation and on an existing profile. Existing profiles still use Foundation recovery keys. Verify the SDK dependencies resolve, Android/OpenXR startup succeeds, and profile linking works on an entitled Quest install. Owner/Staff linking needs the protected relay configuration and independently verified app-scoped roles. Linking remains optional for regular users and is not a content gate.

No paid-catalogue SDK setup, prices, purchases, checkout, purchase refresh, or activation asset is needed.
