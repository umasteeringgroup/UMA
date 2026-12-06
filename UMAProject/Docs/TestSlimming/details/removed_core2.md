# Result: slice core2 (UMA_Core_Editor_Tests, part 2)

## Counts (after pass 2)
- Slice before: **789** test cases (inventory). 60 of them are in the four do-not-touch files, which are counted at full size.
- Pass 1 removed 233 cases. Pass 2 removed 195 more by editing files. After that the lead restored one test and kept one file I had listed for deletion (see "Restored/kept by lead" below), adding 2 back.
- Slice after: **362**, which is 45.9% of the original and a 54% cut. That is 302 cases in the files I edited plus 60 in the do-not-touch files.
- How the counts were made: one per `[Test]`/`[UnityTest]`/`[TestCaseSource]`, and one per `[TestCase]` row (`C:\Users\jaimi\AppData\Local\Temp\claude\c1b3bd35b580e7aa\93e3296b-03a7-432c-a12f-614589899c5b\scratchpad\core2\count.py` and `methods.py`).
- Checks:
  - `git diff --numstat`: every edited file shows only removed lines, plus one-line changes where a removed `[TestCase]` shared a line with a kept row.
  - Brace balance: unchanged in every file. UMAPackageReadinessTests.cs looks unbalanced at HEAD only because a string inside the removed `#if false` block contains a brace.

Per file, original -> after pass 2:
ChainJiggle 17->7, CharacterPreparation 13->6, ClothCombiner 12->3, ClothingConformer 4->2, ContentInstallerFile 8->3,
ContentSceneUpgrade 4->2, ConvertedTextureReadability 7->2, CrowdPreparation 10->5, DnaInstanceSave 5->2, DnaOverrideSlot 8->3,
EditorKeepTicking 7->2, FaceAddOnConsistency 4->1, FaceNormalMapContent 16->2, GeneratedResourceCache 7->3, GeneratorMultiStep 32->12,
GeneratorProAtlasValidation 2->1, GeneratorRuntimeStatistics 2->1, GpuTextureCompression 27->10, HairControl 25->13, HairRootToTip 7->3,
IncrementalMeshCombinerBaseline 2->1, IncrementalMeshCombinerPhase5 9->6, JobifiedMeshCombiner 23->11, LegacyContentConverter 9->4,
LegacyDnaRebuild 10->4, LegacyRecipeRaceMap 6->3, MarkdownViewer 8->2, MaterialInspector 19->5, MaterialParameter 2->1,
MaterialPreviewSync 7->3, MaterialTextureChannelLayout 8->3, MatureFaceContent 10->3, MeshHideAutoGenerator 9->4, MeshHideMaskCombine 13->7,
MeshModifierSlotKey 4->2, MeshPreparation 57->21, MultiStepMeshCombinerContract 8->4, NormalRepair 15->12 (incl. lead restore), PackageReadiness 26->12,
PluginDocumentation 8->3, PluginInstallAll 17->5, PluginPackageBuilder 31->13, PluginPackageDownload 17->9, PluginPackageFiles 8->2,
PluginPackageRemoval 36->14, PluginPackageValidation 13->4, PluginReinstall 18->9, Preset 32->12, PrivateMeshReuse 16->8,
ProjectDefaults 9->4, RaceTPoseEditor 20->9, RandomAvatarPool 25->12, RealisticSkinSSS 7->2,
ContentPackage 5->0 (deleted by the lead).
Unchanged: HairCardsTestsLocation 1 (kept by lead), CombinedBlendShape 1, DocumentationSort 1, PhysicsAvatarRendererBounds 1, RaceSmoke 1, PluginRecipeHost/PluginTests (no tests),
and the four do-not-touch files (60).

## DELETE FILE
- `Assets/UMA/Core/Editor/Tests/UMAContentPackageTests.cs` (and its .meta). 5 cases, category 1 (obsolete). The whole file sits inside
  `#if false`, so it never compiles or runs. Used elsewhere: none. The lead has already deleted it.

## Restored/kept by lead
- UMANormalRepairTests.cs :: ToleranceCrossesHashCellBoundariesButRejectsDistantPoints. I cut it in pass 2; the lead restored it because battle-buddy grouping is a hard project rule. +1 case.
- UMAHairCardsTestsLocationTests.cs: I listed this file for deletion in pass 2. The lead is not deleting it, because it tests IsCompanionPath and OwnsPluginPath, which is real installer behaviour. +1 case.

## REMOVED (pass 1)

### 1. Obsolete / disabled
- UMAPackageReadinessTests.cs :: the whole `#if false // URP/HDRP installer-package tests are disabled...` block: `SrpInstallerArchivesAreValidAndPipelineSplit` and `ShippedWelcomeScenesBelongToBothSrpArchives`. They never compiled, but the inventory counted them. The two smaller `#if false` blocks inside method bodies were left alone.

### 2. Constants, defaults, getters, existence checks
- UMAGpuTextureCompressionTests.cs :: SwitchIsOffByDefaultEverywhere: a default value check.
- UMAGpuTextureCompressionTests.cs :: SwitchIsPartOfTheQualityConfiguration: field capture and copy plumbing.
- UMAHairControlTests.cs :: NewSlotsAreNotHairControlReady: default field values.
- UMAHairControlTests.cs :: TheHairShadersHaveAHairControlSourceThatStartsAsFromSlot: a shader property's default and attribute string.
- UMARealisticSkinSSSTests.cs :: EveryRealisticSkinInputExistsWithTheSameTypeAndDefault: property existence, type and default.
- UMAEditorKeepTickingTests.cs :: UnityProvidesSignalTick: only reports Inconclusive.
- UMAPackageReadinessTests.cs :: PackageManifestIsAtTheResolvedRoot: a file-exists check.
- UMAPackageReadinessTests.cs :: SettingsResolutionUsesInMemoryCache: a singleton getter.
- UMAPackageReadinessTests.cs :: LegacySrpPathsResolveThroughProjectOverride: compares two path functions for one constant.
- UMAMultiStepMeshCombinerContractTests.cs :: StepResultsExposeContinuationAndTerminalSemantics: enum and property semantics.
- UMAJobifiedMeshCombinerTests.cs :: CombineInstanceDefaultsToManagedModifierBehavior: a default value.
- UMAPluginPackageValidationTests.cs :: OnlyPluginsCanBeValidated: an argument guard.

### 3. Restates the implementation
- UMAJobifiedMeshCombinerTests.cs :: InterleavedVertexStructsMatchDeclaredMeshStreams: mirrors the struct layout.
- UMAEditorKeepTickingTests.cs :: NoInstallWorkMeansNoTicking: repeats the IsInstallWorkActive formula.
- UMARealisticSkinSSSTests.cs :: LookupValuesAreLambertWithoutScatteringAndConserveEnergyWithIt: recomputes the lookup formula.
- UMAMaterialTextureChannelLayoutTests.cs :: AutomaticStandaloneOcclusionUsesGreenComponent: mirrors the layout table.
- UMAMaterialTextureChannelLayoutTests.cs :: AutomaticHdrpDetailMapRetainsSplitDetailMeanings: mirrors the layout table.
- UMAHairRootToTipTests.cs :: ColorsAreGreyFromBlackToWhiteAndKeepAlpha: a value-to-grey conversion.
- UMALegacyContentConverterTests.cs :: EyesMouthLashesBrowsAndHairAreNotBodySlots: repeats a name list.
- UMAMeshPreparationTests.cs :: ZeroDetectionIsExactAndRejectsNonfiniteValues: a helper predicate, also covered by PreparationStripsOnlyZeroOptionalChannelsAndRoundTrips.

### 4. Duplicates and near-duplicates
- UMACharacterPreparationTests.cs :: MergeMatchingOverlaysSharesOneListPerMaterialOnManySlots, MergeSlotMergesAChangedListAfterItsSlotIsRemoved: covered by the 1000-seed MergeSlotSharesListsAsAFullPassAfterEveryMergeWould fuzz, which includes removals.
- UMACharacterPreparationTests.cs :: OverlayListAndColorAlwaysMatchThemselves, OverlayMatchingPreservesEmptyAndAsymmetricInvalidEntryBehavior: operator and null-quirk trivia next to OverlayMatchingPreservesOrderColorIdentityAndLiveChanges.
- UMAConvertedTextureReadabilityTests.cs :: ReadableAtlasCpuPixelsMatchTheGpuTexture(both rows): covered by RebuildSwitchesBetweenReadableAndGpuOnly.
- UMAConvertedTextureReadabilityTests.cs :: ReadableAndGpuOnlyAtlasesAreNotShared: covered by the same switch test and by the GPU-compression "not shared" test.
- UMADnaInstanceSaveTests.cs :: SaveDoesNotChangeTheLiveInstances: implied by SaveIsTheSameWithOrWithoutAGroup.
- UMADnaInstanceSaveTests.cs :: EmptyAndMissingCollectionsSaveWithoutThrowing: no-throw only.
- UMAEditorKeepTickingTests.cs :: WorkingSignalTickIsCalledEachTime: the other half of ThrowingSignalTickIsDroppedAfterTheFirstFailure.
- UMAGeneratorMultiStepTests.cs :: ExistingCombinerStillCompletesSynchronouslyInOneWorkCall: duplicates the contract test ExistingSynchronousMeshCombinerContractIsUnchanged.
- UMAGeneratorMultiStepTests.cs :: ZeroBudgetRunsImmediatelyUntilCompletion: the contract test ZeroAndDefaultTimeSlicesAreUnlimited covers it.
- UMAGeneratorMultiStepTests.cs :: ResetStatisticsClearsIncrementalAndStageMetrics: duplicates UMAGeneratorRuntimeStatisticsTests.ResetStatisticsRemovesPreviouslyRecordedAtomicSteps.
- UMAJobifiedMeshCombinerTests.cs :: DerivedDeltaAdjustmentRetainsManagedFallback, DerivedDeltaCollectionRetainsManagedFallback: same fallback path as OrderDependentModifierStackRetainsManagedFallback.
- UMAHairControlTests.cs :: ASlotThatIsNotReadyGetsNoTurn: covered by SlotValuesReachTheShaderOnlyForSlotsMarkedReady.
- UMAHairControlTests.cs :: SettingTheCharacterToANewRotationIsNotATurnOfTheHair: the twin of MovingTheCharacterToAnotherPlaceIsNotAMovementOfTheHair.
- UMAHairControlTests.cs :: DisablingTakesTheSwayOffTheRenderer: near-duplicate of DisablingRemovesTheCenterAndKeepsValuesOtherCodePutOnTheRenderer.
- UMAHairControlTests.cs :: ACharacterThatIsNotAUmaDoesNotSway: a trivial guard.
- UMAPackageReadinessTests.cs :: Uma2ContentUsesAnExplicitAssemblyWhenInstalled: covered by EveryUmaScriptBelongsToAnExplicitAssembly.
- UMAPackageReadinessTests.cs :: OptionalPackageNamespacesStayInsideTheirIntegrationBoundaries: overlaps OptionalPackageReferencesAreConfinedToConstrainedAssemblies.
- UMAPluginInstallAllTests.cs :: CompletedBatchSkipsAlreadyInstalledRemainingPackages: duplicates BatchSkipsInstalledPackages...
- UMAPluginInstallAllTests.cs :: WholeBatchApprovalSurvivesReloadAndOnlyAppliesToCurrentPackage: duplicates ReinstallProcessesEveryInstalledPackageWithOneApprovalAcrossReloads.
- UMAPluginInstallAllTests.cs :: ReportDistinguishesNewInstallsFromAlreadyInstalledPackagesAfterReload: ReportRetainsFailedPackage... is kept.
- UMAPluginPackageBuilderTests.cs :: RebuildReplacesArchiveWithAnotherValidPackage: covered by PublishingReplacesExistingArchive...
- UMAPluginPackageRemovalTests.cs :: AllPluginsBatchAcceptsAbsentPluginsAndRemainingOrphanCompanions: the twin of BatchAcceptsAbsentCompanionsAndSingleCompanionRemoval.
- UMAPluginPackageValidationTests.cs :: ReportListsEveryDifferenceAndExtraFile, ManyFilesKeepManifestOrderAndFindEveryChange: covered by EachKindOfChangeIsReportedOnce and ExtraFilesAreListed...
- UMARealisticSkinSSSTests.cs :: SwitchingAMaterialToTheSSSShaderKeepsItsInputs: near-duplicate of SSSCopyPreservesInputsWithoutChangingSource.
- UMALegacyRecipeRaceMapTests.cs :: SameRaceListedTwiceIsNotAmbiguous: a trivial dedupe beside TwoRacesCrossCompatibleWithEachOtherAreAmbiguous.
- UMAContentInstallerFileTests.cs :: RollbackReplacesDifferentBytesEvenWhenLengthMatches: a byte-compare detail covered by the other rollback tests.
- UMACrowdPreparationTests.cs :: LegacyPackedDataRetainsIndependentLoadBehavior: a one-line legacy branch.

### 5. TestCase rows that add no branch
- UMAClothCombinerTests.cs :: SlotCoefficientsMakeClothAndRendererAssetOnlyTunesIt("DefaultMeshAPI"/"Jobified"/"Incremental", false): renderer-asset tuning runs after the combine. Every combiner keeps its `true` row; DefaultLegacy keeps both rows.
- UMAClothCombinerTests.cs :: ClothPropertiesWithoutSlotCoefficientsAddNoCloth("DefaultMeshAPI"), ("Jobified").
- UMAContentInstallerFileTests.cs :: RollbackRestoresPathsWhoseFileOrDirectoryTypeChanged(false).
- UMAConvertedTextureReadabilityTests.cs :: ConvertedAtlasDropsItsCpuCopyByDefaultAndKeepsItsPixels(false): the async row is kept.
- UMAFaceNormalMapContentTests.cs :: FaceWithReliefHasItsOwnNormalMap: removed Aged_U2, Adult_M, Scar3_U, Scar4_U, TeenFace_1, TeenFace_2. Kept Aged_U and Scar_M.
- UMAFaceNormalMapContentTests.cs :: FaceWithPigmentOrMakeupOnlyKeepsTheBodyNormalMap: removed DetailedFace, Adult_F, Freckled_More_U, LightMakeup2_F, MoreMakeup_F, MoreMakeup2_F. Kept Freckled_Light_U and LightMakeup_F.
- UMAGeneratorMultiStepTests.cs :: NormalsPromotedMeshRebuildPreservesVisibleMaterials("characterBegun"), ("preprocess").
- UMAGeneratorMultiStepTests.cs :: NormalsUseFinalBlendshapeWeightsBeforeDiscardingCpuData(false, true), (true, false).
- UMAGeneratorMultiStepTests.cs :: DeferredNormalsHandleRestartCancellationAndFailure("failure", false).
- UMAGeneratorMultiStepTests.cs :: BuildWithoutABodyUpdateStillAppliesRendererOnlyDNA(false).
- UMAGpuTextureCompressionTests.cs :: EveryMipLevelIsEncodedFromItsOwnSourceLevel(DXT1, false).
- UMAGpuTextureCompressionTests.cs :: ReadbackMatchesTheDirectCopyAndHonoursReadability(false).
- UMAGpuTextureCompressionTests.cs :: Etc2BlocksDecodeToTheSource(RGB_ETC2, false).
- UMAGpuTextureCompressionTests.cs :: GeneratedAtlasIsCompressedThroughEveryRoute(DirectCopy, true), (Readback, false).
- UMAGpuTextureCompressionTests.cs :: ReadableSettingKeepsTheCompressedDataOnTheCpu(true).
- UMAGpuTextureCompressionTests.cs :: MipLevelsAreCompressedWhenTheGeneratorMakesThem(Readback, false).
- UMAGpuTextureCompressionTests.cs :: SharedAtlasWithoutCpuCopyCanBeMadeUnique(false).
- UMAIncrementalMeshCombinerPhase5Tests.cs :: MultipleRenderersAtlasSecondPassClothAndEmptyRendererCommitCorrectly(false).
- UMAJobifiedMeshCombinerTests.cs :: ChunkedBoneRemapPreservesVariableInfluencesAndDuplicateBindPoses(false).
- UMAJobifiedMeshCombinerTests.cs :: AtlasUVRemapWaitsForBoundsJobAndCompletes(3): the 4000-vertex row is kept.
- UMALegacyDnaRebuildTests.cs :: SpoilerChangesPreserveWheelSizeAndSkeletonBaseline("MeshAPI"), ("Jobified").
- UMALegacyDnaRebuildTests.cs :: ClearingAnExternalSkeletonRespectsItsRendererOwner(true).
- UMAMaterialInspectorTests.cs :: ChannelTypesOfGeneratedTextureMaterialsAreLeftAlone(NoAtlas).
- UMAMaterialInspectorTests.cs :: SecondPassFieldsSupportGeneratedAndExistingTextures(UseExistingTextures, true), (NoAtlas, true).
- UMAMaterialInspectorTests.cs :: MaterialTypeChangesPreserveThePassPairForSupportedModes(UET->NoAtlas), (Atlas->NoAtlas), (NoAtlas->UseExistingMaterial).
- UMAMatureFaceContentTests.cs :: OverlayHasItsOwnAlbedoAndNormalMapAndUsesTheFaceMask(2), (3).
- UMAMatureFaceContentTests.cs :: SkinChangesFadeOutBeforeTheEdgeOfTheFaceMask(2).
- UMAMatureFaceContentTests.cs :: RecipeAppliesTheOverlayInTheFaceSlotAndIsInTheLibrary(2), (3).
- UMAMeshHideMaskCombineTests.cs :: ARebuildAtALowerLODHidesTheTrianglesItCopies(false, true), (true, false).
- UMAMeshHideMaskCombineTests.cs :: UMASimpleLODPutsItsLevelBackAfterARebuildWithoutAskingForAnother(true).
- UMAMeshPreparationTests.cs :: SourceEditsInvalidatePreparationAndChangeFingerprint: removed tangents, colors, uv2, uv3, uv4, legacyweights, rootname, bindposes, shapename, frameweight, shapenormal, shapetangent. Kept positions, normals, uv, weights, hierarchy, shape, topology, lod, cloth and bonehash.
- UMAMeshPreparationTests.cs :: EveryCombinerBakesSignedBlendshapeWeights(0.5,100,5), (-1.5,100,-15), (-1,-100,10), (0.5,-100,-5). Kept the -/0/+/>1 and negative-frame rows.
- UMAMeshPreparationTests.cs :: MutationMethodsInvalidateEvenThroughAliases("MirrorV"), ("MirrorUV").
- UMAMeshPreparationTests.cs :: AutomaticAndPersistedBakesMatchAllChannelsAndPreservePreviousFrame(false).
- UMAMeshPreparationTests.cs :: SavingAutomaticallyConvertedSlotPersistsCurrentFormat(false).
- UMAMultiStepMeshCombinerContractTests.cs :: TimeSliceRejectsInvalidBudgets(double.PositiveInfinity).
- UMANormalRepairTests.cs :: CopyCanUseEitherSlot(1).
- UMAPluginDocumentationTests.cs :: InvalidDocumentationRootIsRejected("/Assets/UMA/Docs").
- UMAPluginInstallAllTests.cs :: CancelledOrFailedPackageStopsBeforeAnyFurtherInstallPrompt(Unmanaged).
- UMAPluginInstallAllTests.cs :: RestoredStatusArraysAreResizedWithoutLosingCompletedResults(1).
- UMAPluginInstallAllTests.cs :: FinishMalformedBatchStopsUpdatesAndQueuesOneReport(1).
- UMAPluginPackageBuilderTests.cs :: PackageVersionPreservesUMAReleaseAndProducesSemanticVersion("UMA 3.1f12"), ("3.1.2"), ("3.2a1").
- UMAPluginPackageBuilderTests.cs :: PackageVersionRejectsMissingOrIncompleteRelease("UMA NextGen").
- UMAPluginPackageBuilderTests.cs :: NewPackagesValidateAndHaveDisjointOwnership(HairCardsTests), (DismembermentExamples), (DismembermentTests).
- UMAPluginPackageBuilderTests.cs :: PublishingReplacesExistingArchiveIncludingReadOnlyBuildOutput(false): the read-only row is kept.
- UMAPluginPackageBuilderTests.cs :: BatchCancellationKeepsCompletedResultsAndListsRemainingPackages(false).
- UMAPluginPackageDownloadTests.cs :: ReleaseAndPackageVersionsRemainDistinct("3.1f12").
- UMAPluginPackageDownloadTests.cs :: InvalidVersionCannotSelectAFallbackReleaseOrEscapeCache(""), ("3.1f").
- UMAPluginPackageFilesTests.cs :: DefaultDiscoveryContinuesWithoutAUsableRememberedDirectory(""), ("\t").
- UMAPluginPackageRemovalTests.cs :: RemoveAllOrdersInstalledCompanionsBeforeTheirParent(OverlayPainter), (Dismemberment).
- UMAPluginPackageRemovalTests.cs :: SelectedPolicyRemovesOwnedFilesAndAlwaysPreservesUnownedFiles(true, importer/missing-meta/orphan-meta). With removeModified=true everything owned is removed, as in the (true, unchanged) row.
- UMAPluginPackageRemovalTests.cs :: EmptyFolderCleanupPrunesParentsAndPreservesContentAndCompanions("orphan-meta"): same path as "user-file".
- UMAPluginPackageRemovalTests.cs :: InvalidAllPluginsBatchIsRejectedBeforeAnyPackageIsRemoved("plugin-out-of-order"), ("duplicate-package"), ("missing-bulk-flag").
- UMAPluginPackageRemovalTests.cs :: InvalidBatchIsRejectedBeforeAnyPackageIsRemoved("duplicate-child"), ("invalid-cursor").
- UMAPluginReinstallTests.cs :: RebuiltContentMatchingLocalEditsIsNotAConflict(true).
- UMAPluginReinstallTests.cs :: EditsAfterBuildingStillRequireConflictProtection(true).
- UMAPluginReinstallTests.cs :: ReplacementOptionControlsExtraFilesAndPreservesNestedCompanions(HairCards, true), (Uma3, false).
- UMAPresetTests.cs :: ScreenshotFramingPreservesImageCoordinatesAcrossResolutionAndAvatarMovement: removed (false,3200,1800), (false,600,1200), (false,1000,1000), (true,800,450), (true,3200,1800). Kept landscape, portrait and square.
- UMAPresetTests.cs :: IconSelectionIsSquareInEveryDirection: removed (-80,25), (25,-80), (0,80), (-80,0). Kept (80,25), (-25,-80) and (0,0).
- UMAPresetTests.cs :: LegacyConversionRejectsUnrecognizedFiles("{}").
- UMAPrivateMeshReuseTests.cs :: AnyChangeToWhatGoesIntoTheMeshCombinesAgain("source mesh replaced"), ("generated mesh replaced"), ("expand along normal"), ("lod level").
- UMAProjectDefaultsTests.cs :: HairPresetsKeepOnlyAlphaClipAndRestoreBothPipelineAssignments(true, false), (false, true).
- UMARaceTPoseEditorTests.cs :: PreviewKeepsGeneratedAtlasAfterSourceReleasesIt(false).
- UMARaceTPoseEditorTests.cs :: InvalidDonorLeavesDraftAndAssetsUntouchedAndDisposesItsCopy("unrelated"), ("duplicate").
- UMARandomAvatarPoolTests.cs :: UnlimitedRandomizesEveryCharacterWithoutSavingSetups(-1).
- UMARandomAvatarPoolTests.cs :: RemainingCharactersUseOnlyTheFirstSetups(1).
- UMARandomAvatarPoolTests.cs :: SelectiveRandomizationPreservesUncheckedCategories(false, false, false, true).
- UMARandomAvatarPoolTests.cs :: SelectiveNewDNAUpdatesTheLiveCollection(false).
- UMARandomAvatarPoolTests.cs :: CharacterRerollUpdatesLiveDnaForNewDnaRace(false).

### 6. One-off regressions for trivial code
- UMAContentSceneUpgradeTests.cs :: EmptySceneIsRejected.
- UMAContentInstallerFileTests.cs :: AssetEditingResumesAfterFileOperationThrows.
- UMACrowdPreparationTests.cs :: RuntimeOnlyPropertyWithNoArrayKeepsLegacyUnpackBehavior.
- UMACrowdPreparationTests.cs :: CustomPackedLoadOverrideIsNotBypassedByPreparation.
- UMAGeneratedResourceCacheTests.cs :: ExactKeysCopyTheirDescriptionAndSeparateKindsAndInputs.
- UMAGeneratedResourceCacheTests.cs :: OnlyBuilderCanPublishAndReleasedHandlesCannotPublish.
- UMAPluginInstallAllTests.cs :: FreshConfirmedBatchCanStartAfterItsFirstSerialization.
- UMAPluginPackageBuilderTests.cs :: EmptyBatchReportsNoInstalledSources.
- UMAPresetTests.cs :: CameraCompletionCopiesImageBeforeSceneViewClearsIt.
- UMAPresetTests.cs :: SaveFolderPersistsAndDeletedFoldersFallBackToAssets.
- UMARandomAvatarPoolTests.cs :: ExistingAvatarStartupRegistersOnceAndUnsubscribesBeforeReroll.
- UMAPackageReadinessTests.cs :: SliderSampleRandomAvatarCreatesItsAnimatorController, ChallengerLocomotionUsesChallengerAnimations: checks on one sample's content.

### 7. Narrow UI / editor-window plumbing, and the weakest remaining tests
- UMADnaOverrideSlotTests.cs :: InspectorBindsThreeReorderableCollapsibleListsAndSupportsUndo, ReferenceCharacterSurvivesInspectorRecreationBetweenAdditions (both UnityTest).
- UMAGeneratorMultiStepTests.cs :: IncrementalCombinerIsExposedByEditorSwitcherWorkflows, ToolbarUsesGeneratorParmsWhenSceneGeneratorIsMissing.
- UMAGeneratorMultiStepTests.cs :: AtomicStepOverrunIsRecorded, GeneratorOverrideCapturesAppliesAndRestoresMultiStepBudget: statistics and override plumbing.
- UMAMarkdownViewerTests.cs :: ClickPresentationAppliesBounceSizeOnlyToClickedLink, HoverPresentationHighlightsAndUnderlinesOnlyHoveredLink, MarkdownBackslashEscapeStillRemovesEscapablePrefix, PlainWindowsPathPreservesBackslashSeparators.
- UMAMaterialInspectorTests.cs :: MissingOrDestroyedTargetsDoNotOpenWindowsOrChangeSelection, InvalidQueuedTargetsAreConsumedWithoutOpeningWindowsOnLaterUpdates, ClosingInspectorCancelsPendingRequests.
- UMAMaterialPreviewSyncTests.cs :: ChangingTheShaderOnlyRecords.
- UMAMeshHideAutoGeneratorTests.cs :: TheOverlayShowsWhatIsHiddenAndTheBrushCorrectsIt: Scene-view overlay and brush UI, 124 lines.
- UMARaceTPoseEditorTests.cs :: RotationToolSelectsBoneImmediatelyAndExitsIK (2 rows), TemporaryInspectorDoesNotUseNormalCharacterRebuildLifecycle.
- UMALegacyContentConverterTests.cs :: OptionsTurnEachEditOff.
- UMAPluginPackageValidationTests.cs :: ProgressRunsFromZeroTowardsOne, CancellingStopsWithoutAResult.
- UMAFaceAddOnConsistencyTests.cs :: FaceDisplayNamesAreUnique.
- UMAChainJiggleTests.cs :: SettingUpAgainWhileSwingingKeepsTheAuthoredPose, TiltingTheParentLetsGravityPullTheChainDown, StifferSettingsSwingLess, LeafBoneGetsAVirtualTipSoItCanRotate, BlendWeightFadesBetweenAuthoredAndSimulatedPose, TeleportCarriesTheChainWithoutWhipping. Kept: rest pose, lag and settle, no stretch, frame-rate independence, zero-length bones, colliders, broken frames, pose written by others, multi-character, slot removal, excluded races.

## REMOVED (pass 2)
The pass 2 rule: keep one representative test per distinct behaviour, preferably the deepest one, and drop siblings that check the same behaviour on other inputs, rows or fields. Every entry here is marked (pass 2).

### 4. Duplicate behaviour or sibling tests (pass 2)
- UMAChainJiggleTests.cs :: AuthoredShapeHoldsStillWhenNothingMoves, PoseWrittenByAnythingElseBecomesTheNewAuthoredPose, BoneWithNoLengthStaysOnItsParentWhichSwingsForBoth, OneAnimatorAssetDrivesSeveralCharactersIndependently (pass 2). Kept: lag/settle, no stretch, frame-rate independence, colliders, broken frames, slot removal, excluded races.
- UMACharacterPreparationTests.cs :: CompleteDnaDoesNotLoadDefaultsButMissingDnaResolvesThemOncePerPass, LegacyModifiersKeepTheLastExactNameAcrossBlocksAndReadCurrentValues (legacy DNA), MergeMatchingOverlaysGivesThePairwiseResult (covered by the MergeSlot full-pass fuzz) (pass 2).
- UMAClothingConformerTests.cs :: ClosestPointReturnsTriangleEdgeForOutsidePoint, CollisionSideFollowsTheOriginalClothingSideOfAnInwardNormal (pass 2). Kept: the mapping round-trip and the weld groups test.
- UMAContentInstallerFileTests.cs :: MissingBackupDoesNotDeleteInstalledFiles, RollbackRestoresPathsWhoseFileOrDirectoryTypeChanged (pass 2).
- UMAContentSceneUpgradeTests.cs :: OtherAssetsAndUnknownImportTimesKeepTheStrictCheck (pass 2).
- UMAConvertedTextureReadabilityTests.cs :: ConvertedAtlasDropsItsCpuCopyByDefaultAndKeepsItsPixels (pass 2): RebuildSwitchesBetweenReadableAndGpuOnly covers the same path.
- UMACrowdPreparationTests.cs :: DirectStringEditsAndSetBytesInvalidatePreparation (pass 2).
- UMADnaInstanceSaveTests.cs :: SaveIsTheSameWithOrWithoutAGroup (pass 2): GroupInTextFromAnOlderVersionIsDroppedOnLoad is kept.
- UMADnaOverrideSlotTests.cs :: EventDispatchSkipsSuppressedAndMissingSlots, ExampleSlotHasPersistentHandlersOnItsSettingsPrefab (pass 2).
- UMAEditorKeepTickingTests.cs :: MissingOrChangedSignalTickResolvesToNothing, SrpImportResumeIsScheduledOnEditorUpdateNotDelayCall (pass 2).
- UMAFaceAddOnConsistencyTests.cs :: EveryFaceUsesTheSharedSkinColor, EveryFaceHasAThumbnailForEachRaceItFits (pass 2).
- UMAGeneratedResourceCacheTests.cs :: AbandonedBuildLeavesNoEntryAndCanBeRetried, InvalidatingAnEntryKeepsExistingOwnersAlive... (pass 2).
- UMAGeneratorMultiStepTests.cs :: InterFrameDelayDoesNotBlockAnActiveMultiStepOperation, WaitingForAsyncAlwaysYieldsEvenWithTimeRemaining, CancellingStaleOperationWaitsForOutstandingWorkBeforeDispose, NormalsPromotedMeshRebuildPreservesVisibleMaterials (pass 2).
- UMAGeneratorProAtlasValidationTests.cs :: UpdateUvUsesIdentityFallbackForEmptyGeneratedMaterial (pass 2).
- UMAGeneratorRuntimeStatisticsTests.cs :: ResetStatisticsRemovesPreviouslyRecordedAtomicSteps (pass 2).
- UMAGpuTextureCompressionTests.cs :: EveryMipLevelIsEncodedFromItsOwnSourceLevel, ReadbackMatchesTheDirectCopyAndHonoursReadability, SizesThatAreNotWholeBlocksAreRejected, AtlasSizeIsRoundedUpToWholeBlocks, CompressedAndUncompressedAtlasesAreNotShared (pass 2). The end-to-end generator routes are kept.
- UMAHairControlTests.cs :: AWindZoneInTheSceneLeansTheHair, MovingTheCharacterToAnotherPlaceIsNotAMovementOfTheHair, AnUnpreparedSlotInTheSameSubmeshStopsTheSwayAndWarnsOnce, ASlotWhoseStrandsCannotBeMeasuredDoesNotSwayAndWarns, TheStrandsAreMeasuredFromTheSourceTheMaterialChose, BothPassesOfTwoPassHairUseOneHairControlSource (pass 2).
- UMAHairRootToTipTests.cs :: TheFloorIsAHeadSurfaceWithDistancesNegativeBelowIt, MarksInsideACardClampBeforeTheRootAndPastTheTip, FromRootsGivesTheWholeRootEdgeZeroAndTheTipOne (pass 2).
- UMAIncrementalMeshCombinerBaselineTests.cs :: ManagedAndMeshDataPathsMatchMultipleSlotsAndTriangleMasks (pass 2): the all-channels parity test is kept.
- UMAIncrementalMeshCombinerPhase5Tests.cs :: NonFiniteAtlasTransformReportsActionableSourceData (diagnostics), AssemblyReloadCleanupDisposesOperationAtSkinningStage (pass 2).
- UMAJobifiedMeshCombinerTests.cs :: EmptyCustomCollectionCannotHideAlongsideValidDeltas, SourceValidationRejectsMismatchedVertexChannelsBeforeNativeAllocation, FallbackTangentIsNormalizedAndOrthogonal, ExplicitlyEmptyInternalLodDoesNotFallBackToBaseTriangles, AtlasUVRemapWaitsForBoundsJobAndCompletes, EmptyRendererCleanupRemovesPreviousMeshState (pass 2).
- UMALegacyContentConverterTests.cs :: ASurfaceFacingAwayCountsAsFurther, APreviewChangesNothing, AWardrobeSlotTheNewRaceLacksIsReported (pass 2).
- UMALegacyDnaRebuildTests.cs :: DestroyedExternalReferencesStillInvalidateTheExternalSkeleton (pass 2; legacy DNA is maintenance-only).
- UMALegacyRecipeRaceMapTests.cs :: SharedLegacyRigWithNoBaseRaceIsLeftOutAndReported, RacesWithoutLegacyRigOrWithTheirOwnNameAsSourceAreIgnored (pass 2).
- UMAMaterialInspectorTests.cs :: ChannelTypesOfGeneratedTextureMaterialsAreLeftAlone, UseExistingTexturesChannelsBuiltInCodeBecomeTintedTexture (pass 2).
- UMAMaterialPreviewSyncTests.cs :: PassSetupPropertiesAreNotCopied, APropertyTheSecondPassDoesNotHaveIsSkipped, AToggleCarriesItsKeyword (pass 2).
- UMAMaterialTextureChannelLayoutTests.cs :: AutomaticNormalLayoutUsesChannelTypeWithoutPropertyHeuristic, KnownDataPropertyWinsOverAMistypedNormalMapChannel, BaseAlphaCanDescribeOpacityAndSmoothnessTogether (pass 2). Kept: mask map, metallic/gloss and custom layout.
- UMAMatureFaceContentTests.cs :: FacesHaveSkinOfTheirOwn (pass 2).
- UMAMeshHideAutoGeneratorTests.cs :: ClothingFurtherAwayThanTheOutwardDistanceDoesNotCount, ASurfaceFacingTheSkinIsNotClothingLyingOverIt, SkinPokingThroughClothingIsFoundByTheInwardRay, PaintedMarksAreAppliedOverComputedFlags (pass 2). Kept: the three-strategy test, the jacket end-to-end test and painted-marks regeneration.
- UMAMeshHideMaskCombineTests.cs :: AJobifiedRebuildAtALowerLODHidesThatLODsTriangles, ABuildWithInternalMeshLODOffIsAlwaysLOD0 (pass 2).
- UMAMeshModifierSlotKeyTests.cs :: LegacyAssetNameKeyReachesTheLogicalSlot, KeysForOtherSlotsDoNotMatch (pass 2).
- UMAMeshPreparationTests.cs :: NullableSerializedSourceFieldsDoNotRequireAnotherConversion, InvalidLegacyWeightsDoNotPreventSavingAnOldSlot, NewGeneratedBuffersDoNotInvalidateExistingSources, PreparedFingerprintsDoNotChangeExactReuseEquality, AutomaticConversionDoesNotDirtyLoadedSlot (pass 2).
- UMAMultiStepMeshCombinerContractTests.cs :: ZeroAndDefaultTimeSlicesAreUnlimited (pass 2).
- UMANormalRepairTests.cs :: CopyCanUseEitherSlot, ScanCanCancelAndStaleDataCannotApply (pass 2). The battle-buddy averaging, seam, junction, tangent and blendshape tests are kept. (ToleranceCrosses... was cut here too, but the lead restored it; see "Restored/kept by lead".)
- UMAPackageReadinessTests.cs :: LegacySettingsPreserveActiveValuesWithoutOverridingBuildSymbols, MutableUmaDataAlwaysLivesBelowAssets (EditableContent... is kept), RandomCharacterSampleUsesDedicatedWalkerPrefab, Uma2SampleScenesUseOnlyLegacyUma3AndSharedUmaAssetsWhenInstalled (the Uma3 one is kept), InputActionsDoNotGenerateWrappersIntoConsumerProjects (pass 2).
- UMAPluginDocumentationTests.cs :: ImportRegistersDocumentationAutomatically, DeletedDescriptorRemovesMetadata, InvalidDocumentationRootIsRejected (pass 2).
- UMAPluginInstallAllTests.cs :: UnconfirmedLegacyBatchDoesNotSuppressIndividualConfirmations, RestoredStatusArraysAreResizedWithoutLosingCompletedResults (2 rows), ReportRetainsFailedPackageFilenameAndUnattemptedCompanions (pass 2).
- UMAPluginPackageBuilderTests.cs :: DiscoveryReturnsNoPackageForMissingDirectoryOrWrongPlugin, PublishingRetriesBriefDestinationLocks, BatchCancellationKeepsCompletedResultsAndListsRemainingPackages, BuildReportNamesPackagesWhoseInstalledManifestWasNotUpdated (pass 2).
- UMAPluginPackageDownloadTests.cs :: ReleaseAndPackageVersionsRemainDistinct, FallbackIsTriedOnceWhenBothTagsAreMissing, DownloadValidationRejectsWrongPluginOrReleaseAndAcceptsCurrentArchive (pass 2). That last test is ignored unless a built archive is present.
- UMAPluginPackageRemovalTests.cs :: LegacySinglePackageJournalAndCompletedBatchRemainRecoverable (pass 2).
- UMAPluginPackageValidationTests.cs :: SameSizeEditIsFoundByItsHash, ContentAndMetaChangesOfOneFileCountAsOneDifferingItem, LockedFileIsReportedAsUnreadable, ValidationChangesNothingOnDisk (pass 2).
- UMAPluginReinstallTests.cs :: UnmovablePreviousBackupPreservesBothCompleteBackups (2 rows), IdenticalReinstallIgnoresEmptyFolderTreesAndTheirMetadata, UntrackedContentAndOrphanMetadataAreNotHiddenAsEmptyFolders (pass 2).
- UMAPresetTests.cs :: PopupSavePersistsSelectedValuesAndIcon (UI), LegacyConversionMigratesOriginalColorFields (pass 2).
- UMAPrivateMeshReuseTests.cs :: WithoutMeshReuseEveryBuildCombines, AMeshUploadedAsNotReadableIsCombinedAgain (pass 2).
- UMAProjectDefaultsTests.cs :: UnknownPipelinePairIsNotDiscardedAndTransparentAlphaClipIsNotChosen, HairDiscoveryChecksMaterialNamesAndBackupsWithoutIncludingClothing (pass 2).
- UMARaceTPoseEditorTests.cs :: CancelDisposesPreviewResourcesWithoutDestroyingSourceMeshOrMaterial, PreviewKeepsGeneratedAtlasAfterSourceReleasesIt, DraftRestoresAfterReloadWithoutApplyingSavedOffsetsTwice, CopiedDraftSurvivesReloadAndRepeatedCopyDoesNotAccumulate (pass 2; editor-window plumbing). The save, undo, copy and offset tests are kept.
- UMARandomAvatarPoolTests.cs :: UnlimitedRandomizesEveryCharacterWithoutSavingSetups, RepeatInitialSequenceRecreatesTheSamePoolAndSelections, MissingMatchingRaceLeavesExistingAppearanceIntact, V2MigrationCopiesSettingsAndPreservesForwardingReference, SelectiveNewDNAUpdatesTheLiveCollection, RandomizedWardrobePersistsRegularAndAdditiveDefaults (pass 2).
- UMARealisticSkinSSSTests.cs :: LookupTextureIsBoundToTheShaderAndImportedAsLinearData, ExampleKeepsUmaAtlasChannelsAndReferences (pass 2). Kept: the SSS copy test and the shader-compile test.
- UMAMarkdownViewerTests.cs :: LiteralAngleBracketsDoNotUseHtmlEntities, MultipleLinksReceiveDistinctRichTextTargets (pass 2; one window, two smoke tests kept).

### 5. Per-row / per-field / per-asset siblings (pass 2)
- UMAClothCombinerTests.cs :: SlotCoefficientsMakeClothAndRendererAssetOnlyTunesIt("DefaultLegacy", true), ("DefaultMeshAPI", true), ("Jobified", true); ClothPropertiesWithoutSlotCoefficientsAddNoCloth("Incremental") (pass 2). Kept: (DefaultLegacy, false), (Incremental, true) and the no-cloth test on DefaultLegacy.
- UMACrowdPreparationTests.cs :: SlicedSpawningIsolatesRandomStateAndDisposesOnCancelOrFailure(false) (pass 2).
- UMADnaOverrideSlotTests.cs :: DcaRecipePreparedRunsAfterPredefinedAndRestoredDnaBeforeModifierConfiguration(false) (pass 2).
- UMAFaceNormalMapContentTests.cs :: FaceWithReliefHasItsOwnNormalMap("Scar_M"), FaceWithPigmentOrMakeupOnlyKeepsTheBodyNormalMap("LightMakeup_F") (pass 2). One face per kind is kept.
- UMAGeneratorMultiStepTests.cs :: NormalsUseFinalBlendshapeWeightsBeforeDiscardingCpuData(false, false) (kept: true, true); DeferredNormalsHandleRestartCancellationAndFailure("restart", true), ("cancel", true) (kept: failure) (pass 2).
- UMAGpuTextureCompressionTests.cs :: GeneratedAtlasIsCompressedThroughEveryRoute(DirectCopy, false), MipLevelsAreCompressedWhenTheGeneratorMakesThem(DirectCopy, false) (pass 2). The Readback-async rows are kept.
- UMALegacyDnaRebuildTests.cs :: SpoilerChangesPreserveWheelSizeAndSkeletonBaseline("Incremental"), ("BoneBaking") (pass 2). "Default" is kept.
- UMAMaterialInspectorTests.cs :: SecondPassFieldsSupportGeneratedAndExistingTextures(UseExistingMaterial, false); MaterialTypeChangesPreserveThePassPairForSupportedModes(UET->UEM, false), (NoAtlas->Atlas, true) (pass 2).
- UMAMaterialParameterTests.cs :: OrderedWritesAcrossFragmentsAndMappingsMatchOriginal(false) (pass 2).
- UMAMatureFaceContentTests.cs :: SkinChangesFadeOutBeforeTheEdgeOfTheFaceMask(3) (pass 2).
- UMAMeshHideMaskCombineTests.cs :: ARebuildAtALowerLODHidesTheTrianglesItCopies(false, false) (pass 2). (true, true) is kept.
- UMAMeshPreparationTests.cs :: SourceEditsInvalidatePreparationAndChangeFingerprint("uv"), ("weights"), ("hierarchy"), ("lod"), ("cloth"), ("bonehash") (kept: positions, normals, shape, topology); EveryCombinerBakesSignedBlendshapeWeights(0,100,0), (1.5,100,15) (kept: -0.5 and the negative frame); MutationMethodsInvalidateEvenThroughAliases("Triangles"), ("LOD") (kept: MirrorU, Bone) (pass 2).
- UMAMultiStepMeshCombinerContractTests.cs :: TimeSliceRejectsInvalidBudgets(double.NaN) (pass 2).
- UMAPluginDocumentationTests.cs :: BrowserDefaultsToUmaSeparatesSourcesAndFallsBackAfterRemoval(false) (pass 2).
- UMAPluginInstallAllTests.cs :: FinishMalformedBatchStopsUpdatesAndQueuesOneReport(0) (pass 2).
- UMAPluginPackageBuilderTests.cs :: PackageVersionPreservesUMAReleaseAndProducesSemanticVersion("3.2b3"), PackageVersionRejectsMissingOrIncompleteRelease("3.1f"), NewPackagesValidateAndHaveDisjointOwnership(HairCardsExamples) (pass 2).
- UMAPluginPackageDownloadTests.cs :: InvalidVersionCannotSelectAFallbackReleaseOrEscapeCache(null) (path traversal kept); TransferStreamsExactBytesAndFollowsRedirects(false) (redirect kept) (pass 2).
- UMAPluginPackageFilesTests.cs :: DefaultDiscoveryContinuesWithoutAUsableRememberedDirectory(" "), ("HairCards.unitypackage"), ("invalid|path.unitypackage") (kept: null); DefaultDiscoveryIncludesValidRememberedDirectoryEvenWhenArchiveIsMissing(false) (pass 2).
- UMAPluginPackageRemovalTests.cs :: RemoveAllOrdersInstalledCompanionsBeforeTheirParent(Uma2); InvalidAllPluginsBatchIsRejectedBeforeAnyPackageIsRemoved("parent-first"), ("core-package") (kept: unowned-path); InvalidBatchIsRejectedBeforeAnyPackageIsRemoved("parent-first"), ("unrelated-plugin") (kept: invalid-manifest); SelectedPolicyRemovesOwnedFilesAndAlwaysPreservesUnownedFiles(true, modified), (false, missing-meta), (false, orphan-meta); EmptyFolderCleanupPrunesParentsAndPreservesContentAndCompanions("user-file") (pass 2).
- UMAPluginReinstallTests.cs :: ReplacementOptionControlsExtraFilesAndPreservesNestedCompanions(HairCards, false) (pass 2).
- UMAPresetTests.cs :: ScreenshotFraming(false, 800, 450), (true, 1000, 1000) (kept: portrait 600x1200); IconSelectionIsSquareInEveryDirection(80, 25), (0, 0) (kept: -25, -80); LegacyConversionRejectsUnrecognizedFiles("") (pass 2).
- UMAPrivateMeshReuseTests.cs :: AnyChangeToWhatGoesIntoTheMeshCombinesAgain("atlas region"), ("generated mesh edited") (pass 2).
- UMAProjectDefaultsTests.cs :: HairPresetsKeepOnlyAlphaClipAndRestoreBothPipelineAssignments(false, false) (pass 2).
- UMARaceTPoseEditorTests.cs :: InvalidDonorLeavesDraftAndAssetsUntouchedAndDisposesItsCopy("missing") (pass 2).
- UMARandomAvatarPoolTests.cs :: SelectiveRandomizationPreservesUncheckedCategories(false, false, true, false) (pass 2).

## BORDERLINE (riskiest cuts, restore first if anything regresses)
1. **UMAMeshPreparationTests SourceEdits rows** (pass 1 and pass 2 together, 18 of 22 rows removed). Each row covers one input to the fingerprint hash. With them gone, a change that drops uv, uv2 to uv4, weights, bindposes, bone hierarchy, lod, cloth, colors or blendshape normals and tangents from the fingerprint would no longer be caught. Restore them if the fingerprint code changes.
2. **UMAJobifiedMeshCombinerTests**: SourceValidationRejectsMismatchedVertexChannelsBeforeNativeAllocation and ExplicitlyEmptyInternalLodDoesNotFallBackToBaseTriangles were the only checks of those guards.
3. **UMAGeneratorMultiStepTests**: the scheduler timing tests (InterFrameDelay, WaitingForAsync, CancellingStaleOperationWaits) and the restart and cancel rows of DeferredNormals. The failure path, the stale-request cancel and the destroy cleanup are kept.
4. (Restored by the lead: UMANormalRepairTests ToleranceCrossesHashCellBoundaries is no longer a cut.)
5. **UMAPluginPackageRemoval / Reinstall / Validation**: per-rule rows and backup-rotation edge cases (UnmovablePreviousBackup, missing/orphan meta under the preserve policy, SameSizeEditIsFoundByItsHash). These protect user files during uninstall and reinstall.
6. **UMAGpuTextureCompressionTests**: block-size validation and per-mip encoding unit tests. Only end-to-end routes remain.
7. **UMAChainJiggleTests and UMAHairControlTests**: physics behaviours such as zero-length bones (the breast rig), a WindZone in the scene, and two-pass source selection.
8. **Content checks reduced to one row**: FaceNormalMapContent, MatureFaceContent, FaceAddOnConsistency (skin color and thumbnails are no longer checked).
9. **UMAPackageReadiness**: the legacy settings migration and the Uma2 sample-scene asset ownership checks.
10. Not touched: UMAGeneratedTextureReadbackTests.cs, UMAGeneratorProFittingTests.cs, UMAGlobalLibraryAutoRegistrationTests.cs, UMAOxipngTests.cs.
- Helpers: none removed. Several private helpers are now unused in the edited files, which gives warnings only. No removed test name is referenced elsewhere.
- Not compiled. Per the brief there were no Unity runs.
