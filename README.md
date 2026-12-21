# WARDOGS Flight Controls — camera-switching build

Unofficial Windows utility that reads physical mouse movement through Windows Raw Input and feeds a vJoy device for WARDOGS HOTAS input.

## Mouse mapping
- The utility assumes the game starts in third-person view.
- Press C in-game to switch the camera. The utility observes the same key press without blocking it.
- Third person: Mouse X → Roll.
- First person: Mouse X → Yaw.
- Mouse Y → Pitch in both modes.
- A/D continue to provide gradual Roll in either mode.
- On C, the old horizontal output is neutralized and pending horizontal mouse movement is discarded. Pending vertical movement is retained.

The camera state is mirrored from the C key. The utility does not read the game's camera state. Start controlling from third-person; if already in first-person, switch to third-person before enabling.

## Requirements
- 64-bit Windows and .NET Framework 4.x.
- vJoy installed separately and Device 1 enabled with X, Y, Rx and Ry.
- WARDOGS configured to accept HOTAS/vJoy input.

## Axis mapping
| Function | vJoy axis |
|---|---|
| Yaw | Rx |
| Pitch | Y |
| Roll | X |
| Collective | Ry |

Confirm the game's bindings match these axes. Existing profiles or game updates may differ.

## Other controls
- W/S: full pitch override while held.
- Space / Shift: increase / decrease collective.
- F8: toggle utility enabled state.
- F9: disable utility.
- Tab out: pause and neutralize flight axes; returning to WARDOGS resumes.
- Disable before typing in game chat.

## Safety and compatibility
This tool does not inject into the game, alter game memory, or modify game DLLs. It uses Windows Raw Input and the external vJoy driver. Anti-cheat/game-policy compatibility is not guaranteed. Check WARDOGS' current rules; do not use if vJoy or external remapping is prohibited.

The automated self-test validates control calculations only. It cannot verify camera synchronization, real vJoy hardware/driver operation, or anti-cheat compatibility. Test in a safe practice area first.
