# Test slimming report (2026-12-01 to 12-02)

Goal: cut the NUnit test count by about 50% without losing coverage of real behaviour (mesh, normals and battle buddies, skeleton and bone tables, DNA, recipe save/load, generator builds, the Global Library, package/installer readiness).

Tested in `C:\GitHub\UMA\UMAProject` with Unity 6000.3.26f1 and UMA 3.1.7 (`Assets/UMA/InternalDataStore/InGame/Resources/UMASettings.asset`). Nothing is committed.

## Counts

Source count = `[TestCase]` rows plus `[Test]`/`[UnityTest]`/`[TestCaseSource]` methods (code in `#if false` excluded). The Test Runner expands `[TestCaseSource]` and `[Values]`, so its numbers are higher. No runner count was taken before the cut, so the runner column shows only the "after" figure. Narrowing some sources also removed about 600 runner rows that the source count does not show.

| Assembly | Mode | Source before | Source after | Cut | Runner after |
|---|---|---:|---:|---:|---:|
| UMA_Core_Editor_Tests | Edit | 2,215 | 1,066 | 52% | 1,103 |
| UMA.TexturePaint.Editor.Tests | Edit | 1,434 | 756 | 47% | 1,002 |
| UMA.HairCards.Editor.Tests | Edit | 683 | 342 | 50% | 346 |
| UMA.TexturePaint.Tests | Play | 314 | 156 | 50% | 156 |
| UMA.ClothesDesigner.Editor.Tests | Edit | 293 | 120 | 59% | 120 |
| UMA_Core_Runtime_Tests | Play | 78 | 62 | 21% | 65 |
| UMA.Dismemberment.Editor.Tests | Edit | 57 | 30 | 47% | 30 |
| UMA2Compatibility.Editor.Tests | Edit | 43 | 24 | 44% | 24 |
| UMA3.Samples.Editor.Tests | Edit | 40 | 16 | 60% | 16 |
| **Total** | | **5,157** | **2,572** | **50%** | **2,862** |

Counts for each file: [details/source_counts_per_file.tsv](details/source_counts_per_file.tsv).

## What was removed

Removals fall into these categories:
- Duplicates and near-duplicates.
- Tests that only check a constant, a default, a getter/setter or that a type exists.
- Tests that restate the implementation.
- One-off regressions already covered by a broader test.
- `[TestCase]` rows that exercise no new path. One representative row per behaviour was kept.
- Obsolete or disabled tests.

Shared helpers were kept, so some private helpers are now unused. The diffs only remove code; the few added lines are shortened `[TestCase]`/source lines. Line endings match HEAD.

Each removed test, with a one-line reason and grouped by category:

| Area | List |
|---|---|
| Core Editor, part 1 (normals, bones, DNA, generator, inspectors) | [details/removed_core1.md](details/removed_core1.md) |
| Core Editor, part 2 (mesh prep, combiner, packages, GPU compression, physics) | [details/removed_core2.md](details/removed_core2.md) |
| Core Editor, part 3 (repair, rigs, SRP, weighting, recipes, unused assets) | [details/removed_core3.md](details/removed_core3.md) |
| Clothes Designer, UMA2 Compatibility, Samples, Dismemberment, Core Runtime | [details/removed_misc.md](details/removed_misc.md) |
| Hair Cards | [details/removed_hair.md](details/removed_hair.md) |
| Overlay Painter Editor (TexturePaint.Editor) | [details/removed_tpe.md](details/removed_tpe.md) |
| Overlay Painter PlayMode (TexturePaint) | [details/removed_tpr.md](details/removed_tpr.md) |

### Files deleted

Both files were tracked, unmodified and referenced nowhere else. Each was deleted together with its `.meta`.
- `Assets/UMA/OverlayPainterTests/Runtime/MirroringTests.cs`: its one test restated the mirroring formula.
- `Assets/UMA/Core/Editor/Tests/UMAContentPackageTests.cs`: the whole file was inside `#if false`.

### Decisions I made after the reviewers' passes

- **Restored** `UMANormalRepairTests.ToleranceCrossesHashCellBoundariesButRejectsDistantPoints`. It is the only test that welds buddies across a spatial-hash cell boundary.
- **Restored** the `[TestCase(150f)]` row on `UMABuddyNormalsTests.BuddiesShareOneNormalHoweverSharpTheFold`. A 30° fold on its own cannot show that no smoothing-angle split happens. `removed_core1.md` still lists 150f as removed; it was not. Only 100f was removed.
- **Kept** `UMAHairCardsTestsLocationTests.cs`, which a reviewer had proposed deleting. It tests `UMAContentCatalog.IsCompanionPath`/`OwnsPluginPath`, which is real installer behaviour.

### Not touched (your own uncommitted work)

All of these are in `Assets/UMA/Core/Editor/Tests`.
- Modified: `UMAGeneratedTextureReadbackTests.cs`, `UMAGeneratorProFittingTests.cs`, `UMAGlobalLibraryAutoRegistrationTests.cs`, `UMAOxipngTests.cs`, `UMATextureToolsTests.cs`.
- Untracked: `ColorMultiplierAndParameterTests.cs`, `OverlayEditorColorChannelTests.cs`, `OverlayPositionerUvConversionTests.cs`, `SlotOverlayRecipeOrderTests.cs`, `SlotRaceFilterTests.cs`, `TextureMergeBaseOverlayTests.cs`, `UMAAnimatedBonesTests.cs`, `UMARecipeBuilderTests.cs`.

None of them changed; their test counts are the same before and after.

## Borderline cuts for you to decide

These tests were removed unless marked kept. Each one was the only direct test of its path, or close to it. Restore any you want back from `git diff`.

**Core Editor, part 1**
- Bone-leak tests in `UMABoneLifecycleTests`. Cached-matrix tests in `UMABoneBakingSkeletonTests`.
- `UMABuddyNormalsTests` 100f row (150f restored, see above).
- Determinism and degenerate-mesh tests in `RecalculateNormalsJobified`.
- Fallback tests in `DynamicUMADnaSerialization`.
- `SharedColorClipboard` now has 2 of 15 tests; `AvatarDefinitionInspector` has 3 of 26.
- Two tests each from `GeneratorQuality`, `DNAReverseInterpolation` and the Pelvis/Shoulder controllers.
- Kept: `UnityRecalculateNormals_SplitsTheSameBuddies`, which documents why `Mesh.RecalculateNormals()` is banned.

**Core Editor, part 2**
- `MeshPreparation` fingerprint rows (18 of 22 removed).
- Two `JobifiedMeshCombiner` guards.
- `GeneratorMultiStep` timing tests.
- Plugin removal/reinstall rows that protect user files.
- GPU compression block-size and per-mip tests.
- `ChainJiggle` and `HairControl` physics tests.
- Content checks cut to one row.
- Legacy settings migration in `PackageReadiness`.

**Core Editor, part 3**
- The only tests of `ExecuteAutoRepair` and `UMARecipeSlotAdder.Supports`.
- The zero-GC atlas listener and the 32 KB mesh-key guards.
- Skeleton template fallback rows.
- `EveryBardSlotConvertsExactly` and `TheSlotsOwnBonesTellWhichRigItWasBuiltFor`.
- `UnsupportedInputsUseFullSource` rows.
- SRP `ExclusionRequiresConfirmation(false)`, the HDRP environment prefab check and `ArchivePreservesPackageAndMetaBytes`.
- Weight-field GPU/CPU parity.
- Legacy-DNA cancel/restart restore.
- Move-unused-textures guards.
- Recipe V1/V2 missing-asset unpack, and int/float precision.
- Unused-assets `AlwaysIncludedShader`, `BundleEntry` and `StrongIdentity`.

**Clothes Designer, UMA2, Samples, Dismemberment**
- Only one designer GPU parity test is left (`SolverAndBake`). If you restore any, start with `OneWayLayers_Gpu` and the `SelfCollision` GPU solver test.
- UMA2 races: only HumanMale and HumanFemale are still build-tested.
- `RandomCharacterWalker` cut from 35 tests to 12.
- Dismemberment: the two-sided band and ragdoll-missing-bone tests.
- `SlotRigConverter` mirrored and carried-bone branches.
- Areola checks.

**Hair Cards**
- `HairModifierCoordinateTests` source cut from 50 modifier types to 5.
- Packaged examples: one per family.
- Card-normal blend tests.
- `MapClipboard` paste/lock/topology tests.
- `GetReferenceTypeWarning` is now tested only indirectly.
- `EraseIsSessionOnly`.

**Overlay Painter Editor**
- `MaskStack` effects cut from 45 to 10.
- `TileableMaterial` families.
- No direct test left for `IsExpectedOverlayHost`, `PathEditModeAllows*` or `ImportLegacy`.
- `RejectedFaces` kinds.
- Add/Screen blend goldens.
- The Rust projection row.
- SpriteGrid filters (CLAHE and others).
- The eyebrow `UnityEngine.Random` check.
- `EnsureNormalControlChannel`.
- Garment/hem presets now covered by one sweep only.

**Overlay Painter PlayMode**
- Signed curvature unit test.
- Fabric Fuzz relief clipping.
- sRGB rejection on data channels and the snapshot memory budget.

## Test run

Each of the 345 fixtures was run alone in the open Editor (async `run_tests`, one fixture filter at a time, never an unfiltered run). EditMode fixtures ran first, then PlayMode. The run began on the evening of Dec 1 and finished at 23:47 on Dec 2; it went slowly while the Editor was in the background. Every failure was then rerun on its own, as you asked.

| Assembly | Fixtures | Ran | Passed | Failed (full run) | Skipped |
|---|---:|---:|---:|---:|---:|
| UMA_Core_Editor_Tests | 197 | 1,085 (+19 run alone) | 1,062 | 10 | 13 |
| UMA.TexturePaint.Editor.Tests | 69 | 1,002 | 1,001 | 1 | 0 |
| UMA.HairCards.Editor.Tests | 10 | 346 | 346 | 0 | 0 |
| UMA.TexturePaint.Tests (PlayMode) | 18 | 156 | 156 | 0 | 0 |
| UMA.ClothesDesigner.Editor.Tests | 31 | 120 | 120 | 0 | 0 |
| UMA_Core_Runtime_Tests (PlayMode) | 11 | 65 | 65 | 0 | 0 |
| UMA.Dismemberment.Editor.Tests | 2 | 30 | 30 | 0 | 0 |
| UMA2Compatibility.Editor.Tests | 4 | 24 | 18 | 1 | 5 |
| UMA3.Samples.Editor.Tests | 3 | 16 | 16 | 0 | 0 |

The skips are the tests' own `Assume`/inconclusive checks, which fire when optional content is not installed (UMA2 legacy recipe library, Bard rig and similar).

In the full run, two fixtures did not start: `UmaUnusedAssetsTests` (17) waited 15 minutes for the Editor, and `UnitySpringJointAnimatorTests` (2) was queued behind it. Both were then run alone.

### After rerunning each failure alone

**Passed on rerun (flaky when run with the others):**
- `TexturePaintSpriteMaterialsTests.SpriteMaterialSphereUsesRoughnessAndReleasesPreviewScene`.
- `UMA2CompatibilityTests.CompanionArchivesHaveSeparateOwnership(Uma2CompatibilityExamples)`. It hit its 180 s timeout in the full run and took 145 s alone, which is close to the limit.
- `UMAOxipngTests.SeveralFilesAtOnceAreAllRecompressedAndShareTheThreads`.
- `UMATextureToolsTests`: all 5 failures passed alone. `WindowFiltersByFileType` needed three tries.
- `UmaResizeTexturesTests.LowersImporterWithoutRewritingSourceOrOtherSettings(".png")`, on the second try.
- `UmaUnusedAssetsTests`: 17 tests, all passed. Two needed a second try.
- `UnitySpringJointAnimatorTests`: 2 tests, both passed.

Every flaky failure in the texture, resize, oxipng and unused-assets tests was the same error: `Cannot open file 'Assets/<TestFolder>/....meta' for write`. Something else was briefly holding a new `.meta` file open, likely the indexer or antivirus. The error hit a different test each time, so it is not a defect in any one test.

**Still failing alone (real problems in the project, not caused by the slimming):**
1. `UMAPackageReadinessTests.InstalledUma3SampleScenesUseOnlyUmaOwnedAssets`. `Assets/UMA/SRP/Samples/Scenes/U3-Decals.unity` references generated decal stamps in `Assets/UMAProjectData/Generated/DecalStamps/` (`Stamp_Skin.asset`, `Stamp_Skin 5/7/8/10/11.asset` and others). Those are project data, not UMA package content.
2. `UMAReleaseTests."Validate Recipes"`, and
3. `UMAReleaseTests."Asset Validation"` (6 issues). Both report `Assets/UMAReleaseRecipeTests-6147c7818d0441e9910f7a64d0a1fbf9/Nested/TrackerScarfM.asset`, which refers to slot `M_Ranger 2 Scarf` and overlay `Ranger Scarf`, neither of them indexed. That folder is a test temp folder that **is tracked in git** (committed around Nov 28); `Assets/UMA_Defaults_Test_b517e303bb304707b127f54b52d94675` looks like the same kind of leftover. Asset Validation also reports a missing object reference under `Assets/UMA2/Human20/HumanFema...` and three more issues; open the test for the full list.

None of these three tests was touched by the slimming.

## Project state after the runs

- `UMASettings.asset`, `U3-Character Creator.unity` and `ProjectSettings/EditorBuildSettings.asset` are byte-identical to the copies taken before the run. The active scene is Character Creator, not dirty, and the Editor is not in Play mode.
- **Global Library (`AssetIndexer.asset`).** During the run it was saved with 58 extra `SlotDataAsset` entries: `UMA30_*_baked_<race>` for the Elf, Half-Orc, Human Male, Sprite and Sylvan races. Those entries have no path and no asset behind them. Nothing else in it had changed, so I copied back the backup taken before the run; the file is byte-identical to it again. **The open Editor still holds those 58 entries in memory** (the library is not dirty). Restart Unity before anything saves the library, or the entries will be written again. One of the baked-slot tests puts them into the live library; candidates are `UMABakedCopyReleaseTests`, `UMAMeshPreparationTests`, `UMAMeshHideAutoGeneratorTests`, `UMAWrinkleMapTests` and `TexturePaintReleaseIntegrationTests`.
- I deleted the temp folders that failed teardowns left behind tonight (`UMAReleaseRecipeTests-3be2…`, `UMAResizeTests-*`, `UMATextureToolsTests-*`, `__UMAUnusedAssetsTests_*`, `__UMASlotBlendShapePrefixTests_*`, and five orphan `.meta` files). All were untracked, created by these runs and held only test files. I did not touch `Assets/temp`, which holds hair groom assets dated Dec 1, or `Assets/_Recovery`.
- Copies of the four protected files are in the session scratchpad (`backup/` with `md5.txt`).

