# MariSole 3D introduction

The standalone scene is `Assets/Scenes/MariSole Intro.unity`. It contains the wooden
workbench, procedural leather shoe, cream stitching, brass lamp, tools, and title
artwork from the approved animated concept. There is no replacement menu.

Press Play from Start Scene to see the intro. On application startup,
`MariSoleIntroController` routes the initial Start Scene load to this scene. The
intro was appended to Build Settings, preserving every original build index.
Returning to Start Scene through Continue does not run the startup hook again.
Playing other modules directly remains possible.

The sole assembles at 0.5–2.5 seconds, the leather at 2–4.5 seconds, the stitching
at 4.4–6.4 seconds, and the title begins appearing at 7.2 seconds. Continue becomes
available at 9.2 seconds and waits for the right VR controller's A button or
a desktop mouse click. It fades into the
existing Start Scene by name. No menu scene objects, assets, or scripts are edited.

The XR player uses the project's Starter Assets rig, with locomotion disabled
only in the intro. A desktop camera and mouse button interaction support editor
preview when no headset is active. Physical headset interaction still needs a
device playthrough.

Desktop uses its own Input System UI module. In VR, the A button works without
aiming a controller at the prompt. If OpenXR becomes ready after the scene loads,
the intro switches to the headset camera and restarts the sequence there. In the
Editor, Play clears a retained Pause state and focuses Game view.

To regenerate the scene and its materials/meshes, close the intro scene, then use
`MariSole > Intro > Build 3D Introduction`. The builder restores the previously
active scene and does not save other scenes. The title reveal shares the emblem
and wordmark assets from `Assets/Resources/MariSoleLoading`.
The intro has its own baked text font so it does not alter shared menu fonts.
