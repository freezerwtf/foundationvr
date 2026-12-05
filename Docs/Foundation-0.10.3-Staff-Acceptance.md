# Foundation 0.10.3 Staff acceptance

Do not build an APK or deploy additional server changes until the requested source changes and server-dependent workflows are ready, and Daniel separately approves the build. Do not change Staff or Beta access or publish without the appropriate go-ahead. The current Meta beta and private Staff channel are separate.

## Workshop regression checklist

- Carry a nailed/screwed bracket and multi-board assembly from either end; turn it rapidly, change hands, and place it on the workshop floor and on excavated terrain. Members should stay rigid. Drop an overlapping build and check for launching, sinking, physics errors, or lost objects. Repeat with a long chain and with welded steel. Save, reopen and repeat.
- Place a right-angle bracket on horizontal timber and then fit the upright. Fasteners should bind only their respective pieces. Grabbing a loose nail must favour the nail close to the pinch point without grabbing the plank.
- Grab a shovel, timber, plywood and large metal stock with both controllers. One hand must take over cleanly when the other opens. A partially sawn timber section should only break at the cut under sufficient pressure; ordinary carrying must not snap it. Metal must not snap under hand pressure.
- Repeatedly cut the same timber or sheet, including plywood, with rotated stock and tool approaches. Confirm each stroke/grinder contact advances the cut and contact loss or trigger release stops work. Test an isolated and joined metal pipe, and surface weld in several orientations. Successful fastening and cutting should not obscure the work with black popups; genuine errors still need visible feedback.
- Increase shovel yield without taking control from short strokes. Pour or scoop each bulk type using a bucket; verify open-ground gravel placement, continuous material volume, water, sand and soil. Save/reload bulk objects and previously saved wheelbarrows without offering a new wheelbarrow spawn.
- Test articulated excavator and dump operation, dirt texture and audio, and network/save state. Test cone, construction barrier, scaffolding, grass, ladder extension and collisions. Record asset provenance and ensure only distributable assets are bundled; do not count a catalogue entry as proof that a loaded mesh works on Quest.
- Verify controller rays, front-end profile and workshop UI, checkout preview/live states, verified Owner and Staff, locally visible and server-allowed Plus. No claims about live checkout until no-charge Meta tests pass.

## Network and device gates

- Run server unit and integration tests, verify the public HTTPS and WSS paths and test case-folded usernames, persistent six-character codes, bidirectional updates, reconnect/regeneration, permissions and bug reports. Do not create real players or send repeated webhook tests.
- Server checks and Unity desktop Play Mode are not Quest validation. Once authorised, use a signed build with the matching server protocol. Test on a Quest, then use two physical headsets on different networks for a real join and shared construction edit. Do not promote the release if these checks fail.



## Current test status

- Relay: 15 automated checks passed, and the public relay health endpoint responded for both protocols. These checks do not cover controllers or two physical headsets.
- Unity Play Mode is blocked on the development PC by Windows Application Control loading the editor component Bee.Core.dll. Leave that protection intact. Source compilation and geometry checks are not substitutes for the Play Mode and Quest gates.
- New work is not released. No APK was generated or installed, and Staff and Beta access have not changed.
