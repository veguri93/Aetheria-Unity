# Forgotten Valley performance investigation

## Authenticated Unity Game view

Drama entered Forgotten Valley through the normal character-selection flow in Assets/_Recovery/0.unity. Tests used the PC quality profile, a GTX 1050 Ti and a 1775 × 1081 Game view. The comparison below uses the second sequence in before/samples.txt. All modes sampled 150 focused frames after at least nine seconds of warm-up and completion of background shader compilation. Camera position was approximately (2.12, 5.81, 24.91) and rotation (20.20, 293.50, 0). NPCs continued moving. Actual gameplay screenshots are in before/.

| Configuration | Median FPS | Median ms | P95 ms | P99 ms | CPU frame ms | GPU frame ms | Draw calls | Unity allocated MiB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Archived pre-9A shaders in current scene, original weather | 73.5 | 13.60 | 14.11 | 14.83 | 13.58 | 13.18 | 965 | 1261 |
| Original | 72.0 | 13.88 | 14.36 | 15.21 | 13.86 | 13.41 | 959 | 1261 |
| Clear | 67.8 | 14.76 | 15.40 | 15.64 | 14.74 | 14.33 | 1050 | 1262 |
| Rain | 68.0 | 14.70 | 15.25 | 15.84 | 14.71 | 14.28 | 1053 | 1258 |
| Clear with two shadow cascades | 76.7 | 13.04 | 13.53 | 13.78 | 12.98 | 12.61 | 918 | 1263 |
| Clear with ambient occlusion off | 88.9 | 11.25 | 11.66 | 12.34 | 11.24 | 10.79 | 746 | 1266 |
| Clear with 36 m grass visibility | 69.7 | 14.34 | 14.86 | 15.11 | 14.32 | 13.86 | 1023 | 1264 |
| Clear with camera post-processing off | 69.4 | 14.41 | 14.85 | 15.20 | 14.35 | 13.94 | 1033 | 1265 |
| Clear at 80% render scale | 72.3 | 13.83 | 14.28 | 14.79 | 13.78 | 13.39 | 1050 | 1257 |

The graphics driver reported 100% GPU utilization and 3247 of 4096 MiB of graphics memory in use during the investigation. Clear main-thread time was 13.28 ms and median present wait was zero. GPU and CPU timings overlap. The ablations identify rendering work on both sides. The samples recorded around 9.7 KB of managed allocations per frame and zero generation-zero collections during each measured window. The first cold warm-up reached 882 ms. No stall of that magnitude recurred in the focused comparison. The tests do not attribute that individual stall to a specific shader or loader. The older 728 ms result came from a different camera position and capture method. Its cause remains open.

## Visual findings

Original and Clear both had a warm directional light. Sun intensity changed only from 1.65 to 1.80, fog end distance from 475 m to 440 m, and the near-ground gameplay view showed very little sky. Rain produced obvious streaks, reduced distant visibility to 215 m, reduced sun intensity to 0.48, and showed 936 live particles at steady state. Only one active camera was reported. Rain and Clear cost about the same in this view. The earlier screenshot sample that used a different resolution and position for the archived shaders was excluded from the comparison.

## Production edits

- Assets/Settings/PC_RPAsset.asset uses two sun shadow cascades. Shadow distance remains 50 m, with the existing 2048 shadow atlas.
- Assets/Settings/PC_Renderer.asset computes screen-space ambient occlusion at half resolution. The effect is still enabled. Both settings apply to the PC quality profile.
- Assets/Aetheia/Environments/ForgottenValley/GameWorld/ValleyAtmosphere.cs applies lighting, shader globals, fog and grading when the weather changes or a transition is running. Clear uses a more oblique sun and adjusted ambient fill.
- Assets/_Recovery/0.unity explicitly stores the new sun direction on the existing atmosphere component. A text comparison verified that this one field accounts for the scene change.

## Reproduce and roll back

Open Assets/_Recovery/0.unity, enter Play Mode, sign in, choose Drama and enter the world. Keep the Game tab focused. On the Valley Atmosphere component switch Weather between Original, Clear and Rain, waiting at least seven seconds for a full transition. Compare the cast shadows, visibility through tree trunks and rain in front of the camera. For timing comparisons keep the viewport, position and orbit fixed.

Original restores scene lighting and zeroes the weather shader controls. To undo the quality changes, set the PC asset to four shadow cascades and clear Downsample on the PC renderer's ambient occlusion feature. To undo the lighting edit, restore ValleyAtmosphere.cs from this backup folder and remove only the added sunlightAngles line on the atmosphere component in the scene. The backed-up 0.unity is preserved for comparison. Avoid restoring that entire scene over newer work. The separate Task9A-20261202-185337 backup contains the three previous shaders and the original ValleyGround.mat if the older surface rendering is also desired.

## Windows development player

The Windows build succeeded with zero errors and one warning. The final Editor and Windows player assembly compilation checks also succeeded. The temporary benchmark scripts were removed from Assets. A separate diagnostic executable remains in Builds/ValleyFixCheck.

The first standalone test verified real movement and camera follow, which the player confirmed. All 300 frames in each mode were focused. The camera moved nearly 41 m and turned 178 degrees during Rain. Timings from this moving run therefore describe gameplay and cannot quantify the savings between weather modes. Median and P99 frame times were 8.69/9.50 ms for Original, 16.21/18.65 ms for Clear, and 10.21/14.65 ms for Rain. In Clear, the CPU main thread took 3.37 ms, the GPU took 15.54 ms and present wait was 12.79 ms. One active gameplay camera was reported, memory stayed around 270–271 MiB and Rain had 936 live particles. The standalone draw-call counter was unavailable. The moving captures and timing log are in player-movement/. The earlier corrected editor capture was interrupted during a script reload and was excluded.

## Final fixed-camera result

Drama stood outside the castle in the Windows development player. All five phases used 1775 × 1081 on Direct3D 12 with one camera at (0.95, 5.32, −8.85), rotation (18.50, 356.30, 0). Each sampled 300 focused frames after at least ten seconds of warm-up. Measured camera translation and rotation were zero. NPCs continued their normal simulation.

| Windows player configuration | Median FPS | Median ms | P95 ms | P99 ms | GPU ms | Main thread ms | Present wait ms |
|---|---:|---:|---:|---:|---:|---:|---:|
| Clear, previous PC quality | 50.5 | 19.79 | 20.57 | 20.82 | 19.03 | 3.25 | 16.50 |
| Original, corrected quality | 61.1 | 16.38 | 17.00 | 17.50 | 15.58 | 3.19 | 13.19 |
| Clear, corrected quality | 59.1 | 16.93 | 17.61 | 18.33 | 16.12 | 3.28 | 13.63 |
| Rain, corrected quality | 58.9 | 16.97 | 17.71 | 18.52 | 16.16 | 3.22 | 13.71 |
| Clear repeat, corrected quality | 59.2 | 16.90 | 17.62 | 18.12 | 16.11 | 3.18 | 13.70 |

The previous-quality control used four cascades and full-resolution ambient occlusion in the corrected executable. Its logged sun direction matched corrected Clear. This isolates the two quality settings. It is separate from the archived pre-9A shader comparison in the Editor. Windows Clear gained 17% median FPS, reducing frame time by 2.86 ms and GPU time by 2.91 ms. The stationary samples recorded zero generation-zero collections and 265 MiB allocated Unity memory throughout. Maximum warm-up frames measured 18.4–23.7 ms in this warmed session. The result measures this castle view and hardware. Costs varied during movement and the earlier extreme stalls remain unattributed.

The matched pictures show long tree shadows across the path in Original. In Clear the path opens into warm sunlight and the gatehouse wall falls into shade. Rain softens the distant treeline, darkens the ground and produces visible streaks across the path with 936 active drops. The fixed camera also exposes a repeating pattern in the turf across all three modes. The outdoor test did not exercise rain beneath a roof. Screenshots and machine readings are in player/. Comparison.jpg places the three full frames side by side. The Editor comparison and the Windows castle capture used different camera positions. An interactive Frame Debugger capture was not obtained. GPU timings, draw-call statistics and controlled rendering changes provide the attribution here.
