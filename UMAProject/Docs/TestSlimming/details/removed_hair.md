# Test slimming result: slice `hair` (UMA.HairCards.Editor.Tests, Assets/UMA/HairCardsTests)

All 31 files in the slice were reviewed in pass 1 and pass 2. Only test files were edited. No files were deleted. Nothing was compiled or run in Unity, and nothing was committed.

## Counts (after pass 2)

Each `[TestCase]` row counts as one case.

| | before | after pass 1 | after pass 2 |
|---|---|---|---|
| Named `[Test]`/`[TestCase]`/`[UnityTest]` cases | 682 | 453 | 341 |
| `[TestCaseSource]` cases (EveryModifierKeepsOutputSourceLocal...) | 50 | 25 | 5 |
| **Runner total** | **732** | **478 (-34.7%)** | **346 (-52.7%)** |

The pass-2 target was no more than 366 cases; the slice ends at 346.

Note on the counts: the TSV said 666. The difference is that HairCharacterBindingTests was listed as 0 but holds 15 inline `[Test]`s, and the TestCaseSource expands to 50.

Per file (named cases):

| File | Before | Pass 1 | Pass 2 |
|---|---|---|---|
| HairBakeReferenceTests.cs | 5 | 3 | 2 |
| HairBraidSplineTests.cs | 14 | 9 | 5 |
| HairBrushMirrorTests.cs | 10 | 6 | 3 |
| HairCardClearanceTests.cs | 8 | 7 | 5 |
| HairCardEditTests.cs | 16 | 10 | 7 |
| HairCardLayerTests.cs | 10 | 8 | 6 |
| HairCharacterBindingTests.cs | 15 | 13 | 12 |
| HairCoreTests.cs | 259 | 173 | 142 |
| HairCoverageTests.cs | 7 | 4 | 2 |
| HairEraseTests.cs | 24 | 13 | 7 |
| HairFormTests.cs | 24 | 16 | 13 |
| HairGatherTests.cs | 22 | 16 | 11 |
| HairGrowthDensityTests.cs | 17 | 12 | 7 |
| HairLookPreviewTests.cs | 7 | 4 | 2 |
| HairModifierCoordinateTests.cs | 15 + 50 source | 8 + 25 source | 5 + 5 source |
| HairNaturalStrandTests.cs | 16 | 11 | 8 |
| HairNodeTests.cs | 19 | 10 | 6 |
| HairOutlinerTests.cs | 18 | 7 | 4 |
| HairPaintLifecycleTests.cs | 6 | 4 | 2 |
| HairPopulationTests.cs | 29 | 23 | 18 |
| HairProfileOpacityTests.cs | 8 | 4 | 2 |
| HairRegularHaircutTests.cs | 7 | 4 | 3 |
| HairRibbonReductionTests.cs | 5 | 4 | 3 |
| HairRingletTests.cs | 17 | 12 | 8 |
| HairSceneToolbarTests.cs | 11 | 4 | 2 |
| HairSculptEditingTests.cs | 21 | 13 | 9 |
| HairSimpleModeTests.cs | 7 | 3 | 2 |
| HairSplineFlowTests.cs | 24 | 18 | 13 |
| HairStrandTextureBakerTests.cs | 11 | 9 | 7 |
| HairTextureMapTests.cs | 21 | 17 | 17 |
| HairTriangleOrderTests.cs | 9 | 8 | 8 |

### Edit hygiene
- `git diff --patience` shows 31 files, 29 insertions and 3424 deletions. The default diff algorithm misaligns one HairCoreTests hunk, but the content is unchanged. The 29 inserted lines are of two kinds:
  - 27 are `[TestCase]` attribute lines where some rows were dropped from a shared line.
  - 2 are in HairModifierCoordinateTests' TestCaseSource helper. The type loop is now `new[] { Lift, Gravity, HelperFollow, SplineFlow, Collision }` instead of `Enum.GetValues`, and the domain array is `{ GuidesAndChildren }` only.
- Checks after editing: braces balance in every file, no attribute is left dangling, and there are no double blank lines. Across the assembly, no private method or field is left unreferenced.
- **Line endings:** 22 of the files were CRLF on disk, but HEAD stores all of them as LF. They did not show as modified before my edit. I wrote them back as LF to match HEAD; nothing else changed in those files.
- **Helpers removed** because nothing in the assembly used them any more (grepped first):
  - `HairSimpleModeTests.SimpleTools` and `SimpleModifiers`.
  - `HairNodeTests.FormerWorkspaceVisibility`.
  - `HairNaturalInspectorTestWindow` (pass 2; no use anywhere under Assets).
- `HairGuideDepthTestWindow` is still used by `GuideDepthPassOccludesBackHandles...`.

## DELETE FILE
None. Every file keeps at least 2 cases. The smallest are Bake, Coverage, LookPreview, PaintLifecycle, ProfileOpacity, SceneToolbar and SimpleMode.

## PASS 2 REMOVALS (pass 2)

Rule applied: keep one representative per behaviour (deepest/end-to-end), drop siblings on other inputs, and keep at most 1-2 smoke tests per window fixture.

### 4. Duplicates / sibling behaviours (pass 2)
**HairBakeReferenceTests.cs**
- ValidBakeReferencesAndEmptyOptionalAssignmentsHaveNoTypeWarnings. The positive case is implied by BakeReferenceValidationBlocksOnlyIncompatible...

**HairBraidSplineTests.cs**
- BraidSplineEndpointSurfaceSnappingLeavesMiddleFree.
- BraidSplineHelperAttachmentsFollowTransformsWithoutAccumulation.
- (SurfaceOffsets and ParentBinding are kept.)

**HairBrushMirrorTests.cs**
- MirroredLengthChangesBothSidesEqually.
- MirrorOffLeavesTheOtherSideUntouched.
- MirroredFreezeAndEraseReachTheOtherSide.
- (Comb, CentreLine and OneUndo are kept.)

**HairCardClearanceTests.cs**
- CardClearanceCacheRefreshesInPlaceMeshEditsAndToggleOff. Sibling of CachedBuildMatchesFresh.

**HairCardEditTests.cs**
- RemoveOrphansAndClearAll.
- ChangedKeyIsReattachedByRootOrOrphaned.

**HairCardLayerTests.cs**
- ScalpAtRootBlendUsesEachCardsRootNormal. HeadVolume and PartialBlend normal tests are kept.
- LayeredPresetStyleAddsCardWavesAndKeepsLengthModifier.

**HairEraseTests.cs**
- EraseSweptIntersectionHandlesDegenerate... (unit sibling of the sweep test).
- EraseVisibleScopeChecksSurface... Core VisibleScopeUsesSurfaceOcclusion... covers this.

**HairFormTests.cs**
- FormMissingHelpersSkipSafelyAndDuplicateDoesNotAliasSettings.

**HairGatherTests.cs**
- GatherProtectedDistanceUsesArcLengthAndSourceCoordinates.

**HairGrowthDensityTests.cs**
- GrowthDensityLowTargetsRoundOnce...
- GrowthDensitySeedAndUniformPaint... Determinism is covered by Core GuideGeneratorUsesGrowthAreaAndIsDeterministic.

**HairLookPreviewTests.cs**
- RebuildsOnlyWhenTheGroomChanges.
- DisposeRemovesEverythingThePreviewCreated.

**HairModifierCoordinateTests.cs**
- LiftProtectsFrozenRootAndRootInfluenceAndPersistsNormalMode. Freeze/root protection is covered by the Core modifier tests.

**HairNaturalStrandTests.cs**
- NaturalModifiersKeepInteriorFrozenPointsAndProtectRoots. RespectBypassFreeze... is kept.
- NaturalSamplesOwnTheirSettingsAndHaveAnEditableForelockMask.

**HairPopulationTests.cs**
- LegacyChildClumpingUsesItsOwnIncomingPopulationAndPublicMasks.
- ClumpingPreservesEveryIncomingSegmentAndDoesNotMoveRoots. CurvedClumpModifier... is kept.

**HairProfileOpacityTests.cs**
- HybridPreviewConfiguresLegacyCoreWithoutMutatingMaterialsAndSyncPersistsIt.

**HairRibbonReductionTests.cs**
- CurlMeshQualitySettingsDoNotChangeShape... Sibling of CurlMeshReductionReducesTriangles...

**HairRingletTests.cs**
- RingletDistanceSpacingAddsTurnsForLongerStrands.
- RingletPresetPreservesAuthoredHairAndSharedMaterial. Sibling of RegularPresetPreserves...
- HighResolutionProfilesRetainLongRootVertexColorHolds. Core VertexColorHold... covers this.

**HairSculptEditingTests.cs**
- SculptGravityAfterResampling...
- SculptFinishingAfterConstraintKeepsInput...

**HairSplineFlowTests.cs**
- SplineFlowDuplicateAndJsonRoundtrip...
- SplineFlowMirrorModifierReflectsFacing.

**HairStrandTextureBakerTests.cs**
- DenseStripCoversRootsFarMoreThanWispy.
- StraightStripFlowPointsDownTheCard.

**HairCoreTests.cs**
- MapClipboardPasteClamps...
- MapClipboardLocksReject...
- MapClipboardRejectsChangedTopology...
- (Copy, Cut and SurvivesReload are kept.)
- ProfileWidthPreservesSculptOffsets...
- ProjectedGroomBrushCanAffectGuidesAtDifferentDepths.
- SlicePlaneSupportsOrthographicCameraRays.
- FlowAlignBlendsAngles... FlowAlignAnchors... is kept.
- DensePointIndexHasStableTies...
- PaintedAreaBoundsHandleEmpty... IncludeAllBoneInfluences is kept.

### 5. TestCase rows: one representative per behaviour (pass 2)
**HairModifierCoordinateTests.cs**
- TestCaseSource: 25 -> 5 modifier types. Kept: Lift and Gravity (the context-aware special cases), HelperFollow, SplineFlow and Collision (external/source-space data).
- LiftUsesEachRootNormal `(3)`.
- ExternalHelperSnapshots `Capsule`.

**HairCoreTests.cs**
- SceneCardRenderer `(Cutout,false)`.
- ProfileWidthBlends `(Ribbon,0,.02)` and `(Tube,.02,0)`.
- RootUniformityKeepsMinimumSpacing `(0f)`.
- WorkflowSteps `Growth`.
- ShiftEraseIsTemporary `(LeftShift,false)`.
- GeneratedCardsRefresh `(false)`.
- LengthBrush `(false,false)`.
- PointEditsStay `(0.5f,false)`.
- ReusedEvaluation `ExplicitParent`.
- IndexedSurfaceProjection `(false)`.
- VertexColorHold `(2,0)`.
- GravityModifierMatchesHoldSolver `(false,0f)`.
- GravityModifierConverts `(false,false)`.
- GravityZeroControls `(1)`.
- BendingModifiers `PushOut`.
- CombinedModifiers `Curl`.
- ModifierActiveToggle `Children`.
- FlowAlignZeroControls `(1)`.

**Other files**
- HairCardClearanceTests.cs: `(TaperedTube,false,1)`.
- HairCardEditTests.cs: EditChangesOnlyThatCard `("width")`.
- HairCoverageTests.cs: HairRenderingModes `AlphaBlended`; HairAlphaCoverage `(false,1)`.
- HairEraseTests.cs:
  - EraseRespectsDepth... `(DepthVolume,false,1)` and `(ThroughDepth,true,1)`.
  - EraseCannotDelete... `layerZeroOpacity` and `collectionSelected`.
- HairFormTests.cs: FormsGenerate `(Braid)`; ClosestSurfaceRetains `(.03f)`.
- HairGatherTests.cs: GatherExtend `(false)`; GatherZeroControls `(3)`; BunPartsFollowGather `SurroundingBraid`.
- HairGrowthDensityTests.cs: PaintScales `(0f,0)`; OptionalMultiplier `(1f,0f,0)`; Integral `(4)`.
- HairNaturalStrandTests.cs: NaturalModifiersAnchorRoot `SurfaceBend`.
- HairOutlinerTests.cs: OutlinerNodeStructure `ShortHairPart_HairGroom`. Only BraidedBun_HairGroom is left.
- HairPaintLifecycleTests.cs: PaintRelease `(false)`; TexturePreviewRepairs `("Parameters")`.
- HairPopulationTests.cs: SweptShaderActuallyDraws `(false,true)`; SweptShaderCompiles `(false)`.
- HairProfileOpacityTests.cs: RootTipRgba `(false,1)`.
- HairRegularHaircutTests.cs: PackagedShortHairPart `FrontFlipNatural`. Only ShortHairPart_HairGroom is left.
- HairRingletTests.cs: RingletBypassZero `(2)`.
- HairSceneToolbarTests.cs: FitsBetweenRails `(240,40,40)`.
- HairSculptEditingTests.cs: RepeatedFlowStrokes `(false,0,1f,Additive)`; AllShapeBrushes `Part`.
- HairSplineFlowTests.cs: EmptyDisabled... `(2)` and `(5)`.

### 7. Window plumbing: 1-2 smoke tests per window (pass 2)
**HairBraidSplineTests.cs**
- BraidSplineCanBePickedAndDraggedDirectlyInScene.

**HairCharacterBindingTests.cs**
- ExitGroomingReturnsToPreviousStageAndSavesChanges.

**HairGatherTests.cs**
- GatherSetupIsUndoableAndLinkedGrowthNodeOpensRealPainting.

**HairNodeTests.cs**

Kept: HairCardScriptsAreImported..., NodeModel..., TreeOwnsSculpt..., NodeDragOrder..., LockedPass..., NodeWindowsRenderEveryNode...
- TreeCreatesAndSelectsHelpersAndConstraintsWithoutAPropertiesNavigator.
- NodeSelectionNavigatesWithoutMutatingAuthoredDataAndPersistsPerGroom.
- NodeToggleIsIndependentOfSelectionAndRemovalFallsBackToAValidNode.
- NodeValidationLinksOpenTheRelevantResourceProperties.

**HairOutlinerTests.cs**
- OutlinerReferencesShowHelperAndMaskUsage.
- OutlinerDropsOnlyReorderCompatibleSiblings. Same behaviour as NodeDragOrder...

**HairPopulationTests.cs**
- PopulationBypassAndInspectionDoNotModifySavedSettings.

**HairSceneToolbarTests.cs**
- SceneToolbarKeepsValidBoundsDuringExtremeResize.

**HairSimpleModeTests.cs**
- ExistingHiddenModifierConstraintAndHelperStayVisible.

**HairSplineFlowTests.cs**
- SplineFlowEditorMirrorAttachesToSourceAndReverseSupportsUndo.

**HairCoreTests.cs**
- EraseIsSessionOnlyAndIgnoresPreviouslySavedPreferences.
- HighlightCacheTracksDeformationTopologySelectionAndVisibility.
- FocusCurrentAreaUsesGrowthMapAndFramesWithoutChangingGroomOrVisibility.

## PASS 1 REMOVALS
### (pass 1) 2. Constants / defaults / enum tables / existence
- HairCoreTests.cs :: GroomIntegrityCreatesStableSerializableIdentitiesAndDefaultData. Checks default data and ids, which every other test relies on implicitly.
- HairCardLayerTests.cs :: RoleDefaultsGiveLayersOnlyWhereTheyMakeSense. Checks default values per role.
- HairCardEditTests.cs :: CardsToolIsVisibleInSimpleModeAndBelongsToCards. An enum/table membership check; IsToolAllowed and StepForTool are still covered in Core.
- HairGrowthDensityTests.cs :: GrowthDensityAdvancedDefaultsResetAndNeutralMultiplierDetection. Checks defaults and a reset.
- HairSimpleModeTests.cs :: ToolVisibilityListsInBothModes. A list-membership table.
- HairSimpleModeTests.cs :: ModifierOfferListsInBothModes. A list-membership table.
- HairPopulationTests.cs :: ExternalGuideJsonUsesOrdinaryNonzeroUvRectangles. Checks a constant in the shipped JSON.
- HairCoreTests.cs :: AuthoredGuidesDefaultsCollapsedAndRemembersFoldoutState. A foldout default plus an EditorPrefs value.

### (pass 1) 3. Restates the implementation
- HairCoreTests.cs :: WorkflowStepsChooseScopedToolsAndUsefulPreviews, rows Setup, Guides, Cards, Optimize and ValidateAndBake. These mirror the DefaultTool/DefaultPreview switch. The Growth and Groom rows are kept.
- HairRibbonReductionTests.cs :: CurlRibbonParametersAndVertexRgbaFollowDistanceAfterReduction. Asserts the same distance formula the mesher uses.
- HairCardEditTests.cs :: ShapeOffsetIsZeroAtRootAndHitsTheHandles. Restates the offset curve.
- HairCoreTests.cs :: MirroredBrushUsesLocalXPlaneAndMaximumFalloff. Restates MirrorX and max(); the mirrored growth/comb stroke tests cover the real behaviour.

### (pass 1) 4. Duplicates (the stronger test is kept)
- HairBrushMirrorTests.cs :: MirroredGrabMovesTheMirroredGuideByTheReflectedDelta (2 rows). Same helper and path as MirroredComb.
- HairOutlinerTests.cs :: SelectingANodeSelectsItsWorkflowStepAndEachStepHasADefaultNode. Duplicates HairNodeTests NodeSelectionNavigates...
- HairTriangleOrderTests.cs :: UnselectedSubmeshIsUntouched. Covered by BakeSortsOnlyBlendedSubmeshes.
- HairCoreTests.cs :: MirroredSlicePreviewIncludesTheOppositeSideWithoutDoubleCounting. Covered by SlicePreviewIsNonMutatingAndHonors...Mirror.
- HairTextureMapTests.cs :: NewGroomInheritsTextureSettingsButNotItsPaint. Covered by Core NewGroomsInheritPrivateProfilesTexturesAndSetup...
- HairCoreTests.cs :: UniformLowGrowthScalesCountOnceWithoutRepeatedMaskRejection. Covered by GrowthDensityPaintScalesActualGuideCount.
- HairCoreTests.cs :: GuidePreviewRetainsBuffersAndPrunesRemovedGuides. Covered by the MutablePreview, PreviewPools and PooledPose tests.
- HairCoreTests.cs :: ShiftEraseClearsOnExitAndDoesNotReverseGroomingTools. Covered by ShiftEraseIsTemporary and ShiftEraseChangesDirection.
- HairCardEditTests.cs :: KeysAreStableAcrossEvaluationsAndCopies. Covered by the edit-persistence tests.
- HairCardEditTests.cs :: ReplacingGenerationKeepsEditsAsOrphans. A narrow variant of the edit-lifetime tests.
- HairCardLayerTests.cs :: ZeroBlendLeavesCardNormalsExactlyAsBefore. A zero-input no-op; the layer blend tests cover the non-zero path.
- HairLookPreviewTests.cs :: PresetsLookDifferentFromEachOther. Covered by EveryPresetRendersAVariedImage.
- HairLookPreviewTests.cs :: PreviewingDoesNotDirtyTheGroom. Covered by RebuildsOnlyWhenTheGroomChanges.
- HairFormTests.cs :: BraidCrossingsHaveOppositeDepthRatherThanHelicalOrbit. Braid shape is covered by the BraidSpline and FormLod tests.
- HairGatherTests.cs :: GatherMissingHelperIsReportedAndCurveDataStaysIntact. Same non-mutation path as the GatherZeroControls row.
- HairNaturalStrandTests.cs :: NaturalSettingsDuplicateSerializeAndUndoWithoutSharingCurves. Same pattern as the other settings duplicate/undo tests.
- HairRingletTests.cs :: RingletSettingsPersistAndDuplicateIndependently. Same pattern as above.
- HairRingletTests.cs :: MatteFinishChangesOnlyHighlightSettingsAndSupportsUndo. A narrow settings/undo test.
- HairBraidSplineTests.cs :: BraidSplineReverseSwapsEndpointBindings. A small command already covered by the endpoint tests.
- HairBakeReferenceTests.cs :: ValidateAndBakeHandlesIncompatibleObjectReferencesWithoutChangingSettings. Covered by BakeReferenceValidationBlocksOnlyIncompatibleReferences...
- HairCharacterBindingTests.cs :: PointyReferenceCanUseRealBodySlotWeightsWhenReferenceFixturesArePresent. A no-op unless optional fixtures are installed; the skinning tests cover the real path.

### (pass 1) 5. TestCase rows with no new branch
**HairCoreTests.cs**
- MapClipboardCut... `(Density,1f)`.
- SceneCardRenderer... `(AtlasAlpha,false)` and `(Cutout,true)`.
- ProfileWidthBlends... `(Ribbon,.02,.02)`, `(Ribbon,.02,0)`, `(Ribbon,.02,.03)`, `(Tube,.02,.02)`, `(Tube,.02,.01)` and `(Tube,0,.02)`. Kept: Ribbon taper, Ribbon zero-root, Tube zero-tip.
- ProfileWidthPreserves... `(0.005f)`.
- RootUniformityKeepsMinimumSpacing... `(0.5f)`.
- GrowthPaintingKeepsSoftFalloff... `(true)`.
- ShiftEraseIsTemporary... `(RightShift,false)`.
- SmallScalpTriangleNormals... `(0.01f)`.
- FreezeBrushCanErase... `(0.999f)`.
- LengthBrush... `(true,false)` and `(false,true)`.
- SamplingSource... `(false,4)`.
- PointEditsStay... `(1f,true)`.
- RootEmbedding... `(TaperedTube)`.
- GroomRootInfluence... `Grab`, `Smooth`, `Clump` and `Part`. Comb is kept.
- UvRefresh... `(TaperedTube)`.
- CardPickingMetadata... `(false)`.
- DensePointIndexMatchesBruteForce... `(1)`.
- ReusedEvaluationTracks... `Nearest` and `ClumpParent`.
- ReusedMeshBuffers... `(TaperedTube)`.
- CardVertexColorsHold... `(TaperedTube)`.
- VertexColorHoldClamps... `(4,2)`.
- SharedColorShaderParameters... `(false)`.
- GravityModifierMatchesHoldSolver... `(false,1f)`.
- GravityModifierConverts... `(false,true)`.
- GravityZeroControls... `(2)` and `(3)`.
- BendingModifiersKeepRoots... `Lift`, `Clump`, `Part`, `Wave`, `Noise`, `HelperFollow`, `FlowAlign` and `Collision`. Each has its own dedicated tests; Smooth, Curl and PushOut are kept.
- CombinedModifiersApplyOnce... `Width`, `Mirror` and `Twist`.
- TrimByMesh... `(0.5f,0.225f)`.
- ModifierActiveToggle... `(GuidesAndChildren)`.
- UnifiedStackResampling... `(Override)`.
- FlowAlignBlendsAngles... `(false)`.
- FlowAlignZeroControls... `(2)` and `(3)`.
- PreviewPools... `(false)`.
- ValidationResourceFix... `("assign-atlas")`.

**HairModifierCoordinateTests.cs**
- TestCaseSource: the `Children` domain was dropped for every modifier type (-25). `GuidesAndChildren` still evaluates the children.
- LiftUsesEachRootNormal `(1)` and `(2)`.
- LiftUsesInverseTranspose `(false)`.
- LiftProtectsFrozenRoot `(true)`.
- ExternalHelperSnapshots `Sphere` and `Box`.

**HairBraidSplineTests.cs**
- SurfaceOffsets `(false)`.
- EndpointSurfaceSnapping `(true,true)`.
- HelperAttachments `(false)`.

**Other files**
- HairBrushMirrorTests.cs: MirroredComb `(false)`.
- HairCardClearanceTests.cs: CardClearanceChecksFaces `(Ribbon,false,1)`.
- HairCardEditTests.cs: EditChangesOnlyThatCard `("lift")` and `("twist")`.
- HairCoverageTests.cs:
  - HairRenderingModes `(Cutout)`.
  - HairAlphaCoverage `(false,4)` and `(true,1)`.
- HairEraseTests.cs:
  - EraseProtectsEntireGuide `(1,1f)` and `(2,0.5f)`.
  - EraseVisibleScope `(false)`.
  - EraseCannotDelete... `groupHidden`, `groupDisabled`, `layerLocked`, `layerHidden` and `modifierSelected`. Kept: groupLocked, layerZeroOpacity, collectionSelected.
  - EraseSweptIntersection `(false)`.
- HairFormTests.cs:
  - FormLod `(Braid)`.
  - PackagedBunRebuild `Loose` and `Compact`.
  - PaintedFormRoots `(Braid)`.
  - ClosestSurfaceRetains `(.003f)` and `(1f)`.
- HairGatherTests.cs:
  - GatherPreservesEverySegment `(false)`.
  - GatherZeroControls `(1)` and `(2)`.
  - BunPartsFollowGather `(CenterTuck)`.
- HairGrowthDensityTests.cs:
  - PaintScales `(0.25f,25)` and `(1f,100)`.
  - OptionalMultiplier `(1f,0.5f,50)` and `(0.25f,1f,25)`.
- HairNaturalStrandTests.cs:
  - FollowSourceRotation `(SurfaceBend)`.
  - RespectBypass `(SurfaceBend)`.
  - KeepInterior `(Noise)`.
- HairNodeTests.cs: NodeValidationLinks `assign-atlas` and `assign-atlas-region`.
- HairOutlinerTests.cs: OutlinerNodeStructureOfPackagedExamples, 8 of 10 example rows. BraidedBun_HairGroom and ShortHairPart_HairGroom are kept.
- HairPaintLifecycleTests.cs: TexturePreviewRepairs `("Texture")` and `("Mesh")`.
- HairPopulationTests.cs:
  - RibbonFrontFaceWinding `(1,0f)`.
  - SweptShaderActuallyDraws `(false,false)` and `(true,true)`.
- HairProfileOpacityTests.cs: RootTipRgba `(false,4)` and `(true,1)`.
- HairRegularHaircutTests.cs: PackagedShortHairPart `Relaxed`, `CloseCut` and `Natural`.
- HairRingletTests.cs:
  - RingletResampling `(KeepEnvelope)`.
  - RingletBypassZero `(0)` and `(3)`.
- HairSceneToolbarTests.cs:
  - FitsBetweenBothDockedRails: 5 of 7 width/rail rows. `(700,40,56)` and `(240,40,40)` are kept.
  - KeepsValidBounds `(20f)` and `(100f)`.
- HairSculptEditingTests.cs:
  - RepeatedFlowStrokes: 3 of 5 rows.
  - AllShapeBrushes `Smooth` and `Clump`.
  - PointHandle `(Additive)`.
  - SculptGravity `(1f)`.
- HairSplineFlowTests.cs:
  - EmptyDisabled... `(1)`, `(3)` and `(4)`.
  - BankRotates `(0f)` and `(180f)`.
- HairStrandTextureBakerTests.cs: LibraryStylesBake `Straight` and `Wavy`. Curly is kept.
- HairTextureMapTests.cs:
  - TriangularFilter `(16)` and `(64)`.
  - PaintHardness `(true)`.

### (pass 1) 6. One-off regressions covered elsewhere
- HairCoreTests.cs :: SliceIntersectionMustLandOnFiniteDragGesture. A narrow guard; the slice tests cover cutting.
- HairCoreTests.cs :: GrowthStrokeRefreshesBaselineWhenItsMapStorageOrTargetChanges. A stroke-baseline regression; the growth stroke tests remain.
- HairCoreTests.cs :: GuideDeletionPopupCannotTargetADifferentGroupAfterConfirmation. A popup edge case.
- HairCoreTests.cs :: SnapshotMainObjectNameMatchesStableRecoveryFilename. A name string check; RepairCorrectsLegacyRecoveryMainObjectName and RestorePreserves... are kept.
- HairCoreTests.cs :: FocusBoneSnapshotUsesRendererSpaceAndDoesNotFollowSourceAnimation. Camera focus.
- HairCoreTests.cs :: FocusAxisIsStableForLeftRightFrontAndQuarterHeadPaint. Camera focus.
- HairCoreTests.cs :: NamedBoneFocusPreservesAngleAndUsesUpdatedOffsetAndPointFourFiveMeterDistance. Camera framing details; NamedBoneFocusSnapshots... and FocusCurrentArea... are kept.

### (pass 1) 7. Narrow UI / editor-window plumbing
**HairBakeReferenceTests.cs**
- IncompatibleBakeReferenceIssueNavigatesToOutputProperties.

**HairBraidSplineTests.cs**
- BraidSplinePropertiesRenderAtNarrowAndWideWidths.

**HairBrushMirrorTests.cs**
- MToggleKeepsGrowthPaintCutAndBrushSettingsSeparate.

**HairCharacterBindingTests.cs**
- BoundStageHasSlotVisibilityAndHeadNeckFocus.

**HairEraseTests.cs**
- EraseToolRoutesToGroomButIsNotRearmedBySavedPreferences. Core EraseIsSessionOnly... covers the preference part.
- EraseShelfAndPropertiesRenderAtNarrowAndWideWidths.

**HairFormTests.cs**
- FormNodesRenderAtNarrowAndWideWidthsWithoutChangingData.

**HairGatherTests.cs**
- GatherAndBunPropertiesRenderWithoutMutatingData.

**HairLookPreviewTests.cs**
- WindowTurntableAndViewsWithoutShowingIt.

**HairModifierCoordinateTests.cs**
- LiftNormalPropertiesRenderInNarrowAndWideWindows.

**HairNaturalStrandTests.cs**
- NaturalModifierPropertiesDrawForSelectedTreeNodes (UnityTest).

**HairNodeTests.cs**

The NodeWindowsRenderEveryNode... test is kept. It renders every node.
- PropertiesWindowHasNoSecondNavigatorOrNodeManagementUi.
- NodeAtlasCanvasUsesTheWholePropertiesPanelWithoutAnExplorerDeduction.
- PreviewWindowPreferencesMoveWithoutCopyingPlacementOrChangingNodeProperties.
- NodeTreePreferencesAreGroomLocalAndResetIndependentlyOfAuthoredData.
- NodeSearchIncludesAncestorsAndOptionalMapsRemainCollapsedByDefault.
- NodeCardPickingRoutesToMaterialsAndUvsInsteadOfHidingTheSelectedSet.
- NodeKeyboardNavigationAndCollectionSelectionKeepEditingTargetsSafe.

**HairOutlinerTests.cs**
- OutlinerMenusBuildForEveryNodeKindWithoutChangingTheGroom.
- OutlinerWindowShowsTheGroomAndFollowsStageSelection.

**HairPopulationTests.cs**
- PopulationTreeSupportsSingleSelectionToggleDuplicateReorderAndPopupRemoval.
- PopulationInspectionDoesNotPersistVisibilityAndExitsForSculpting.

**HairProfileOpacityTests.cs**
- FriendlyHairListNamesTrackRenamesWithoutExposingIdsAsLabels.
- GroomAndCardProfileInspectorsRenderNamedItemsWithoutMutation.

**HairSculptEditingTests.cs**
- SculptEditActionsAndPropertiesRenderInNarrowAndWideDockedLayouts.

**HairSimpleModeTests.cs**
- AdvancedSectionsHideOnlyInSimpleModeAndWhenUnused.
- FlippingTheModeRaisesTheRefresh.

**HairSplineFlowTests.cs**
- SplineFlowScenePathsRenderAndObeyDepthAndHelperVisibility.

**HairCoreTests.cs**
- GroomCreationRemembersItsLastValidFolderAndRepairsMissingLocations (EditorPrefs folder memory).
- InlineUvEditorDrawsAlphaAndCheckerPreviewAtCompactAndWideSizes. It also wrote a PNG.
- BrushAdjustmentRendersLiveOuterAndFalloffCircles.
- StageDottedGuidePreviewsRespectDepthToggle.
- AtlasPanelPreferencesRememberDisplayOptionsAndResetWithoutChangingAtlas.
- FixFirstWorkspacePanelsRenderAtNarrowAndWideSizes.
- BrushAdjustmentUsesPaintSurfaceOrientationAndFallsBackOffSurface.
- BrushAdjustmentCursorStaysAnchoredAndUsesLiveWorldRadiusWithoutEditingHair. GrowthBrushAndResizeUseInterpolatedPosedSurfaceNormal still exercises the cursor capture.
- RootInfluenceRampAndWireframeToggleAreNonDestructive.
- GuideDeletionRemoveAllPopupCancelsOrRemovesOnlyCurrentGroupWithUndo. GuideDeletionImmediately... and GuideDeletionRespectsLocks... are kept.
- UnifiedStackSelectionIsExclusiveAndSerialized.

## BORDERLINE (riskiest cuts first, so they can be restored)

**Pass-2 cuts in or near keep areas**
1. HairModifierCoordinateTests TestCaseSource, 25 -> 5 types (pass 1 dropped the Children domain). Per-modifier world-translation invariance is no longer checked for 20 modifier types. To restore it, revert the two lines in `ModifierCoordinateCases()`.
2. Packaged examples:
   - Outliner structure hash: BraidedBun_HairGroom only.
   - RegularHaircut budget: ShortHairPart_HairGroom only.
   - PackagedBunRebuild: BraidedBun_HairGroom only.
   - A broken Curly, Pointy, or ShortHair variant asset would no longer be caught by these tests. PackagedCurlyExampleHasEditableRinglets... and PackagedHairExamplesAreDiscoverable... are kept.
3. Normals:
   - HairCardLayerTests ScalpAtRootBlendUsesEachCardsRootNormal (pass 2).
   - ZeroBlendLeavesCardNormalsExactlyAsBefore (pass 1).
   - HeadVolumeBlend... and PartialBlendStaysUnitLength... are kept.
4. Core IndexedSurfaceProjection `(false)` (no source normals path) and SlicePlaneSupportsOrthographicCameraRays. Both are distinct code branches cut to a single representative.
5. Core GravityModifierConverts `(false,false)` and GravityModifierMatchesHoldSolver `(false,0f)`: gravity coordinate branches cut to one row each.
6. Core MapClipboard: Paste clamping, locks, and topology rejection were removed. Only copy, cut and reload are left.
7. HairBakeReferenceTests ValidBakeReferences... was the only direct call of `HairBakePipeline.GetReferenceTypeWarning`; it is now covered only indirectly.
8. Core EraseIsSessionOnly... After pass 1 removed the Erase fixture's preference test, this was the last check that the erase tool is not restored from saved prefs.

**Pass-1 cuts still worth a look**
- HairTextureMapTests NewGroomInheritsTextureSettingsButNotItsPaint, treated as a duplicate of Core NewGroomsInherit...
- Core BrushResizeControls... (kept) restates constants. It is the only test of the resize helpers.

**Not touched (in the protected list)**
- None of the 13 protected files are in this slice.

**Not verified**
- Nothing was compiled. Compile-cleanliness was checked by brace balance, dangling-attribute and helper-reference scans only.
