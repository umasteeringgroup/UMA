# result_tpe: UMA.TexturePaint.Editor.Tests (Overlay Painter), Assets/UMA/OverlayPainterTests

The Runtime folder was not touched. Nothing was compiled or run: no Unity, and no git writes.

## Counts
- **Counter used:** `index.py` in the scratch tpe folder. Each `[TestCase]` row counts as 1, and each `[Test]`, `[TestCaseSource]` or `[Values]` method counts as 1. The slice TSV under-counts: it gave 1267, because it missed `[TestCase]` rows sharing one line, attributes on the same line as the method, and `async Task` tests. Corrected baseline: **1431**.
- **Slice: 1431 -> 753, so 678 cases removed (47%).**
- **The runner removes more than this.** Several `[TestCaseSource]` sweeps were cut to representative subsets:
  - garment/hem presets, patterns and the path-generator Suite (F3): about 155 runner rows
  - MaskStack effect kinds, 45 -> 10 (F4): about 35 rows
  - LayerMerge channels, 14 -> 4 (F2)
  - the GpuGolden `[Values]` pairs, 4 runs each -> 2 explicit rows (F2)
  - two deleted PreviewRendering per-preset sweeps: about 58 rows

  In runner terms the cut is well over 50%.
- **Per-file before -> after (counter):**

| File | Before | After |
|---|---|---|
| AnatomicalRegionTests.cs | 29 | 20 |
| ArtistGeneratorTests.cs | 11 | 6 |
| ClothingFinishAndGeometryTests.cs | 11 | 7 |
| EyebrowPathGeneratorTests.cs | 27 | 15 |
| OverlayPainterSpriteSetTests.cs | 11 | 4 |
| SpriteGridOptionsTests.cs | 26 | 10 |
| SurfaceDetailGeneratorTests.cs | 14 | 7 |
| TexturePaintAuthoringTests.cs | 94 | 48 |
| TexturePaintColorCorrectnessTests.cs | 28 | 13 |
| TexturePaintCustomGuideTests.cs | 3 | 2 |
| TexturePaintDocumentPersistenceTests.cs | 21 | 7 |
| TexturePaintExporterTests.cs | 11 | 7 |
| TexturePaintExposedEdgeTests.cs | 15 | 12 |
| TexturePaintFillMappingTests.cs | 6 | 4 |
| TexturePaintGarmentConstructionTests.cs | 18 | 10 |
| TexturePaintGarmentDepthTests.cs | 39 | 11 |
| TexturePaintGarmentRealismTests.cs | 22 | 9 |
| TexturePaintGarmentTests.cs | 62 | 28 |
| TexturePaintGarmentWidthTests.cs | 5 | 1 |
| TexturePaintGpuGoldenTests.cs | 62 | 36 |
| TexturePaintHemSeamTests.cs | 21 | 16 |
| TexturePaintLayerMergeTests.cs | 38 | 28 |
| TexturePaintLayerMergeUITests.cs | 2 | 1 |
| TexturePaintLayerPreviewTests.cs | 15 | 3 |
| TexturePaintLayerSymmetryTests.cs | 17 | 11 |
| TexturePaintMaskStackTests.cs | 17 | 13 |
| TexturePaintMigrationTests.cs | 4 | 2 |
| TexturePaintNaturalStubbleTests.cs | 12 | 6 |
| TexturePaintNormalControlTests.cs | 12 | 7 |
| TexturePaintOriginalOverlayTests.cs | 6 | 4 |
| TexturePaintPathFadeTests.cs | 25 | 16 |
| TexturePaintPathGeneratorEditorTests.cs | 5 | 2 |
| TexturePaintPathGeneratorTests.cs | 84 | 40 |
| TexturePaintPathMirroringTests.cs | 31 | 14 |
| TexturePaintPathSymmetryTests.cs | 28 | 14 |
| TexturePaintPbrImportTests.cs | 10 | 5 |
| TexturePaintPluginInvalidationTests.cs | 5 | 4 |
| TexturePaintPluginParameterUITests.cs | 11 | 1 |
| TexturePaintPluginPreviewTests.cs | 25 | 13 |
| TexturePaintPreviewMaterialTests.cs | 5 | 4 |
| TexturePaintPreviewOnlyMaterialTests.cs | 3 | 2 |
| TexturePaintPreviewRenderingTests.cs | 7 | 5 |
| TexturePaintProjectionTests.cs | 139 | 56 |
| TexturePaintPropertiesWindowTests.cs | 3 | 1 |
| TexturePaintReferenceTargetTests.cs | 5 | 4 |
| TexturePaintReleaseIntegrationTests.cs | 167 | 95 |
| TexturePaintRibbonJoinTests.cs | 58 | 25 |
| TexturePaintSavedLayoutTests.cs | 11 | 6 |
| TexturePaintSceneNavigationTests.cs | 18 | 4 |
| TexturePaintScriptedSessionTests.cs | 2 | 1 |
| TexturePaintSkinFieldTests.cs | 3 | 1 |
| TexturePaintSpriteMaterialsTests.cs | 7 | 6 |
| TexturePaintStubbleReliefTests.cs | 6 | 3 |
| TexturePaintTileableMaterialTests.cs | 28 | 7 |
| TexturePaintVDMTests.cs | 20 | 13 |
| TexturePaintVeinTests.cs | 5 | 2 |

These files were reviewed and left unchanged: QuiltSpriteSetPicker, CharacterPose, ClothingPreset, FaceCoatingPreset, GroupPath, HemDepth, MaterialCapability, MaterialPreset, PackedDirtyRect, ShapeNormals (battle buddies), StaleLayerRegeneration, StandalonePhase3, Stencil, UdimTileOverlay, WardrobeRecipe (recipe load), WeatheringNormal and WrinkleMap. TexturePaintGpuTestFixture.cs is a shared helper and was not edited.

## Line endings (important)
In this folder git stores the files as LF, but the working copies were CRLF. `git ls-files --eol` shows i/lf w/crlf, and core.autocrlf=false. Every edited file was written back as LF, so `git diff --stat` shows only removed lines plus shortened `[TestCase]` attribute lines and narrowed source lists. Totals for the folder excluding Runtime: 131 insertions and about 4176 deletions. The untouched files are still CRLF on disk, as before.

## Checks done
- Braces, parentheses and brackets balance in every file.
- No attribute is left without a method.
- No files were deleted. Nothing outside these test files was edited.
- Private helpers were removed only after grepping. The forks list the ones removed.

## DELETE FILE
None.

## Lead-reviewed small files (this session)
### REMOVED
- 2. TexturePaintMigrationTests.cs :: PainterOwnsSingleTargetAvatarAndSlotRegistrations. Only checks that two `[UMAPlugin]` attributes exist and what they target.
- 2. TexturePaintScriptedSessionTests.cs :: APainterOpenedTheOrdinaryWay_IsNotAScriptedSession. Only checks the default property value.
- 2. TexturePaintPropertiesWindowTests.cs :: CompactLayoutStacksPropertiesBelowLayersAndBrush. Only checks the contents of a constant layout JSON string.
- 2. TexturePaintReferenceTargetTests.cs :: ReferenceVisibilityRoundTripsSeparatelyFromTheCurrentTarget. Only a JsonUtility round trip of two serialized lists.
- 3. TexturePaintMigrationTests.cs :: LegacySettingsCopyAllFiveValuesWithoutRetainingLegacyOwnership. Mirrors a five-field copy.
- 6. TexturePaintPreviewMaterialTests.cs :: SavedLayoutAcceptsDockedMaterialWindow. `ValidateLayout` is covered by TexturePaintSavedLayoutTests.
- 7. TexturePaintPathGeneratorEditorTests.cs :: PathMenuPlacesEveryGeneratorAfterGarmentsWithoutLegacyDuplicates. Only checks the order of entries in a menu.
- 7. TexturePaintPropertiesWindowTests.cs :: OpeningAnExistingFloatingPropertiesWindowPreservesItsPlacement. Narrow window-docking plumbing.
- 5. TexturePaintCustomGuideTests.cs :: MaterialWithoutCustomChannelSupportsPathGuidedScars(false,true). Takes the same no-scar branch as the hidden-guide row (true,false).
- 5. TexturePaintOriginalOverlayTests.cs :: HidingOriginal...(Roughness), (NormalControl). Albedo and Normal still cover both default-colour paths.
- 5. TexturePaintPluginInvalidationTests.cs :: UnresolvedOrDeleted...(""). Takes the same unresolved-lookup branch as "missing". The null row is kept.
- 5. TexturePaintFillMappingTests.cs :: LinkedSpriteMaps...(Flat,CrossFade), (Triplanar,Hard). The blend setting does not matter for Flat. (Flat,Hard) and (Triplanar,CrossFade) are kept.
- 5. TexturePaintPathGeneratorEditorTests.cs :: PathGeneratorEdits...(true,false), (false,true). (false,false) and (true,true) still cover both spaces and both generators.
- 5. TexturePaintPreviewOnlyMaterialTests.cs :: ChannelLessCornea...(false). An empty channels array is still covered by AvatarWithOnlyPreviewMaterialsReportsNoPaintableGeometry. The null row is kept.
- 5. TexturePaintSpriteMaterialsTests.cs :: SpriteMaterialPreviewCreationTarget...(true,false). The cube thumbnail shape does not affect the scene-target logic.
- 5. TexturePaintLayerMergeUITests.cs :: ModifierClicks...(true). The Command modifier repeats the Ctrl path. The Ctrl row is kept.

### BORDERLINE
- The two PropertiesWindow removals and the menu-order test are UI regressions the maintainer may have added after real bugs.
- LegacySettingsCopy is the only test of `TexturePaintProjectSettings.ImportLegacy`.

---
Fork sections follow (F1-F4). Each has its own per-file counts, REMOVED list by category and BORDERLINE list. Items marked SECOND PASS / [P2] were cut to reach ~50%, and all of them are borderline by nature.


---

## F1 part (tpe slice): ReleaseIntegration, DocumentPersistence, Exporter, SavedLayout, SceneNavigation, PluginPreview, PluginParameterUI

Counts use scratch index.py (each [TestCase] row = 1, [TestCaseSource]/[Values] method = 1).

| File | Before | After pass 1 | After pass 2 (final) | Removed |
|---|---|---|---|---|
| TexturePaintReleaseIntegrationTests.cs | 167 | 129 | 95 | 72 |
| TexturePaintDocumentPersistenceTests.cs | 21 | 10 | 7 | 14 |
| TexturePaintExporterTests.cs | 11 | 9 | 7 | 4 |
| TexturePaintSavedLayoutTests.cs | 11 | 9 | 6 | 5 |
| TexturePaintSceneNavigationTests.cs | 18 | 6 | 4 | 14 |
| TexturePaintPluginPreviewTests.cs | 25 | 18 | 13 | 12 |
| TexturePaintPluginParameterUITests.cs | 11 | 4 | 1 | 10 |
| **Total** | **264** | **185** | **133** | **131 (50%)** |

The lead asked for a second pass, which removed 52 more cases; see "SECOND PASS" below. Every second-pass removal is
also listed under BORDERLINE, because these were real tests: narrow UI plumbing or near-duplicates, not dead weight.

Line endings: HEAD stores these files with LF, but the working copies were CRLF (git status did not show it because the
stat cache was clean). Edited files are written as LF, so `git diff` shows only the removed lines. The one exception is
PluginPreview, which has 2 intended `+` lines where a matrix line was rewritten to keep its surviving rows.

### DELETE FILE
None.

### REMOVED

### 2. Constant / default / getter / string / type-exists
- TexturePaintReleaseIntegrationTests.cs :: LayerDisplayNameIncludesItsAffectedChannel: checks only the display-name string format and the default `visible` value.
- TexturePaintReleaseIntegrationTests.cs :: ToolRailUsesTheFirstThirteenOrderedSpriteSheetSlices: checks only that icon sprite assets exist and how they are named.
- TexturePaintReleaseIntegrationTests.cs :: SceneViewPaintingToolbarOwnsAllThirteenToolControls: checks only overlay title and element-ID constant lists.
- TexturePaintReleaseIntegrationTests.cs :: LayerWindowAndSceneToolOverlayHaveDistinctTitles: compares two title string constants.
- TexturePaintReleaseIntegrationTests.cs :: SceneToolbarProvidesAnExplicitFullWidthShutdownButton: checks only button text, tooltip and style constants.
- TexturePaintReleaseIntegrationTests.cs :: LayerRowExtendedControlsRespondToAvailableWidth (3 rows): checks only a single 600 px width threshold.
- TexturePaintDocumentPersistenceTests.cs :: TransientDocumentIsNotAProjectAsset: checks only hideFlags, empty asset path and the createdUtc default.
- TexturePaintDocumentPersistenceTests.cs :: AutomaticRecoverySettingsExposeDisableAndSafeTimingBounds: UMASettings getter clamps only.
- TexturePaintExporterTests.cs :: PlanWarnsWhenStoredTemplateRequestsUnavailableAddressablesIntegration: checks only a warning string (only compiled without UMA_ADDRESSABLES). The now-empty `#if` block was removed too.

### 3. Restates the implementation (field copy / switch-table mirror)
- TexturePaintReleaseIntegrationTests.cs :: BrushPresetPaintSettingsCopyIncludesAllBrushFeaturesButPreservesShelfTags: asserts field-by-field copying.
- TexturePaintDocumentPersistenceTests.cs :: SelectingRestoredPathAppliesSavedRibbonRotationAndBrushValues: asserts that SyncActiveLayerSelection copies fields one by one.
- TexturePaintDocumentPersistenceTests.cs :: GeneratedContourEffectEditsDoNotRequirePathReprojection: mirrors which effect flags the private signature function reads.
- TexturePaintDocumentPersistenceTests.cs :: TextureOverlayEditsDoNotRequireRibbonReprojection: mirrors a private predicate table of effect kinds.
- TexturePaintPluginParameterUITests.cs :: ClothMappingControlsFollowProjectionAndKeepHiddenValues: mirrors a parameter-visibility table.

### 4. Duplicates / near-duplicates
- TexturePaintReleaseIntegrationTests.cs :: ChangingActiveChannelRefreshesSelectedSpriteExtraction: SpriteNormalSourceIsChannelConventionAndColorSpaceAware already proves the per-channel cache split.
- TexturePaintReleaseIntegrationTests.cs :: UnityNormalMapTextureIsCanonicalizedBeforePainting: UnityNormalMapMaterialChannelIsCanonicalizedBeforeCompositingAndExport is the stronger version of the same import path.
- TexturePaintReleaseIntegrationTests.cs :: RibbonProjectionRasterizesOneContinuousWorldStripIntoLayerUVs: every later ribbon test rasterizes the same strip and asserts its centre and coverage.
- TexturePaintReleaseIntegrationTests.cs :: NestedGroupOpacityCompositesItsSubtreeExactlyOnce: covered by GroupCompositionKeepsHigherLayersVisible… (group opacity) and the LayerMerge ancestor-opacity tests.
- TexturePaintReleaseIntegrationTests.cs :: ChangingFillSourceInvertRegeneratesLayerPixels: regeneration on update is covered by FlatTextureFillAppliesOffsetAndRotationAndRegeneratesPixels; invert is covered by GrayscaleDirectTextureSourceCreatesAndCachesCanonicalTexture.
- TexturePaintReleaseIntegrationTests.cs :: ArbitraryOverlayAssetResolvesEveryCompatibleMaterialChannel: overlay channel resolution is exercised by UdimFillOverlayUsesTileCoverage… and OverlayFillPickerBakesSharedCoverage….
- TexturePaintSceneNavigationTests.cs :: OrdinaryPaintEventsDoNotRequestNavigation: ReleaseIntegration AltMouseNavigationTakesPriorityOverPainterHandleCapture already asserts that an ordinary drag does not yield.
- TexturePaintExporterTests.cs :: CancelBeforeCommitLeavesFilesAndStateUntouched: CancelDuringCommitRollsBackTexturesOverlaysAndIndex covers cancellation and is the stronger test.
- TexturePaintSavedLayoutTests.cs :: SavedLayoutReplacementWaitsForTemporaryReader: overlaps SavedLayoutReplacementFailurePreservesPreviousSnapshot, and its 100 ms sleeping thread makes it timing-sensitive.

### 5. [TestCase] rows with no new branch
- TexturePaintReleaseIntegrationTests.cs :: CopyAndPasteLayerMaskSnapshotsPixelsSettingsAndSupportsUndoRedo(false): the `true` row also pastes non-inverted at its end.
- TexturePaintReleaseIntegrationTests.cs :: SpriteSetFillMapsShareProjectedAlbedoHolesAndPartialAlpha(Flat,true), (Triplanar,false): kept (Flat,false) and (Triplanar,true), so each projection and each alpha mode is still covered.
- TexturePaintReleaseIntegrationTests.cs :: PathEditModesExposeOnlyTheirIntendedOperations(Move…), (Adjust…): truth-table rows; Standard is kept.
- TexturePaintReleaseIntegrationTests.cs :: RibbonRotationPresetRecognizesExactAnglesAndLeavesOthersCustom(-90,2), (0,3), (90,4), (-179,0), (-100,0), (-44,0), (46.25,0), (150,0): kept the ±180 edges (exact match) and 89.999 (custom).
- TexturePaintReleaseIntegrationTests.cs :: RibbonOuterEffectDoesNotLeaveADistantSegmentOwnershipContour(Stroke), (OuterShadow): same distance-field path; OuterGlow is kept.
- TexturePaintReleaseIntegrationTests.cs :: ColorExportRoundTripPreservesLinearWorkingRgb(Sixteen): 8-bit PNG and EXR are kept, and 16-bit is still covered by ExportRoundTripPreservesDeclaredPrecision.
- TexturePaintReleaseIntegrationTests.cs :: ImportWarningSceneNoticeLastsTenSecondsAndFadesAtTheEnd(0), (9.9), (12): kept before-start, plateau, mid-fade and end.
- TexturePaintReleaseIntegrationTests.cs :: BrushWindowOwnsAClampedOptionalAssetShelf(600,178,true), (1000,800,true): kept the window clamp, minimum clamp and hidden rows.
- TexturePaintDocumentPersistenceTests.cs :: ExplicitDocumentOpenIsNotSilentlyReplacedByRecovery: 5 of 7 rows of a dialog-choice switch removed; kept (true,0→Open) and (false,2→Discard).
- TexturePaintSceneNavigationTests.cs :: AltNavigationReleasesStaleCaptureBeforeReconstructionOrLayerChecks: removed 6 of 7 field rows (same release loop); kept paintHotControl.
- TexturePaintSceneNavigationTests.cs :: NavigationNeverConsumesEventsOrStealsUnitysCapture(Layout,0), (MouseDown,1), (MouseDown,2), (MouseUp,0): kept Repaint, MouseDown 0 and MouseDrag.
- TexturePaintSceneNavigationTests.cs :: AltKeyReleasesCaptureBeforeFirstNavigationMouseDown(RightAlt): same branch as LeftAlt.
- TexturePaintPluginPreviewTests.cs :: RustFollowsUnderlyingNormalReliefAndAoWithoutReadingItselfOrHigherLayers(1,0), (0,1): kept (0,0), (1,1) and (0,2), which still cover every input kind and both projections.
- TexturePaintPluginPreviewTests.cs :: SkinPoresReachNormalControlAndMergeWithExistingNormals(1,0,Half), (0,1,Half), (1,1,ARGB32): kept (0,0,Half), (1,1,Half) and (0,0,ARGB32).
- TexturePaintPluginPreviewTests.cs :: VeinNetworkColorsAndThicknessFollowTheSameVessels(1): projection does not change the assertion; row 0 is kept.
- TexturePaintPluginPreviewTests.cs :: RealClothSupportsFlatAndTriplanarWithoutRepairingTheLiveMesh(0): kept the triplanar row, which builds mesh maps and so is the one that could touch the live mesh.
- TexturePaintPluginParameterUITests.cs :: TextileModeShowsOnlyItsOwnControlsWithoutDiscardingOtherModeSettings(1), (2), (3): visibility-table rows; mode 0 (quilt, the only mode with extra inputs) is kept.
- TexturePaintPluginParameterUITests.cs :: StripeButtonsCommitTheirEditsThroughTheClonedInspectorChangeCheck(Horizontal,false), (Vertical,true), (Horizontal,true): kept one click row.

### 6/7. Narrow regression / UI plumbing
- TexturePaintReleaseIntegrationTests.cs :: TextureOverlayEffectHonorsIndependentXYTiling: tiling uniforms only; TextureOverlayEffectCombinesTwoTintedSourcesInOrder covers the effect. Removed the private helpers `CreateSplitTexture` and `RgbDistance`, which became unused (both were private to this file).
- TexturePaintReleaseIntegrationTests.cs :: CompactWorkspaceDefinesRequestedTabsAndIsOptional: layout-string `Contains` checks plus a settings default.
- TexturePaintDocumentPersistenceTests.cs :: ExternalOperationCompletionRestartsAutosaveDebounce: a single deadline field set by a one-line method.
- TexturePaintSavedLayoutTests.cs :: DetachedSpritePickerClosesWithoutRefreshingAssets: only checks that the window closes.

### BORDERLINE
- Removed: CompactWorkspaceDefinesRequestedTabsAndIsOptional. It was the only test of `TexturePaintWorkspaceLayout.IsExpectedOverlayHost` (internal). Restore it if that predicate matters.
- Removed: PathEditModesExposeOnlyTheirIntendedOperations Move/Adjust rows. The Move/Adjust branches of `PathEditModeAllowsMove/Adjust` are now asserted only through the Standard row.
- Kept: CompactPluginTilesCommitThroughTheGpuKernel and StandardGpuGeneratorPathAvoidsCpuTileFallback overlap, but they use different commit paths.
- Kept: AutomaticRecoveryUsesRecommendedDefaultsAndHonorsBothDeadlines. It partly asserts default values, but the deadline function has real branches.
- Kept: ClothCloseupShowsDefaultWeaveWithoutChangingAuthoredScaleOrColors. It writes `Library/cloth-review.png` as a dev aid, which the maintainer may want removed.
- Kept: ImportWarning / BrushWindow shelf matrices, reduced to 4 and 3 rows. Both are pure UI math and could go entirely (−7) if more cuts are wanted.
- Kept: Vein/RealCloth/Rust/SkinPores projection rows are now one per projection where it matters. If projection is a real code split in the vein generator, add back VeinNetwork…(1).
- Further candidates if the lead wants more (all real behaviour, so I left them in): GrayscaleAdjustmentCurveProtectsBlack…, FlatTextureFillKeepsSourceYOrientation, RestoredCharacterWorkspaceRetainsItsExplicitIsolateChoice, SceneOverlaysDefaultHiddenAndRepairRestoredVisibility, ObjectPickerCompletionNeverConsumesLayoutOrRepaintEvents, AfterReloadClosesOrphanedSeparatePainterWindows.

### SECOND PASS (52 cases; all are also BORDERLINE)
Brief category 7 (narrow UI/editor plumbing) unless marked [4] (near-duplicate) or [5] (matrix row). Each line gives why it
went and what still covers that area.

### TexturePaintReleaseIntegrationTests.cs (−34)
- BrushWindowOwnsAClampedOptionalAssetShelf (3 rows): pure layout-height math for the brush shelf.
- ImportWarningSceneNoticeLastsTenSecondsAndFadesAtTheEnd (4 rows): alpha-over-time math for a notice.
- RibbonRotationPresetRecognizesExactAnglesAndLeavesOthersCustom(180,5) [5]: the -180 exact row and the 89.999 custom row remain.
- SceneOverlaysDefaultHiddenAndRepairRestoredVisibility: overlay visibility truth table plus a default.
- ObjectPickerCompletionNeverConsumesLayoutOrRepaintEvents: event-name predicate.
- RestoredCharacterWorkspaceRetainsItsExplicitIsolateChoice: launch default; FreshCharacterLaunchPrefersBody… still calls ShouldDefaultCharacterIsolate.
- CharacterBodyDefaultTakesPriorityOverRestoredSlotSelection: launch target default; FreshCharacterLaunch… covers body preference.
- AltMouseNavigationTakesPriorityOverPainterHandleCapture: ShouldYieldToSceneNavigation is still exercised by SceneNavigationTests through OnSceneGUI.
- EscapeExitsLayerMaskModeBeforeUnityCanCloseTheStage: keyboard shortcut plumbing.
- ChannelDetailsOnlyOffersMaterialChannelsCreatedOnTheLayer: channel dropdown list.
- LayerThumbnailUsesItsOwnChannelInsteadOfTheSelectedChannel: layer-row thumbnail choice.
- SplineAuthoringOverlayRequiresAnActiveVisiblePathLayer: whether handles are drawn.
- PathEditModesExposeOnlyTheirIntendedOperations (last row): mode truth table; no direct test of PathEditModeAllows* is left.
- ShiftStrokeConstraintChoosesAndRetainsTheInitialDominantViewAxis: shift-drag axis lock (input UX).
- FirstFollowStrokeStampUsesResolvedWorldDirectionWithoutPreviousUv: first-stamp direction edge case.
- RerasterizingExistingSplineLayerKeepsPointSelection: handle-selection retention; EnsuringSplineLayerRepairsSelectionAfterPointDeletion is kept and covers the same method.
- ScenePositioningOfTwoDimensionalPointKeepsSplineInTextureSpace: scene handle positioning of 2D path points.
- SynchronizingSplinePeersPreservesTheActiveUVEditingInstance: UV editor reference identity; CrossSlotPathCreatesAReusableLinkedResultLayer covers peers.
- GrayscaleAdjustmentCurveProtectsBlackAndWeightsBrighterValues [4]: ChannelAdjustmentsAffectOnlyTheirSelectedChannel… covers channel adjustments.
- FlatTextureFillKeepsSourceYOrientation [4]: FlatTextureFillGeneratesAndCachesTiledLayerPixels and …AppliesOffsetAndRotation… cover flat fills (orientation is no longer asserted explicitly).
- CompactPluginTilesCommitThroughTheGpuKernel [4]: StandardGpuGeneratorPathAvoidsCpuTileFallback and PluginLayer… cover plugin GPU commits. The private CompactSolidPlugin class it used was removed too.
- PreviewBindingEnablesThePackedSmoothnessMapKeyword: one-off check of a Standard-shader keyword.
- BrushPresetResolvesSpriteRegionAsStampTexture [4]: GpuGolden SpriteStampUsesOnlyTheAssignedSpriteRegion covers sprite-region stamps.
- SpriteSourceDoesNotRequireAPreExtractedTextureToBeginStroke: one-off BeginStroke guard.
- NegativeRibbonStrokeOffsetPullsStrokeInsideLongEdges [4]: NegativeStrokeOffsetPullsOutlineAcrossAuthoredBoundary covers negative stroke offset (layer path).
- LayerMaskPaintSourceIsAlwaysScalarGrayscale [4]: mask grayscale is covered by GpuGolden LayerMaskStrokeIsGrayscale… and PaintingEngineDefensivelyConverts….
- ActivePaintLayerOwnsStrokeWhenLegacyBaseDestinationIsRequested: legacy destination fallback.
- RemovingOnlyLayerRecomposesUntouchedBaseWithoutPreviewMaterial: one-off recompose after delete.
- LegacyOverlayFillCoverageMigrationPreservesPaintAndOtherMaskEffects(true,false) [5]: (false,true) takes the same keep-mask-coverage branch.

### TexturePaintDocumentPersistenceTests.cs (−3)
- ExplicitDocumentOpenIsNotSilentlyReplacedByRecovery(false,2) [5]: dialog-choice table row; the (true,0) row remains.
- AutomaticRecoveryUsesRecommendedDefaultsAndHonorsBothDeadlines: mostly settings defaults, plus deadline arithmetic.
- CloseDuringBackgroundPersistenceIsAcceptedAndCompletesAfterThatSave: close-request flag and status string.

### TexturePaintExporterTests.cs (−2)
- AuthoredOverlayPlanRejectsSourceOverwrite: single plan validation message.
- PlanUsesPhysicalMaterialOrderAndIdentifierNaming [4]: UdimPlanCreatesOneTileResultSet… and ExportCreatesRecipeReady… cover plan naming and overlay output.

### TexturePaintSavedLayoutTests.cs (−3)
- AfterReloadClosesOrphanedSeparatePainterWindows [4]: ReloadClosesDedicatedPainterContainer… covers reload shutdown.
- ClosedPreviewCreationTargetIsClearedBeforeDeferredWork: reflection into an internal EditorSceneManager target.
- PickerCloseDefersSelectionAndShutdownCancelsPendingCallback(false) [5]: the shutdown row remains.

### TexturePaintSceneNavigationTests.cs (−2)
- NavigationNeverConsumesEventsOrStealsUnitysCapture(Repaint,0), (MouseDrag,0) [5]: MouseDown is the capture-steal case.

### TexturePaintPluginParameterUITests.cs (−3)
- TextileModeShowsOnlyItsOwnControlsWithoutDiscardingOtherModeSettings: parameter-visibility table.
- StripeButtonsCommitTheirEditsThroughTheClonedInspectorChangeCheck: IMGUI click plumbing.
- ExpandingAPluginSectionDoesNotCreateAParameterEdit: IMGUI foldout plumbing.
- Their private Layout/Click helpers were removed. The TexturePaintPluginParameterInputTestWindow class is KEPT because SceneNavigationTests uses it.

### TexturePaintPluginPreviewTests.cs (−5)
- RustFollowsUnderlyingNormalReliefAndAoWithoutReadingItselfOrHigherLayers(1,1) [5]: rows (0,0) and (0,2) remain; the projection=1 variant is no longer run.
- SkinPoresReachNormalControlAndMergeWithExistingNormals(1,1,Half) [5]: rows (0,0,Half) and (0,0,ARGB32) remain.
- FilterReadsSquareSnapshotOfRectangularInput [4]: draft sizing is covered by DraftUses128Dimensions…. Its private InputFilter class was removed.
- RectangularMaskFillsSquareDraftAndRemainsUntouched [4]: same draft-size path, mask target.
- ClothCloseupShowsDefaultWeaveWithoutChangingAuthoredScaleOrColors: wrote Library/cloth-review.png as a dev aid. Its private Range helper was removed.

---

## F2 part: Projection / GpuGolden / Authoring / LayerMerge

### Counts (after second pass)
Counter = scratch index.py (each [TestCase] row = 1, [Test]/[TestCaseSource]/[Values]-method = 1).
Runner = what the NUnit runner shows ([Values] bool x bool = 4, TestCaseSource expanded).

| File | Counter before | After pass 1 | After pass 2 | Runner before | Runner after |
|---|---|---|---|---|---|
| TexturePaintProjectionTests.cs | 139 | 81 | 56 | 139 | 56 |
| TexturePaintGpuGoldenTests.cs | 62 | 51 | 36 | 74 | 36 |
| TexturePaintAuthoringTests.cs | 94 | 64 | 48 | 94 | 48 |
| TexturePaintLayerMergeTests.cs | 38 | 34 | 28 | 51 | 31 |
| **Total** | **333** | **230** | **168 (-165, 50%)** | **358** | **171 (-187, 52%)** |

GpuGolden: the four `[Values] bool gpu, [Values] bool capPerStroke` methods (4 runner cases each) became explicit rows
(pass 1: 2 rows each; pass 2: Erase-on-base and Dodge/Burn down to 1 row). LayerMerge GroupToPaint runs 4 channels (was 14).

Line endings: the lead converted the four files to LF (matching the index); pass 2 was applied by a byte-level script
(scratch f2_pass2.py) that keeps LF. `git diff --stat`: Projection +21/-317, GpuGolden +10/-113, Authoring +4/-208,
LayerMerge +2/-26 (the "+" lines are shortened attribute lines and the narrowed channel list). Braces, brackets and
parentheses balance; every private helper left in the files is still referenced. TexturePaintGpuTestFixture.cs not touched.

### DELETE FILE
None.

### REMOVED

### 2. Constant / default / enum checks
- TexturePaintProjectionTests.cs :: LayerDiscriminatorsRemainBackwardCompatibleAndCloneIsIndependent - asserts enum ints 4/5 plus a settings clone; clone independence is covered by GestureUndoRedoDuplicationAndRasterizationKeepIndependentDefinitions.
- TexturePaintProjectionTests.cs :: SourceColorsPersistWithRGBAAndLegacyDefaultsAreNeutral - default multiplier/additive values and a JSON round trip of two fields.
- TexturePaintAuthoringTests.cs :: RegionRoundtripAndCloneAreIndependent - region Encode/clone/JSON round trip; regions are round-tripped by DocumentRoundtripPreservesReferencesRegionsAndCachedMask.
- TexturePaintAuthoringTests.cs :: SymmetrySettingsCloneWithoutSharingAndSurviveJson - clone/JSON of symmetry settings; covered by LayerSymmetry clone/document tests and SharedSymmetryUsesMovableRotatedPlane.

### 3. Restates the implementation
- TexturePaintAuthoringTests.cs :: RegionOperationsPreserveSoftCoverage(Add,200), (Subtract,99), (Intersect,100) - one-line Combine() table; the same modes are checked through the real combine path by CombiningSelectionsPreservesExactPixelsAndUndo. Replace row kept.
- TexturePaintAuthoringTests.cs :: SceneSelectionPreviewShowsProtectedSelectedAndFeatheredCoverage(0), (255) - expected value is the shader's own linear tint formula; one soft value (128) kept.
- TexturePaintGpuGoldenTests.cs :: BlurReachFollowsTheTextureSize(512,1,1), (1024,1,1), (2048,2,3) - mirrors the BlurScale/BlurRadius table; 4096 row kept (also checks the budget fallback), behaviour covered by OneBlurStampSoftensAnEdgeTheSameDistanceAt1024And2048.

### 4. Duplicates / near-duplicates
- TexturePaintProjectionTests.cs :: SourceColorsUndoRedoRestoresBothSettingsAndPixels - same ChangeLayerChannelSources undo/redo path as SourceBlurUndoRedoAndDocumentRoundTrip; colour math covered by ProjectionSourceColorsApplyRGBAAndSharedCoverage.
- TexturePaintProjectionTests.cs :: ChannelSourceEditsUndoWithoutReplacingOtherMapsOrPlacement - add/clear/undo a normal map; SharedChannelControlsAddEditRemoveAndUndoProjectionMaps does the same and more.
- TexturePaintProjectionTests.cs :: OverlayProjectsAllCompatibleChannelsWithCommonCoverage - LegacyOverlayCanEditAndRemoveIndividualChannels and SpriteAndOverlayChannelsShare... assert the same shared overlay coverage.
- TexturePaintProjectionTests.cs :: FailedProjectionEditLeavesExistingPixelsAndHistoryIntact - same as FailedDragUpdateKeepsLastValidResultAndUndoSnapshot (missing region surface, pixels and history kept).
- TexturePaintProjectionTests.cs :: CancelGestureRestoresAllSettingsAndPixelsWithoutAddingHistory - CancelProjectionEdit covered by RepeatedDragUpdatesPreserveOriginalPixelsAndCommitOneUndoStep and the Escape steps of SceneMoveHandle/RotationRing.
- TexturePaintProjectionTests.cs :: SpriteRegionUsesItsOwnCoverageAndOrientation - cropped-sprite coverage covered by SpriteAndOverlayChannelsShareAlbedoHolesAndPartialCoverage (cropped atlas rects).
- TexturePaintProjectionTests.cs :: ChannelSpritesUseIndependentAtlasRectsAndAlbedoSilhouette - same as SpriteAndOverlayChannelsShare... sprite rows (independent atlas rects per channel, albedo silhouette).
- TexturePaintProjectionTests.cs :: MovingProjectionReplacesOutputAndMissingSourceClearsIt - ReusingProjectionTargetsMatchesFreshRenderingAndClearsPreviousPlacement checks moved output clears and null source clears.
- TexturePaintProjectionTests.cs :: SurfaceDepthFadesAtBothVolumeBoundaries (both rows) - depth fade at the back covered by SurfaceDepthFadeKeepsContactOpaqueAndFadesAtTheBack, at the front by BackfaceAngleAndDepthFadesAreIndependent.
- TexturePaintAuthoringTests.cs :: SceneSelectionPreservesVerticalOrientation - same camera/polygon as ProjectedSelectionHasContinuousCoverageAtSplitUVSeams, which also asserts top selected / bottom not.
- TexturePaintAuthoringTests.cs :: CorruptPreviousSelectionCannotPartiallyApplyACombine - same atomic multi-tile rejection as InvalidSelectionDataCannotPartiallyChangeOtherTiles.
- TexturePaintAuthoringTests.cs :: SelectionClickWithoutAreaCannotEraseSelection - UVSelectionEventsCancelSafelyAndUseTheMouseUpPosition asserts a click does not replace the region.

### 5. [TestCase] rows with no new branch
Projection:
- ProjectionMirrorsPixelsAndRetainsEditablePlacement(NormalControl, Planar) - kept Albedo/Planar and NormalControl/Wrapped.
- ResizePreservesSurfaceFrameAndOnlyChangesRequestedAxes(false) - identical assertions; locked=true kept.
- SurfaceDepthIncludesBothSidesAndRejectsBeyondItsFullLength(0,1), (.1,1), (-.5,0) - kept inside-back, inside-front, beyond-front.
- RaisedAndRecessedFacetsReceiveContinuousCoverage(false) - kept firstSurfaceOnly=true (occlusion pass).
- SceneHandlesResizeWithoutRepositioningAndRingKeepsTheNormal(false) - flag only seeds lockAspect, assertions identical.
- SceneMoveHandleFollowsSurfaceNormalPreservesSizeAndCommitsOneUndo(Planar), (Cylindrical) - mode is only echoed; Wrapped kept (has pinned points).
- RotationRingFollowsTracedCircleAcrossTurnsAndDirectionChanges(true,false), (false,true) - kept (persp,front) and (ortho,back).
- FadeKeepsSourceAlphaSingleAndSoftensEdges(AlphaOutline) - AlphaOutline has its own test (AlphaOutlineFadesAroundAnInteriorHole).
- RejectedFacesSharingUvsDoNotEraseProjection: all `rejectedFirst=false` rows (8) - every rejection kind kept once with the rejected face first (the order that erased).
- WrappedPatchFitsCurvedSurfaceAndRemainsFixedWhenModelMoves(false) - same fit assertions.
- TextureMirroringKeepsEveryChannelAndSilhouetteAligned: 6 of 9 rows - kept one row per mode covering flipX, flipY and both.
- ChannelImagesSharePlacementAlbedoAlphaAndCorrectNormalConvention(Wrapped) - wrapped channel alignment covered by TextureMirroring.
- ProjectionSourceColorsApplyRGBAAndSharedCoverage(false), FillSourceColorsApplyRGBA(true) - one texture and one sprite path kept between the two.
- ProjectionHeightUsesOwnAlphaIndependentOfAlbedo(false,false), (true,true) - kept sprite/planar and texture/wrapped.
- SourceBlurFiltersRGBAWithoutFringesOrAtlasBleed(false) - sprite row is a superset (adds atlas-bleed check).
- SpriteAndOverlayChannelsShareAlbedoHolesAndPartialCoverage: 6 of 8 rows - kept (Planar, sprite, transparent secondary) and (Wrapped, overlay, opaque secondary).
- GpuVisibilityMatchesRaycastDepthForPlanarAndWrappedPatches: 4 of 8 rows - kept a pairwise set over wrapped/frontOnly/mirrored.
- ReusingProjectionTargetsMatchesFreshRenderingAndClearsPreviousPlacement(Planar) - Wrapped kept.
- MaterialPresetPreservesAndRegeneratesWorldSpaceProjection(false), SavedProjectionRestoresSourcePatchAndRegeneratesForCurrentGeometry(false) - multipleChannels=true rows are supersets.
GpuGolden:
- SurfaceAngleCoverageMatchesAcrossCpuSingleAndBatchedStamps: (0,false,30), (2,false,30), (1,true,30), (1,false,0) - each backend and each angle setting still run; batched runs all three settings.
- BatchedPreviewRefreshesEveryDirtyTile: Metallic, AmbientOcclusion, Emission, Custom, SkinColorMask, Thickness, DetailMask - plain scalar channels take the Albedo path; kept Normal, NormalControl, Albedo, Roughness (inverted pack).
- TonalToolsMatchReferenceImage(Dodge) - same shader path with the other target colour; Dodge still covered by DodgeAndBurnOnAPaintLayerKeepItsCoverage.
- Erase/EraseOnAPaintLayer/DodgeAndBurnOnAPaintLayer/SmearAndCloneOnAPaintLayer: [Values] x [Values] (4 runs) -> (gpu,no cap), (cpu,cap) (2 runs each).
Authoring:
- ComponentReferencesExtractScalarCoverage(Green), (Blue) - same RGB component branch as Red; Alpha kept.
- GeneratedPathIgnoresTemporarySelectionButRetainsPersistentMask(1) - GPU single; CPU (0) and GPU batched (2) kept.
- PaintingAPathLayerMaskStillHonorsTemporarySelection(false) - CPU selection clipping covered by SelectionClipsBrushOnCPUAndGPU.
- ProjectedSelectionHasContinuousCoverageAtSplitUVSeams(true) - through/occlusion branch covered by SceneSelectionRespectsOcclusionUnlessThroughEnabled.
- FirstSelectionCombinesWithUnrestrictedCoverage(Add,128) - same result as Intersect; Subtract and Intersect kept.
- CombiningDifferentResolutionsKeepsPixelCenteredSoftCoverage: (Subtract,4,4), (Intersect,4,4), (Subtract,3,5) - mode does not affect resampling; kept upsample, downsample and non-uniform.
- UVSelectionEventsCancelSafelyAndUseTheMouseUpPosition: Spline, Fill, Projection, Plugin - all take the same supported-kind branch; Paint kept.
- SelectionToolbarTracksSupportedModesAndRetainsClearForStoredSelections: Spline, Fill, Projection, Plugin (true), Reference (false) - one supported and one unsupported kind kept.
- SelectionConversionReplacesLogicalLayerMasksAndUndoRestoresBothTiles(Fill), (Plugin) - Projection kept.
LayerMerge:
- MergedPaintKeepsIndependentSymmetryFrameFromRetainedRoot(0,0), (1,1), (2,0) - version is only copied; each selection kind kept once.
- GroupMergeBakesLayerHeightSamplingOnce(false) - invert=true kept.
- GroupToPaintPreservesNestedMasksOpacityAndAuthoredChannels: TestCaseSource narrowed from all 14 channels to Albedo, Normal, NormalControl, Roughness (runner 14 -> 4; counter unchanged).

### Second pass (lead asked for ~50%)
Category 5 (matrix rows):
- [P2] Projection ProjectionMirrorsPixelsAndRetainsEditablePlacement(Albedo, Planar) - NormalControl/Wrapped row kept (mirroring plus aux channel plus wrapped).
- [P2] Projection SurfaceDepthIncludesBothSides...(.3,1) - kept inside-back (-.3) and beyond-front (.5).
- [P2] Projection RotationRing...(false,false) - (ortho, from back) kept.
- [P2] Projection FadeKeepsSourceAlphaSingleAndSoftensEdges(None), (Rectangle) - Ellipse kept; None is the default in every other projection test.
- [P2] Projection RejectedFacesSharingUvsDoNotEraseProjection: bounds, footprint, visibility, fade rows - depth, backface, angle, alpha kept.
- [P2] Projection TextureMirroring...(Wrapped,true,false), (Cylindrical,false,true) - Planar flipX+flipY kept; cylinder channel alignment in CylinderWrapCoversEverySideAndKeepsChannelsAligned.
- [P2] Projection ProjectionHeightUsesOwnAlpha...(false,true); TransparentProjectionHeight...(false); SourceBlurIsIndependent...(true); SourceBlurPreservesUniformColorSpace(false) - one row each kept.
- [P2] Projection SpriteAndOverlayChannelsShare...(Planar,false,false) - overlay/wrapped/opaque row kept.
- [P2] Projection GpuVisibilityMatches...(true,true,false), (false,true,true) - (plain) and (wrapped+mirrored) kept.
- [P2] GpuGolden PaintBlendModeMatchesReferenceImage(Add), (Screen) - Normal, Multiply, Subtract, Overlay kept.
- [P2] GpuGolden SurfaceAngleCoverage...(1,false,30), (2,true,30), (0,false,0) - CPU single (backfaces) and GPU batched (hard cut) kept; single==batched parity proven by SoftBrushCoverageMatchesAcrossCpuSingleAndBatchedTiles.
- [P2] GpuGolden ProjectionDepthFadesPerPixel...(0), (1) - batched (2) kept; parity as above.
- [P2] GpuGolden BatchedPreviewRefreshesEveryDirtyTile(Albedo), (NormalControl) - Normal and Roughness (packed inversion) kept.
- [P2] GpuGolden EraseOnTheEditableBaseBringsBackTheOriginal(false,true), DodgeAndBurnOnAPaintLayerKeepItsCoverage(false,true) - GPU rows kept; CPU erase/smear/clone on layers still run in EraseOnAPaintLayer and SmearAndClone.
- [P2] GpuGolden TransferToolsMatchReferenceImage(Smear) - Clone kept; Smear still covered on a layer by SmearAndCloneOnAPaintLayer.
- [P2] Authoring ComponentReferencesExtractScalarCoverage(Red) - Alpha kept.
- [P2] Authoring CombiningSelectionsPreservesExactPixelsAndUndo(Add), (Intersect); CombiningDifferentResolutions...(Add,4,4), (Add,1,1); FirstSelectionCombines...(Intersect) - one row each kept (Subtract / non-uniform Intersect).
- [P2] Authoring GeneratedPathIgnoresTemporarySelection...(0) - batched GPU kept; CPU selection clipping in SelectionClipsBrushOnCPUAndGPU.
- [P2] Authoring AutomaticGeneratorRefreshFollowsReference...(false) - garment input row kept (also follows a reference layer).
- [P2] LayerMerge MergedPaintKeepsIndependentSymmetryFrame...(0,1), (1,0) - two-group row kept.
- [P2] LayerMerge ExternalChildReferencesPrevent...(0), (1); ExternalGroupContentAndMaskReferences...(1) - layer-reference-effect row kept in both, content row kept for groups.
Category 3/4/6/7 (whole tests):
- [P2] Projection WarpDragIsOneUndoStepAndRestoresPinsAndPixels - one-undo drag covered by RepeatedDragUpdatesPreserveOriginalPixelsAndCommitOneUndoStep; pins by WarpSubdivision and SceneMoveHandle.
- [P2] Projection RepeatedSurfaceClicksMoveImmediatelyAndUndoIndividually - (7) click-placement undo plumbing; placement covered by ClickAcrossUdimMembers and CreatingProjectionFindsTransformedSurface.
- [P2] Projection ResizePreservesSurfaceFrameAndOnlyChangesRequestedAxes - (7) reflection call of a static helper; resize behaviour driven through SceneHandlesResize.
- [P2] Projection MultipleChannelMapsCrossUdimBoundaryTogether - (4) UDIM crossing in ProjectionCrossesUdimBoundary..., multi-map in LogicalUdimEdits / channel tests.
- [P2] Projection UnsupportedChannelOverlayLeavesProjectionAndUndoUnchanged - (4) rejection-without-change also in ChannelValidationLeavesEarlierTargetsUnchanged....
- [P2] Projection RotatedNormalProjectionReorientsIntoDestinationUvBasis - (4) normal reorientation under rotation covered by ChannelImagesShare... (90 degree rotation, DirectX) and symmetry normal reflection.
- [P2] Projection ProjectionSymmetryOverlapKeepsOpacityAndInstancesStaySingle - (4) symmetry pixels covered by ProjectionMirrorsPixels / ToggleUndo / RadialCopies.
- [P2] GpuGolden BlurReachFollowsTheTextureSize - (3) last row of the BlurScale table; behaviour in OneBlurStampSoftensAnEdgeTheSameDistanceAt1024And2048.
- [P2] GpuGolden PaintingEngineDefensivelyConvertsTextureInputToGrayscaleForMaskStroke - (6) legacy-caller defensive path the editor never uses; mask grayscale covered by LayerMaskStrokeIsGrayscale....
- [P2] GpuGolden PartialAlphaPaintIsUniformAcrossSharedTriangleEdge - (4) single-dispatch twin of TriangleRestrictedBatchPreservesSharedEdgeOwnership.
- [P2] Authoring SceneSelectionPreviewShowsProtectedSelectedAndFeatheredCoverage - (7) scene tint shader colour.
- [P2] Authoring UVSelectionPreviewTintsOnlyProtectionAndRefreshesWithoutChangingSelection - (7) preview texture lifecycle.
- [P2] Authoring SelectionCancellationReleasesOnlyItsOwnMouseCapture - (7) hotControl plumbing; cancel covered by UVSelectionEvents....
- [P2] Authoring SelectionAndProjectionModeTransitionsDoNotLeaveCompetingToolsArmed - (7) tool-state plumbing.
- [P2] Authoring ReferenceCreationSelectsAnAuthoredNonAlbedoChannel - (7) default channel choice of a menu action.
- [P2] Authoring RegionOperationsPreserveSoftCoverage(Replace) - (3) one-line Combine() call.
- [P2] Authoring ProjectionInstanceKeepsOneIndependentWorldPlacement - (4) LinkedProjectionInheritsEveryMapAndRetainsOwnPlacement (Projection tests) covers the projection instance link.
- [P2] Authoring MultiTileSelectionAndMaskConversionUndoCleanly - (4) multi-tile region-to-mask undo covered by SelectionConversionReplacesLogicalLayerMasksAndUndoRestoresBothTiles.
- [P2] LayerMerge MergeSelectionPrunesRemovedLayersAndCannotLeakToAnotherTarget - (7) Ctrl-selection bookkeeping; CtrlSelectionIsIndependentOfActiveLayerAndClearsAfterMerge kept.

### BORDERLINE
- GroupToPaintPreservesNestedMasksOpacityAndAuthoredChannels: dropped channels include WrinkleHeight/Crease/Flush; if wrinkle channels merge differently from NormalControl, add WrinkleHeight back to `Channels`.
- SceneMoveHandle... kept only Wrapped: if Cylindrical placement uses a different refit path, restore that row.
- SpriteAndOverlayChannelsShare...: cut to 2 rows; (sprite, opaque secondary) and (overlay, transparent secondary) combinations no longer run.
- GpuVisibilityMatches...: pairwise 4 of 8 rows; all three-way combinations no longer run.
- SurfaceAngleCoverage...: GPU single runs only one setting (false, 30).
- [Values] -> explicit rows in four GpuGolden tests: GPU+cap and CPU+no-cap no longer run.
- CorruptPreviousSelectionCannotPartiallyApplyACombine removed as near-duplicate of InvalidSelectionData... (corrupt existing vs corrupt incoming region).
- Kept despite being plumbing-heavy: SceneHandlesResize..., SceneMoveHandle..., RotationRing... (Scene view event-driven handle tests, one or two rows each); they are the only tests of the projection gizmos.
- [P2] RejectedFaces...: 4 of the 8 rejection kinds (bounds, footprint, visibility, fade) no longer have a shared-UV regression row.
- [P2] PaintBlendMode...: Add and Screen golden images dropped.
- [P2] SurfaceAngle / ProjectionDepth GPU single-dispatch rows dropped (parity proven only by SoftBrush).
- [P2] EraseOnTheEditableBase and TransferTools(Smear) no longer run on the CPU / as a golden image.
- [P2] PaintingEngineDefensivelyConverts... removed: keep if legacy callers can still pass texture sources to mask strokes.
- [P2] SceneSelectionPreview / UVSelectionPreview removed: no remaining test checks the selection tint colours.
- [P2] ResizePreserves... removed: the numeric resize field path (lockAspect) is only covered via the scene handles.
- (pass 1 note, superseded) Short of the ~165 target (counter -103, runner -125): the rest of these four files is GPU/CPU parity, golden images, merge/undo correctness or single-instance coverage; further cuts would remove real coverage.

---

## tpe slice, part F3 (path / garment / hem / ribbon / colour files)

Counter: scratch `index.py`, where each `[TestCase]` row counts 1 and each `[TestCaseSource]` method counts 1.
**Before 459, after 212: 247 removed by the counter** (first pass 260, second pass -48).
The runner removes more than that. The two deleted `[TestCaseSource]` tests in PreviewRendering ran once per preset (44 garment presets + 16 hem presets), so about 58 more runner rows are gone. The runner total removed is about 257 in the first pass and about 155 more in the second pass (about 412 in all).

### LINE ENDINGS (important for the lead and other forks)
In this folder, HEAD stores files as **LF**, but the working copies were **CRLF** (`git ls-files --eol`: i/lf w/crlf, no .gitattributes, autocrlf=false). Git showed them as clean only because of the stat cache. Any rewrite therefore shows the whole file as changed unless it is written back as LF. All 14 edited F3 files were written as LF. `git diff --stat` shows only removed lines, plus the `[TestCase]` attribute lines that were shortened. In the second pass TexturePaintHemDepthTests.cs was also edited and written as LF (now i/lf w/lf). Other files in this folder already show whole-file diffs, for example TexturePaintAuthoringTests.cs (1863 +/-). That is another fork's edit and needs the same LF fix.

### Per file (before -> after)
| File | Before | After |
|---|---|---|
| TexturePaintPathGeneratorTests.cs | 84 | 40 |
| TexturePaintGarmentTests.cs | 62 | 28 |
| TexturePaintGarmentDepthTests.cs | 39 | 11 |
| TexturePaintGarmentRealismTests.cs | 22 | 9 |
| TexturePaintGarmentConstructionTests.cs | 18 | 10 |
| TexturePaintGarmentWidthTests.cs | 5 | 1 |
| TexturePaintHemSeamTests.cs | 21 | 16 |
| TexturePaintHemDepthTests.cs | 3 | 3 |
| TexturePaintRibbonJoinTests.cs | 58 | 25 |
| TexturePaintPathMirroringTests.cs | 31 | 14 |
| TexturePaintPathSymmetryTests.cs | 28 | 14 |
| TexturePaintPathFadeTests.cs | 25 | 16 |
| TexturePaintTileableMaterialTests.cs | 28 | 7 |
| TexturePaintColorCorrectnessTests.cs | 28 | 13 |
| TexturePaintPreviewRenderingTests.cs | 7 (runner ~65) | 5 |

### DELETE FILE
None.

### REMOVED

### 2. Default, getter or serialisation-only checks
- TexturePaintGarmentTests.cs :: ReliefPresetsDefaultToHeightWhileSavedOutputChoicesRemainExplicit. It mirrors the per-preset default flags table. Loading saved output choices goes through Normalize, which the other migration tests still cover.
- TexturePaintGarmentWidthTests.cs :: ZipperWidthSurvivesCloningAndSerializationAndDefaultsForOlderDocuments. It covers default, clone, JSON, bind and NaN for one float. ZipperDepthPersistsDefaultsAndBindsItsOwnShaderControl is the stronger twin and is kept.
- TexturePaintGarmentDepthTests.cs :: ZipperPartControlsCloneSerializeAndRetainExplicitZeroes. It covers clone/JSON of plain fields and an OutputChannels contains check.
- TexturePaintPathGeneratorTests.cs :: WoundDetailSettingsSurviveSerializationAndClone. It is a JSON/Clone round trip of plain fields. SettingsDeepCloneAndJsonRoundTripIncludeGenerators is kept.

### 3. Restates the implementation
- TexturePaintColorCorrectnessTests.cs :: ColorChannelsDecodePickerRgb (3 rows). It mirrors the IsColor switch in WorkingColor. The colour-vs-data decode is still covered end to end by DraftTextureStoresDisplayEncodedRgbAndPreservesAlpha and BrushGpuAndDraftDecodeColorsOnlyForRgb (Albedo and Roughness).
- TexturePaintColorCorrectnessTests.cs :: NumericChannelsKeepMidpointAndAlpha (8 rows). Same reason (the non-colour side of the switch).

### 4. Duplicates
- TexturePaintPreviewRenderingTests.cs :: GarmentSamplesUseTheProductionShaderWithoutEditingSettings ([TestCaseSource], every garment preset). It makes the same `TexturePaintGarmentPreview.Generate` call with the same size and the same settings-unchanged assert as ColorCorrectness EveryGarmentUsesLinearPickerColors, which also checks the rendered pixels. The `Garments()` source was removed with it.
- TexturePaintPreviewRenderingTests.cs :: EveryHemConstructionRendersAVisibleFiniteSample ([TestCaseSource], every hem preset). Same reason, against EveryHemUsesLinearThreadColors. The `Hems()` source and the `AssertPreview` helper (private, no other users) were removed with it.
- TexturePaintHemSeamTests.cs :: MaximumThreadReliefKeepsHeightInRange. HemDepth MaximumHemDepthKeepsEightCrossingRowsAndCordProfilesUnclipped makes the same 8-row max-relief range assertion and is stronger.
- TexturePaintGarmentTests.cs :: ZeroReliefAlsoFlattensBorderThreadsAndNeedleHoles(MetalZipper,false) and (PatchPocket,false). Projection-mode zero relief is covered for every preset by GarmentRealism EveryConstructionHonorsZeroReliefAndKeepsExtremeReliefUnclipped. The (WovenLabel,true) path row is kept.

### 5. [TestCase] matrices collapsed to one row per distinct branch
Rule used: CPU / single / batch backends were kept. `path` (ribbon) vs projection was kept where a test has both. directUV was kept where the expected values differ. worldSpace rows were dropped where the test only edits settings or undo state.
- TileableMaterial :: SpriteSetHasAlignedLinearDataAndFullResolution: 13 -> 3 (generic, Chainmail renamed tiles, Interlinked 4-tile/2080). Removed Woven Fabrics, Aged Leather, Denim, Rubber and Elastomers, Plastics and Coatings, Knits and Soft Clothing, Technical Weaves and Composites, Brocade and Decorative Fabrics, Wood and Natural Materials, Bone Horn and Keratin.
- TileableMaterial :: AtlasGuttersRepeatTheirOwnTileAcrossEveryChannel: 13 -> 2 (Aged Metals, Interlinked). The same 10 families plus Chainmail and Scale Armor were removed.
- ColorCorrectness :: NeutralGeneratorOutputMatchesPickerAndExportsToSrgb("TextileSurfaceGeneratorPlugin"); CpuAndGpuGeneratorsRenderTheSameLinearPigment("EdgeWearGeneratorPlugin",0).
- Garment :: SeedAndSizeAreDeterministicAndZeroAmountClears: 4 -> 1 (MetalZipper). TensionFolds, PatchPocket and FrayedTear removed.
- Garment :: IndividualZipperTeethCastLocalAlbedoShadowsWithoutAnAOTexture and ZipperPullShadesItsPerimeterAndCutoutWhileKeepingTheHoleOpen: 4 -> 2 each (Metal/projection, Coil/path).
- Garment :: ZipperThreadContactsRemainVisibleWithoutAOAndFollowThreadOpacity(true); ZipperSliderAndPullKeepTheirPhysicalShapeWhenTheProjectionGetsLonger(CoilZipper); ZipperStopsCanBeRemovedIndependentlyWithoutRemovingTheSlider(CoilZipper).
- Garment :: ClosedRibbonKeepsClothAndStitchDetailContinuousAtTheJoin: 3 -> 1 (MetalZipper). Waistband is covered by ClosedWaistbandHasNoEnds and cloth roping by HemSeam ClosedLoopFits.
- Garment :: WaistbandFinishesOpenIndependentlyAtTheActualPathEnds: 8 -> 2 ((0,false), (90,true)). 180 and -90 are rotations of the same path.
- Garment :: WaistbandEndStitchesAndContactShadowsKeepTheirPhysicalWidthOnLongStrips(90).
- Garment :: DefaultHeightAddsReliefThroughRnmAndPreservesUnderlyingFabricNormal: 6 -> 2 ((CompressionFolds,false), (FrayedTear,true)).
- Garment :: GarmentPathRoundTripsThroughDocumentAndEditorUndoWithoutOverwritingAssignedSources(false).
- GarmentDepth :: ZipperToothDesignsAndStitchPatternsHaveDistinctCoordinatedOutputs(true); ZipperTapeWidthWeaveAndCordsAreIndependentOfHardware(true).
- GarmentDepth :: EachZipperPartWritesIndependentMetalShineAndHeight: 10 -> 5 (all 5 parts, projection only).
- GarmentDepth :: ZipperStopsReachBothPhysicalEndsDespiteOrdinaryAreaFade: 8 -> 2 ((Metal,false,.5), (Coil,true,1.5)).
- GarmentDepth :: LengtheningAProjectionDoesNotMoveItsStopAwayFromThePhysicalEnd: 4 -> 1 (Metal,.5).
- GarmentDepth :: TheBottomStopCannotPaintOverTheSolidZipperPull and ZipperDepthControlsReliefAndContactWithoutChangingToothLayout: 4 -> 2 each.
- GarmentDepth :: MaximumReliefOnANarrowZipperRetainsUnclippedBevelsAndDepthResponse(CoilZipper).
- GarmentRealism :: NonZipperDepthChangesOnlyPhysicalRelief: 13 -> 2 (DirtyCuffs = material-only branch, PatchPocket = relief branch). EveryConstruction tests already iterate all presets.
- GarmentRealism :: ClothPanelContactSitsOutsideTheOverlapInsteadOfDirtyingTheWholeFace(ReinforcementPanel). It takes the same edge branch as PatchPocket.
- GarmentWidth :: ZipperWidthResizesHardwareWithoutMovingTheBackingOrStitches: 4 -> 2.
- GarmentConstruction :: ExplicitGarmentConversion…(false); GeneralPathWidth…(false,false) and (false,true); SwitchingToHemAndBack…(false); HemWidthAndNestedRows…(false). worldSpace does not change these settings-and-undo paths.
- HemSeam :: GeneratorRoundTripsThroughDocumentAndEditorUndoWithoutOverwritingAssignedSources(false).
- RibbonJoin :: RibbonSourceColorsApplyRGBAIncludingSharedAlpha 4 -> 2; RibbonSourceBlurIsSpecificToTheChannel(true); ImageAspectChoosesNearestWholeRepeatCount 4 -> 2; AspectFittingKeepsCompleteBeginningAndEndImages(3.3f,1); CroppedSpriteAspectControlsAllChannels(false); SpriteSetChannelsShareCroppedAlbedoCoverageThroughJoinsAndFlips 8 -> 2; OverlaySetChannelsShareAlbedoOrExplicitMaskCoverage 4 -> 2; AChannelWithoutAuthoredAlbedoRetainsItsOwnCoverage(0f); SharedPartialCoveragePreservesFlippedNormalsAndStraightAlphaAccumulation 4 -> 2; CrossfadeUsesComplementaryWeightsOnEveryChannelWithoutOpacitySeams 6 -> 2; TransparentEndpointImageDoesNotBleedAndOpenEndsRemainInPlace(false); ClosedRibbonCrossfadesLastImageIntoFirstWithoutAnOpacityGap 4 -> 2. The rows kept still cover every flag value (directUV, alongY, reversed, overlap 0/.5/1, endpoints, aspect, explicit mask).
- PathMirroring :: RibbonCrossingSplitUVIslandsHasNoTransparentSeamAndPreservesSourceHoles 6 -> 2 ((Albedo,false), (Normal,true)); EveryMirroredRibbonCopyKeepsBothButtCaps(false); RibbonMirrorsWholeTilesConsistentlyAcrossEveryChannel 10 -> 4; MirroredStampSamplesAndNormalsMatchForCpuSingleAndBatch 6 -> 3 (all 3 backends kept).
- PathSymmetry :: PathSelectionsRemainAvailable…(true); SelectionToolsFollowLayerContent… 6 -> 2 ((Paint,false), (Group,true)); ToolbarTurnsOffLegacyBrushMirror… 4 -> 2; LegacyEnabledFrameWithXOff…(false); LayerMirrorCheckbox…(false); RibbonRenderingUsesTheSelectedLayerFrame… 4 -> 2. The worldSpace rows with different expected transforms (LayerFrameAxes, LegacyX, TurningOffLegacyX) were kept.
- PathFade :: SavedBrushSoftnessFadesSidesWithoutSeamsOrLosingSourceAlpha 4 -> 2; SideFadeBeyondOneHundredAlsoFadesCenter 4 -> 2; LoadedPathKeepsSoftEdges…(false).
- PathGenerator :: TattooAllChannelsShareGlyphAlphaAndScalarValues(false); TextFlipsMirrorGlyphsAndAllChannelMasks 6 -> 2; TextFlipsAlsoMirrorTheDraftPreview 3 -> 1 (true,true); ShapeTattoosShareTheirSilhouetteAcrossAllChannels 3 -> 1 (the silhouette-share assert is generic); TattooDesignsHaveSolidInkAndTransparentNegativeSpace 4 -> 2 (.hooks, .flame); TribalArmControlsChangeTheActualSilhouette 12 -> 3 (count, placement, direction on .scroll); TribalSilhouettesRetainTransparentGuttersAtExtremeSettings(1); WoundNoise…(false); SutureVariation…(false); SutureHeight…(false); DraftPreviewRendersBeforePathPointsExist(ScarId); GeneratedPathEffectsFollowVisiblePixelsAndLeaveRawRasterUnchanged 10 -> 4 (Stroke, InnerGlow, BevelEdge, EdgeFade on text; all tattoo rows removed; EveryLayerEffectChangesEveryRegisteredPathGenerator covers every effect on every generator); GeneratedPathPreviewIncludesContourEffects 4 -> 2 (Stroke, InnerGlow).

### 6. Trivial one-off regressions
- TexturePaintGarmentTests.cs :: SnapAndRivetHaveDifferentConstructionAtTheSameSizeAndRepeatCount. It only asserts that two presets differ (> .0001).
- TexturePaintHemSeamTests.cs :: ZeroClothAdjustmentsAndNoThreadLeaveAlbedoTransparent. It is a 2-line zero-output check. DisablingRowsAndOutputsDoesNotLeakMaterialState and InvisibleThread… cover no-output leakage.

### SECOND PASS (counter 260 -> 212, -48; runner about -155 more)
Whole methods (weak UI plumbing / near-identical editor round trips):
- GarmentConstruction :: SharedGeneratorToggleEditsTheLoadedHemInTheActualIMGUI (IMGUI checkbox plumbing). The TexturePaintConstructionInputTestWindow helper class is kept (still used in the file).
- PathSymmetry :: LayerMirrorCheckboxControlsTheCurrentPath (IMGUI checkbox plumbing; the layer-frame behaviour is covered by LayerFrame/RibbonRendering tests).
- HemSeam :: GeneratorRoundTripsThroughDocumentAndEditorUndoWithoutOverwritingAssignedSources (same harness as Garment GarmentPathRoundTrips…, which is kept).
- HemSeam :: ExistingImageSourceCannotOverrideGeneratedOutput (trivial regression). The private reflection helpers `Private`/`Invoke`/`Field` in HemSeam lost their last users and were removed (grep: no other users in the partial class).
Matrices collapsed further (rows removed):
- GarmentConstruction: GeneralPathWidth(true,false); DisabledConstructionSelectionSurvives…(false).
- GarmentDepth: EachZipperPartWritesIndependentMetalShineAndHeight 5 -> 2 (teeth, pull; stops/slider/tang removed); ZipperStops (Metal,false,.5); TheBottomStop (Coil,true); ZipperDepthControls (Coil,true).
- Garment: ZipperStitches(true); IndividualZipperTeeth (Coil,true); ZipperPull (Coil,true); Waistband (0,false); DefaultHeight (FrayedTear,true).
- GarmentRealism: ClothPanelContact(RepairPatch). GarmentWidth: (Coil,true).
- PathFade: SavedBrushSoftness(false,1f); SideFadeBeyondOneHundred(false,false); PathSampleEndpointFade(true); EndpointFadesFollowWholePath(false,false).
- PathGenerator: TextFlips(true,false,false); TattooDesigns(".flame"); EmptyText(""); TribalArm 3 -> 1 (count); TribalSilhouettes(0); GeneratedPathEffects 4 -> 2 (Stroke, EdgeFade); GeneratedPathPreview(InnerGlow); DraftPreview(TextId).
- PathMirroring: RibbonMirrors 4 -> 2; RibbonCrossing(Albedo,false).
- PathSymmetry: Toolbar(false,false); RibbonRendering(true,false).
- RibbonJoin: one row each removed from RibbonSourceColors, ImageAspect, SpriteSet, OverlaySet, SharedPartial, Crossfade, ClosedRibbon, FittedTile (2 -> 1 each).
- ColorCorrectness: CpuAndGpu("DirtifyGeneratorPlugin",1); Neutral("NoiseGeneratorPlugin").
Runner-expanded [TestCaseSource] sweeps narrowed (counter unchanged, runner rows change):
- GarmentTests `Presets()` (AllPresetsRenderFiniteCoordinatedOutputsInProjectionAndPath): every preset x path (88) -> first preset of each TexturePaintGarmentKind x path (9 kinds, 18).
- GarmentRealism ShadingStrengthChangesContacts…: new private source `OneGarmentPerKind()` (44 -> 9; Wear covers the material-only branch). EveryConstructionHonorsZeroRelief… keeps the full `EveryGarmentConstruction()` sweep as the per-variant smoke test.
- ColorCorrectness `Garments()`: 44 -> one per kind plus Abrasion (9-10; covers the Wrinkles/Wear/Abrasion colour branches). `Hems()`: 16 -> 8 (DoubleTurnHem, Lapped, PlainPressedOpen, FrenchSeam, Piping, BoundEdge, RawFrayedHem, BarTack = every seam profile, 0/1/2-row presets).
- HemDepth HemDepthAndShadingAreIndependentForEveryConstruction: new private source `RepresentativeHems()` (same 8 presets), 16 -> 8. HemSeam `Presets()` stays on the full sweep for its own EveryConstruction test; `Patterns()` and PathGenerator `Suite()` kept (each element is distinct code).
Runner total for the second pass is about -155 (88->18, 44->9, 44->~10, 16->8, 16->8, plus the 48 counter rows).

### BORDERLINE
- TileableMaterial matrices: each row validates a different shipped asset (import settings, gutters). Collapsing them drops per-asset content validation for 10 to 11 families. If the maintainer wants that kept, a single test that loops all families gives the same coverage at 1 runner row each.
- The removed PreviewRendering tests also asserted that the GarmentPreview shader compiles with no errors. That is now implied only because the ColorCorrectness Every* tests render through it.
- Tribal arm controls (6 -> 3) and zipper parts (kept 5): the asserts are weak "image changed" checks. Further cuts are possible.
- Second pass (risky ones):
  - The garment/hem shader paths branch per preset variant. Per-variant coverage now relies on one full sweep each: GarmentRealism EveryConstructionHonorsZeroRelief… (all 44 garments) and HemSeam EveryConstruction… (all 16 hems). The other sweeps use one representative per kind/profile.
  - HemSeam GeneratorRoundTrips… removed; editor undo/document round trip is now only covered for garments (GarmentPathRoundTrips…) and paths (PathFade LoadedPathKeepsSoftEdges…). The hem settings object differs.
  - DisabledConstructionSelectionSurvives…(false) removed: the hemSelected=false restore branch is no longer exercised; only (true) remains.
  - GarmentDepth EachZipperPart now only checks teeth and pull; stops, slider and tang shader controls are covered only indirectly (ZipperStops/BottomStop tests).
  - Single-row tests (e.g. ZipperPull/IndividualTeeth now Metal projection only, Width Metal only) lose the Coil/path combination.
- TexturePaintGarmentTests is a partial class shared with ArtistGeneratorTests.cs and SurfaceDetailGeneratorTests.cs, which are not F3 files. Its shared helpers (Fixture, Difference, MeanWindow, MaximumDarkening, ConfigureZipperWithoutAO) were not removed.

---

## F4 part of slice tpe (18 files)

Counted with scratch `index.py` (each `[TestCase]` row = 1; `[TestCaseSource]` = 1).
Before 261, after 145, removed 116 (44%): 72 in the first pass and 44 in the second (items marked [P2]). Cutting further would mean removing real pixel/geometry coverage or the anatomical bone coverage the lead asked to keep.

Runner-count change that the counter does not show: `TexturePaintMaskStackTests.cs :: EveryEffectProducesFiniteGrayscaleOutput` (TestCaseSource) went from all 45 `TexturePaintMaskEffectKind` values to 10 representative kinds [P2], so the runner shows about 35 fewer cases. Combined with the 116 counter cases, the runner total drops by about 151.

| File | Before | After |
|---|---|---|
| AnatomicalRegionTests.cs | 29 | 20 |
| ArtistGeneratorTests.cs | 11 | 6 |
| ClothingFinishAndGeometryTests.cs | 11 | 7 |
| EyebrowPathGeneratorTests.cs | 27 | 15 |
| OverlayPainterSpriteSetTests.cs | 11 | 4 |
| SpriteGridOptionsTests.cs | 26 | 10 |
| SurfaceDetailGeneratorTests.cs | 14 | 7 |
| TexturePaintExposedEdgeTests.cs | 15 | 12 |
| TexturePaintLayerPreviewTests.cs | 15 | 3 |
| TexturePaintLayerSymmetryTests.cs | 17 | 11 |
| TexturePaintMaskStackTests.cs | 17 | 13 |
| TexturePaintNaturalStubbleTests.cs | 12 | 6 |
| TexturePaintNormalControlTests.cs | 12 | 7 |
| TexturePaintPbrImportTests.cs | 10 | 5 |
| TexturePaintSkinFieldTests.cs | 3 | 1 |
| TexturePaintStubbleReliefTests.cs | 6 | 3 |
| TexturePaintVDMTests.cs | 20 | 13 |
| TexturePaintVeinTests.cs | 5 | 2 |

Line endings: HEAD stores these files as LF, but the working copies were CRLF (git stat cache hid the difference). After the edits the files were written as LF, so `git diff --stat` shows only removed lines, plus a handful of lines where an attribute row list was shortened and the replaced MaskStack `Kinds` source. Braces and parentheses balance in every edited file.

### Second pass [P2] removals
- Category 6 (smoke checks and trivial one-offs):
  - SpriteGridOptionsTests.cs :: ClaheExpandsLocalContrastAndBlendsRegions, BlueNoiseDitheringAddsSubtlePeriodicLuminanceVariation, MultiOctaveNoiseUsesDifferentPeriodicSeedsPerTile, MicroWarpChangesStructureWithoutOpeningTileSeams, FrequencyScramblingChangesLowFrequenciesButPreservesMean: "changes something within bounds" smoke checks of optional texture filters.
  - SpriteGridOptionsTests.cs :: BilateralFilterReducesNoiseWhilePreservingAnEdge: a filter smoke check (see BORDERLINE).
  - SpriteGridOptionsTests.cs :: IndividualSpriteOffsetCannotMoveRectangleOutsideTexture: an argument guard.
  - SpriteGridOptionsTests.cs, helpers left unused and removed with them (grep showed no other users): TileRange, Average, MeanAbsoluteDifference, AssertPeriodicEdges (both overloads), MaxAdjacentDifference, InteriorVariance, RegionVariance.
  - EyebrowPathGeneratorTests.cs :: ArcLengthContextIgnoresRedundantPathPoints, ZeroDensityIsTransparentAndZeroLengthIsRejected, ReflectedRibbonDoesNotSnapToDistantOrInvalidSurfaces: small edge guards.
  - OverlayPainterSpriteSetTests.cs :: SpriteSetFillTilingIsClampedToSupportedRange: a clamp.
  - TexturePaintNaturalStubbleTests.cs :: StubbleColorsRemainBrownAndRootsAreSpatiallyBalanced, StubblePresetsPreservePlacementAndSeed.
  - TexturePaintVDMTests.cs :: ProjectionCanSelectVDMTypeBeforeAssigningBrush, PathSourcePopulationDoesNotDropVDMWithNoOrdinaryTexture: one-off regressions.
  - TexturePaintVeinTests.cs :: VeinDirectionRotatesTheWholeNetwork.
- Category 2 (field copy):
  - OverlayPainterSpriteSetTests.cs :: SpriteSetFillSettingsKeepProjectionTilingAndSpriteSource: a factory copies its arguments into fields.
- Category 3 (switch mirror):
  - TexturePaintLayerPreviewTests.cs :: OrdinaryLayersShowTheirOwnOutput: LayerPreviewKind is still covered by DraftSelection and GarmentPaths.
- Category 4 (near-duplicates):
  - SpriteGridOptionsTests.cs :: PolynomialGradientRemovalFlattensQuadraticLuminance: near-duplicate of BrightnessFixRemovesPlanarGradientAndPreservesAlpha.
  - EyebrowPathGeneratorTests.cs :: ParallelRasterRetainsDeterministicFragmentOrderingAndCancellation: cancellation is covered by PreparationFailureCancellationAndDisposalAreSafe.
  - EyebrowPathGeneratorTests.cs :: EveryMaterialOutputUsesIdenticalCoverageAndNeutralBackground: coverage alignment is covered by MinifiedMaterialMaps and HostRaster.
  - EyebrowPathGeneratorTests.cs :: LayerDepthIsOrderedAndContrastDoesNotRearrangeHair.
  - AnatomicalRegionTests.cs :: SlightReverseBendKeepsEnvelopeFrameInTheJointPlane: the orthonormal frame is also asserted by FullyFoldedJoints.
  - ArtistGeneratorTests.cs :: EyeTransparentCoverageAndSeedSurviveSerialization: a parameter-set JSON round trip.
  - TexturePaintMaskStackTests.cs :: DuplicatedGroupsRemapMaskInputsToTheirCopiedChildren: the same remap as Authoring's GroupDuplicationRemapsInternalReferences.
  - TexturePaintNormalControlTests.cs :: NeutralControlPreservesComposedNormal: neutral passthrough is also asserted by the ClothingFinish neutral relief and StubbleRelief "disabled restores" checks.
  - TexturePaintExposedEdgeTests.cs :: RestoredLayersKeepOverallWearWhileNewAndResetLayersUseEdges: the parameter migration is also asserted by the generated-pixel check in GeneratedWearFollowsRims.
- Category 7 (UI plumbing):
  - TexturePaintLayerPreviewTests.cs :: FloatingPreviewRemainsReachableAfterResizing, CollapsedPreviewRetainsItsHeightWhenMoved: floating-panel layout clamp.
  - TexturePaintLayerSymmetryTests.cs :: NewPaintLayerStartsDisabledEvenAfterAnEnabledLayerWasSelected: toolbar/default state.
- Category 5 rows:
  - AnatomicalRegionTests.cs :: AllLayerKindsUseIdenticalRegionCoverageAcrossChannels(Plugin); UvRasterizationUnionsMirroredOwnersWithoutDependingOnOrder(false,false): the overlapping rows already rasterize the base quad.
  - SurfaceDetailGeneratorTests.cs :: SpatialIndexDoesNotClipExtremeStretchedMarks(false).
  - ArtistGeneratorTests.cs :: WrapsProjectAndFollowPathsWithMatchingCoverage(GauzeWrap).
  - ClothingFinishAndGeometryTests.cs :: FinishOutputsShareCoverageHaveReliefAndRespectOutputSwitches(1), (2).
  - TexturePaintMaskStackTests.cs :: InvertedPasteComplementsTheEntireMaskWithoutChangingClipboard(true); WhiteAndBlackPaintedMasksReplaceDormantEntriesAndUndoEverything(false).
  - TexturePaintStubbleReliefTests.cs :: StubbleReliefRaisesHairRecessesFolliclesAndBuildsConicalPimples(0,false).
  - TexturePaintVDMTests.cs :: CoverageIsIndependentOfSignedHeight(Footprint,1f); ProjectionWritesHDRHeightWithIndependentAlpha(Wrapped).
  - TexturePaintLayerPreviewTests.cs :: CachedLayerReadbackPreservesWorkingPixelsAndActiveTarget(Roughness).
  - TexturePaintExposedEdgeTests.cs :: EdgeFadeIsLinearAndCurvesControlCoverageWithoutRimGaps(false): the CPU path is still covered by GeneratedWear(false).
  - TexturePaintPbrImportTests.cs :: ProposesKnownMapsAndLeavesUnknownFilesUnassigned("Leather_NormalDX.png").
- Runner sweep:
  - TexturePaintMaskStackTests.cs :: EveryEffectProducesFiniteGrayscaleOutput: the source now lists 10 kinds instead of all 45 (Texture, Noise, Voronoi, Stripes, Levels, Blur, Distance, Warp, Curvature, EdgeWear), one per effect family plus both sides of the `kind>=Curvature` texture branch.
- Not changed: LayerSymmetry `EveryLayerKind` (7 kinds). CloneLayer and RestoreLayer can differ for Group, Plugin and Reference layers, so the full sweep stays.

### DELETE FILE
None.

### REMOVED

### 2. Constant / default / getter / menu-path / type-exists
- EyebrowPathGeneratorTests.cs :: RegistrationAndDefaultChannelsAreAvailable: asserts the menu path string.
- SurfaceDetailGeneratorTests.cs :: ResidueDefaultsToRoughnessAndOptionalRelief: asserts three default parameter values.
- TexturePaintMaskStackTests.cs :: PaintedMaskCreationChoicesAndFactoryStartEnabledAtFullOpacity: label list and factory defaults.
- TexturePaintNormalControlTests.cs :: NormalControlIsClassifiedAsGrayscaleAuxiliaryData: channel display name and classification flags.
- TexturePaintNormalControlTests.cs :: AutomaticChannelMatchesNormalAndHasNoMaterialBinding: mostly default fields of the created channel (see BORDERLINE).
- SpriteGridOptionsTests.cs :: IndividualSpriteSettingsRoundTripSpatialAndProcessingValues: field-by-field copy through a settings DTO.
- SpriteGridOptionsTests.cs :: SavedSpriteConfigurationCloneRetainsSettingsWithoutAliasing: Clone field copies.
- SpriteGridOptionsTests.cs :: SavedSpriteConfigurationSurvivesJsonRoundTrip: plain JsonUtility round trip of serialized fields.
- OverlayPainterSpriteSetTests.cs :: OptionalSpriteNamesFallBackToImportedName: name getter fallback.
- OverlayPainterSpriteSetTests.cs :: LeatherSampleHasThreeAlignedSixteenSpriteSheets: checks the contents of a sample asset.
- OverlayPainterSpriteSetTests.cs :: SpriteSetPathSettingsKeepSpriteChannelAndNormalConvention: a factory copies its arguments into fields.
- OverlayPainterSpriteSetTests.cs :: OverlayPathSettingsKeepLiveOverlaySource: a factory copies its arguments into fields.

### 3. Restates the implementation / mirrors a switch
- SpriteGridOptionsTests.cs :: LinearSpaceConversionMatchesSrgbTransferFunctionAndRoundTrips: restates the sRGB formula constant.
- TexturePaintLayerPreviewTests.cs :: GarmentProjectionUsesItsDraftAndMissingSelectionHasAnEmptyState: mirrors LayerPreviewKind switch arms (the function stays covered by OrdinaryLayers, DraftSelection and GarmentPaths).
- TexturePaintLayerPreviewTests.cs :: OrdinaryLayersShowTheirOwnOutput(Fill), (Spline), (Projection): the same switch arm as Paint.
- TexturePaintPbrImportTests.cs :: ProposesKnownMapsAndLeavesUnknownFilesUnassigned("Leather_ORM.png"), ("Leather_RMA.png"), ("Leather_MaskMap.png"), ("Leather_Glossiness.png"): rows of a filename keyword table. Kept Albedo, NormalDX and the Ignore fallback.

### 4. Duplicates / near-duplicates
- SpriteGridOptionsTests.cs :: LeatherGridInsetRemovesTwoPixelsFromEveryCellEdge: same BuildSpriteRects path as GridRectsUseInsetAndTopLeftNamingOrder, only with other numbers.
- EyebrowPathGeneratorTests.cs :: RegenerationIsDeterministicAndDoesNotTouchUnityRandom: GenerateGroom determinism is also asserted by AppearanceStreams, HigherCount and others (see BORDERLINE for the Random-state part).
- EyebrowPathGeneratorTests.cs :: UndoRedoRestoresEditableSettings (and its local `HistoryData` class, used nowhere else): this tests Unity Undo on a string field, not painter code.
- AnatomicalRegionTests.cs :: DocumentSerializationAndUndoClonesRetainIndependentRegionSettings: the serialize/clone independence is covered by UnionMembersSurviveSerializationAndHaveIndependentUndoCopies. The rest of the test asserts enum integer values.
- TexturePaintNaturalStubbleTests.cs :: StubbleSettingsSurviveCloneAndJsonRoundTrip: a generic parameter-set clone/JSON round trip, also covered by the Eye seed serialization and other plugin tests.

### 5. [TestCase] rows that add no new branch
- AnatomicalRegionTests.cs :: BentJointsFaceAwayFromTheBend(Elbows), FullyFoldedJointsKeepFiniteOrthonormalEnvelopes(Elbows): the same envelope maths as Knees. StraightJoints keeps both rows because the outward direction differs.
- AnatomicalRegionTests.cs :: AllLayerKindsUseIdenticalRegionCoverageAcrossChannels(Fill), (Spline), (Projection): the mask is applied by the compositor regardless of kind. Kept Paint and Plugin.
- SurfaceDetailGeneratorTests.cs :: SurfaceDetailPathsAndProjectionsHaveMatchingCoverageAndRaisedRelief(MigWeld), (SolderSeam), (BrazedSeam), (GothicLace), (ScallopedLace): one weld row (TigWeld) and one lace row (FloralLace) are kept.
- ArtistGeneratorTests.cs :: WrapsProjectAndFollowPathsWithMatchingCoverage(ClothBandage), (GripTape), (AdhesiveDressing): all are Wraps kind. Kept LeatherWrap and GauzeWrap. ClothBandage is still rendered by WrapOverlapAndLiftChangeHeightWithoutMovingTheFootprint.
- ClothingFinishAndGeometryTests.cs :: NewGeneratorReliefPreservesUnderlyingHeightAndNormalAndHonorsAuthoredBlend(1), (2): the relief-preserving blend is host behaviour shared by every plugin. FinishOutputs... keeps all three plugins.
- OverlayPainterSpriteSetTests.cs :: ImportedSpriteSuffixDeterminesCrossSheetIndex("LeatherStampsAlbedoMap_15", 15): the same branch as "_0".
- TexturePaintNaturalStubbleTests.cs :: StubblePresetsPreservePlacementAndSeed(1), (2), (3): the same Apply path. Kept (0).
- TexturePaintStubbleReliefTests.cs :: StubbleReliefRaisesHairRecessesFolliclesAndBuildsConicalPimples(1,false), (0,true): kept (0,false) and (1,true), which still cover both directions and both upload paths.
- TexturePaintVDMTests.cs :: SignedHeightSurvivesGPUConversionWithoutLuminanceOrClamping(0f), (3f): kept (-2f), the unclamped negative case.
- TexturePaintVDMTests.cs :: UnsupportedPathModePreservesPixels(Filled): the same rejection branch as Continuous.
- TexturePaintVeinTests.cs :: BranchingVeinsDoNotEncloseGridCells(7), (42): extra seeds through the same code. Kept 1731, which also writes the QA image.
- TexturePaintSkinFieldTests.cs :: BruisesRemainContinuousAcrossCellAndNearestSeedBoundaries(7), (42): extra seeds. Kept 1731, which also writes the QA image.
- TexturePaintLayerSymmetryTests.cs :: MasterOffOverridesOldAxesAndBrushSettingsOnTheSelectedLayer(Projection): the same path as Paint. Spline is kept because it is a separate branch.
- TexturePaintLayerSymmetryTests.cs :: UndoRedoAfterSwitchingLayersRestoresOnlyTheEditedFrame(Spline), (Projection): the undo of the frame does not depend on layer kind.
- TexturePaintLayerSymmetryTests.cs :: OldMirrorAndBrushFlagsMigrateOnlyForUnversionedLayers(Paint,true), (Spline,false): kept (Paint,false) and (Spline,true), which still cover both kinds and both flags.
- TexturePaintLayerPreviewTests.cs :: FloatingPreviewRemainsReachableAfterResizing(640,480), (1920,1080): the same clamp. Kept 360x300.
- TexturePaintLayerPreviewTests.cs :: GarmentPathsUseDraftSettingsWithoutChangingTheLayer(true): the hem arm of the same switch.
- TexturePaintNormalControlTests.cs :: LineHeightProducesExpectedRecessedOrRaisedSlopes(1f,-1): a sign-symmetric twin of (0f,1).
- TexturePaintNormalControlTests.cs :: LayerRadiusPreservesTransparentExportAndDirtyUpdates(true): invert is already asserted in PathHeightStrengthDoesNotRescaleOtherNormalControlLayers.
- TexturePaintExposedEdgeTests.cs :: ThinBevelTrianglesRetainGeometricNormals(1f): the ordinary scale. Kept the .001 edge case.

### 6. Trivial one-off regressions
- SpriteGridOptionsTests.cs :: InsetCannotConsumeAnEntireCell: an argument guard. The sibling guard test IndividualSpriteOffsetCannotMoveRectangleOutsideTexture is kept.
- EyebrowPathGeneratorTests.cs :: ResolutionAndPreviewQualityOnlyChangeSampling: geometry independence of resolution, already implied by groom generation not taking resolution.

### 7. Narrow UI / editor-window plumbing
- SpriteGridOptionsTests.cs :: PreviewBestFitUsesAvailableHeightInAWideColumn, PreviewBestFitUsesAvailableWidthInATallColumn: preview rectangle layout maths.
- EyebrowPathGeneratorTests.cs :: ProceduralPathEditsDebounceForTwoSecondsAndExplicitUpdateIsImmediate: a reflection check of the stage-window debounce timer.
- EyebrowPathGeneratorTests.cs :: UvPathSceneCurveExistsWithoutSelectingAPointAndTracksEdits: a reflection check of the scene-view curve drawing helper.
- TexturePaintLayerPreviewTests.cs :: FloatingTitleControlsReopenTheCollapsedPreviewAndMoveIt: simulated IMGUI clicks on a floating panel title.

### BORDERLINE
- [P2] MaskStack EveryEffectProducesFiniteGrayscaleOutput subset: 35 effect kinds lose their per-kernel finite/grayscale smoke check. A newly added effect is also no longer covered automatically. This is the riskiest second-pass change.
- [P2] SpriteGrid filter tests removed (CLAHE, bilateral, blue noise, multi-octave, micro-warp, frequency scrambling, polynomial gradient): those filters no longer have any test. Poisson, tile normalization, seamless, seam-blend and brightness are kept.
- [P2] ClothingFinish FinishOutputs (1), (2): the LeatherCoatedFabric and PrintAging plugins no longer have an output-coverage test.
- [P2] EdgeFade CPU row and StubbleRelief (0,false): the CPU paths are now covered by one test each.
- EyebrowPathGeneratorTests.cs :: RegenerationIsDeterministicAndDoesNotTouchUnityRandom (removed): it was the only check that UnityEngine.Random state is left untouched. Restore it if that matters.
- TexturePaintNormalControlTests.cs :: AutomaticChannelMatchesNormalAndHasNoMaterialBinding (removed): it also checked that the auto-created channel matches the Normal size. It was the only test of TextureStore.EnsureNormalControlChannel (a private method).
- EyebrowPathGeneratorTests.cs :: UvPathSceneCurveExistsWithoutSelectingAPointAndTracksEdits (removed): it also covered MoveTwoDimensionalSplinePoint keeping the spline in UV space. ReleaseIntegration's ScenePositioningOfTwoDimensionalPointKeepsSplineInTextureSpace likely covers that (another fork's file).
- SurfaceDetailGeneratorTests.cs (removed rows): weld and lace presets may use separate generator branches inside a kind. One per kind kept.
- TexturePaintMaskStackTests.cs :: EveryEffectProducesFiniteGrayscaleOutput and TexturePaintLayerSymmetryTests.cs :: CloneAndDocumentRoundTripPreserveAnIndependentFrameForEveryLayerKind (kept): TestCaseSource over every enum value, so the runner shows about 45 and 6 cases. They are kept as cheap smoke coverage and could be cut to a subset if the runner count matters.
- AnatomicalRegionTests.cs (kept the rest): bone/skeleton-driven coverage, left alone per the brief.
- ClothingFinishAndGeometryTests.cs :: FinishOutputsShareCoverageHaveReliefAndRespectOutputSwitches(0/1/2) (kept): three different plugins.
