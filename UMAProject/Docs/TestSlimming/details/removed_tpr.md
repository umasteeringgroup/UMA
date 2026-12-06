# Slice `tpr`: UMA.TexturePaint.Tests (PlayMode), `Assets/UMA/OverlayPainterTests/Runtime`

All 28 files were reviewed. After pass 1 and pass 2, all 27 remaining files are edited (removals only); MirroringTests.cs
was deleted by the lead. Nothing was compiled or run. Brace balance is 0 in every file.
Line endings: HEAD stores these files as LF, but the working copies were CRLF (the stat cache hid the difference), so every
edited file was normalised back to LF. `git diff --stat` shows 1773 deleted lines and 6 inserted lines. The 6 inserted lines
are one-line `[TestCase]` rewrites (MakeupCoatingTests.cs x4, SurfaceDetailHostTests.cs, CoordinateMappingTests.cs), each
of which only drops rows.

**Final: 313 -> 156 (157 removed, 50.2%).** Pass 1 reported 198, but a recount of the files gives 199 (one row was miscounted in pass 1). Pass 2 removed 43 more. The final 156 comes from counting the [Test]/[UnityTest] methods and [TestCase] rows in the files as they are now.

## Counts (test cases as the runner shows them)

| File | Before | After pass 1 | After pass 2 |
|---|---|---|---|
| ArtistGeneratorHostTests.cs | 2 | 1 | 1 |
| CoordinateMappingTests.cs | 31 | 24 | 18 |
| DocumentModelTests.cs | 18 | 9 | 8 |
| ExportModelTests.cs | 6 | 2 | 2 |
| FabricFuzzGeneratorTests.cs | 13 | 4 | 3 |
| LayerOrderingTests.cs | 6 | 6 | 4 |
| MakeupCoatingTests.cs | 20 (actually 21: the TSV counted one `[TestCase(false),TestCase(true)]` line as 1 row) | 12 | 10 |
| MaskAndMeshMapTests.cs | 10 | 5 | 4 |
| MaterialPresetModelTests.cs | 2 | 2 | 2 |
| MirroringTests.cs | 1 | 0 (deleted by lead) | 0 |
| NormalTouchupTests.cs | 2 | 2 | 1 |
| PerformancePrecisionTests.cs | 7 | 5 | 3 |
| PluginApiV2Tests.cs | 50 | 38 | 30 |
| PluginClothColorTests.cs | 3 | 2 | 2 |
| PluginGarmentMaterialTests.cs | 10 | 6 | 4 |
| PluginMeshMapContractTests.cs | 3 | 3 | 2 |
| PluginParameterMigrationTests.cs | 6 | 4 | 4 |
| PluginProjectionTests.cs | 20 | 12 | 10 |
| PluginQuiltPuffTests.cs | 16 | 8 | 6 |
| PluginQuiltSpriteSetTests.cs | 6 | 5 | 4 |
| PluginSpriteReferenceTests.cs | 4 | 2 | 1 |
| ReleaseQualityMatrixTests.cs | 20 | 9 | 7 |
| SlotTargetTests.cs | 18 | 12 | 10 |
| SplineTests.cs | 18 | 13 | 10 |
| StrokeHistoryTests.cs | 3 | 2 | 2 |
| StrokeSamplingTests.cs | 5 | 4 | 3 |
| StubbleWorldDirectionTests.cs | 10 | 4 | 3 |
| SurfaceDetailHostTests.cs | 3 | 3 | 2 |
| **Slice total** | **313** | **198** | **156 (157 removed, 50.2%)** |

## Pass 2 removals (43), grouped by category. All are marked (pass 2) and come on top of the pass-1 lists below.

### Category 4 / pass-2 rule "one representative per behaviour; keep the deepest test" (pass 2)
- PluginApiV2Tests.cs :: AtlasScatterTextureProducesStampColorAndRelief (pass 2): atlas mode is already run through the host by TextileSurfaceModes...
- PluginApiV2Tests.cs :: AtlasScatterWithoutTextureReportsRequirementAndRetainsCachedOutput (pass 2): keep-cache-on-failure is covered by FailedPluginLayerRegenerationRetainsPreviousCachedLayer.
- PluginApiV2Tests.cs :: SnapshotMemoryBudgetRejectsReadBeforePluginRuns (pass 2): budget rejection is kept in CommandMemoryBudget...; snapshot budget=1 is still used by ClothTexture and DynamicMeshMap tests.
- PluginApiV2Tests.cs :: DataChannelRejectsColorEncodedPayload (pass 2): transaction validation is kept in UndeclaredChannelFailsBeforeCommit.
- PluginApiV2Tests.cs :: SignedCurvatureSeparatesConvexAndConcaveBends (pass 2): a unit test; the convex/concave behaviour is run end to end by Agify and DirtifyAndEdgeWear.
- PluginApiV2Tests.cs :: ChannelOperationsRegeneratesBeforeFirstSave(null) (pass 2): unsaved-surface handling is kept in UnsavedSurfaces... and SavingAfterPluginSnapshot...
- PluginApiV2Tests.cs :: ComplexParametersCloneWithoutSharingCurvesOrStripeEntries (pass 2): non-sharing is kept in ResetToDefaults... and QuiltSpriteSetSelectionClones...
- PluginQuiltPuffTests.cs :: QuiltRoundnessProducesFullerPaddingInRectangularNormalControlOutput (pass 2): the slow host version of QuiltRoundnessBroadens...
- PluginProjectionTests.cs :: RustProjectionSettingActuallySwitchesBetweenUvAndWorldCoordinates (pass 2): same flat/world switch as ClothFlatModeIgnoresWorldMaps...
- PluginProjectionTests.cs :: ClothTriplanarUsesTheCorrectWorldPlaneForEveryChannel (pass 2): all three planes are checked by ClothTriplanarBlendsAllThreeAxes...
- FabricFuzzGeneratorTests.cs :: DepthOnlyChangesHeightAndRetainsRoundedUnclippedPeaks (pass 2): depth/shading independence is kept in Garment...DepthAndShadingRemainIndependent and Fabric Shading...
- NormalTouchupTests.cs :: TouchupPreservesLengthAndMovesTowardVertexNormal (pass 2): FullStrength... is kept.
- CoordinateMappingTests.cs :: StrokeCoverageAccumulatesOnlyTheRemainingPartialAmount (pass 2): SoftBrushEdge... runs the same coverage capping.
- CoordinateMappingTests.cs :: ConservativeTriangleClipClosesSubTexelGapBetweenAdjacentTriangles (pass 2): TrueUvBoundary... and SharedEdgeTexel... are kept.
- CoordinateMappingTests.cs :: BrushFootprintRetainsEveryIntersectedTriangleWithinOneUVBranch (pass 2): RetainsBothUVBranches... is kept.
- CoordinateMappingTests.cs :: ClosestSurfaceProjectionUsesWorldPositionAndNormalSideInsteadOfOverlappingUVs (pass 2): ConnectedSurfaceProjection... is kept.
- CoordinateMappingTests.cs :: BackfaceContactsAgreeWithPixelCoverageAtDefaultAngleLimit (pass 2): backface handling is kept in SurfaceAngleFade... and SelectedTargetRaycast...
- DocumentModelTests.cs :: AddingLayerToActiveGroupCreatesChild (pass 2): group parenting is covered by LayerOrderingTests.
- LayerOrderingTests.cs :: RemoveLayerSelectsNearestRemainingLayer, MoveLayerPreservesActiveLayerIdentity (pass 2): the group versions (cascade remove, subtree move) also check active-layer tracking.
- PerformancePrecisionTests.cs :: MapBuildHonorsCancellationBeforeAllocating (pass 2): mesh-map cancellation is kept in CheapMeshMapsUpgradeWithoutLosingCanceledCache.
- PerformancePrecisionTests.cs :: MetricsExposeRollingP95AndMaximum (pass 2): a narrow metrics helper.
- SplineTests.cs :: StraightTangentsPointTowardAdjacentNodesInWorldAndUvSpace (pass 2): StraightTangentRefreshes... is kept.
- SplineTests.cs :: RibbonSamplesCompleteTilesAtIntervalCentersWithoutEndpointOverlap (pass 2): RibbonFitsOnlyWholeSourceTiles... is kept.
- SplineTests.cs :: RibbonSlicesKeepContinuousFootprintsAndContiguousSourceRanges (pass 2): ReversedVerticalRibbonSlices... is kept.
- SlotTargetTests.cs :: LogicalPathCreationCopiesAuthoredChannelSourcesToEveryMember (pass 2): LogicalLayerCreation... is kept.
- StrokeSamplingTests.cs :: PartialPaintOnTransparentLayerKeepsStraightColor (pass 2): CappedStrokeDeposit... is kept.
- ReleaseQualityMatrixTests.cs :: ProductionTextureResolutionAllocatesAndReleases(4096) (pass 2): slow; allocate/release is kept in RepeatedResourceLifecyclesReturnToBaseline.

### Category 5: rows (pass 2)
- MakeupCoatingTests.cs :: MakeupIsMirroredDeterministicAndChannelAligned(6); CoatingHostWritesRaisedAndRecessedMaterialWithSharedAlpha(false) (pass 2).
- MaskAndMeshMapTests.cs :: CreatureCovers...(0,false,16) (pass 2). Kept (1,true,64).
- StubbleWorldDirectionTests.cs :: StubbleWorldDownResolves...(0,false,0) (pass 2). Kept (135,true,35).
- PluginQuiltPuffTests.cs :: QuiltPuffsHaveSmoothCrowns...(1,8,.4) (pass 2).
- PluginSpriteReferenceTests.cs :: MissingOptionalSpriteReferences...(false,false) (pass 2). Kept (true,true).
- PluginQuiltSpriteSetTests.cs :: QuiltSpriteSetRandomChoice...(2) (pass 2).
- SlotTargetTests.cs :: OnlyExistingMaterialModesUseReadOnlyMaterialSources(UseExistingMaterial) (pass 2).
- ReleaseQualityMatrixTests.cs :: SupportedUmaMaterialPipelineKeywords...(_NormalMap) (pass 2).
- PluginGarmentMaterialTests.cs :: GarmentMaterialDepthAndShading...(3), TextileAccentAmount...(1,false) (pass 2).
- PluginMeshMapContractTests.cs :: DynamicMeshMapRequestsCannotExceedTheDeclaredContract(false) (pass 2). Kept the plugin-layer row.
- PluginApiV2Tests.cs :: StubbleMakerCoverageDefaults...(0,false) (pass 2).
- SurfaceDetailHostTests.cs :: SurfaceDetailPluginHistoryAndCancellation(false) (pass 2). Residue is also covered by SurfaceDetailGeneratorTests in the editor assembly.
- CoordinateMappingTests.cs :: ProjectedBrushKeepsSoftEdgeBeyondSphereAndPartialDepthTriangles(false) (pass 2). Kept the crossesDepth row.

## DELETE FILE

- `Assets/UMA/OverlayPainterTests/Runtime/MirroringTests.cs` (+ `.meta`). Already deleted by the lead. 1 case removed. Category 3: `GlobalXMirrorIsAnInvolution`
  checks `x -> -x` twice, which restates the formula. The real mirror behaviour is covered by the makeup mirroring tests
  (`MakeupIsMirroredDeterministicAndChannelAligned`). Used elsewhere: none (the class has no helpers).

## REMOVED

### Category 2: constants, defaults, getters/setters, descriptor or schema existence
- DocumentModelTests.cs :: DocumentChannelRetainsSharedCoverageAlphaMode: SetSourceSettings/GetSourceSettings round trip of two fields.
- DocumentModelTests.cs :: PixelDataCanUseExternalTextAssetStorage: property getters over a TextAsset.
- DocumentModelTests.cs :: NewChannelSettingsAreIndependentFromLayerOpacity: default opacity value.
- DocumentModelTests.cs :: NewPathLayersDefaultToRibbonApplyMode: default enum and bool.
- DocumentModelTests.cs :: EditableTextureRevisionChangesWhenContentIsReplaced: a counter increments.
- DocumentModelTests.cs :: SplineSettingsCloneRetainsAssetReferencesAndValues: field-by-field Clone copy.
- DocumentModelTests.cs :: SkinAndNormalControlChannelsSurviveDocumentSerialization: JsonUtility round trip of plain serialized fields.
- ExportModelTests.cs :: ChannelSelectionAndInversionAreIndependent: flag-mask getters.
- ExportModelTests.cs :: ExportContentModeDefaultsToFlattenedAndSurvivesSerialization: default enum plus JsonUtility field.
- ExportModelTests.cs :: ExportRecordsSurviveRecipeStateSerialization: JsonUtility field round trip.
- ExportModelTests.cs :: WorkspaceLayoutAndBrushShelfSurviveRecipeStateSerialization: JsonUtility round trip of UI layout fields.
- FabricFuzzGeneratorTests.cs :: ReliefControlsAndAoAreDeclaredOnlyForFabric: descriptor min/max/default/displayName constants.
- MaskAndMeshMapTests.cs :: LayerChannelCloneRetainsLocksAndContribution: field-by-field Clone copy.
- PerformancePrecisionTests.cs :: StrokeDiagnosticsAreDisabledByDefaultAndCanBeStoppedImmediately: default flags and setter.
- PluginApiV2Tests.cs :: WeatheringPluginsExposeIndependentSpreadAndFractalControls: parameter ids exist (generation is covered by Agify/Dirtify tests).
- PluginApiV2Tests.cs :: ScarGeneratorDocumentsAndReadsTheCustomRibbonGuide: descriptor strings. Scar generation is covered by AAAOrganic... and by TexturePaintCustomGuideTests in the other assembly.
- PluginApiV2Tests.cs :: ScratchDentGeneratorExposesCombatMorphologyAndPbrChannels: parameter ids exist (generation covered by AAAOrganic...).
- PluginApiV2Tests.cs :: DrippingCorrosionUsesGpuContractAndMeterScaledDefaults: kernel-name string and default values. Also used in TexturePaintColorCorrectnessTests.
- PluginProjectionTests.cs :: ClothKeepsColorControlsTogetherAndDefaultsToFlatMapping: inspector section ordering and a default.
- SlotTargetTests.cs :: SurfaceResolvesSlotForEachTriangle: array lookups.
- SlotTargetTests.cs :: SelectedSlotsRoundTripThroughStageState: JsonUtility list round trip.

### Category 3: restates the implementation or a switch table
- CoordinateMappingTests.cs :: BarycentricCoordinateMapsToExpectedUV: weighted-sum formula.
- CoordinateMappingTests.cs :: MeshTriangleMappingUsesTriangleAndBarycentricCoordinate: same formula through a mesh.
- PluginApiV2Tests.cs :: AgifyCurvatureContrastRestrictsWeakEdgeCoverage: a pow-curve direction check.
- PluginApiV2Tests.cs :: OrganicGeneratorsSnapshotOnlyTheirRequiredInputs: rebuilds the per-type read-mask table in the test.
- StrokeSamplingTests.cs :: SourceOverAlphaUsesHardnessCoverageOnce: the alpha-over formula.
- ReleaseQualityMatrixTests.cs :: SupportedUmaMaterialPipelineKeywordsResolveToLogicalChannels: 7 of 9 rows (`_MainTex`, `_BumpMap`, `_MaskMap`, `_MetallicGlossMap`, `_OcclusionMap`, `_RoughnessMap`, `_EmissionMap`) only mirror the name table. Kept `_BaseMap` (Texture) and `_NormalMap` (NormalMap channel type).

### Category 4: duplicates or near-duplicates (the stronger test is kept)
- ArtistGeneratorHostTests.cs :: AdvancedEmbroideryGeneratesCoordinatedChannelsThroughHost: embroidery mode is already run through the host by TextileSurfaceModes... and TextileAccentAmount...(1,false).
- CoordinateMappingTests.cs :: StrokeCoverageStopsAtOneHundredPercent: subsumed by StrokeCoverageAccumulatesOnlyTheRemainingPartialAmount, which also ends at 1.
- CoordinateMappingTests.cs :: SharedBrushProjectionUsesOneWorldPlaneAcrossTileTriangles: subsumed by SharedProjectionOriginMatchesAcrossBentTriangles...
- CoordinateMappingTests.cs :: BrushProjectionPreservesWorldSizeAcrossDifferentUVDensities: same; that test checks brush-space positions across two UV densities.
- CoordinateMappingTests.cs :: ProjectionPadsOuterEdgesButNotSharedMeshEdge: same masks are asserted by DuplicatedHardEdgeVerticesStillSharePaintOwnership (the harder, buddy-vertex case).
- CoordinateMappingTests.cs :: TriangleRestrictedProjectionClipsPixelsToItsOwnUVTriangle: basic PointInsideTriangle, covered by the three conservative-edge tests.
- DocumentModelTests.cs :: ImageAdjustmentsCloneAndNormalizeAllChannelSpecificSettings: clone plus clamp, same as ChannelAdjustmentsCloneNormalizeAndResetToNeutral.
- DocumentModelTests.cs :: LayerEffectsCloneOwnsIndependentCurves: clone independence is covered by LayerEffectStackPreservesOrderInstancesAndTextureTransforms, and curve deep copy by ChannelAdjustments... (see BORDERLINE).
- MaskAndMeshMapTests.cs :: ProceduralMeshMapCacheBuildsAllRequiredMaps: covered by CheapMeshMapsUpgradeWithoutLosingCanceledCache (all maps not null, cache identity).
- PerformancePrecisionTests.cs :: CapturedStrokeReportIncludesGrowthGeometryAndRasterCounters: report text formatting only.
- PluginApiV2Tests.cs :: CancellationBeforeSnapshotCannotCommit: a pre-cancelled token is also tested by Eye/Makeup/SurfaceDetail host tests, and CancellationDuring... is stronger.
- PluginApiV2Tests.cs :: ParameterProfilesRoundTripWithoutSharingInstances: RestoringOldPluginProfilesMergesNewDefaults... covers restore, and more.
- PluginApiV2Tests.cs :: DiscoveryIgnoresPrivatePluginTestHelpers: only checks diagnostics for private nested types. Discover() still runs elsewhere (none left in this slice; see BORDERLINE).
- PluginApiV2Tests.cs :: PluginPixelSamplingUsesTexelCentersWithoutSofteningEdges: the texel-centre convention is also pinned by PluginPixelSamplingInterpolatesBetweenTexelCenters.
- PluginParameterMigrationTests.cs :: NewlyAddedCurveAndStripeDefaultsAreIndependentBetweenLayersAndSchema: same as ResetToDefaultsRestoresEveryParameterKindWithoutSharingMutableDefaults.
- SlotTargetTests.cs :: CatalogBindsEachMemberToItsPhysicalTextureSet: BindTextureSets is exercised and checked through Activate in LogicalLayerCreationLinksAndActivatesEveryUdimMember.
- SlotTargetTests.cs :: LogicalPluginCreationPreservesFutureOutputSettingsBeforeGeneration: same copy-to-peers path as the layer and path creation tests.
- SplineTests.cs :: BezierControlsChangeSampledCurve: weaker than the InsertPoint and SharpBezier sampling tests.
- SplineTests.cs :: InsertPointSplitsBezierWithoutMovingCurveMidpoint: subsumed by InsertPointAtRequestedFractionPreservesBothBezierSubcurves.
- SplineTests.cs :: AdaptiveCurveSamplingMaintainsGapFreeArcLengthSpacing: same as ReleaseQualityMatrixTests.SharpBezierCurveHasNoGaps... (kept, it is stronger).
- SplineTests.cs :: BrokenTangentsCanBeEditedIndependently: one setter, covered by the corner/straight handle tests.
- SplineTests.cs :: EditingAStraightHandleChangesItToCustom: same path as EditingACollapsedCornerHandleChangesItToCustom (kept).
- StrokeHistoryTests.cs :: UndoAndRedoRestoreGpuTextureTile: same undo/redo as PerformancePrecisionTests.HistoryStoresOnlyTouchedFormatPreservingTiles (stronger).

### Category 5: `[TestCase]` rows that add no new branch
- FabricFuzzGeneratorTests.cs :: DepthOnlyChangesHeightAndRetainsRoundedUnclippedPeaks(1..4): kept (0). Family presets go through the same depth path; FixedSeed and AAAOrganic still run other families.
- FabricFuzzGeneratorTests.cs :: ShadingOnlyChangesAlbedoAndContactOcclusion(0..3): kept (4).
- MakeupCoatingTests.cs :: MakeupIsMirroredDeterministicAndChannelAligned(1,2,3,4,5): kept (0) and (6). Style 3 is still run by four other tests.
- MakeupCoatingTests.cs :: BoundaryControlsMoveEveryMakeupPattern(0,6): kept (4).
- MakeupCoatingTests.cs :: CoatingsHaveRaisedDamageAndExposedSubstrate(0,1): kept (2). Style 1 is still run through the host by CoatingHostWrites...
- MaskAndMeshMapTests.cs :: MeshMapsCoverFullUvRectangleAtTexelCenters(true): mirrored winding is still covered by CreatureCovers...(1,true,64).
- MaskAndMeshMapTests.cs :: CreatureCoversDiagonalAndMirroredBoundariesWithCoarserMeshMaps(0,true,32), (1,false,32): kept (0,false,16) and (1,true,64).
- PluginApiV2Tests.cs :: ChannelOperationsRegeneratesBeforeFirstSave(""): same null-or-empty branch as (null).
- PluginApiV2Tests.cs :: StubbleMakerCoverageDefaultsToFullAreaAndPreservesMasksAndShapes(1,false): same "saved shape" assertion branch as (0,false).
- PluginClothColorTests.cs :: DyedClothKeepsAuthoredColorThroughCompactUpload(.15,.4,.7): the dark row is the precision edge case.
- PluginGarmentMaterialTests.cs :: GarmentMaterialDepthAndShadingRemainIndependent(0,1,2): kept cloth (-1) and textile atlas (3).
- PluginGarmentMaterialTests.cs :: TextileAccentAmountChangesOnlyColorInEmbroideryAndAtlas(3,false): kept (1,false) and (3,true).
- PluginParameterMigrationTests.cs :: ExecutingOldPluginParametersHydratesTheSnapshotBeforeThePluginReadsIt(false): the plugin-layer row runs the same hydration and also checks the recorded parameters.
- PluginProjectionTests.cs :: ClothTriplanarUsesTheCorrectWorldPlaneForEveryChannel(1,5,23), (2,5,11): all three planes are weighted and checked by ClothTriplanarBlendsAllThreeAxesUsingWorldNormals.
- PluginProjectionTests.cs :: ClothStripeAnglesRenderIndependentlyOfDirectionPreset(-45,…), (0,…), (90,…): kept (45). Preset angles are covered by LegacyStripeDirectionsRetainAnglesAndPresetsResetCustomAngles.
- PluginProjectionTests.cs :: ClothMappingTransformMovesCoordinatesAndBlendNormalsTogether(0), (1): kept (2). The rotation path is shared; only the Euler axis differs.
- PluginQuiltPuffTests.cs :: QuiltPuffsHaveSmoothCrownsAndNoDiagonalCrease(0,1.7,.4), (0,8,3), (1,.25,3), (1,1.7,1): kept (0,.25,1) and (1,8,.4), one per pattern at opposite roundness extremes.
- PluginQuiltPuffTests.cs :: QuiltRoundnessBroadensTheCrownWithoutReducingPuffHeight(1): kept (0).
- PluginQuiltPuffTests.cs :: QuiltWavePaddingHasSmoothCrestsAndContinuousCellBoundaries(8f): kept (.25f).
- PluginQuiltPuffTests.cs :: QuiltPanelAtlasFitsOneSelectedImageToEachPanelWithoutTileBleed(1): kept (0).
- PluginQuiltPuffTests.cs :: QuiltPanelAtlasRandomChoiceIsStableWithinPanelsAndIndependentOfStampGrid(1): kept (0).
- PluginQuiltSpriteSetTests.cs :: QuiltSpriteSetRandomChoiceStaysWithinEnabledTilesAndAlignsChannels(1): kept (0) and (2).
- PluginSpriteReferenceTests.cs :: MissingOptionalSpriteReferencesDoNotPreventGeneration(false,true), (true,false): kept (false,false) and (true,true), so each flag value is still run.
- ReleaseQualityMatrixTests.cs :: ProductionTextureResolutionAllocatesAndReleases(1024), (2048): kept (4096).
- ReleaseQualityMatrixTests.cs :: EditableTargetPreservesItsDeclaredFormatPrecision(ARGB32), (ARGBHalf): kept (ARGBFloat), the tightest tolerance.
- SlotTargetTests.cs :: OnlyExistingMaterialModesUseReadOnlyMaterialSources(Atlas), (NoAtlas): kept (UseExistingTextures, true) and (UseExistingMaterial, false).
- StubbleWorldDirectionTests.cs :: StubbleWorldDownResolvesRotatedMirroredAndSkewedSurfaceMetric(45,false,0), (90,true,0), (0,true,-60): kept (0,false,0) and (135,true,35) (rotation + mirror + angle).
- StubbleWorldDirectionTests.cs :: StubbleWorldDownGeneratesAlignedStrandsAndRootRedness(false,false), (false,true), (true,false): kept (true,true). Its UV-direction tail still checks the unrotated dx>dy case.

## BORDERLINE (for the maintainer): riskiest cuts first, restore from git if needed
- (pass 2) PluginApiV2Tests.cs :: SignedCurvatureSeparatesConvexAndConcaveBends. This was the only direct unit test of `ProceduralMeshMapBuilder.BuildVertexSignedCurvature`; it is now covered only through the Agify and Dirtify generator outputs.
- (pass 2) FabricFuzzGeneratorTests.cs :: DepthOnlyChangesHeightAndRetainsRoundedUnclippedPeaks. This was the only clipping/headroom check for Fabric Fuzz relief. Garment...DepthAndShading checks the same rule for the cloth and textile plugins.
- (pass 2) CoordinateMappingTests.cs :: ConservativeTriangleClipClosesSubTexelGapBetweenAdjacentTriangles and BackfaceContactsAgreeWithPixelCoverageAtDefaultAngleLimit. Both were narrow seam/backface guards for brush coverage. The remaining sibling tests cover the same functions, but with other inputs.
- (pass 2) PluginApiV2Tests.cs :: DataChannelRejectsColorEncodedPayload. This was the only check that sRGB payloads are rejected on data channels.
- (pass 2) PluginApiV2Tests.cs :: SnapshotMemoryBudgetRejectsReadBeforePluginRuns. This was the only check that a snapshot over the budget fails before the plugin runs.
- (pass 2) ReleaseQualityMatrixTests.cs :: ProductionTextureResolutionAllocatesAndReleases. This was the only 4096^2 allocation gate.
- (pass 2) SplineTests.cs :: RibbonSlicesKeepContinuousFootprintsAndContiguousSourceRanges. This was the only check of non-reversed slice offsets.
- (pass 2) Every per-style/per-preset matrix now has 1 row (Makeup styles, Quilt patterns, Fabric presets, Garment textile modes, Stubble direction metrics, material keywords). A regression in one style or preset that is not tested will only show up in the generator-wide tests (AAAOrganic, TextileSurfaceModes).
- (pass 1) DocumentModelTests.cs :: LayerEffectsCloneOwnsIndependentCurves. It was the only check that the ribbon, stitch and overlay effect fields survive Clone.
- (pass 1) PluginApiV2Tests.cs :: OrganicGeneratorsSnapshotOnlyTheirRequiredInputs. It guarded the snapshot-budget read masks for six generators.
- (pass 1) PluginApiV2Tests.cs :: DiscoveryIgnoresPrivatePluginTestHelpers. `PluginHost.Discover()` is still called by three tests in the editor assembly.
- Kept: PluginApiV2Tests.cs :: ProductionFiltersExposeStableContractsAndMaskCompatibility. It only checks descriptors, but it is the only test that creates the LevelsCurves, NormalHeight and BlurSharpen filters. It is the next cut if more are needed.
- Protected Core/Editor/Tests files are not in this slice and were not touched.
