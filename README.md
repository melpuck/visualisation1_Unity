# Visualization 1: matrix visualization

A Unity audio visualization with four moving circles (vocals, bass, drums, other) orbiting a shining sun in the centre designed in Blender.

## Requirements
- Unity 6000.6 with the Universal Render Pipeline (URP)

## Running it
1. Open the project in Unity and open `SampleScene`.
2. Press Play. All four stems start together.

## Keys
| Key | What it does |
|---|---|
| M | switch all circles to the next motion style (Flow, Pulse, Flutter, Sparkle) |
| P | pause / resume |
| R | restart the song |
| Up / Down | raise / lower the camera |
| Shift + Up / Down | move the camera closer / further away |
| Left / Right | orbit slower / faster |
| [ / ] | zoom in / out |

## Changing the song
The stems are in `Assets/Stems` (Discipline and Gotye). To switch song, drag the matching stem files into the
Audio Source of `Vocals`, `Bass`, `Drums` and `Other` under `Stems`.

## Scripts
- `StemPlayer`: starts all stems on the same audio sample.
- `SpectrumAnalyzer`: FFT analysis, 64 bands from 30 to 14000 Hz, normalised 0 to 1, with spectral flux for onsets.
- `MatrixVisualizer`: draws the centre object and the four circles.
- `CameraOrbitControls`, `VisInput`: camera and keyboard controls.

The stems were made with AI source separation.
