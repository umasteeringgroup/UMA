# UMA repository reorganization plan

Split `umasteeringgroup/UMA` so that Core can be cloned, opened and merged on its own, while the model collections and the large plugins live in their own repositories. Asked for by the maintainer on 2026-12-06, from a proposal that this document reviews and adjusts.

Status: proposal. Nothing built, no repository created.

Revised 2026-12-06: UMA 4 supports URP only (maintainer). The `SRP` folder is cleaned up before the split; see "UMA 4 is URP only".

Reviewed checkout: `C:\GitHub\UMA`, branch `develop` at `03c1146da`, UMA 3.1.7, Unity 6000.3.26f1. All sizes below are measured from that commit, not from the working tree.

## Verdict on the proposal

The shape is right and is kept: `UMA` stays the public home and release host, a new `UMA-Dev` is the project contributors open, Core, content and each large plugin get a repository, and submodules record which revisions work together.

Eight adjustments, each explained below:

1. The weight is art and build outputs, not code. The plan now says what is done about history and binaries; without that, a split repository is still a multi-gigabyte clone.
2. `UMA-Content-1` is dropped. The original models and the Human 2 models are one plugin with one assembly today, and they share assets.
3. The Core boundary is defined, and Core has references into content that must be removed first.
4. HDRP support is removed for UMA 4 before anything is extracted. `Assets/UMA/SRP` shrinks to the URP shaders; everything else in it moves to its owner or is deleted.
5. A preparation phase is added in the current repository, before any extraction.
6. The extraction is a script that can be run again, rehearsed on local disk, and the real switch happens once. No period with some components moved and others not.
7. The workspace layout is made concrete: Core is an ordinary submodule at `Assets/UMA`, optional components are linked in.
8. The release tooling is brought under version control. Most of it is not tracked today.

## What was measured

Checkout at `03c1146da`: 2,838 MB in 13,426 files. History, all branches: about 7.0 GB compressed.

| Part | Checkout | History | Note |
| --- | --- | --- | --- |
| Core code (`Core`, `Editor`) | 18 MB | 37 MB | 2,507 files. This is what most contributors edit. |
| UMA 3 content (`UMA3`) | 664 MB | 1,671 MB | Wearables 309 MB, textures 243 MB. |
| `SRP` | 184 MB | 1,261 MB | 81 MB is two `.unitypackage` files; 1,065 MB of the history is 19 stored copies of them. Sample scenes are 84 MB. |
| Overlay Painter, three folders | 721 MB | 945 MB | 380 MB is `Textures/Tileable Materials` in the main package, not in Examples. |
| UMA2 Compatibility, three folders | 616 MB | about 1,330 MB | Includes the earlier `Assets/UMA2` and `Human2` paths. |
| Hair Cards, three folders | 273 MB | about 85 MB | 268 MB is Examples. |
| Dismemberment | 9 MB | 16 MB | |
| Clothes Designer, three folders | 6 MB | 5 MB | |
| Archives at the project root | 221 MB | 221 MB | `OldTextures/*.zip`, `HDRP_SRP.zip`. |
| `Assets/UMAProjectData` | 73 MB | 65 MB | Per-project data: recovery files, fits, settings. |
| `Build` (now ignored) | 0 | 397 MB | Build outputs that were committed in the past. |

Code references between the parts point the right way. Every plugin assembly references Core assemblies only; no Core assembly references a plugin.

Asset references do not all point the right way. Counted over text-serialized assets at `03c1146da` (binary assets are not in the count):

| From | To | Count | What it is |
| --- | --- | --- | --- |
| `Favorites` (Core) | SRP sample scenes, UMA 3, Dismemberment sample | 27 | Favorite lists that name content. |
| `ShaderPackages/UMA_SRP_SimpleToon.mat` (Core) | UMA 3 textures | 2 | |
| `SRP/Objects/EyeMaterial.mat` | UMA2 eye texture | 1 | |
| `SRP/Samples` scenes | UMA 3 | 2,441 | Expected: the scenes are UMA 3 samples. |
| `SRP/Samples` scenes | UMA2 | 55 | `U3-Sandbox` uses the Athletic races. |
| `SRP/Samples` scenes | Dismemberment | 4 | Character Creator and the ragdoll scene carry `UmaDismemberment`. |
| `InternalDataStore/.../AssetIndexer.asset` (Core) | all content | n/a | The Global Library is tracked with content entries in it. |

Also found:

- Core code holds about eight path literals into `Assets/UMA/UMA3` (wrinkle textures, expressions, the body slot).
- 18 of the 213 Core test files name UMA 3 content.
- Package roots are defined in three places that disagree: `UMAContentCatalog` (current), `tools/Packaging/Build-UMAPluginPackages.ps1` (tracked; still `Assets/UMA2` and `Assets/UMAProjectData/HairCards/Examples`), and `Build/Build-UMAPluginPackages.ps1` (untracked; no Clothes Designer, old Hair Card Tests root).
- `UMAProject/Build` is ignored by Git. `Build-UMASrpPackages.ps1`, `Validate-UMAContentInstall.ps1`, `Validate-UMAContentMatrix.ps1` and `Run-HairCardsReleaseGate.ps1` exist only there.
- No Git LFS, no submodules, and `.gitattributes` has two lines.
- The Welcome installer downloads from `https://github.com/umasteeringgroup/UMA/releases/download/V<version>/<Name>-<version>.unitypackage`.

What exists for pipeline support today:

- `WelcomeToUMA.cs` imports `SRP/UMAURP.unitypackage` or `SRP/UMAHDRP.unitypackage` from inside Core.
- Four `UMASrp*` files in `Editor/PackageSupport` (1,836 lines) and `Build-UMASrpPackages.ps1` (1,398 lines) build, classify and validate the two packages. `UMAURPManifest.json` lists what the URP one installs.
- HDRP-only assets: `SRP/HDRPSetup` (its own assembly), `SRP/DiffusionProfiles`, 8 shader graphs, 7 materials, 3 skin shader files, `UMACommonHDRP.hlsl`, `UMASweptHairHDRP.hlsl`.
- HDRP is named in about 30 other source files: 15 in `Core/Editor`, and a few each in Overlay Painter, Hair Cards, Dismemberment, the UMA 3 sample scripts and the shader packager. It is named in 24 documentation files.
- Code holds about 29 path literals into `Assets/UMA/SRP`.
- Every content and example package lists `srp` as a dependency.

## UMA 4 is URP only

UMA 4 does not support HDRP (maintainer, 2026-12-06). There is then one pipeline, so there is nothing to choose at install time and no reason to ship pipeline assets as packages inside Core.

This work is done first, in the current repository. It removes the largest item in the history from the problem, about 3,200 lines of packaging code that would otherwise have to be ported to `UMA-Dev`, and the pipeline dimension from every validation run.

### What goes where

| In `SRP` today | Size | Used by | Goes to |
| --- | --- | --- | --- |
| `UMAHDRP.unitypackage`, `UMAURP.unitypackage`, `UMAURPManifest.json` | 81 MB | Welcome | Deleted. The URP assets are ordinary files in their owner's folder. |
| `HDRPSetup`, `DiffusionProfiles`, the HDRP graphs, materials and shader files | small | HDRP only | Deleted, after the reference check below. |
| `Samples` (scenes, utility slots) | 84 MB | UMA 3 samples | `UMA3/Scenes`, in Content-3. |
| `Environment`, `SRP/Settings`, `SRP/SampleSceneProfile.asset` | 3 MB | The sample scenes | Content-3, with the scenes. |
| `Colors` (skin, hair and eye color tables) | 0.8 MB | UMA 3 (24 references), UMA2 (3), sample scenes (4) | `UMA3/Colors`, in Content-3. Content-2 already depends on Content-3. |
| `Objects/EyeMaterial.mat` | small | No reference found in text assets; it uses a UMA2 texture | Content-2 if something still uses it, otherwise deleted. |
| `Shaders/HairCards` | small | Hair Card Examples only (37 references) | `HairCards/Shaders`, in the plugin's main package. |
| `ShaderGraphs`, `Shaders/Skin`, `Shaders/Eyes`, `Textures` | about 15 MB | Everything | Stay. This is the `SRP` folder, and it belongs to Core. |

The folder keeps its name, so the path literals to the shaders stay valid.

`SampleSceneProfile.asset` exists in three places (`SRP`, `SRP/Settings` and `Assets/UMA/Settings`). The environment prefab uses the last one. Compare them and keep one.

### Rules for the move

- Every move goes through Unity (`AssetDatabase.MoveAsset`), so GUIDs are kept and no reference breaks. Check afterwards that Git recorded each `.meta` move.
- Before deleting an HDRP asset, look up its GUID across the project. Some URP assets point at HDRP ones: `UMA2/Races/HumanShared/Materials/Hair/UMA2_Hair.asset` references `UMA2_Hair_1Pass_HDRP.mat`. Clear those first.
- `SkinDetail_HDRPStyle.png` is HDRP in name only until the lookup says otherwise.
- Shader files that move are checked for relative `#include` paths. The Hair Card shaders are the case to test.
- Path literals into moved folders are updated in the same commit as the move.

### Code that goes

- `UMASrpPackageBuilder`, `UMASrpPackageSource`, `UMASrpPipelineClassifier`, `UMASrpPackageArchiveValidator`, their tests, and `Build-UMASrpPackages.ps1`.
- The pipeline import step in Welcome. In its place Welcome checks that the project uses URP and says so plainly when it does not.
- `UMAPathUtility.ProjectSrpRoot` and `ResolveSrpAssetPath`: there is no separate writable SRP copy any more.
- The `UMA.HDRPSetup` assembly.
- The HDRP branches in Core, Overlay Painter, Hair Cards and Dismemberment. One commit in the current repository, in place of five pull requests after the split.
- Check whether `ShaderPackages/ShaderPackager-main` is still needed. It names HDRP; if its only job is producing one shader for several pipelines, it goes too.

### The `srp` dependency

The URP shaders are part of Core, so a package that needs them needs `core`. New manifests stop listing `srp`. The installer keeps reading `srp` in a manifest written by an older package and treats it as met by Core.

### Upgrading a 3.x project

A package import puts an asset where its GUID already is in the project, so moved files keep working but stay at their old paths, and deleted files stay behind. For UMA 4:

- The installer removes the files the old `UMAURPManifest.json` listed that UMA 4 no longer owns, and the HDRP-only files, using the same removal code it uses for a plugin.
- The upgrade notes say that a project on HDRP stays on UMA 3.
- The 24 documentation files that name HDRP are corrected.

## Repositories

| Repository | Owns | History |
| --- | --- | --- |
| `UMA` | Issues, existing branches and tags, wiki, GitHub Releases, and UMA 3 with its HDRP support. Its default branch ends with one commit: a README that points to `UMA-Dev`. Branches are protected against new commits, except one 3.x maintenance branch. | Unchanged. It is the full archive. |
| `UMA-Dev` | The Unity project: `ProjectSettings`, `Packages/manifest.json`, the setup tool, the release and validation scripts, the boundary check, `AGENTS.md`, cross-cutting plans, and the pinned revisions. | New. |
| `UMA-Core` | Everything in `Assets/UMA` that is not content or a plugin: `Core`, `Editor`, `Settings`, `UI`, `QualityProfiles`, `ShaderPackages`, `InternalDataStore`, `Docs`, and `SRP` as it is after the UMA 4 clean-up (URP shaders, shader graphs, UMAMaterials and their default textures). | Code history kept. |
| `UMA-Content-3` | `UMA3`, including the sample scenes, environment and color tables moved out of `SRP`. | Starts at the baseline commit. |
| `UMA-Content-2` | `UMA2`, `UMA2CompatibilityExamples`, `UMA2CompatibilityTests`. The original models, Human Male 2, Human Female 2 and the Athletic SSS bodies. | Starts at the baseline commit. |
| `UMA-OverlayPainter`, `UMA-ClothesDesigner`, `UMA-HairCards`, `UMA-Dismemberment` | The plugin, its Examples and its Tests. Three downloads from one repository, as now. | Code history kept; art starts at the baseline commit. |

UMA 3 lives in `UMA`; UMA 4 lives in the new repositories. Nobody has to find HDRP code in a repository that no longer supports it.

Why no `UMA-Content-1`: `Assets/UMA/UMA2` holds `Races/HumanMale`, `Races/HumanFemale`, `Races/HumanShared` and `Human20` under one `UMA2.Content` assembly, and it ships as one package. The Human 2 bodies use the UMA2 T-poses, DNA, eyebrows and skin materials. Two repositories would split one package and force a shared-asset rule for no smaller download that anyone has asked for. Split it later only if a measurement gives a reason.

One issue tracker. Issues stay in `UMA`; the component repositories have issues switched off, and their pull requests refer to `umasteeringgroup/UMA#N`.

Releases stay in `UMA`, so the installer needs no change. A UMA 4 release tag in `UMA` then points at the README commit; the real source is the tag of the same name in `UMA-Dev`, and the release notes list each component's commit.

## History and large files

The checkout of a content repository cannot be made small: the art is the content. What can be fixed is the history and the files that should never have been tracked.

- **Core and plugin code**: `git filter-repo` keeps the history of text sources (`.cs`, shaders, `.asmdef`, `.asmref`, `.md`, `.json`, UI files, and their `.meta`), with the earlier paths renamed to the current ones. Everything else is added in one commit at the baseline. Old commits are then not buildable on their own; `UMA` remains the place to build an old version.
- **Content**: one commit at the baseline. Art does not diff, and the full history stays readable in `UMA`.
- Every new repository records `extracted from umasteeringgroup/UMA@<sha>` in its first commit and README. Commit messages are rewritten so `#123` becomes `umasteeringgroup/UMA#123`.
- **Build outputs are never committed.** With the SRP packages gone, no tracked file in any new repository is a build output.
- **Not carried over**: the root archives, `UMAProjectData`, `UserSettings`, `Wrinklesources`, `.idea`, `ProjectSettings/*.bak`, loose assets in `Assets/`. Source art worth keeping goes on a release in `UMA` as an archive.
- **No Git LFS at the start.** The setup tool clones with `--filter=blob:none`, so a contributor downloads only the files of the commit they check out, however long the history gets. LFS adds a quota, a second tool for every contributor and a history rewrite to adopt. Revisit only if the pilot numbers say partial clone is not enough.

Expected result, to be confirmed in the pilot: a Core clone in the order of 100 MB instead of 7 GB.

## Layout of UMA-Dev

```
UMA-Dev/
  Assets/
    UMA/                 submodule: UMA-Core (always present)
  Sources/               outside Assets, never imported by Unity
    UMA-Content-3/       submodule, fetched on request
    UMA-HairCards/       submodule, fetched on request
    ...
  ProjectSettings/  Packages/  Tools/  AGENTS.md
```

Core is needed by every workspace, so it is a plain submodule at the path UMA already uses. Nothing is linked for a Core-only workspace. The project is a URP project; there is no second pipeline to set up.

An optional component repository mirrors what it installs into `Assets/UMA`. Hair Cards, for example:

```
UMA-HairCards/
  HairCards/           HairCards.meta
  HairCardsExamples/   HairCardsExamples.meta
  HairCardsTests/      HairCardsTests.meta
```

The setup tool links each folder to `Assets/UMA/<same name>` and copies the folder `.meta` beside it. Links are directory junctions on Windows (no administrator rights or Developer Mode needed) and symbolic links on macOS and Linux. `UMA-Core/.gitignore` lists the known optional roots and their `.meta` files, so Core never shows a linked plugin as untracked.

Installed paths and development paths are therefore identical. `UMAContentCatalog.Root`, the path literals in plugin code and the package builder keep working unchanged.

### The setup tool

One PowerShell 7 script in `UMA-Dev/Tools`, so it runs on all three systems.

- `Setup -Core`: Core only.
- `Setup -Plugin HairCards`: Core, that plugin, and what its Examples declare as dependencies (`uma3`), read from the plugin's manifest.
- `Setup -Full`: everything, for integration and release.
- `-Latest` checks out each component's development branch tip, on a real branch, ready to commit. `-Pinned` checks out the exact recorded commits, for a release or to reproduce a report.
- Initializes only the selected submodules, with partial clone.
- Refuses to switch a component that has uncommitted changes; never resets or cleans.
- Removing a link removes the link only, never the contents behind it.
- Prints, and writes to a file, the UMA version, Unity version and each component's commit, so every test record can name what was tested.
- The Global Library is rebuilt for the selected components after linking. Core ships `AssetIndexer.asset` empty and marks it so local changes are not offered for commit.

### Everyday work

- **Plugin-only fix**: `Setup -Plugin X`, edit and test in Unity, one pull request to the plugin repository.
- **Change across Core and a plugin**: a branch of the same name in each, tested together in one Unity session, two linked pull requests. Core merges first. Then one commit in `UMA-Dev` moves both pins.
- **Release**: `Setup -Full -Pinned` in a clean clone, run the validation gates, build the packages, tag `UMA-Dev` and each pinned component commit with `V<version>`, attach the packages to the release in `UMA`. Keep the single coordinated UMA version. Plugin packages are stamped from it at build time, as now.

## Phases

### 0. Prepare, in the current repository

All of this is useful even if the split never happened, and each item ships as a normal commit. The last 3.x release is made before item 1, and a maintenance branch is cut from it; from then on `develop` is the UMA 4 line.

1. Remove HDRP and the pipeline packages, and move the rest of `SRP` to its owners, as set out under "UMA 4 is URP only".
2. Remove the remaining upward references listed under "What was measured": favorites move to the component that owns the scene or asset; the toon material stops pointing at content textures; `U3-Sandbox` and the two scenes with `UmaDismemberment` either move to the component they need or lose that dependency.
3. Make the Core path literals into UMA 3 fail soft when the content is absent, and confirm Core compiles and opens with `UMA3` removed.
4. Mark the Core tests that need content with a category, so a Core-only workspace can run the rest.
5. Move the scripts in `Build/` to `tools/Packaging` under version control. Make `UMAContentCatalog` the one definition of package roots and dependencies, and have the scripts read it.
6. Add the boundary check: a script that maps every `.meta` GUID to its component and fails on a reference from a lower layer to a higher one. Allowed direction: plugin and content to Core; Content-2 and Examples to Content-3; Examples to their plugin. The same GUID map answers the HDRP reference lookups in item 1, so build it first.
7. Decide whether Overlay Painter's 380 MB of tileable materials stay in the main package (see decisions).

Done when: the boundary check passes, Core compiles with every optional folder absent, no file or source line names HDRP, and a 3.x project upgrades cleanly through the installer.

### 1. Rehearse on local disk

Nothing is published in this phase. The new repositories are bare repositories on disk, and `UMA-Dev` points its submodules at them.

1. Write the extraction script: fresh clone of `UMA`, `git filter-repo` per component with its current and earlier paths, add the baseline commit, verify.
2. Verification per component: the set of GUIDs equals the set in the source commit, every `.meta` is byte-identical, and folder `.meta` files are present.
3. Run it for Core and Dismemberment. Dismemberment is the simple case: one folder, with `UMADismemberment.meta` beside it.
4. Build `UMA-Dev` and the setup tool. Prove the round trip: open Core alone; link Dismemberment; edit a script and a sample asset in Unity and see the change in the plugin's working tree; build its three packages; install them into a clean project through Welcome.
5. Prove the link behaves: Unity picks up a file changed from outside; `git status` in Core is clean with a plugin linked; `git clean -fdx` in `Assets/UMA` does not delete through a link. If any of these fails on Windows, fall back to nesting Examples and Tests inside the plugin folder (the Dismemberment layout) and mounting the submodule directly, with no links.
6. Run it for Hair Cards. This is the case that matters: three sibling folders from one repository.
7. Measure download size and first import time for Core, one plugin, and Full.

Done when: the round trip works for both plugins, and the numbers justify continuing.

### 2. Extend the rehearsal to everything

Run the script for Content-3, Content-2, Overlay Painter and Clothes Designer. Build every package from `Setup -Full -Pinned` and compare each against the package built from the current repository at the same commit: same entries, same GUIDs. Run the existing validation gates.

Development continues in `UMA` throughout. The script is rerun against the newer commit whenever needed.

### 3. Switch

1. Merge or close the open pull requests and working branches in `UMA`.
2. Pick the baseline: a `develop` commit with all of phase 0 in it, whose packages matched in phase 2.
3. Run the script on that commit, create the GitHub repositories, push.
4. Commit the README pointer to `UMA`, protect its branches other than the 3.x maintenance branch, update `CONTRIBUTING.md`.
5. A change that was left behind can still be ported with `git format-patch` and `git am --directory`.

The first UMA 4 release is then built from `UMA-Dev`.

Rollback is to keep working in `UMA`: nothing in it is rewritten or deleted.

### 4. After the switch

- The Unity 6.6 project and the Addressables project become further `UMA-Dev` checkouts with a different package manifest, in place of copies kept in step by hand. The HDRP check copy is retired.
- The package catalog is compiled into Core, so adding a plugin means a Core change. Reading it from a file published with the release would remove that.
- Independent plugin version numbers, only if coordinated releases become a real obstacle.
- Continuous integration for the boundary check and a Core-only compile.

## Decisions for the maintainer

| Decision | Recommendation |
| --- | --- |
| Remove HDRP before or after the split | Before. The split then never has to carry the pipeline packages, and UMA 3 stays whole in `UMA`. |
| Fixes for 3.x after UMA 4 | One maintenance branch in `UMA`, cut from the last 3.x release, for fixes only. |
| Color tables | Content-3. A Core-only project has no race to color. |
| Hair Card shaders | The Hair Cards plugin. Only its examples use them. |
| Drop `UMA-Content-1` | Yes. |
| Content history | Start at the baseline; `UMA` is the archive. |
| Git LFS | Not now; partial clone. |
| Branch model in the new repositories | One default branch plus `V<version>` tags. `master` as "the released version" is replaced by the tag. |
| Dismemberment layout | Leave nested for the pilot. Move Samples and Tests to sibling folders later for one rule everywhere; the installer already moves a legacy root. |
| Overlay Painter tileable materials | Move to a companion package, so the plugin repository and the main download are small. Needs an installer entry. |
| Where plans live | Cross-cutting plans in `UMA-Dev`; a plugin's plans in its repository. |

## Not doing

- Unity Package Manager packages. UMA writes into its own folders and names `Assets/UMA` paths; that is a separate project.
- Rewriting history in `UMA`. Existing clones, links and tags keep working.
- One repository with sparse checkout. It reduces the download but leaves every pull request and merge in one place, which is the problem being solved.
