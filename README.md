<div align="center">

# AR Portal — Dimension Gateway

### **Open a door on your real floor, walk through it, and step into another world**
*A mobile AR → VR experience for Android: a portal opens in your room, the door stays open, and you can always walk back.*

[![Unity](https://img.shields.io/badge/Unity-6000.6-000000?style=for-the-badge&logo=unity&logoColor=white)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-IL2CPP%20ARM64-7c3aed?style=for-the-badge&logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![AR Foundation](https://img.shields.io/badge/AR%20Foundation-6DoF-0ea5e9?style=for-the-badge)](https://docs.unity3d.com/Packages/com.unity.xr.arfoundation@latest)
[![ARCore](https://img.shields.io/badge/Google-ARCore-4285F4?style=for-the-badge&logo=google&logoColor=white)](https://developers.google.com/ar)
[![Gyro Fallback](https://img.shields.io/badge/Fallback-Gyro%203DoF-ec4899?style=for-the-badge)](#4-tracking-arcore-and-the-gyro-fallback)
[![Image Targets](https://img.shields.io/badge/Image%20Targets-Custom%20QR%20(no%20Vuforia)-f59e0b?style=for-the-badge)](#6-image-targets-the-qr-portal-keys)
[![Android](https://img.shields.io/badge/Android-APK-3DDC84?style=for-the-badge&logo=android&logoColor=white)](#10-getting-started)
[![nginx](https://img.shields.io/badge/World%20Server-nginx-009639?style=for-the-badge&logo=nginx&logoColor=white)](#7-the-world-server-vps)
[![Git LFS](https://img.shields.io/badge/Assets-Git%20LFS-f05032?style=for-the-badge&logo=git&logoColor=white)](https://git-lfs.com/)

[![Download APK](https://img.shields.io/badge/Download-APK%20for%20Android-10b981?style=for-the-badge&logo=android&logoColor=white)](https://drive.google.com/file/d/1H9a7EUwTk8rMu88IgT-PStN3jTHmke9_/view?usp=sharing)

[**Download APK**](https://drive.google.com/file/d/1H9a7EUwTk8rMu88IgT-PStN3jTHmke9_/view?usp=sharing) • [**Architecture**](#2-system-architecture) • [**Workflow**](#3-user-workflow) • [**Portal Keys**](#6-image-targets-the-qr-portal-keys) • [**World Server**](#7-the-world-server-vps) • [**Demo Pictures**](#11-demo-pictures)

</div>

---

## Index
- [1. Overview](#1-overview)
- [2. System Architecture](#2-system-architecture)
- [3. User Workflow](#3-user-workflow)
- [4. Tracking: ARCore and the Gyro Fallback](#4-tracking-arcore-and-the-gyro-fallback)
- [5. The Portal: Seeing One World Through Another](#5-the-portal-seeing-one-world-through-another)
- [6. Image Targets: the QR Portal Keys](#6-image-targets-the-qr-portal-keys)
- [7. The World Server (VPS)](#7-the-world-server-vps)
- [8. The Worlds](#8-the-worlds)
- [9. Repository Structure](#9-repository-structure)
- [10. Getting Started](#10-getting-started)
- [11. Demo Pictures](#11-demo-pictures)
- [12. Limitations & Roadmap](#12-limitations--roadmap)

---

## 1. Overview

**AR Portal — Dimension Gateway** turns a phone into a door between two realities.

1. You pick a world from a modern, card-based menu.
2. You **unlock it with a printed QR "portal key"** — the app plays a *KEY UNLOCKED* animation and a golden 3D key appears.
3. You tap the key, aim at the floor and place a **futuristic animated door** in your real room.
4. Through the door you see the virtual world. **Walk through it** and you are inside, surrounded 360° by the environment, with its own ambient soundscape.
5. **The door stays open.** Turn round and you see your real room through it — walk back out whenever you like.

The app works on **every Android phone**: it uses **Google ARCore** (real floor detection, real walking) when the phone supports it, and automatically falls back to its own **Gyro 3DoF mode** (camera video + gyroscope + step detector) when it does not.

| Feature | How it is done |
|---|---|
| Walk-in portal | Stencil-buffer masking + inside/outside crossing detection + depth-tested "reality window" |
| Works on any phone | ARCore 6DoF when available, automatic Gyro 3DoF fallback otherwise |
| Image targets | Our own QR recogniser in pure C# (adaptive threshold, finder patterns, homography) — no Vuforia, no licence |
| Small APK, many worlds | Worlds are Unity AssetBundles streamed from a VPS, cached for offline use |
| Robust downloads | HTTP Range resume, stall watchdog, retries, download queue |
| Real walls | Top-down walk maps: you can only pass through doors, never through walls |
| Atmosphere | Ambient music per world, portal & key sound effects, quality booster |

---

## 2. System Architecture

<p align="center">
  <img src="docs/architecture.svg" alt="System architecture" width="100%"/>
</p>

The project has **three cooperating parts** plus a physical one:

| Part | Role |
|---|---|
| **Android app** (`ARPortalProject/`, Unity 6) | Menu, downloads, QR key scanner, tracking, portal rendering, locomotion, audio |
| **World server** (`ServerData_To_Upload_To_VPS/`) | Linux VPS + nginx serving `manifest.json`, world bundles, covers and walk maps over HTTP |
| **World builder** (`EnvBuilder/`, Unity 6) | Turns 3D environment scenes into Android AssetBundles, renders covers, exports walk maps, writes the manifest |
| **Printed portal keys** (`Image Target - Portal Keys (print A4).pdf`) | One A4 QR key per world, scanned by the phone camera |

### App modules

| Module (script) | Responsibility |
|---|---|
| `ARModeManager` | Chooses ARCore or Gyro, runs the camera feed, floor reticle, door placement and anchoring |
| `PortalController` + `FuturisticPortalFrame` | Animated door, stencil switching on crossing, reality window, crossing sound |
| `EnvironmentDownloadManager` | Reads the manifest, downloads / resumes / caches bundles, loads the world, loads walk maps |
| `PortalKeyScanner` + `QrKeyDetector` | Captures frames ~8×/s, detects the printed keys on a worker thread |
| `KeyUnlockUI` + `PortalKey3D` | *KEY UNLOCKED* banner, procedural golden 3D key, tap-to-activate |
| `LocomotionController` + `WalkCollision` | Step detector and HOLD-to-glide in Gyro mode, wall sliding with walk maps |
| `CarouselMenuUI` | All screens: world carousel, settings sheet, download cards, HUD |
| `AmbientAudioManager` | Per-world ambience, menu music, sound effects |

---

## 3. User Workflow

<p align="center">
  <img src="docs/workflow.svg" alt="User workflow" width="100%"/>
</p>

---

## 4. Tracking: ARCore and the Gyro Fallback

To pin a door to the floor and let you walk through it, the app must know where the phone is and how it is turned.

**ARCore (best case).** ARCore fuses the camera image with the motion sensors (visual-inertial odometry) and tracks the phone in **6 degrees of freedom** — rotation *and* real position. It detects horizontal planes; a ray from the screen centre hits the floor to show a reticle, and tapping **+** creates an **ARCore anchor**. The door is a child of that anchor, so it stays exactly on the real floor while you turn and walk around it.

**Gyro fallback (phones without ARCore).** ARCore only runs on phones Google has certified. Everywhere else the app switches to its own **3DoF mode**: the rear camera video is drawn as the background, the gyroscope rotates the virtual camera, and the Unity camera's field of view is **matched to the real lens** (read from Android Camera2) so the door does not slide over the floor while you turn. The floor is a virtual plane 1.5 m below the eye, and walking comes from an **adaptive accelerometer step detector** (≈0.65 m per step) or the **HOLD** button.

| | ARCore mode | Gyro fallback |
|---|---|---|
| Degrees of freedom | 6DoF: rotation + position | 3DoF: rotation |
| Floor | Detected planes | Virtual plane 1.5 m below the eye |
| Door placement | Raycast + ARCore anchor | Ray hits the virtual floor |
| Walking | Real walking | Step detector or HOLD to glide |
| Walls inside a world | Glide is blocked | Steps and glide are blocked |
| Phones | Google's ARCore device list | Any phone with a gyroscope |

A **5-second watchdog** catches phones where ARCore starts but never delivers camera frames and drops to Gyro mode automatically. The mode can also be forced in **Settings → Camera tracking** (Auto / ARCore / Gyro).

---

## 5. The Portal: Seeing One World Through Another

```
        OUTSIDE (in your room)                       INSIDE THE WORLD
   +------------------------------+          +------------------------------+
   |  virtual world, drawn only   |          |  the whole 360 deg world     |
   |  where the stencil is set    |          |        ####  wall            |
   |        \          /          |          |                              |
   |  =========[ DOOR ]=========  |  walk -> |  =========[ DOOR ]=========  |
   |          \      /            |          |   camera feed of your room   |
   |           (you)              |          |   (depth-tested window)      |
   |  real room = camera feed     |          |           (you)              |
   +------------------------------+          +------------------------------+
```

- **Stencil mask.** The door opening is an invisible mesh that writes a value into the GPU stencil buffer; the world's shaders only draw where that value is set. From the room you see the world *only through the door*.
- **Crossing detection.** Every frame the camera position is compared with the door plane (sign of the dot product with the door's forward axis, inside the frame bounds). When it flips, you have crossed.
- **Reality window.** Inside, the stencil test is switched off so the world surrounds you. A GrabPass copies the camera image *before* the world is drawn, and a second shader paints it into the doorway **with a normal depth test** — so a wall standing between you and the door correctly hides it.
- **Walk maps.** For the walk-in worlds, EnvBuilder exports a 15 cm top-down grid (floor / blocked / door). Movement is filtered through it: you slide along walls and can only pass through doors.

---

## 6. Image Targets: the QR Portal Keys

<table>
<tr>
<td width="38%" align="center"><img src="screenshots/Screenshot%202026-12-09%20131316.png" alt="Printable portal key" width="280"/></td>
<td>

Before the **+** door button appears, the world must be **unlocked with its printed key**. Each of the 6 worlds has its own A4 key whose QR code contains `ARPORTAL-KEY:<world id>`.

We wrote the recogniser ourselves — **no Vuforia, no watermark, no licence**:

1. Screen captured ~8×/s at ≤ 720 px, converted to greyscale.
2. **Adaptive threshold** for uneven light.
3. **Finder patterns** found by their 1 : 1 : 3 : 1 : 1 ratio.
4. **Homography** from 3 finders + alignment pattern removes perspective.
5. The **29 × 29 module grid** is sampled and matched against the 6 known keys (mirror too).
6. A key counts when it clearly beats the others in 2 frames in a row.
7. *KEY UNLOCKED* banner, sound, vibration and a **golden 3D key**; tapping it shows the **+**.

A wrong key shows which world it opens. Detection runs on a worker thread so the camera view stays smooth.

**Print them:** [`Image Target - Portal Keys (print A4).pdf`](Image%20Target%20-%20Portal%20Keys%20(print%20A4).pdf) — print at 100 %, hold the phone 40 cm – 1.5 m away. Single keys and PNGs are in [`ARPortalProject/Assets/Image Target/`](ARPortalProject/Assets/Image%20Target).

</td>
</tr>
</table>

---

## 7. The World Server (VPS)

The 3D worlds are large (7 – 170 MB each), so only four are packed into the APK; the rest are **streamed from a VPS** and cached on the phone. Adding or removing a world only means changing files on the server — **no new APK**.

```
ServerData_To_Upload_To_VPS/
├── manifest.json     ← list of worlds the app shows (id, name, bundle, size, cover)
├── bundles/          ← one Android AssetBundle per world
├── thumbnails/       ← menu cover images
└── walk/             ← wall / door walk maps
```

- **Resumable downloads:** partial file + HTTP `Range` requests, a 25 s stall watchdog, up to 10 attempts, max 2 downloads in parallel.
- **Offline first:** finished worlds stay cached; damaged files are detected and downloaded again.
- **Setup guide:** nginx config, upload commands and how to point the app to your own server → [`ServerData_To_Upload_To_VPS/README.md`](ServerData_To_Upload_To_VPS/README.md).

---

## 8. The Worlds

| World | Biome | Delivery |
|---|---|---|
| **Fantasy Adventure** | Enchanted forest — waterfalls, meadows, glowing crystals | Inside the APK + server |
| **Dark City 2: Cyberpunk** | Neon metropolis — rainy streets, skyscrapers, billboards | Inside the APK + server |
| **Winter Environment** | Frozen alpine — snowy pine forest, frosted boulders | Inside the APK + server |
| **Rocky Desert Canyon** | Sunset canyon — dunes, sandstone cliffs, mesas | Inside the APK + server |
| **Orbital Lab** | Deep space — white-and-orange lab, sector doors (walk maps) | Downloaded from the server |
| **Modular Moon Base** | Moon base — catwalks, pipes, blast doors (walk maps) | Downloaded from the server |

> The 3D environment packs themselves are third-party assets and are **not** included in this repository; only the built bundles are.

---

## 9. Repository Structure

```
.
├── ARPortalProject/                 Unity 6 Android app
│   ├── Assets/_App/Scripts/         AR · Portal · Download · Keys · UI · Audio · Core
│   ├── Assets/_App/Shaders/         stencil, reality-window and portal shaders
│   ├── Assets/Image Target/         printable keys (PDF) + key images
│   ├── Assets/StreamingAssets/      the 4 built-in world bundles (Git LFS)
│   ├── BUILD_AND_INSTALL.bat        build the APK and install it on a USB phone
│   └── INSTALL.bat / GET_*_LOG.bat  install only · read phone logs
├── EnvBuilder/                      Unity 6 project that builds worlds for the server
│   └── BUILD_WORLDS.bat             bundles + covers + walk maps + manifest
├── ServerData_To_Upload_To_VPS/     everything the world server needs (+ setup README)
├── docs/                            architecture.svg · workflow.svg
├── screenshots/                     demo pictures
├── AR_Portal_How_It_Works.pdf       technical explanation with diagrams
└── Image Target - Portal Keys (print A4).pdf
```

---

## 10. Getting Started

**Just want to try it?** [Download the ready-made APK](https://drive.google.com/file/d/1H9a7EUwTk8rMu88IgT-PStN3jTHmke9_/view?usp=sharing) from Google Drive, copy it to your Android phone and open it (allow "Install unknown apps" if Android asks). On ARCore phones also install *Google Play Services for AR* from the Play Store.

**To build it yourself:** you need Unity **6000.6.3f1** with Android Build Support, an Android phone with USB debugging, and [Git LFS](https://git-lfs.com/).

```bash
git lfs install
git clone <this repository>
```

1. **Open** `ARPortalProject/` in Unity Hub (*Add → Add project from disk*). The first import rebuilds the `Library/` folder and takes a while.
2. **Build & install:** run `ARPortalProject/BUILD_AND_INSTALL.bat` (edit the Unity path at the top if yours differs), or use *File → Build Profiles → Android → Build*. The APK is written to `ARPortalProject/Builds/AR_Portal_Dimension_Gateway_latest.apk`.
3. **ARCore phones:** install *Google Play Services for AR* from the Play Store. Other phones automatically use the Gyro mode.
4. **Print** the portal keys PDF on A4 at 100 %.
5. **Your own server (optional):** follow [`ServerData_To_Upload_To_VPS/README.md`](ServerData_To_Upload_To_VPS/README.md) and change `serverBaseUrl` / `manifestUrl` in `EnvironmentDownloadManager.cs`.

---

## 11. Demo Pictures

| <img src="screenshots/14793.jpg" width="200" alt=""/> | <img src="screenshots/14794.jpg" width="200" alt=""/> | <img src="screenshots/14795.jpg" width="200" alt=""/> | <img src="screenshots/14801.jpg" width="200" alt=""/> |
|:---:|:---:|:---:|:---:|
| <img src="screenshots/14804.jpg" width="200" alt=""/> | <img src="screenshots/14797.jpg" width="200" alt=""/> | <img src="screenshots/14798.jpg" width="200" alt=""/> | <img src="screenshots/14799.jpg" width="200" alt=""/> |
| <img src="screenshots/14803.jpg" width="200" alt=""/> | <img src="screenshots/14805.jpg" width="200" alt=""/> | <img src="screenshots/14806.jpg" width="200" alt=""/> | <img src="screenshots/14807.jpg" width="200" alt=""/> |

---

## 12. Limitations & Roadmap

- Without ARCore the position comes from steps, so small side-steps are not tracked and the gyroscope can drift slowly over minutes (the **Move** button re-places the door).
- In ARCore mode a real step cannot be stopped by a virtual wall — only gliding is blocked.
- The 3D key appears where the paper was seen; it is not tracked continuously on the page.
- **Next:** walk maps for the four original worlds, a re-centre button for Gyro mode, HTTPS for the world server.

---

<p align="center"><sub>Built with Unity 6 · AR Foundation · ARCore · C#</sub></p>
