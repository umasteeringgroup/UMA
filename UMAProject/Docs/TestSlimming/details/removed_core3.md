# Slice core3 result (UMA_Core_Editor_Tests, UMARealisticSkinTests .. WelcomeToUMAStartupTests)

Slice total after pass 2: **772 -> 375 test cases (397 removed, 51.4%)**, target was <= 386.
Do-not-touch files are counted at full size (UMARecipeBuilderTests 45, UMATextureToolsTests 18 = 63).

| Part | Files | Original | After pass 1 | After pass 2 |
|---|---|---|---|---|
| A | UMARealisticSkin .. UMAResourceUsageMonitor | 187 | 138 | 87 |
| B | UMAResourceUsageSampleScene .. UMATestRunLog | 206 | 135 | 84 |
| C | UMATreemap .. UmaResizeTextures | 169 | 113 | 72 |
| D | UmaUnusedAssets .. WelcomeToUMAStartup | 147 | 110 | 69 |
| Not touched | UMARecipeBuilderTests, UMATextureToolsTests (hard rule) | 63 | 63 | 63 |

## DELETE FILE
None. Every fixture keeps at least one test.

## BORDERLINE (slice level)
- UMARecipeBuilderTests.cs (45) and UMATextureToolsTests.cs (18): not touched (hard rule).
- Riskiest pass-2 cuts (restore candidates) are listed first in each part's BORDERLINE below, e.g. A: only tests of
  ExecuteAutoRepair and RecipeSlotAdder.Supports, zero-GC listener / 32 KB mesh-key guards; B: Bard conversion
  report check, UnsupportedInputsUseFullSource rows, SRP archive byte-preservation; C: weight-field GPU/CPU parity,
  legacy-DNA cancel/restart restore; D: V1/V2 missing-asset unpack, int/float property precision, unused-asset
  AlwaysIncludedShader/BundleEntry/StrongIdentity.
- Harmless leftovers (compile-clean): unused private nested AtlasListener in UMAResourceReuseAtlasTests; some switch
  cases in Atlas/Normals tests for removed rows, left so diffs stay removal-only.

Edits: removals only (plus shortened `[TestCase]` attribute lines), LF line endings kept, brace balance equal to
HEAD; nothing compiled or run. Per-part detail follows.

## core3 part A result (pass 1 + pass 2)

Part A: **187 -> 87 test cases** (100 removed, 53%). Pass 1 went 187 -> 138, pass 2 went 138 -> 87.
The pass-2 limit was 88 or fewer.

Checks after both passes:
- Every part A file is still LF only (0 CRLF).
- `git diff` shows only removed lines, plus shortened `[TestCase]` attribute lines (single-line row edits).
- Brace balance is unchanged from HEAD. UMAReleaseRecipeValidationTests and UMAReleaseTests both show +1, but HEAD has the same +1 because of the `"{invalid json"` and YAML string literals.
- No file deleted, and no fixture left empty.
- Removed whole methods with `partA_remove.py` (byte-safe and LF-preserving), and row edits with Edit or sed. Both scripts are in this scratch folder.

Small leftovers, all compile-clean and harmless:
- UMAResourceReuseAtlasTests has the private nested `AtlasListener` class, now unused (only the removed persistent-listener test used it).
- The `switch` statements in `EarlyAtlasLookupRejectsChangedInputs` and `AnyChangedInputIsRecalculated` keep cases for rows that are gone. I left them so the diff stays removal-only. The maintainer can delete them, or restore rows without code changes.

| File | Original | After pass 1 | After pass 2 |
|---|---|---|---|
| UMAResourceReuseAtlasTests.cs | 59 | 39 | 21 |
| UMAResourceReuseMeshTests.cs | 28 | 23 | 15 |
| UMARendererNormalsTests.cs | 23 | 17 | 10 |
| UMAResourceReuseSerializationTests.cs | 10 | 4 | 2 |
| UMAReleaseRecipeValidationTests.cs | 17 | 13 | 9 |
| UMAResourceUsageMonitorTests.cs | 14 | 11 | 7 |
| UMARealisticSkinTests.cs | 8 | 5 | 4 |
| UMAReleaseValidationRepairUtilityTests.cs | 7 | 6 | 4 |
| UMARenderTexturePoolTeardownTests.cs | 4 | 3 | 2 |
| UMARecipeSlotAdderTests.cs | 6 | 6 | 4 |
| UMAReleaseSerializedGuidLocationTests.cs | 3 | 3 | 2 |
| UMAResourceReuseFirstStageTests.cs | 5 | 5 | 4 |
| UMARecipeSharedColorValidationTests.cs | 1 | 1 | 1 |
| UMAReleaseTests.cs | 2 | 2 | 2 |
| **Total** | **187** | **138** | **87** |

### DELETE FILE
None.

### REMOVED

#### 2. Tests that only check a constant, a type or a member
- UMAResourceReuseSerializationTests.cs :: ReuseSettingHasExactlyOneSerializedDeclaration(UMAData, both fields) and (UMAAvatarBase, both fields): 4 rows. This is a reflection check. The DynamicCharacterAvatar row walks the whole base-type chain, so it already covers UMAData and UMAAvatarBase.
- UMAResourceReuseSerializationTests.cs :: ReuseSettingHasExactlyOneSerializedDeclaration(DynamicCharacterAvatar, reuseGeneratedTextures) (pass 2): the same reflection walk as the meshes field.
- UMARealisticSkinTests.cs :: MetallicIsAScalarWithSkinDefaultAndSurvivesMaterialCopy: it checks a shader property's type, range and default. Its copy check duplicates MaterialCopyPreservesInputsWithoutChangingSource.

#### 3. Tests that restate the implementation
- UMAReleaseValidationRepairUtilityTests.cs :: UniversalDestination_UsesUniversalCategoryFolder: the expected path is built with the same package/install branch the code uses.
- UMAResourceUsageMonitorTests.cs :: MonitorUsesStopwatchUnitsAndBaselinesWithoutResettingTheGenerator (pass 2): tick-to-millisecond arithmetic. JsonExportIncludesSettingsBreakdownsAndCanBeSavedToChosenPath covers baseline/reset through the report.
- UMAResourceUsageMonitorTests.cs :: DiagnosticDeltasUseStopwatchUnitsAndReuseDestinationWithoutChangingBaseline (pass 2): tick arithmetic. BuildSlices and JsonExport cover the Since(...) deltas.

#### 4. Duplicates or near-duplicates
- UMAResourceReuseAtlasTests.cs :: EarlyAtlasLookupRejectsChangedInputs("color"), ("revision"), ("additive"): ColorAndSourceRevisionAndOutputSettingsMissButUnchangedRequestsHit already covers color and revision misses. "additive" is another color sub-field.
- UMAResourceReuseAtlasTests.cs :: LayeredAndTransformedAtlasPixelsMatchReuseOff(false,false): the plain-overlay pixel check.
- UMAResourceReuseAtlasTests.cs :: MeshOnlyRendererReplacementKeepsPrivateSurfaces(false,false): the same path as ReusedPrivateAtlasSurvivesRendererReplacement(false).
- UMAResourceReuseAtlasTests.cs :: ReusedPrivateAtlasSurvivesRendererReplacement(false) (pass 2): MeshOnlyRendererReplacementKeepsPrivateSurfaces(false,true) checks the same renderer retirement with a reused atlas.
- UMAResourceReuseAtlasTests.cs :: CachedPixelsMatchTheUnmodifiedCompositor (pass 2): the kept LayeredAndTransformedAtlasPixelsMatchReuseOff(true,false) does the same reuse-on vs reuse-off pixel compare.
- UMAResourceReuseAtlasTests.cs :: PersistentAtlasListenersStayPrivateEvenWhenRuntimeListenersAreCleared (pass 2): listeners-keep-the-atlas-private is covered by RuntimeAtlasListenersStayPrivateAndShareAfterRemoval(true).
- UMAResourceReuseAtlasTests.cs :: EmptyEventCheckDoesNotAllocateOrInvokeListeners (pass 2): HasListeners true/false is covered by EmptyAtlasEventsShareLikeNullEvents and RuntimeAtlasListeners. The zero-allocation check is lost (see BORDERLINE).
- UMAResourceReuseAtlasTests.cs :: MeshOnlyRebuildDoesNotMutateAnotherAvatarsMaterials (pass 2): ExplicitPerRendererEditsAndStaticConversionLeavePeersUnchanged covers peers being unchanged.
- UMAResourceReuseAtlasTests.cs :: IdenticalAtlasesBuildOnceAndSeparateMaterialParametersDoNotPreventSharing (pass 2): ThirtyIdenticalAvatarsShareOutputsAndMaterialChangesStillShareAtlases is the same behaviour at a larger scale.
- UMAResourceReuseAtlasTests.cs :: DefaultCombinerSharesOutputsAndPreservesIndependentBones (pass 2): TwoPass(NoAtlas, Default) and the Jobified/Incremental tests check sharing across combiners.
- UMAResourceReuseAtlasTests.cs :: UnsupportedMaterialPropertiesDoNotPreventAtlasSharing (pass 2): atlas sharing across differing materials is covered by ThirtyIdentical and UmaMaterialColorMappings.
- UMAResourceReuseMeshTests.cs :: ColorOnlyDifferencesShareMeshButAtlasLayoutAndGeometryChangesDoNot: CompactInputsShareUnchangedBuffersAndDetectMutableInputChanges checks the same key changes.
- UMAResourceReuseMeshTests.cs :: LargeSourceMeshLookupIsStableAndKeySizeIsBounded (pass 2): key stability and invalidation are covered by CompactInputs. The 32 KB key-size bound on a 25k-vertex mesh is lost (see BORDERLINE).
- UMAResourceUsageMonitorTests.cs :: RealAtlasAndMeshBuildsExposeMemoryAndReuseCounts(false): with reuse off, every assertion expects 0 or 2.
- UMAResourceUsageMonitorTests.cs :: PrivateObjectsAndUnavailableSizesAreReportedWithoutInventingSavings (pass 2): SharedObjectsCountOnceGloballyAndOncePerAvatarNotPerPass covers the same Capture counting.
- UMARenderTexturePoolTeardownTests.cs :: PrivatePersistentTextureIsStillDestroyed: Atlas tests already check that private atlases are destroyed.
- UMARenderTexturePoolTeardownTests.cs :: TextureAlreadyReturnedToPoolIsLeftToUnity (pass 2): PendingCopyCancelledAtPlayModeExitIsNotDestroyedByTeardown goes through the same returned-to-pool teardown path end to end.
- UMAReleaseRecipeValidationTests.cs :: RepeatedIndexEntryForTheSameAssetIsNotANameCollision (pass 2): IndexedDuplicateNames covers the collision logic.
- UMAReleaseRecipeValidationTests.cs :: GuidFallbackLoadsMovedAssetsWithoutChangingIndexedPaths (pass 2): LoadableIndexedAssets is the representative passing-path test.
- UMAReleaseValidationRepairUtilityTests.cs :: AutoMaterialCleanupPlan_CleansAffectedMaterialWithoutMovingAssets (pass 2): BulkMaterialCleanup_ProcessesEachMaterialOnlyOnce builds the same plan and runs it.
- UMAReleaseValidationRepairUtilityTests.cs :: AutoPlan_WithUnknownReferrer_IsConservativelySkipped (pass 2): the same "no plan" result as AutoPlan_WithUma2AndUma3Referrers_IsAmbiguous.
- UMARendererNormalsTests.cs :: ASecondCallWithNothingChangedDoesNoWork (pass 2): every AnyChangedInputIsRecalculated row first checks that unchanged inputs are skipped, and RendererAssetRecalculatesOnlyWhenSomethingChanged covers the no-op rebuild.
- UMARecipeSlotAdderTests.cs :: SeveralRecipesAreDoneInOneGoAndTheRestIsReported (pass 2): batch wrapper over AddToRecipe. AnAdditionIsChecked still calls AddToRecipes.
- UMARecipeSlotAdderTests.cs :: OnlyRecipesThatHoldSlotsAreTaken (pass 2): the Supports/NotSupported paths for collections, saved characters, V2 recipes and empty recipes.
- UMAReleaseSerializedGuidLocationTests.cs :: FindsOwningListForBareArrayReference (pass 2): the kept nested-material test also goes through the list-owner (`- _Name:`) path.

#### 5. [TestCase] rows that reach no new branch
- UMAResourceReuseAtlasTests.cs :: EmptyAtlasEventsShareLikeNullEvents(false,false), (true,true), (true,false).
- UMAResourceReuseAtlasTests.cs :: RuntimeAtlasListenersStayPrivateAndShareAfterRemoval(false).
- UMAResourceReuseAtlasTests.cs :: the convert=true rows of ReusedPrivateAtlas, PromotedPrivateAtlas, MeshOnlyRendererReplacement (2 rows) and IdenticalAtlasesBuildOnce.
- UMAResourceReuseAtlasTests.cs :: FailedAtlasBuildReleasesHandedOverPrivateTextures(false) (pass 2): kept convert=true, the only convert ownership test left besides the pending readback test.
- UMAResourceReuseAtlasTests.cs :: EarlyAtlasLookupRejectsChangedInputs("pixels"), ("invalidation"), ("prefill"), ("background") (pass 2): kept "sampling" and "size".
- UMAResourceReuseAtlasTests.cs :: LayeredAndTransformedAtlasPixelsMatchReuseOff(false,true) (pass 2): the advanced blend mode, where the early path is skipped.
- UMAResourceReuseAtlasTests.cs :: TwoPassSurfacesShareGeneratedTexturesInEveryCombiner(Atlas, BoneBaking/Jobified/Incremental), then (pass 2) (Atlas, Default), (NoAtlas, BoneBaking), (NoAtlas, Incremental): kept NoAtlas Default and Jobified.
- UMAResourceReuseAtlasTests.cs :: JobifiedBackendSharesOutputsAndDestroyedRenderersReleaseAllReferences(true).
- UMAResourceReuseAtlasTests.cs :: ClonedStaticRendererRetainsSharedAtlasWithSharedOrPrivateMaterials(false).
- UMAResourceReuseAtlasTests.cs :: DefaultCombinerSharesOutputsAndPreservesIndependentBones(false).
- UMAResourceReuseAtlasTests.cs :: OnlyRealSlotAtlasListenersDetachSharedCallbackMaterials(false) (pass 2).
- UMAResourceReuseMeshTests.cs :: LargeSourceMeshLookupIsStableAndKeySizeIsBounded(1).
- UMAResourceReuseMeshTests.cs :: JobifiedRebuildReplacesUnreadableOutput(false,false), (true,true), then (false,true) (pass 2): kept (true,false).
- UMAResourceReuseMeshTests.cs :: BakedAndIncludedBlendshapesDistinguishMeshesButLiveWeightsDoNot(1), then (2) (pass 2): kept Incremental (0).
- UMAResourceReuseMeshTests.cs :: GeneratorDeferredCombinersKeepCpuDataUntilNormalsAreFinalized("Default"), ("Incremental") (pass 2): kept "Jobified".
- UMAResourceReuseMeshTests.cs :: DirectCombinersRecalculatePrivateMeshesAndHonorFinalUpload("Jobified"), ("Incremental") (pass 2): kept "Default".
- UMAResourceReuseMeshTests.cs :: MatchingAvatarsShareMeshButNotBonesOrExpressionWeights(false) (pass 2): kept secondPass=true, which also checks the submesh count.
- UMARendererNormalsTests.cs :: ResultIsExactlyWhatTheManagedArrayCodeGave(UInt32,false), (UInt16,true), then (UInt16,false) (pass 2): kept (UInt32,true), with separate streams.
- UMARendererNormalsTests.cs :: AnyChangedInputIsRecalculated("weight to zero"), ("second blendshape"), ("tangents overwritten"), then (pass 2) ("weight"), ("triangle order"), ("uv"), ("normals overwritten"): kept angle, prefix, vertex position, blendshape deltas, and another renderer state. A weight change is still covered by RendererAssetRecalculatesOnlyWhenSomethingChanged.
- UMARendererNormalsTests.cs :: GeometryFingerprintIgnoresOnlyNormalsAndTangents(UInt16,false), then (UInt32,false) (pass 2): kept (UInt16,true).
- UMAResourceReuseSerializationTests.cs :: InspectorSettingsRoundTripAndDriveTheSameBaseFields(false,false), (true,true), then (false,true) (pass 2): kept (true,false).
- UMAReleaseRecipeValidationTests.cs :: LoadableIndexedAssetsPassWithoutDuplicateFolderDiscovery(1), (2).
- UMAReleaseRecipeValidationTests.cs :: MissingNamesFailTheReportForEveryRecipeVersion(2), (3) (pass 2): kept V1. Loadable(3) and PlaceholderSlot still go through V3 parsing.
- UMAReleaseRecipeValidationTests.cs :: IndexedDuplicateNamesReportTheSelectedAssetInsteadOfMissingMembership(false).
- UMAResourceUsageMonitorTests.cs :: DestroyedAvatarsAreRemovedFromEveryMonitorCollection(true).
- UMARealisticSkinTests.cs :: PresetKeepsUmaAtlasChannelsAndReferences("Matte"), then ("Dewy") (pass 2): kept "Natural" (SSS).
- UMAResourceReuseFirstStageTests.cs :: PendingInputChangesNeverPublishAStaleLazyCandidate(false) (pass 2): kept the geometry-invalidation row.

#### 6. One-off checks of trivial code
- UMAReleaseRecipeValidationTests.cs :: MissingGlobalLibraryFailsTheReport: a null-index guard.
- UMARealisticSkinTests.cs :: CopyRejectsUnrelatedShaders: argument-guard exceptions.
- UMAResourceUsageMonitorTests.cs :: SchedulerGapsAreOnlyRecordedWhilePendingAndUsePreviousYieldReason (pass 2): bookkeeping for the diagnostics counters only.

#### 7. Narrow UI plumbing
- UMAResourceUsageMonitorTests.cs :: InspectorImportsWithComparisonAndRestartControls: it only checks that buttons, foldouts and a label exist.

### BORDERLINE (riskiest cuts, easiest to restore first)
1. UMAReleaseValidationRepairUtilityTests.cs :: AutoMaterialCleanupPlan_CleansAffectedMaterialWithoutMovingAssets (pass 2): it was the **only test of `ExecuteAutoRepair`**, the public API that combines the material cleanup and move plans. Restore it if that API matters.
2. UMARecipeSlotAdderTests.cs :: OnlyRecipesThatHoldSlotsAreTaken (pass 2): it was the only test of `UMARecipeSlotAdder.Supports`. It also covered the refusals (collection, saved character, V2 recipe), which stop the adder from corrupting data.
3. UMAResourceReuseAtlasTests.cs :: EmptyEventCheckDoesNotAllocateOrInvokeListeners and UMAResourceReuseMeshTests.cs :: LargeSourceMeshLookupIsStableAndKeySizeIsBounded (pass 2): the zero-GC listener check and the 32 KB mesh-key size bound were performance guards that nothing else asserts.
4. UMAResourceReuseAtlasTests.cs :: PersistentAtlasListenersStayPrivateEvenWhenRuntimeListenersAreCleared (pass 2): the only test of the persistent (serialized) UnityEvent listener path, which `RemoveAllListeners` does not clear.
5. UMAResourceReuseAtlasTests.cs :: TwoPass and EarlyAtlasLookup rows (pass 2): the Atlas (one shared surface) material type and the BoneBaking combiner are no longer two-pass tested. The early signature now only checks the sampling and size inputs; colour/additive, pixel, invalidation, prefill and background inputs are no longer tested there.
6. UMARendererNormalsTests.cs (pass 2): rows "uv", "normals overwritten" and "triangle order" were the only checks that writes to UVs, normals or indices are noticed. GeometryFingerprintIgnoresOnlyNormalsAndTangents still checks UV and index changes at the hash level.
7. UMAResourceReuseMeshTests.cs :: GeneratorDeferred/DirectCombiners (pass 2): only one combiner each now (Jobified for deferred, Default for direct), down from all three.
8. UMAReleaseRecipeValidationTests.cs :: GuidFallbackLoadsMovedAssetsWithoutChangingIndexedPaths (pass 2): the only test that a moved asset still loads via its GUID without rewriting the index path. This is Global Library behaviour.
9. UMAResourceReuseAtlasTests.cs :: UnsupportedMaterialPropertiesDoNotPreventAtlasSharing (pass 2): the only test using a compute-buffer property block.
10. Helpers used elsewhere and kept: UMAResourceReuseMeshTests.Fixture and UMAResourceReuseAtlasTests.Fixture (used by the FirstStage, UsageMonitor and RenderTexturePool tests), and UMAReleaseTests.ValidateRecipeAssets / FindSerializedGuidPropertyPath (used by the validation tests).

## core3 part B (21 files)

Before: 206 test cases. After pass 1: 135. **After pass 2: 84** (removed 122, 59%).

Edits were made with byte-preserving scripts (scratch `partB_slim.py`, `partB_pass2.py`, helpers `partB_lib.py`);
`git diff --numstat` shows only removed lines for every file except the rewritten TestCase attribute lines
(UMASourceUVCroppingTests 4 lines, UMASlotBuilderSettingsTests 2 lines). Brace balance is the same as HEAD in every file
(UMASrpPackageBuilderTests is +1 in HEAD too, from a string literal). No helpers used from other files were removed;
private helpers removed only when nothing left in the file used them.

### Per file (before -> after pass 1 -> after pass 2)
| File | Before | Pass 1 | Pass 2 |
|---|---|---|---|
| UMASourceUVCroppingTests.cs | 35 | 17 | 9 |
| UMASrpPackageBuilderTests.cs | 36 | 21 | 13 |
| UMASlotProcessingUtilBlendShapePrefixTests.cs | 15 | 10 | 6 |
| UMASlotProcessingUtilSkeletonRootTests.cs | 15 | 8 | 5 |
| UMASkinDetailUVTests.cs | 14 | 9 | 7 |
| UMASlotBuilderSettingsTests.cs | 10 | 4 | 2 |
| UMASkeletonTemplateTests.cs | 11 | 9 | 5 |
| UMAShaderPackageTests.cs | 13 | 12 | 7 |
| UMASlotRigConverterBardTests.cs | 11 | 9 | 6 |
| UMARigProfilePreviewTests.cs | 6 | 4 | 2 (plus the [UnityTest] ThePreviewSurvivesTheEditorTicking, not counted in the TSV) |
| UMASlotProcessingUtilExistingSlotTests.cs | 6 | 5 | 3 |
| UMASlotPublisherTests.cs | 6 | 5 | 3 |
| UMASkinDebugViewTests.cs | 5 | 4 | 2 |
| UMAStageLightingTests.cs | 5 | 3 | 2 |
| UMATaskListTests.cs | 4 | 2 | 1 |
| UMATestRunLogTests.cs | 5 | 4 | 4 |
| UMASimpleLODDonorTests.cs | 2 | 2 | 1 |
| UMARigProfileCreateTests.cs | 2 | 2 | 1 |
| Unchanged: UMAResourceUsageSampleSceneTests (1), UMARigEffectorBardTests (1), UMASimpleLODHairControlTests (3) | 5 | 5 | 5 |

### DELETE FILE
None.

### REMOVED
#### 2. Constant / default / property checks
- UMATaskListTests.cs :: NewTaskHasValidTodayDateAndExpectedDefaults - default field values of a new ScriptableObject.
- UMAStageLightingTests.cs :: ScenariosHaveUniqueNamesAndAUsableKeyLight - checks the static scenario table's data.
- UMAStageLightingTests.cs :: RigIsThreeDirectionalLightsInThePreviewScene - light count/type/direction constants of the rig.
- UMASkinDebugViewTests.cs :: EveryViewHasItsNumberInTheShader - mirrors the enum against #define numbers and menu labels (private helper DefineName removed with it).
- UMASlotProcessingUtilExistingSlotTests.cs :: UdimMetadataCanBeAssignedAndCleared - set/clear of plain fields through reflection.
- UMASkinDebugViewTests.cs :: DebugShaderHasEveryInputOfTheProductionShader (pass 2) - property-table mirror of the production shader; Apply test still switches a live material and keeps its inputs.
- UMASkinDebugViewTests.cs :: ProductionShaderNeverCompilesTheDebugCode (pass 2) - text scan of shader sources for debug defines.

#### 4. Duplicates / near-duplicates (same behaviour, other inputs)
- UMATaskListTests.cs :: NewTaskIsImmediatelyCreatedAsPersistentAsset - same create+folder assertions as the save test.
- UMATaskListTests.cs :: TaskAssetIsCreatedUnderRequiredFolderAndLoaded (pass 2) - kept DirectAssetEditsPersistAllTaskInformation (create, save, reimport, read back).
- UMASrpPackageBuilderTests.cs :: BinaryAssetsAreNeverReadAsTextByTheBuilder - same binary guard as NativeBinaryAssetIsNeverDecodedOrRewritten.
- UMASrpPackageBuilderTests.cs :: YamlLikePrefixDoesNotAuthorizeTextTransformation (pass 2) - same "not Unity YAML -> null, bytes untouched" path as NativeBinaryAssetIsNeverDecodedOrRewritten.
- UMASrpPackageBuilderTests.cs :: HdrpKeepsDefaultMaterialWhenNoHdrpReplacementExists (pass 2) - HDRP fallback to _material covered by MaterialsFollowTheirShaderAndTheUmaMaterialFieldThatUsesThem (Diffuse.asset case).
- UMASrpPackageBuilderTests.cs :: ClearingAReferenceLeavesOtherReferencesAlone (pass 2) - unit check of ClearReferences; the end-to-end TheUrpSampleProfileIsClearedFromHdrpScenesOnly goes through it.
- UMASkinDetailUVTests.cs :: RelaxedBakeWritesOnlyTheFourthUVChannel - covered by BakeWritesOnlyTheFourthUVChannelAndClearRemovesIt plus the Relaxed* tests.
- UMASkinDetailUVTests.cs :: LooseVerticesAndCollapsedTrianglesUseTheMeshScale (pass 2) - loose/collapsed input kept in RelaxedCoordinatesKeepSplitVerticesTogetherAndSurviveBadTriangles.
- UMASkinDetailUVTests.cs :: RelaxedCoordinatesKeepAMirroredIslandMirrored (pass 2) - mirrored-island variant of the relaxed evenness test.
- UMASlotRigConverterBardTests.cs :: ConvertedJacketWearsOnHumanMale30WithoutBoneWarnings - same as ALegacySlotIsConvertedWhenAHumanMale30CharacterIsBuilt (helper Describe removed too).
- UMASlotRigConverterBardTests.cs :: RestPosesMatchTheGeneratorsRigPlacement - rig placement is checked against a generated skeleton in ConvertedSlotsSkinLikeTheOriginalsOnGeneratedSkeletons.
- UMASlotRigConverterBardTests.cs :: EveryBardSlotConvertsExactlyWithoutLosingWeights (pass 2) - exact conversion positions/normals checked end to end by ConvertedSlotsSkinLikeTheOriginalsOnGeneratedSkeletons.
- UMASlotRigConverterBardTests.cs :: ConvertedSlotSavesAndReloadsAsANewAsset (pass 2) - save/reload covered by ConvertingAgainReplacesTheEarlierAssetInPlace.
- UMASlotRigConverterBardTests.cs :: TheSlotsOwnBonesTellWhichRigItWasBuiltFor (pass 2) - rig detection on Bard and HumanMale30 slots exercised by ALegacySlotIsConverted... and SlotsAlreadyOnTheTargetRigAreRecognisedAndRefused.
- UMARigProfilePreviewTests.cs :: AnEffectorsReachIsMeasuredOnEverySlotWhateverItIsKeptTo - covered by TheVerticesAnEffectorHolds...
- UMASourceUVCroppingTests.cs :: PreviousMetadataVersionAutomaticallyUpgrades - re-preparation covered by PreparedBoundsUpgradePersistAndInvalidate...
- UMASourceUVCroppingTests.cs :: GeneratorKeepsDifferentSlotsOnOneSharedCroppedRectangle (pass 2) - shared-rect union covered by SharedRegionUsesUnionAndAnyParticipantCanVeto.
- UMASourceUVCroppingTests.cs :: ClipUsesCorrectSourceOrientationAndNeverDrawsOutsideAllocation (pass 2) - ClipDraw is exercised by the pixel comparison test.
- UMASourceUVCroppingTests.cs :: AllPackingModesPreserveCrop (pass 2) - crop rect after a build is asserted by every build test.
- UMAShaderPackageTests.cs :: ArchivePreservesPackageAndMetaBytesBeforeDeletingSource (pass 2) - byte preservation kept in ArchivePreservesExistingEntriesAndStoresNameCollisionsSeparately.
- UMAShaderPackageTests.cs :: UndoAndRedoRestoreReferencesAndMappingsWhileKeepingCopies (pass 2) - undo/redo kept in UpdateConsolidatesSharedChannelsAndUndoRestoresEveryOwner.
- UMAShaderPackageTests.cs :: MultipleMatchingSlotsShareOneNewCopyInsideSelectedOwner (pass 2) - multi-slot variant of ReplaceCopiesMaterial...
- UMAShaderPackageTests.cs :: UpdateRejectsIncompatibleRemainingPassOnSharedOwner (pass 2) - "Second pass" validation kept in UnchangedPassBlocksIncompatibleSharedChannelMapping.
- UMAShaderPackageTests.cs :: UpdateRejectsNewSharedUsersBeforeChangingAnyAssets (pass 2) - stale-request rejection kept in InvalidOrStaleMappingsCannotCreateCopies.
- UMASlotProcessingUtilExistingSlotTests.cs :: UdimGroupIdIsStableForTheSameSourceMeshAndCompositeName (pass 2) - reflection unit on a private helper; UDIM builds cover it.
- UMASlotProcessingUtilExistingSlotTests.cs :: AssignCopiesUdimMetadataAndOwnsItsSeamMap (pass 2) - field copy of SlotDataAsset.Assign.
- UMASlotPublisherTests.cs :: Validate_ARecipeNeedsAWardrobeSlotAndAnOverlay (pass 2) - more Validate messages; kept Validate_SaysWhatIsMissing.
- UMASlotPublisherTests.cs :: Publish_WithAnInvalidRequest_WritesNothing (pass 2) - Validate is the gate, kept above.
- UMAStageLightingTests.cs :: RotationTurnsTheWholeSetupAndBrightnessScalesIt (pass 2) - property clamps of the rig; kept scene isolation and dispose.
- UMARigProfileCreateTests.cs :: RaceWithAProfileOfItsOwnKeepsIt (pass 2) - kept NewProfileIsWrittenWithoutSavingOtherUnsavedAssets.

#### 5. TestCase rows with no new branch
- UMASourceUVCroppingTests.cs :: UnsupportedInputsUseFullSource - pass 1 removed slot/overlay/uvChannel/placedSlot/shader/textureScale/callback; (pass 2) removed generator, transform; kept tiledUV.
- UMASourceUVCroppingTests.cs :: CroppedAtlasReusesOnlyMatchingCrops(false); GeneratorKeeps...(true); MeshBackendsRemap...(1), (2), (pass 2) (0) - kept 3 (real Mesh API combiner); AllPackingModes...(BestFitSquare), (MultipleHeuristics); CroppedPixels...(false,0), (false,1), (false,2), (true,2), (pass 2) (true,0) - kept (true,1) (layered + normal post-process).
- UMASrpPackageBuilderTests.cs :: Export...(HDRP); YamlLikePrefix("%YAML 1.1\n..."); ExistingArchives...(UMAURP.unitypackage, Textures/Old, ShaderPackages/Old, UMAHDRPManifest.json, (pass 2) UMAURPManifest.json) - kept the upper-case .UNITYPACKAGE row; PathRules...(TempMat .mat, HDRPSetup .cs, .asmdef, DiffusionProfiles, SkinDetail .tga, (pass 2) HDRP .shadergraph, Settings URP asset) - kept the URP-named UMAMaterial row; TheUrpSampleProfile...("URP"); APipelineVariant...("URP"); ShaderGraphExport...(HDRP); (pass 2) ExclusionRequiresConfirmation...(false) - kept accept.
- UMASlotProcessingUtilBlendShapePrefixTests.cs :: OnlyThePartUpToTheFirstDotIsRemoved(".BigNose"), ("."), (""), (pass 2) ("Head.BigNose"), ("Head."), (null) - kept "BigNose" and "Head.Smile.L"; UpdatingAnExistingSlot...(false); (pass 2) CreateSlotStrips...(false).
- UMASlotProcessingUtilSkeletonRootTests.cs :: pass 1 off-diagonal rows; (pass 2) CreateSlotRetains...(false,false), AWeaponSkinnedToAHandBone...(false,false), AWeaponWithItsOwnGlobal...("Root",false) - one row each; AMeshWhoseBonesWereStripped...(false).
- UMASkinDetailUVTests.cs :: UMA3BodySlotHasEvenDetailCoordinates("1002".."1005").
- UMASlotBuilderSettingsTests.cs :: Builds... 6 of 8 rows, (pass 2) (false,false,false) - kept (true,true,true); (pass 2) MissingOrBlankMaterial...(true) - kept the null-material row.
- UMASkeletonTemplateTests.cs :: UnusualInput("few bones"), ("null entry"), (pass 2) ("duplicate bone"), ("missing parent") - kept "skeleton not empty" and "parent loop"; (pass 2) BonesFromATemplate...(false,false), (false,true) - kept (true,false).
- UMATestRunLogTests.cs :: NextRunArchivesPreviousEvidence...(true).
- UMASimpleLODDonorTests.cs :: OnlyDrawnSlotsContribute...(false) (pass 2) - kept targetHasLods=true.

#### 6/7. Trivial guards, UI plumbing
- UMAShaderPackageTests.cs :: WindowLayoutLoadsAndContainsBothPanes.
- UMASlotPublisherTests.cs :: Validate_AcceptsASlotOnlyRequest.
- UMASlotProcessingUtilBlendShapePrefixTests.cs :: MeshDataWithoutBlendShapesIsLeftAlone.
- UMARigProfilePreviewTests.cs :: ARaceWithoutALegacyRigIsExplainedInsteadOfBuilt.
- UMARigProfilePreviewTests.cs :: ABonesVertexBoundsCoverTheConvertedVerticesItMovesWhereThePreviewShowsThem (pass 2) - framing helper of the editor window.
- UMARigProfilePreviewTests.cs :: SavingTheSceneLeavesThePreviewCharacterBuilt (pass 2) - regression for scene-save cleanup touching the preview.

### BORDERLINE (riskiest cuts, restore first if wanted)
- UMASkeletonTemplateTests: BonesFromATemplate now only (true,false); the (false,true) row was the only one with a non-bone child under the root (a mounted item). UnusualInput lost "duplicate bone"/"missing parent"/"few bones"/"null entry": each is a separate fallback check in TryEnsureBonesFromTemplate.
- UMASlotRigConverterBardTests EveryBardSlotConvertsExactlyWithoutLosingWeights: only test asserting the conversion report (no weights moved to ancestor/root, one bind pose per bone, umaBones defines every skinned bone).
- UMASlotRigConverterBardTests TheSlotsOwnBonesTellWhichRigItWasBuiltFor: only direct check that HumanMale30 base slots pass the GetBoneMatch threshold.
- UMASourceUVCroppingTests: UnsupportedInputsUseFullSource keeps only tiledUV; the generator switch, slot/overlay opt-outs, UV channel, placed slot, transform, shader, texture scale and callback vetoes are no longer pinned individually. TurningCroppingOffClearsReusedTextureCommands was a regression test for stale reused texture commands.
- UMASrpPackageBuilderTests: PathRules keeps one row; HDRPSetup/DiffusionProfiles/Settings folder rules are unpinned. ExclusionRequiresConfirmation(false) was the only check that cancel leaves the manifest unchanged. TheHdrpEnvironmentVariantKeepsTheObjectsScenesPointAt was the only check on the real HDRP environment prefab's file IDs.
- UMAShaderPackageTests ArchivePreservesPackageAndMetaBytesBeforeDeletingSource: only check that archiving deletes the source package and its .meta.
- UMASlotProcessingUtilSkeletonRootTests: each import scenario now runs in one batchMode setting only.
- UMARigProfilePreviewTests SavingTheSceneLeavesThePreviewCharacterBuilt: regression for "Clean and regenerate on save" destroying the preview.
- UMASkinDetailUVTests UMA3Body tiles 1002-1005: a body tile without baked uv4 goes unnoticed unless it is 1001.

## core3 part C (18 files)

Before: 169 test cases. After pass 1: 113. After pass 2: **72**. Removed: 97 (57%).

All edits delete lines only. They were made at byte level in Python, so LF line endings are kept. `git diff --numstat` shows 0 insertions on every file, and `{`/`}` counts balance in every edited file.
Scripts:
- C:\Users\jaimi\AppData\Local\Temp\claude\c1b3bd35b580e7aa\93e3296b-03a7-432c-a12f-614589899c5b\scratchpad\core3\partC_remove.py (pass 1)
- C:\Users\jaimi\AppData\Local\Temp\claude\c1b3bd35b580e7aa\93e3296b-03a7-432c-a12f-614589899c5b\scratchpad\core3\partC_pass2.py (pass 2)

| File | Before | After |
|---|---|---|
| UMAWeightTransferTests.cs | 33 | 15 |
| UMAWelcomeScanRepairTests.cs | 18 | 7 |
| UMAWrinkleMapTests.cs | 19 | 11 |
| UMAWardrobeOverrideDnaTests.cs | 13 | 7 |
| UMAWrinkleSourceMapTests.cs | 12 | 6 |
| UMAWardrobeRecipeDisplayNameTests.cs | 17 | 3 |
| UMAVisemePoseTests.cs | 11 | 3 |
| UMAUnusedBonePlaceholderTests.cs | 8 | 2 |
| UmaResizeTexturesTests.cs | 10 | 4 |
| UmaMoveUnusedTexturesTests.cs | 6 | 3 |
| UMAWelcomePluginStatusTests.cs | 5 | 1 |
| UMAVisemeSurfaceTests.cs | 4 | 1 |
| UMATwoPassAtlasConversionTests.cs | 3 | 2 |
| UMAUnsavedAssetMarkerTests.cs | 2 | 1 |
| UMAUtilsHash64Tests.cs | 3 | 2 |
| UMAWardrobeRecipeRaceCleanupTests.cs | 2 | 1 |
| Unchanged: UMATreemapTests (2), UMAWardrobeRecipeDeepCloneTests (1) | 3 | 3 |
| **Total** | **169** | **72** |

(VisemePose counts its TestCaseSource as one case, as in the slice TSV.)

### DELETE FILE
None. Every fixture still has at least one test.

### REMOVED

#### 2. Constant / formula checks
- UMAWrinkleMapTests.cs :: SignedExpressionValueIsZeroAtNeutralAndOneAtEitherEnd: restates the Signed formula. The driver test goes through it.
- UMAWrinkleMapTests.cs :: ZoneIdsSurviveEncodingAndFilteringNoise: checks the id*17 encoding and property-name strings. Encoding is checked end to end by the bilinear-filter test.
- UMAWrinkleSourceMapTests.cs :: HeightGrayMappingCentresFlatOnMidGray: restates the height/gray mapping constants.
- UMAWrinkleSourceMapTests.cs :: WrinkleTexturesGetWrinkleLayoutsAndSafeImportSettings (pass 2): mirrors the channel-layout table.

#### 4. Duplicates / near-duplicates (one representative kept per behaviour)
- UMAWeightTransferTests.cs :: Auto_WithoutPoses_UsesRobustInpaint: the same fallback was checked by the SlotBuilderOverload(Auto) row (that row was cut in pass 2).
- UMAWeightTransferTests.cs :: SimulatedFit_WithoutDrapedPoses_UsesRobustInpaint: the same fallback pattern.
- UMAWeightTransferTests.cs :: MirrorName_SwapsTheSides (all rows; 3 cut in pass 1, last 3 in pass 2): MirrorLeftRight_MakesBothSidesMatch runs MirrorName end to end.
- UMAWeightTransferTests.cs :: SparseCholesky_SolvesAGridLaplacian (pass 2): this solver unit test is covered by every RobustInpaint test, which solves through it.
- UMAWardrobeOverrideDnaTests.cs :: GeneratorEventsNeverWriteOrRestoreNewDna: EveryBuildStepReadsTheOverrideAndOwnDnaNeverChanges covers it.
- UMAWardrobeOverrideDnaTests.cs :: RestorationIsConsumedAndDoesNotOverwriteLaterDnaEdits, RestartedGenerationDoesNotSaveThePreviousOverrideAsPersonalDna, CancelledUpdateRestoresPersonalDna (pass 2): legacy-DNA restore variants. OverrideIsWrittenForGenerationAndRestoredBeforeNotifications and GeneratorCompletionRestoresDna are kept.
- UMAWelcomeScanRepairTests.cs :: MissingModesDefaultToNormalAndRetainExistingModes; ExtraModesAreTrimmedWithoutChangingRetainedModes (pass 2): OverlayRepairSavesNativeAsset resizes blend modes end to end.
- UMAWelcomeScanRepairTests.cs :: RecipeScanUsesDeclaredVersionAndRetainsPlaceholderAndSharingInformation: RecipeScanReadsLegacySlots covers the reader.
- UMAWelcomeScanRepairTests.cs :: PlaceholderRecipesCanOmitRaceWithoutSlotAssetLookup: UtilityRecipesCanOmitRace includes a placeholder.
- UMAWelcomeScanRepairTests.cs :: EmptySlotRepairHandlesAllEmptyAndMissingSlotArrays; EmptySlotRepairRetainsOverlaysReferencedThroughRemovedEntries (pass 2): EmptySlotRepairPreservesNamedSlotsAndRemapsSharedOverlays is kept.
- UMAWelcomeScanRepairTests.cs :: MissingRecipeRaceRepairHandlesEscapesAndRejectsDuplicateFields (pass 2): MissingRecipeRaceRemoval and Replacement are kept.
- UMAWrinkleMapTests.cs :: ThreeZonesOnOneTexelAreReported; ZonesOfOneLayerTooCloseTogetherAreReported (pass 2): further "packing not Ok" paths. OnlyTheForeheadHalvesMayTouch is kept.
- UMAWrinkleMapTests.cs :: OverlappingZonesGoToDifferentLayersAndIdsFillTheGaps (pass 2): BilinearFilteringNeverShowsAWrongZone packs overlapping zones and checks the ids.
- UMAWrinkleMapTests.cs :: ProfileUsesEachDirectionsAmountAddsRulesAndClamps (pass 2): DriverFollowsAClassicExpressionPlayer evaluates the profile end to end.
- UMAWrinkleSourceMapTests.cs :: SlopeDecodesAndEncodesBackExactly; SlopesSteeperThanTheMapCanStoreAreClampedAndCounted (pass 2): Pack and AddSlopes encode slopes.
- UMAWrinkleSourceMapTests.cs :: PngReaderKeepsSixteenBitGrayAndRowOrder; PngReaderReadsEightBitColorTopRowFirst (pass 2): HeightIsKeptNextToItsWrinkleMapAsSixteenBitR16 reads PNGs through the same reader.
- UMAVisemePoseTests.cs :: LipJawAndTongueMoveInAnatomicalDirections, SilenceIsRelaxedSlightlyOpenWithoutPursing (pass 2): UMAVisemeSurfaceTests measures the same aperture, rounding and silence on the skinned surface.
- UMAVisemePoseTests.cs :: GroupsPreserveExistingExpressionsAndRaceAssignments (pass 2): an asset check. The per-viseme asset test checks the group definitions.
- UmaMoveUnusedTexturesTests.cs :: AlphaMaskReferenceKeepsTextureAndReportsAlphaMask; NameOnlyReferenceKeepsStrippedTexture (pass 2): the same "found in overlay" path as the textureList test.
- UMATwoPassAtlasConversionTests.cs :: PrivateConversionRebindsBothPasses: the same VerifyConversion path as CachedConversion.
- UMAUtilsHash64Tests.cs :: Hash64CanBeCalculatedIncrementally (pass 2): the known-value and mesh-hash tests are kept.
- UMAUnsavedAssetMarkerTests.cs :: ImportedFilesAndFoldersAreNotMarked (pass 2): SerializedAssetIsMarkedUntilSaved is kept.
- UMAWardrobeRecipeRaceCleanupTests.cs :: ExistingUnindexedRaceIsValidAndUsesRaceNameRatherThanFileName (pass 2): RemovesOnlyInvalidReferences is kept.

#### 5. TestCase rows with no new branch
- UMAWeightTransferTests.cs :: RobustInpaint_FillsClothBetweenTwoPartsSmoothly(Harmonic): Biharmonic kept.
- UMAWeightTransferTests.cs :: DeepPokeThrough_IsFilledInsteadOfCopied(TightSurface): RobustInpaint kept.
- UMAWeightTransferTests.cs :: VerticesAtOnePlace_EndWithOneSetOfWeights(ExactMatch / TightSurface / RobustInpaint): Volumetric kept.
- UMAWeightTransferTests.cs :: SlotBuilderOverload_WeighsAMeshFromACapturedRenderer(TightSurface / Volumetric; Auto in pass 2): RobustInpaint kept.
- UMAWardrobeOverrideDnaTests.cs :: OverrideIsWrittenForGenerationAndRestoredBeforeNotifications(0.7f): 0.5f kept.
- UMAWardrobeOverrideDnaTests.cs :: GeneratorCompletionRestoresDnaEvenWhenNotificationsAreDisabled(true): false kept.
- UMAWardrobeRecipeDisplayNameTests.cs :: CleansMarkersAndUsesUnityWordSpacing: 7 rows cut in pass 1 and 7 in pass 2 ("ShortHair_Recipe", "Hair_Straight_Recipe", "bb_female_hair_recipe", "Hair_Recipe", whitespace/tab, "bb_Recipe", null). Kept "HumanMale_Hair_Crew_Cut_Recipe" and "Malevolent_Chair_Recipe". The menu test still runs ShortHair, bb_Male_Military and Hair_Straight end to end.
- UMAVisemePoseTests.cs :: LipJaw and Silence mild rows; AllVisemesApplyThroughPlayer (true,Female), (false,Male), (true,Male): (false, HumanFemale30) kept.
- UMAUnusedBonePlaceholderTests.cs :: UnusedZeroHashes (false,false), (true,true); (false,true) (pass 2): (true,false) kept.
- UMAUnusedBonePlaceholderTests.cs :: ReferencedZeroHash (false,1f), (true,0f); (true,1f) (pass 2): (false,0f) kept (the zero-weight edge).
- UmaResizeTexturesTests.cs :: SourcesAtOrBelowMaximum(64): 32 kept.
- UmaResizeTexturesTests.cs :: LowersImporterWithoutRewritingSource(".jpg"), (".tga"); (".exr") (pass 2): .png kept.
- UMAVisemeSurfaceTests.cs :: (Female,mild), (Male,full), (Male,mild): (HumanFemale30, false) kept.

#### 6. Small regression guards / 7. editor-window plumbing
- UMAWelcomeScanRepairTests.cs :: AlreadyValidOrDisabledBoundsAreNotOverwritten: a no-op guard.
- UMAWelcomeScanRepairTests.cs :: MissingRecipeRaceRepairRejectsStaleScanAndInvalidReplacement: argument-guard throws.
- UMAWelcomeScanRepairTests.cs :: InvalidBoundsSourceCannotChangeTarget (pass 2): a validation guard. It was the only direct test of HasValidManualBounds.
- UMAWrinkleMapTests.cs :: ProjectSettingOffStopsTheDriver: one settings branch.
- UMAWrinkleMapTests.cs :: WrinkleOverlayCarriesOnlyTheWrinkleChannels: shipped-asset plumbing.
- UmaResizeTexturesTests.cs :: SmallerExistingLimitIsNotRaised, NativeTextureAssetIsSkippedWithoutRewritingItsData (pass 2): skip guards. ReadOnlyImporterIsSkipped is kept.
- UmaMoveUnusedTexturesTests.cs :: MissingOverlayAbortsBeforeAnyTextureIsMoved (pass 2): an abort guard. ExistingDestinationIsNeverOverwritten is kept.
- UMAWelcomePluginStatusTests.cs :: OtherPagesDoNotRunPluginVerification, ProjectChangesRefreshOnceAndKeepActionsCurrent; IdlePollingKeepsTheSameVerifiedCards, NavigationStatusRefreshesOnlyAfterInvalidationOnAnyPage (pass 2): Welcome window polling plumbing. BusyOperationsDeferVerificationUntilTheyFinish is kept as the smoke test.

### BORDERLINE (riskiest cuts, restore first if wanted)
- UMAWeightTransferTests :: WeightField_GpuGivesTheSameFieldAsTheCpu (pass 2, cut as a slow GPU parity test). It is the only GPU-vs-CPU check of the volumetric field. Restore it if the GPU solver changes.
- UMAWeightTransferTests :: SlotBuilderOverload(Auto) row (pass 2): it was the last check that Auto without poses falls back to RobustInpaint with the "Auto needs poses" message.
- UMAWardrobeOverrideLegacyDnaTests :: CancelledUpdateRestoresPersonalDna / RestartedGeneration (pass 2): legacy DNA restore on a cancelled or restarted build is no longer tested directly.
- UmaMoveUnusedTexturesTests :: MissingOverlayAbortsBeforeAnyTextureIsMoved and NameOnlyReferenceKeepsStrippedTexture (pass 2): both guard against moving a texture that is still in use (data-loss risk).
- UmaResizeTexturesTests :: NativeTextureAssetIsSkippedWithoutRewritingItsData (pass 2): guards against rewriting a native .asset texture.
- UMAWelcomeScanRepairTests :: InvalidBoundsSourceCannotChangeTarget (pass 2): the only direct test of HasValidManualBounds and the NaN/Inf rejection.
- UMAUnsavedAssetMarkerTests :: ImportedFilesAndFoldersAreNotMarked (pass 2): the regression guard for imported textures that a build marks dirty.
- UMAWardrobeRecipeDisplayNameTests: only 2 rows are left. Null and empty-result inputs are no longer covered.
- UMAVisemePoseTests / UMAVisemeSurfaceTests: mild sets and the male race now run only through the per-asset TestCaseSource checks.

## core3 part D result

Files: 11 (UmaUnusedAssetsTests .. WelcomeToUMAStartupTests). Test cases **147 -> 69** (78 removed, 53%).
Pass 1: 147 -> 110. Pass 2: 110 -> 69.

All edited files are LF on disk and stayed LF; `git diff --numstat` shows deletions only (0 insertions) for every
edited file. Brace and parenthesis balance checked by script (strings/comments stripped): 0 for every file.
No file edited outside the part. Not compiled (brief forbids Unity commands).

### Per file (cases before -> after pass 1 -> after pass 2)
| File | Before | Pass 1 | Pass 2 |
|---|---|---|---|
| UmaUnusedAssetsTests.cs | 36 | 27 | 17 |
| UnitySpringJointAnimatorTests.cs | 2 | 2 | 2 (not changed) |
| VertexEditorBeautifyTests.cs | 6 | 5 | 4 |
| VertexEditorBrushSurfaceTests.cs | 6 | 4 | 3 |
| VertexEditorToolSettingsTests.cs | 5 | 3 | 2 |
| VertexEditorUVSculptTests.cs | 8 | 7 | 6 |
| VertexEditorWorkflowTests.cs | 15 | 8 | 5 |
| VertexStageSlotTargetsTests.cs | 9 | 7 | 5 |
| WardrobeRecipeSaveRoundTripTests.cs | 45 | 37 | 18 |
| WardrobeStandardInspectorTests.cs | 7 | 5 | 3 |
| WelcomeToUMAStartupTests.cs | 8 | 5 | 4 |
| **Total** | **147** | **110** | **69** |

### DELETE FILE
None.

### REMOVED

#### 2. Constant / type-exists checks
- VertexEditorWorkflowTests.cs :: ToolSettings_DoNotStoreAPluginWorkflow: only checks a field name is absent from JSON.

#### 4. Duplicates / near-duplicates (one representative per behaviour)
- UmaUnusedAssetsTests.cs :: CanceledScanNeverReportsComplete: Complete flag is asserted after every full Scan().
- VertexEditorBeautifyTests.cs :: BothSidesOfDoubleSidedGeometryAreOneSurface: same topology path as QuadDiagonalsAreNotLinesOfTheMesh.
- VertexEditorToolSettingsTests.cs :: ChoicesAreReadByNameOnly: Read* fallbacks exercised by UnknownOrOutOfRangeValuesKeepTheDefaults.
- VertexEditorUVSculptTests.cs :: BorderIsOnlyTheOutlineOfAnIsland: border flag covered by SeamCopiesAreSeparateIslands...
- VertexStageSlotTargetsTests.cs :: EverySlotThatCanBeEditedStartsEditable: covered by SoloMakesOneSlotEditableAndAllRestoresTheRest.
- WelcomeToUMAStartupTests.cs :: UndismissedRequiredSetupStillPromptsAutomatically: same branch as ChangedRequiredSetupCanPromptAfterAnEarlierDismissal.
- WardrobeRecipeSaveRoundTripTests.cs :: ARaceListedTwiceGetsOneThumbnailThatStaysOne: BuildRaceThumbs dedupe/redraw covered by ARaceSettingsRedrawKeepsTheDefaultThumbnail.
- WardrobeRecipeSaveRoundTripTests.cs :: MergingNewerUnreadDnaReplacesTheOlderValues: unread-DNA merge.
- WardrobeStandardInspectorTests.cs :: AdvancedOverlayPickerSelectionSurvivesRepaintAndSaves: same helper as the slot-picker test.
- (pass 2) UmaUnusedAssetsTests.cs :: UnsavedMaterialReferencesAreProtected: unsaved-reference protection kept via OpenUnsavedSceneReferencesAreProtected.
- (pass 2) UmaUnusedAssetsTests.cs :: ReadOnlyMetadataProtectsTheWholeAsset: read-only protection kept via ReadOnlyIndexPreventsDeletion...
- (pass 2) UmaUnusedAssetsTests.cs :: SavedContentChangeInvalidatesPreviouslyScannedIdentity: identity guard kept via FreshScanRejectsNewReferenceAndIdentityGuardRejectsReplacement.
- (pass 2) UmaUnusedAssetsTests.cs :: RegisteredUnityMaterialsAndShadersAreAlsoEligibleForCleanup: registered-entry cleanup kept via DeletionRemovesMatchingEntries... and SystemTrashDeletion...
- (pass 2) UmaUnusedAssetsTests.cs :: BundleEntryIsProtectedWithoutAStaticReference: protection rules kept via DynamicLoadingFolders / OpenUnsavedScene / LiteralShaderFind.
- (pass 2) UmaUnusedAssetsTests.cs :: AlwaysIncludedShaderInGraphicsSettingsIsProtected: same protection behaviour; also edits ProjectSettings/GraphicsSettings during the test.
- (pass 2) UmaUnusedAssetsTests.cs :: StrongIdentityDoesNotRemoveAnotherSameNamedAsset: name-collision safety kept via AmbiguousNameOnlyRegistrationPreventsAccidentalRemoval.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: SavingKeepsSlotsWhoseOverlaysDifferOnlyInRotationApart: rotation in Equivalent...; merge+pack kept in LocalColorsThatDifferOnlyInShaderPropertiesAreStoredApart.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: OverlaysThatDifferOnlyInTheirSwatchAreNotLinkedBySaving: Equivalent sibling.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: SlotsLinkedToTwoLookAlikeSharedColorsAreNotMergedBySaving: look-alike shared colors kept via AnOverlayKeepsTheSharedColorItIsLinkedTo.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: LocalColorsThatDifferOnlyInTheirSwatchSettingAreStoredApart: "local colors stored apart" kept via the shader-properties test.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: AShaderParameterOnlySharedColorKeepsNoChannels: parms-only shared color kept via SharedColorShaderSettingsSurviveAReload.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: AnIntegerShaderPropertyKeepsItsName, SmallShaderValuesKeepTheirPrecision: property string round trip kept via NameOnlyShaderProperties... and HdrShaderColors...
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: ARaceKeepsTheThumbnailThatHasASprite: BuildRaceThumbs kept via ARaceSettingsRedrawKeepsTheDefaultThumbnail.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: ASlotTheProjectLacksIsReportedNotSilentlyDropped: missing-asset reporting kept via AMissingOverlayIsReported... and OverlaysSharedFromAMissingSlot...
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: AVersion1RecipeKeepsOverlaysSharedFromAMissingSlot, AVersion2RecipeWithAMissingSlotReportsItInsteadOfFailing: same behaviour on legacy pack versions; V3 test kept.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: MergingARecipeKeepsTheDnaItCouldNotRead: unread DNA kept via DnaOfATypeTheProjectLacksIsKeptWhenTheRecipeIsSaved.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: MergingIntoAnExistingSlotTakesTheIncomingOverlaySettings: merge settings kept via DragMergingARecipeKeepsItsSlotAndOverlaySettings.
- (pass 2) VertexEditorBeautifyTests.cs :: ThreeLinesOfATriangleMeshAndPoles: BeautifyTarget kept via AVertexGoesWhereItsTwoLinesMeet...
- (pass 2) VertexEditorWorkflowTests.cs :: Register_MakesTheWorkflowFindable, Unregister_RemovesTheWorkflow: register/find kept via Register_AgainWithTheSameId_ReplacesTheEarlierOne; Unregister still runs in TearDown.
- (pass 2) VertexStageSlotTargetsTests.cs :: HiddenUtilityOrEmptySlotsAreNeverEditable, SlotsAddedLaterAreEditableByDefault: canEdit filter kept via NoneLocksEverySlotAndInvert...; defaults via Solo/EditOnly.

#### 5. TestCase rows with no new branch
- UmaUnusedAssetsTests.cs :: DynamicLoadingFoldersAreProtected("Editor Default Resources"), ("StreamingAssets").
- UmaUnusedAssetsTests.cs :: UmaRegistryEntriesAreInformationalNotUsage("Guid"), ("Path"); (pass 2) ("Object"). Kept "Name".
- UmaUnusedAssetsTests.cs :: DeletionRemovesMatchingEntriesFromAllIndexesAndLiveCaches("Path"), ("Object"); (pass 2) ("Name"). Kept "Guid".
- UmaUnusedAssetsTests.cs :: FailedDeletionRestoresRegistrationAndCaches(false). Kept true.
- (pass 2) UmaUnusedAssetsTests.cs :: ActualOverlayUsageStillKeepsRegisteredMaterial(false). Kept true (name-only reference).
- VertexEditorWorkflowTests.cs :: Register_RefusesAnIdThatIsEmptyOrBuiltIn(""), ("   "), ("VertexPaint"), ("AdvancedVertexAdjustments"), ("BlendshapeExtraction"); (pass 2) (null). Kept "Sculpt".
- WelcomeToUMAStartupTests.cs :: RequiredSetupCanStillOpenAfterDomainReload(true,false,false), (false,false,true).
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: GraphEditsUseAssetUndoAndOnlyAutoSaveControlsDiskWrites(false). Kept true.

#### 6. Trivial one-off regressions
- VertexEditorWorkflowTests.cs :: Register_Null_IsRefused.
- VertexStageSlotTargetsTests.cs :: EmptyNamesAndNullSlotsAreIgnored.
- VertexEditorBrushSurfaceTests.cs :: TangentsStayPerpendicularAndKeepTheirHandedness.
- VertexEditorToolSettingsTests.cs :: SteppedFalloffCurveSurvivesSaving.
- WardrobeRecipeSaveRoundTripTests.cs :: AFlagOnlyShaderBlockIsNotTheSameAsNone.
- WardrobeRecipeSaveRoundTripTests.cs :: MergingAnOverlayWithoutAMaterialDoesNotThrow.
- (pass 2) VertexEditorToolSettingsTests.cs :: NothingStoredChangesNothing: null/empty JSON guards.
- (pass 2) VertexEditorBrushSurfaceTests.cs :: RayHitsOnlyTheFrontOfATriangle: ray/triangle math.
- (pass 2) VertexEditorUVSculptTests.cs :: ADragIsLaidOnTheSurfaceAlongTheLineOfSight: drag projection math.
- (pass 2) WelcomeToUMAStartupTests.cs :: EnabledWelcomeStaysClosedAfterDomainReload.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: AnOverlayWhoseMaterialIsMissingKeepsItsColors: OverlayData.Validate regression.

#### 7. Narrow UI / editor-window plumbing
- UmaUnusedAssetsTests.cs :: WindowOpensWithoutSelectingAssetsOrEnablingUnscannedDeletion.
- VertexEditorBrushSurfaceTests.cs :: ClosingWhenTheCharacterIsGoneDoesNotThrow.
- WardrobeRecipeSaveRoundTripTests.cs :: EachNewPlaceholderSlotGetsItsOwnName.
- WardrobeRecipeSaveRoundTripTests.cs :: OneEditorLettingGoDoesNotUnlockARecipeAnotherHoldsPartially.
- WardrobeRecipeSaveRoundTripTests.cs :: TypingInAGraphNoteIsOneUndoStepAndWritesOnceWhenItEnds (6.4+ only).
- WardrobeRecipeSaveRoundTripTests.cs :: UndoKeysWhileTypingInAGraphNoteUndoTheTyping (6.4+ only).
- WardrobeStandardInspectorTests.cs :: PreviewUsesTextureZeroOrExistingMaterialsMainTextureAndHandlesEmptyTextures.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: ConnectingAnOverlayKeepsTheTargetSlotsOwnOverlays, MovingAnOverlayConnectionMovesOnlyThatOverlay, ASlotSharingAStackCanBeGivenItsOwnOverlays (all 6.4+ only): wardrobe graph window; kept AuthoredGraphTravelsWithTheAsset... and GraphEdits...(true) as the graph smoke tests.
- (pass 2) WardrobeRecipeSaveRoundTripTests.cs :: ThePositionerFindsItsLayerAfterTwoLayersOfOneOverlaySwapPlaces: overlay positioner write-back.
- (pass 2) WardrobeStandardInspectorTests.cs :: AdvancedSlotPickerSelectionSurvivesRepaintAndSaves (plus its now-unused private helper ConfirmAdvancedPickerSelection), MetadataOnlyEditDoesNotRepackRecipe. Kept StandardDraw..., StandardEdits..., RemovingSharedColor... as smoke tests.

### BORDERLINE (riskiest cuts, restore candidates)
- WardrobeRecipeSaveRoundTripTests.cs :: AVersion1RecipeKeepsOverlaysSharedFromAMissingSlot / AVersion2RecipeWithAMissingSlotReportsItInsteadOfFailing (pass 2): the only coverage of the V1/V2 unpack paths with missing assets. Restore if legacy-recipe loading matters.
- WardrobeRecipeSaveRoundTripTests.cs :: MergingIntoAnExistingSlotTakesTheIncomingOverlaySettings (pass 2): the existing-slot merge branch differs from the new-slot branch that DragMerging covers.
- WardrobeRecipeSaveRoundTripTests.cs :: ThePositionerFindsItsLayerAfterTwoLayersOfOneOverlaySwapPlaces (pass 2): end-to-end positioner write-back with reordered layers; no other test covers SameUnwrittenSettings/WritePositionIntoCurrentRecipe.
- WardrobeRecipeSaveRoundTripTests.cs :: SmallShaderValuesKeepTheirPrecision / AnIntegerShaderPropertyKeepsItsName (pass 2): per-type property serialization (float/vector/transform precision, int name) now covered only by the HDR color and name-only array tests.
- UmaUnusedAssetsTests.cs :: AlwaysIncludedShaderInGraphicsSettingsIsProtected and BundleEntryIsProtectedWithoutAStaticReference (pass 2): each was the only test of one protection rule in the deleter. The deleter moves assets to the trash, so a missed rule could put a needed asset in the trash.
- UmaUnusedAssetsTests.cs :: StrongIdentityDoesNotRemoveAnotherSameNamedAsset (pass 2): GUID-identity removal with a same-named survivor in the index.
- UmaUnusedAssetsTests.cs :: DeletionRemovesMatchingEntries...("Name") (pass 2): only "Guid" row left; name-only index entries are no longer deletion-tested (only the Ambiguous refusal is).
- VertexEditorBeautifyTests.cs :: BothSidesOfDoubleSidedGeometryAreOneSurface (pass 1): regression for double-sided cloth/hair cards.
- WardrobeRecipeSaveRoundTripTests.cs :: graph window tests (pass 2) are under `#if UNITY_6000_4_OR_NEWER`; they never run on this project's Unity 6.3, so their removal does not change the 6.3 run.
- UnitySpringJointAnimatorTests.cs: both kept (only coverage of the spring joint animator).
