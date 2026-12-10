# Voice Haunt Map SDK

Make your own maps for Voice Haunt.

## Requirements

- Unity **6000.3.10f1** (other versions can't be loaded by the game)
- Universal Render Pipeline **17.3.0**
- Addressables **2.9.1** (installed automatically with this package)

## Installation

### From OpenUPM (recommended)

1. Open **Edit → Project Settings → Package Manager** and add a scoped registry:
   - Name: `package.openupm.com`
   - URL: `https://package.openupm.com`
   - Scope: `com.wikkl.voicehaunt.modding`
2. Open **Window → Package Manager**, choose **My Registries**, select **Voice Haunt Map SDK** and click **Install**.

Or with the [OpenUPM CLI](https://openupm.com/docs/getting-started-cli.html): `openupm add com.wikkl.voicehaunt.modding`

### From Git

Requires [Git](https://git-scm.com/) on your PATH. In **Window → Package Manager**, click **+ → Install package from git URL** and enter:

```
https://github.com/Wikkl-Works/Voice-Haunt-Modding-Tool.git
```

Add `#v0.1.0` to the end to install a specific version.

## Making a map

1. Build your level in a scene as usual.
2. Add a **Map Info** component (Add Component → Voice Haunt → Map Info) to one object and fill in the title, author and preview image.
3. Add **Map Spawn Point** components where players should spawn. The blue arrow is the direction they face.
4. Add a **Hauntable Prop** component to every object ghosts can haunt and give it one or more sounds. Each round one of them is picked; a ghost haunting the prop has to imitate it.
   - The prop needs a collider so players can shoot and enter it. Without one, the game adds a box around it.
   - Enable **Read/Write** on the prop's mesh import settings.

## Building your map

Open **Voice Haunt → Build Map** with your map scene open. The window walks you through three steps:

1. **Map details**: the title, author, description, preview image and player count from your Map Info.
2. **Checks**: everything the game needs, with **Select** to find the object and **Fix** buttons where the SDK can fix it for you. Errors block the build; warnings don't.
3. **Build**: builds the map for Windows (64-bit) into the output folder (`MapBuilds/<map id>` in your project by default).

The output folder holds everything the game needs:

- `map.json`: the map's details
- `preview.jpg`: the preview image
- `StandaloneWindows64/`: the map's content

The SDK sets up Addressables for you; you don't need to change any Addressables settings.

## Rules

- Custom scripts aren't supported: maps can only use Unity's built-in components and the components in this package.
- Don't put a Rigidbody on a hauntable prop; the game handles its physics.
