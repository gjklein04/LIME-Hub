---
name: lime-game
description: Visual direction and playable feel for games, simulations, Canvas, WebGL, 3D scenes, lighting, animation and HUDs.
---

# Game art and motion

Build a readable scene around the player's objective. Separate foreground, playable space and distance through scale, lighting and atmospheric depth. Give interactive objects distinct silhouettes. Use stable camera motion and time-based animation. Keep the HUD clear of the action. Play through a real input, a failure and a restart.

## Compose the scene

Choose a camera and a visual landmark that explain the world at a glance. Establish consistent units, horizon, key light and a restrained material palette. Vary value and scale before adding texture. For a landing simulator, align runway markings to perspective, put distance cues along the approach and test whether the runway stays visible against terrain and sky. Use shadows or contact cues to ground moving objects.

Build motion from state. Advance physics in bounded fixed steps and interpolate rendering between steps. Clamp elapsed time after a background tab resumes. Tie secondary motion to acceleration, avoid sliding contacts and provide immediate input feedback. Cap pixel ratio where high resolution would cause dropped frames. Profile frame time before simplifying geometry.

## Test the experience

Check wide and tall views, different input rates and resize while playing. Verify that cues remain readable on both dark and bright backgrounds. Try losing focus, pause, restart and input release. Check that the simulation speed is stable across refresh rates. If visual inspection is unavailable, use deterministic state checks and explain which aspects still need a human look.
