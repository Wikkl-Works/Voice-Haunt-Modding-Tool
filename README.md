# Voice Haunt Map SDK

Make your own maps for Voice Haunt and share them on the Steam Workshop.

![From your scene, through the four steps of the Build Map window, to the Steam Workshop](Documentation~/images/build-flow.png)

## Requirements

- Unity **6000.3.10f1**. Maps built with another Unity version can't be loaded by the game.
  - [Download Unity 6000.3.10f1](https://unity.com/releases/editor/whats-new/6000.3.10) and click **Install** to install it with Unity Hub.
  - Or paste this link into your browser to open it in Unity Hub directly: `unityhub://6000.3.10f1/e35f0c77bd8e`
  - On macOS or Linux, also add the **Windows Build Support (Mono)** module: maps are built for Windows.
- Universal Render Pipeline **17.3.0**
- Addressables **2.9.1** (installed automatically with this package)

## Installation

### From Git

Requires [Git](https://git-scm.com/) on your PATH. In **Window → Package Manager**, click **+ → Install package from git URL** and enter:

```
https://github.com/Wikkl-Works/Voice-Haunt-Modding-Tool.git
```

Add `#v1.1.0` to the end to install a specific version.

### From OpenUPM

1. Open **Edit → Project Settings → Package Manager** and add a scoped registry:
   - Name: `package.openupm.com`
   - URL: `https://package.openupm.com`
   - Scope: `com.wikkl.voicehaunt.modding`
2. Open **Window → Package Manager**, choose **My Registries**, select **Voice Haunt Map SDK** and click **Install**.

Or with the [OpenUPM CLI](https://openupm.com/docs/getting-started-cli.html): `openupm add com.wikkl.voicehaunt.modding`

## Making a map

Build your level in a scene as usual, then add the Voice Haunt components from **Add Component → Voice Haunt**.

### Map Info

Add a **Map Info** component to one object in the scene and fill in:

- **Title** and **Description**: shown in the game and on the Workshop.
- **Preview Image**: shown in the map list, on the loading screen and on the Workshop.
- **Min Players** and **Max Players**: how many players the map is made for.

Steam shows you as the map's author. Add co-authors as contributors on the map's Workshop page.

### Spawn positions

![Hiding phase: hiders at the green positions, hunters in their room at the red ones. Search phase: the hunters move to the green positions.](Documentation~/images/spawn-positions.png)

- **Hider Spawn Position** (solid green): where the hiders start the round. When the search phase starts, the hunters are let loose here too. Add **8 or more**, spread over the map.
- **Hunter Spawn Position** (red outline): where the hunters wait while the hiders hide. Put them somewhere the hunters can't see or reach the hiders, like a closed-off room. Add **4 or more**.

Players face along the object's forward direction (its blue **Z** axis). The short line on the gizmo shows which way that is.

### Spectator bounds

Players who are out of the round can fly around the map as a spectator. **Spectator Bounds** boxes keep them near the map: the camera can go anywhere inside the boxes together (through walls, objects and the ground too), but not outside them. Each box is an object you can move, rotate and scale (and resize with the handles in the Scene view), and the Scene view shows all boxes together as one shape. Without any boxes, spectators can fly anywhere.

- **Voice Haunt → Spectator Bounds** generates boxes around the part of the map that's played: the Hauntable Props and Hider Spawn Positions, plus **Edge Margin** around them (set **Follow** to *Ground* to cover all of the map's ground instead). With **Allow Rotation**, each group of props gets the angle that fits it best, so boxes can be diagonal. They reach from **Depth** below the lowest ground to **Headroom** above the highest. A larger **Cell Size** makes fewer, coarser boxes. Generating again replaces the boxes under the *Spectator Bounds* object.
- You can also add boxes yourself: **Add Component → Voice Haunt → Spectator Bounds** on any object.

### Hauntable props

Add a **Hauntable Prop** component to every object ghosts can haunt.

- **Display Name**: the name shown in the game. Leave it empty to use the object's name.
- **Sounds**: one or more sounds this prop makes. Each round one of them is picked, and a ghost haunting the prop has to imitate it. Short sounds (under 10 seconds) are easier to imitate.
- **Volume**: how loud the prop's sounds play.
- **Automatic Timing** and **Timing**: when the prop plays its sound. See [Prop timing](#prop-timing).

The prop also needs:

- **A collider**, so players can shoot and enter it. Without one, the game adds a box around the prop; your own collider fits better.
- **Read/Write** enabled in its mesh's import settings: the game reads the mesh to place the ghost's mouth. The checks in Build Map can enable it for you.

### Prop timing

![Props that can hear each other play far apart in the 10-second sound cycle; props that can't may play at the same time.](Documentation~/images/prop-timing.png)

Props don't play their sounds at random. The map has a **sound cycle of 10 seconds**, and every prop plays its sound once per cycle, at its own **timing** (0 is the start of the cycle, 1 the end). Good timings keep props you can hear together from talking over each other, so players can tell which prop is which.

With **Automatic Timing** on (the default), Build Map works out the timings for you each time you build:

- Props that can be **heard together** are played as far apart in the cycle as possible. A prop's sound carries about **9 metres**.
- **Walls** between two props make them matter less for each other. Every wall counts, and small objects like furniture don't.
- Props that **can't hear each other** may play at the same time.
- **Longer sounds** get more room before the next nearby prop starts.

To choose a prop's timing yourself, untick **Automatic Timing** and set the **Timing** slider. Automatic props are then planned around it. Build Map saves the timings it works out into your scene.

## Building your map

Open **Voice Haunt → Build Map** with your map scene open. The window walks you through four steps:

1. **Map details**: the title, description, preview image and player count from your Map Info.
2. **Checks**: everything the game needs. **Select** finds the object a check is about, and **Fix** buttons fix what the SDK can fix for you. Errors block the build; warnings don't.
3. **Build**: works out the [prop timings](#prop-timing), saves the scene and builds the map for Windows (64-bit) into the output folder (`MapBuilds/<map id>` in your project by default).
4. **Upload**: uploads the build to the Steam Workshop. See [Uploading to the Steam Workshop](#uploading-to-the-steam-workshop).

The output folder holds everything the game needs:

- `map.json`: the map's details
- `preview.jpg`: the preview image
- `StandaloneWindows64/`: the map's content
- `build-log.txt`: only when the build logged warnings or errors, to help find out what went wrong

The SDK sets up Addressables for you; you don't need to change any Addressables settings.

## Uploading to the Steam Workshop

Step 4 of the Build Map window uploads your last build to the Steam Workshop.

- It needs [Steamworks.NET](https://steamworks.github.io/) in your project. If it's missing, step 4 has an **Install Steamworks.NET** button.
- Steam must be running, and you must be logged in with an account that owns Voice Haunt.
- The first upload creates a Workshop item. It's **Private** by default, so you can test it first. Later uploads update the same item.
- Steam may ask you to accept the Steam Workshop agreement before your map becomes visible. Step 4 shows a button for it when needed.

## Rules

- **No custom scripts.** Maps can only use Unity's built-in components (including URP and TextMeshPro) and the components in this package. The checks in Build Map list anything else, and objects with missing scripts.
- **No Rigidbody on hauntable props.** The game handles their physics and removes it.
- **No cameras or audio listeners.** They're fine while editing, but the game uses its own and removes yours.
