# Matsuri Night

A Japanese summer festival at night, built in Unity 6 with the Universal Render Pipeline (URP).
Render Showcase final output for GAMEDEV.

**Creator:** BAYOS, ANDREA NELI (S01)
**Video:** [VIDEO LINK](https://youtu.be/yRxkSj0ruCM)
**Technical design document:** [https://docs.google.com/document/d/1X27-b7dlgz7MZtZ9sS_Ci23sBIC9HBjW4pAw0JzhlpI/edit?usp=sharing]

## About the scene

You walk down a busy cobblestone street of eight food and game stalls under zig-zag strings of paper lanterns, pass through a red torii gate, and reach a shrine on mossy stone steps in a cedar forest, with a pond beside it. About 45 festival-goers stand at the stalls, pray at the shrine, stroll the street and watch the sky. Walking through the gate starts a firework show above the shrine. The fireworks light up the smoke and the shrine roof, and reflect in the pond while fireflies blink over the water.

What it shows off:

- **Lighting:** 49 baked point and spot lights (paper lanterns, stone lanterns, stall lights, torii uplight), a Mixed directional moonlight, baked global illumination with ambient occlusion, emissive materials that add to the bake, and a 314-probe Light Probe Group.
- **Materials and reflections:** damp cobblestones with a normal map made in code, a near-mirror pond, glossy candy apples, metal grills, HDR emissive lanterns and signs, two baked box-projected reflection probes and one real-time reflection probe at the pond.
- **Particles:** five firework types built with sub emitters (rocket, burst, crackle, lit smoke) and the Lights module, grill smoke, a small waterfall, fireflies and stars.
- **Post-processing:** Bloom, ACES tonemapping, color adjustments, split toning and vignette.

All models, materials, textures and effects were made for this project. No Asset Store assets were used.

## How to run

**Play the build:** download [BUILD LINK OR "see Releases"] and run `MatsuriNight.exe`.

**Open the project:**

1. Open the project folder in Unity Hub with Unity 6000.7.0.
2. Open `Assets/Scenes/MatsuriNight.unity`.
3. Press Play.

To rebuild the scene from scratch, use **Tools > Matsuri > 1. Build Matsuri Scene**, then **Tools > Matsuri > 2. Bake Lighting (Draft, fast)**.

## Controls

| Key | Action |
| --- | --- |
| W A S D / arrow keys | Walk |
| Left Shift | Walk faster |
| Mouse | Look around |
| Esc | Free the mouse (click to lock it again) |

Walk through the red torii gate to start the fireworks. For the best view, stand behind the group of watchers by the pond, on the right side of the shrine path.

## Project structure

```
Assets/
  Materials/   URP Lit, emissive and particle materials, night sky
  Prefabs/     FireworkLight (used by the particle Lights module)
  Scenes/      MatsuriNight scene and its baked lighting data
  Scripts/     FireworkShow, FestivalWalker, MatsuriPlayerController, LanternSway, LightFlicker
    Editor/    MatsuriSceneBuilder (builds the scene, bake menu items)
  Settings/    URP settings, lighting settings, post-processing profile
  Textures/    Cobblestone, spark, trail, smoke and awning textures made in code
```

## Scripts

| Script | What it does |
| --- | --- |
| `MatsuriSceneBuilder` | Editor tool that builds the whole scene and gives Draft and Final bake buttons |
| `FireworkShow` | Starts the show at the torii trigger and launches random fireworks in a loop |
| `FestivalWalker` | Makes visitors stroll up and down the street |
| `MatsuriPlayerController` | First-person movement and smoothed mouse look |
| `LanternSway` | Makes lanterns, curtains and flags sway, and gives standing people a gentle idle sway |
| `LightFlicker` | Makes the yakitori grill fire flicker |

## Credits

- Unity 6 and the Universal Render Pipeline (Unity Registry)
- Input System package (Unity Registry)
