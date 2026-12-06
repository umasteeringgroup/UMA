# Test slimming result: slice `misc` (pass 1 + pass 2)

Counts are test cases as the runner shows them (each `[TestCase]` row counts as one). They come from the files on disk, not
from the TSV. The TSV undercounts four files: TryOnPoseTests has 9 cases (TSV says 4), DartsAndPleatsTests has 21 (TSV
says 14) and UMAAnimatorRebuildTests has 6 (TSV says 2), because the TSV missed rows written as `[TestCase(a), TestCase(b)]`
and expression-bodied `[UnityTest] ... => ...;` methods. In pass 2 I also found that DynamicCharacterAvatarRaceWardrobeTests
uses `[Values]`, so it has 7 cases, not 4: `[Values] Order` gives 3, `[Values(a, b)]` gives 2, plus two plain tests. That
puts UMA_Core_Runtime_Tests at 81 cases and the slice at 514. Pass 2 did not change that file.

## Totals

| Assembly | Original | After pass 1 | After pass 2 | Removed |
|---|---:|---:|---:|---:|
| UMA.ClothesDesigner.Editor.Tests | 293 | 201 | 120 | 173 (59%) |
| UMA.Dismemberment.Editor.Tests | 57 | 44 | 30 | 27 (47%) |
| UMA2Compatibility.Editor.Tests | 43 | 33 | 24 | 19 (44%) |
| UMA3.Samples.Editor.Tests | 40 | 33 | 16 | 24 (60%) |
| UMA_Core_Runtime_Tests (PlayMode) | 81 | 73 | 65 | 16 (20%) |
| **Slice** | **514** | **384** | **255** | **259 (50.4%)** |

Target met: 255 is at most 50% of 514 (257). As the coordinator asked, Runtime took the smallest cut and Clothes Designer
took most of it.

## Per file changed (original -> pass 1 -> pass 2)

| File | Orig | P1 | P2 |
|---|---:|---:|---:|
| ClothesDesignerTests/BeltAndLayerTests.cs | 15 | 8 | 3 |
| ClothesDesignerTests/CanvasEditingTests.cs | 7 | 3 | 2 |
| ClothesDesignerTests/ClothMotionTests.cs | 5 | 2 | 1 |
| ClothesDesignerTests/ClothRollerTests.cs | 6 | 4 | 2 |
| ClothesDesignerTests/ClothesDesignerWorkflowTests.cs | 17 | 5 | 2 |
| ClothesDesignerTests/CollarTests.cs | 7 | 4 | 2 |
| ClothesDesignerTests/DartsAndPleatsTests.cs | 21 | 14 | 9 |
| ClothesDesignerTests/DesignerV2Tests.cs | 14 | 8 | 6 |
| ClothesDesignerTests/DrapeDetailTests.cs | 4 | 3 | 2 |
| ClothesDesignerTests/EditingAndBakeExtrasTests.cs | 8 | 6 | 5 |
| ClothesDesignerTests/FabricAndPlacementTests.cs | 11 | 6 | 4 |
| ClothesDesignerTests/FitPaintTests.cs | 6 | 4 | 3 |
| ClothesDesignerTests/GarmentGeneratorTests.cs | 9 | 7 | 6 |
| ClothesDesignerTests/GarmentTrimsTests.cs | 7 | 4 | 2 |
| ClothesDesignerTests/GarmentWeightsTests.cs | 6 | 6 | 4 |
| ClothesDesignerTests/MeshAndUvTests.cs | 10 | 6 | 4 |
| ClothesDesignerTests/MeshTopologyTests.cs | 4 | 3 | 2 |
| ClothesDesignerTests/OpeningFacingTests.cs | 5 | 4 | 2 |
| ClothesDesignerTests/PatternFeatureTests.cs | 15 | 13 | 9 |
| ClothesDesignerTests/PatternOnBodyTests.cs | 8 | 6 | 3 |
| ClothesDesignerTests/PatternTests.cs | 17 | 12 | 7 |
| ClothesDesignerTests/PatternToolsTests.cs | 9 | 9 | 7 |
| ClothesDesignerTests/PieceLooksTests.cs | 6 | 4 | 1 |
| ClothesDesignerTests/PieceSizingTests.cs | 22 | 18 | 8 |
| ClothesDesignerTests/QuadRemeshTests.cs | 6 | 5 | 3 |
| ClothesDesignerTests/SamplePatternsTests.cs | 6 | 4 | 3 |
| ClothesDesignerTests/SelfCollisionTests.cs | 7 | 6 | 4 |
| ClothesDesignerTests/SleeveLayoutTests.cs | 7 | 6 | 2 |
| ClothesDesignerTests/SolverAndBakeTests.cs | 13 | 11 | 7 |
| ClothesDesignerTests/TryOnPoseTests.cs | 9 | 5 | 2 |
| ClothesDesignerTests/UvPackingTests.cs | 6 | 5 | 3 |
| UMADismemberment/Tests/Editor/DismembermentMeshBuilderTests.cs | 43 | 34 | 23 |
| UMADismemberment/Tests/Editor/SurfaceCutTests.cs | 14 | 10 | 7 |
| UMA2CompatibilityTests/Editor/UMA2CompatibilityTests.cs | 18 | 14 | 10 |
| UMA2CompatibilityTests/Editor/UMA2FemaleBodyAreolaTests.cs | 3 | 3 | 1 |
| UMA2CompatibilityTests/Editor/UMA2LegacyRecipeLibraryHookTests.cs | 17 | 12 | 10 |
| UMA2CompatibilityTests/Editor/UMA2SkinDetailUVTests.cs | 5 | 4 | 3 |
| UMA3/Tests/Editor/NewUMAGUIPresetTests.cs | 5 | 5 | 4 |
| UMA3/Tests/Editor/RandomCharacterWalkerTests.cs | 35 | 28 | 12 |
| Core/Tests/Runtime/UMAAnimatorRebuildTests.cs | 6 | 5 | 3 |
| Core/Tests/Runtime/UMAPhysicsAvatarRestTests.cs | 10 | 8 | 7 |
| Core/Tests/Runtime/UMARigEffectorTests.cs | 10 | 9 | 8 |
| Core/Tests/Runtime/UMASlotRigConverterTests.cs | 33 | 29 | 25 |

Not changed: AssetLogicalNameRuntimeTests, DynamicCharacterAvatarRaceWardrobeTests,
DynamicCharacterAvatarRendererCleanupRuntimeTests, DynamicExpressionPlayerRuntimeTests, UMAAvatarReuseRuntimeTests,
UMAResourceReuseRuntimeTests, UMAResourceUsageMonitorRuntimeTests.

Checks (after pass 2):
- `git diff --shortstat`: 43 files, 3 insertions and 3894 deletions. The 3 insertions are the shortened
  `[TestCase(a), TestCase(b), ...]` lines in DartsAndPleats (2) and TryOnPose (1).
- Line endings: files that came out CRLF were put back to LF, matching HEAD.
- Braces, parentheses and brackets balance in every file.
- A script compared HEAD with the working tree. The test methods that disappeared are exactly the ones in my removal
  lists, with 0 mismatches.
- No fixture is left with zero tests. No `.asmdef`, `.meta` or non-test file was touched.
- Removed: the unused field `DesignerV2Tests.NewSamples` and three section headers left empty
  (DesignerV2 "Samples and pictures", EditingAndBakeExtras "Step 6: views and measuring", FabricAndPlacement "Presets and
  the artist's values").
- Private helper methods left unused (not removed, harmless): ClothMotionTests `NoSeams`/`Strip`/`StripTriangles`,
  CollarTests `VerticesOf`/`Vest`, DartsAndPleatsTests `SlowPleatLine`, PieceLooksTests `Mesh`, PieceSizingTests `Flat`.
  The lead can delete them if wanted.

## DELETE FILE

None. Every fixture keeps at least one test.

## REMOVED (pass 1)

### 2. Constant, default, getter/setter, menu string, or "exists" checks
- ClothesDesignerWorkflowTests.cs :: Workflow_IsRegisteredWithTheVertexEditor: checks only that the singleton is registered.
- ClothesDesignerWorkflowTests.cs :: Workflow_IdIsStable: checks a string constant.
- ClothesDesignerWorkflowTests.cs :: Workflow_ButtonSaysWhatItIsFor: checks the toolbar label text.
- ClothesDesignerWorkflowTests.cs :: Workflow_HidesTheWorkflowBars: checks a bool property.
- ClothesDesignerWorkflowTests.cs :: Workflow_HasNothingUnsavedBeforeItIsUsed: checks default null/false values.
- ClothesDesignerWorkflowTests.cs :: Publish_IsOnTheClothToolsToolbar_AndWaitsForTheDesigner: checks button text, tooltip constant and disabled state.
- ClothesDesignerWorkflowTests.cs :: PublishWindow_KnowsWhetherTheOverlayPainterIsInstalled: checks a registry property and a default bool.
- ClothesDesignerWorkflowTests.cs :: TemporaryObjects_AreNotMade_OutsideALiveStageScene: checks that a default(Scene) gives null.
- BeltAndLayerTests.cs :: Mirror_KeepsThePiecesThickness: one field copied by MirrorCopy.
- PieceLooksTests.cs :: MirrorCopy_KeepsThePiecesLook: one field copied by MirrorCopy (same as above).
- PieceLooksTests.cs :: Bake_WithoutLooks_MakesNone: checks only the HasLooks bool.
- CollarTests.cs :: MeshDetail_IsKeptInRange_AndOldPatternsGetOne: clamp and migration default.
- FabricAndPlacementTests.cs :: NewPiece_IsCotton_AndCottonKeepsTheOldDefaults: default field values.
- FabricAndPlacementTests.cs :: Sliders_RoundTrip: property getter/setter round trip.
- FabricAndPlacementTests.cs :: Presets_AreCopies_AndAChangedValueIsCustom: preset list plumbing and the "Custom" name.
- FabricAndPlacementTests.cs :: Pattern_GivesOldPiecesCotton_AndCopiesKeepTheFabric: migration default and field copies.
- GarmentTrimsTests.cs :: ShortName_IsTheLastPartOfTheMenuPath: menu-path string split.
- GarmentGeneratorTests.cs :: LengthStops_RunDownTheBody: a constant table in order, plus StopName strings.
- EditingAndBakeExtrasTests.cs :: ViewColours_RunFromBlueToRed: colour constants.
- DesignerV2Tests.cs :: BrowserLists_TheVestAndEverySample: browser list contents and category string.
- SamplePatternsTests.cs :: Samples_ArePlacedOnTheirParts: sample data constants.
- UMA2SkinDetailUVTests.cs :: BothSkinMaterialsUseOneDetailTiling: two material values are equal (asset constant).
- RandomCharacterWalkerTests.cs :: NewWalkersDefaultToNormalAnimationPlayback: a default field value.
- DismembermentMeshBuilderTests.cs :: SurfaceFluidDefaultsUseBoundedMetricValues: default profile values are > 0.
- DismembermentMeshBuilderTests.cs :: NewBoneSettingsDefaultToLegacyCapUvMapping: default settings values.
- DismembermentMeshBuilderTests.cs :: SurfaceFluidGpuResourcesArePackagedAndLoadable: Resources.Load gives non-null (exists check).
- DismembermentMeshBuilderTests.cs :: EmptyRuntimeSurfaceControllerOwnsNoActiveEffects: a new controller has 0 effects.
- DismembermentMeshBuilderTests.cs :: RuntimeDecalHandlesAreSessionScopedAndStable: struct equality of a handle.
- SurfaceCutTests.cs :: SurfaceCutResultReportsAllProjectedAtlasTargets: property getters of a result struct.
- SurfaceCutTests.cs :: SurfaceCutPreviewShaderSupportsTheActiveRenderPipeline: shader found and its render queue constant.
- UMAPhysicsAvatarRestTests.cs :: PhysicsSlotCopiesRestSettingsToItsGeneratedAvatar: four fields copied across.
- UMASlotRigConverterTests.cs :: MissingNormalsAndTangentsAreLeftMissing: null in, null out.

### 3. Restates the implementation (same formula or table)
- ClothMotionTests.cs :: Settle_FirmFabricIsStifferThanLimpFabric: compares the mapping's own constants.
- DrapeDetailTests.cs :: Substeps_GrowWithFinerMeshes: repeats the substep table.
- DesignerV2Tests.cs :: Weight_MakesTheClothHeavier_UpToFourTimes: asserts 1 + MaxExtraWeight, the code's own formula.
- FitPaintTests.cs :: Model_HuggedClothRestsShorter_AndInflateIsPressureEitherWay: asserts rest * (1 - MaxHugShrink); Puff/Slim/Hug covers the behaviour.
- DartsAndPleatsTests.cs :: APleatedPiece_IsMeshedAtHalfItsPleatDepth_OthersAtTheMeshLevel: recomputes the expected edge length the same way the mesher does.
- SamplePatternsTests.cs :: TorsoAngleForLeg_SplitsTheHipsAtTheCentreFrontAndBack: a table of angle values.
- TryOnPoseTests.cs :: Shoulder_TakesNothingLow_AThirdHigher_AndFiftyAtTheTop: the ShoulderPart table.
- DismembermentMeshBuilderTests.cs :: AutomaticPhysicsUsesRigidForOneDefinitionAndArticulatedForAChain: the ResolvePhysicsMode switch table.
- ClothesDesignerWorkflowTests.cs :: DesignerToolbars_AreHiddenOutsideTheDesigner_AndLeftAsSetWhileDesigning: the ToolbarShown truth table.

### 4. Duplicates or near-duplicates (stronger test kept)
- ClothesDesignerWorkflowTests.cs :: ClothTools_HaveNoSessionOutsideTheDesigner: same as the "no session" half of the FitTools toggles test.
- CanvasEditingTests.cs :: Duplicate_OfALineOrPartOnTheMiddle_WithMirrorX_GoesBesideIt_NotOnTopOfItself: DuplicatePleatLineAndPart_BesideOrMirrored covers DuplicateLine/DuplicatePart.
- CollarTests.cs :: Revision_ChangesWithDetailInterfacingAndFolds_AndNotOtherwise: the same revision-hash path as PatternTests' Revision tests.
- DartsAndPleatsTests.cs :: Revision_ChangesWithDarts_AndIsUnchangedWithout: as above.
- MeshTopologyTests.cs :: Revision_ChangesWithTheTopology_OnlyWhenItIsSet: as above.
- SleeveLayoutTests.cs :: TiltAndEndDistance_ChangeThePlacementAndTheRevision: as above. Placement_IsPartOfTheRevision_ButFabricIsNot is kept.
- CollarTests.cs :: OxfordShirt_HasATwoPartCollar_StandFirmLeafLightAndFolded: PoloShirt_TurnsItsCollarDown covers stand and leaf.
- GarmentGeneratorTests.cs :: PoloPreset_TurnsItsCollarDown_TheLeafHangingPastTheStand: CollarTests' PoloShirt test covers the same collar fold.
- BeltAndLayerTests.cs :: BeltedDress_IsTwoLoosePanels_WithAFreeThickBelt_TackedLikeBeltLoops: sample structure; FreePieces/FreeBelt use the belted dress.
- BeltAndLayerTests.cs :: ElasticWaistDress_GathersTheBodiceAndSkirtIntoAThickBandOutsideThem: sample structure; Samples_AreThirtyOne meshes every sample.
- BeltAndLayerTests.cs :: OuterCopies_GiveEachPointOfAThickPieceItsCopyOnTheOutside_AndNoneOnAThinPiece: ThickPiece_IsCopiedItsThicknessOut covers the thick shell.
- DartsAndPleatsTests.cs :: DoubleDart_ReachingTheEdge_IsAProblem: the same FindProblems path as Problems_AreReported.
- DesignerV2Tests.cs :: NewSamples_BuildWithoutProblems_InTheirGroups: SamplePatternsTests' Samples_AreThirtyOne_AndEachMeshesWithEverySeamSewn covers it.
- DesignerV2Tests.cs :: CreateQuick_PacksByBoundingBox_AndPutsTheSwitchBack: GarmentGenerator's QuickPack_IsFast_AndRepackIsTighter covers it.
- MeshAndUvTests.cs :: Uvs_InsideTheTexture_NoOverlap_OneDensity: UvPacking's Repack_EverySample (FindProblems on all samples) covers it.
- MeshAndUvTests.cs :: Mesh_KeepsEveryOutlineSampleAsAnEdge_NoWarnings: no warnings and a vertex count, covered by every meshing test.
- OpeningFacingTests.cs :: RimAlone_AddsOnlyTheRim: a subset of Rim_JoinsEveryOpeningEdge.
- PatternFeatureTests.cs :: OldPatterns_GainTheNewListsWhenMigrated: PatternTests' Migrate_GivesMissingIdsAndSettings covers it.
- PatternFeatureTests.cs :: SewingAPartlySewnEdge_UsesWhatIsStillFree: the same split-edge sewing path as OneEdge_SewsToTwo.
- PatternTests.cs :: DeletePoint_KeepsTheSeamsOfBothEdges_OnTheJoinedEdge: PatternTools' DeletePoint_UndoesASplit is the stronger version.
- PatternTests.cs :: SplitEdge_KeepsTheSeamResolving: DeletePoint_UndoesASplit splits a sewn edge first.
- PatternTests.cs :: Vest_IsReadyToSimulate: sample structure; the vest is meshed and draped by many tests.
- PatternTests.cs :: Seams_JoinEdgesOfEqualLength: sample data; Samples_AreThirtyOne checks every seam.
- PatternOnBodyTests.cs :: NearestEdge_FindsTheEdgeAndThePlaceOnIt: AddDartAt/AddPleatAt-style tests go through it.
- PatternOnBodyTests.cs :: AddPleatAt_PutsAPleatOnTheNearestEdge: the same nearest-edge path as AddDartAt.
- PieceSizingTests.cs :: SizeAfterDrag_FromAHandle_ChangesOnlyItsWay: SizeAfterDrag_ReadsTheMoveAlongThePiece covers the same function.
- SolverAndBakeTests.cs :: Restore_PutsTheClothBackExactly: KeptDrape_IsRestoredOnRebuild checks an exact restore too.
- GarmentTrimsTests.cs :: DrawnPath_Span_TakesThatPartOfTheEdge: DrawnPath_FollowsItsEdge covers DrawnPath.
- EditingAndBakeExtrasTests.cs :: Cut_ThatMissesThePiece_IsRefused: CutPieceAlong_MustCrossTheOutlineTwice covers the refusal path.
- UvPackingTests.cs :: Repack_PiecesCloseToRectangles_PackAtLeastAsWellAsBoxes: Repack_EverySample checks coverage on every sample.
- FabricAndPlacementTests.cs :: MixedFabrics_GpuMatchesCpuBeforeContact: GPU/CPU parity is kept in SolverAndBake's GpuSolver_AgreesWithTheCpuSolver.
- FitPaintTests.cs :: GpuSolver_AgreesWithTheCpuSolver_OnPaintedCloth: as above.
- DismembermentMeshBuilderTests.cs :: StrictCapsRejectUnmatchedSeamsInsteadOfLeavingAHole: StrictCapsRejectAnOpenBoundaryWithoutMutatingSource covers the same rejection.
- DismembermentMeshBuilderTests.cs :: MainBodyRagdollResolverFindsPhysicsAvatarOnCharacterHierarchy: a GetComponentInParent-style lookup, used by the ragdoll tests.
- DismembermentMeshBuilderTests.cs :: ComponentReturnsPhysicsDefinitionsForTheRequestedCut: a lookup that DetachedRagdollUsesUmaPhysicsDefinitions goes through.
- SurfaceCutTests.cs :: BleedSourceCountScalesWithMetricCutLength: BleedSpacingSupportsDryShortAndBoundedDenseCuts covers the count/length path.
- SurfaceCutTests.cs :: PerDripSpeedAndSizeVariationIsBoundedAndDeterministic: the same seeded jitter path as BleedSpacingVariationIsBoundedAndDeterministic.
- UMA2LegacyRecipeLibraryHookTests.cs :: Uma2HeadSlotRecipeWornInTheEditorStaysOffTheUma3Race: RecipeOnTheUma2HeadSlotDoesNotGetTheUma3Race covers the same rule.
- UMAPhysicsAvatarRestTests.cs :: RepeatedWakeCallsKeepAnActiveRagdollFromFreezing: WakeRestartsRestWindowAndRecoveryStillWorks covers wake.
- UMASlotRigConverterTests.cs :: BlendShapeNormalsFollowTheChosenNormalMode: NormalsFollowTheSourceSkinningWhereTheBlendIsNotRigid covers both normal modes.
- UMASlotRigConverterTests.cs :: JointDeltaIsNotReportedForAParentThatOnlyLendsItsRotation: a report detail; InheritParentUsesTheParentBonesCorrection checks MaxJointDelta.
- UMAAnimatorRebuildTests.cs :: SynchronousRebuildsRefreshCurves: the plain synchronous path; the other 4 rebuild variants go through the same Rebuilds helper.

### 5. Extra TestCase rows (one kept per branch)
- DartsAndPleatsTests.cs :: CurvedDarts_MeshAtEveryCurve_AndTheLegsNeverCross(-1f), (0.45f): kept -3, 0.2, 3 (both signs and the extremes).
- DartsAndPleatsTests.cs :: Pleat_IsFoldedInTheLayout_AndSewnAtTheEdge(KnifeLeft): the mirror of KnifeRight; Box and Inverted kept.
- TryOnPoseTests.cs :: Split_AddsUpToTheWholeMove(45,150), (90,150), (45,90): kept (0,150), (90,180), (90,20).
- ClothRollerTests.cs :: Roll_LiftsThePressedSheet_TheThicknessClearOfTheClothBehind(-0.0003f): the sunk-behind row kept.
- ClothRollerTests.cs :: Roll_StopsAtAFold_AndLiftsOnlyTheSideThatWasPressed(0.0005f): the too-close row kept.
- UMA2CompatibilityTests.cs :: LegacyBaseRaceBuildsIndependentlyOfWearableExamples("HumanMaleHighPoly"), ("HumanFemaleHighPoly"), ("HumanGirl"), ("Elf Female"): HumanMale, HumanFemale, HumanBoy and Elf Male kept.
- UMA2LegacyRecipeLibraryHookTests.cs :: HandsRecipeGetsTheUma3RaceAndTheHandHide(FemaleHandsMid, ...): the male row kept.
- UMA2LegacyRecipeLibraryHookTests.cs :: RecipeOnTheUma2HeadSlotDoesNotGetTheUma3Race(FEyebrow2, ...), (MHair8, ...): the FFace1 row kept.
- RandomCharacterWalkerTests.cs :: AutoClassifiesAuthoredRootMotionIndependentlyOfPlaybackSpeed(0.1f), (0.75f): 0.05 and 2 kept.
- RandomCharacterWalkerTests.cs :: InPlaceFallbackScalesLinearlyWithPlayback(0.05f), (2f): 0.75 kept (the formula is linear).
- RandomCharacterWalkerTests.cs :: HysteresisNeitherAddsNorClearsChecksInsideTheThresholdBand(1f, 0.04f, 0.08f): the same band at another scale.
- RandomCharacterWalkerTests.cs :: ProgressChecksAreStableAcrossAnimationSampleRates(60): 30 and 144 kept.

### 6. Trivial one-off checks covered elsewhere
- ClothMotionTests.cs :: Serialize_GivesOneCoefficientPerPosition_InTheOrderTheyFirstAppear: Bake_WithClothMotion checks one coefficient per unique position.
- ClothMotionTests.cs :: MaxDistances_ClothHeldNowhere_SwingsTheMost: the MaxDistances_Grow test covers the clamp to the most.
- MeshAndUvTests.cs :: MeshLevel_FinerHasMoreVertices: a vertex count is smaller at a coarser level.
- SelfCollisionTests.cs :: BackFaces_AreTheTrianglesAgainWoundTheOtherWay: an index-reversal helper.
- SolverAndBakeTests.cs :: Capsule_FacesOut: checks the test fixture, not product code.
- GarmentTrimsTests.cs :: Create_PrefersAZipper_WhenAPainterIsInstalled: ignored unless a painter is installed; the rest is a field check.
- UMA2LegacyRecipeLibraryHookTests.cs :: HookDoesNothingDuringOtherTestRuns: ignored inside every Test Runner run (it only runs by reflection).

### 7. Narrow UI/editor-window plumbing
- ClothesDesignerWorkflowTests.cs :: ClothTools_EachHasAnIconAndATooltip_InTheToolbarAndThePanel: icons, tooltips and the toolbar count.
- ClothesDesignerWorkflowTests.cs :: FitTools_Toggles_ShowTheirMode_AndHaveNoSessionOutsideTheDesigner: toggle text, icons and order.
- CanvasEditingTests.cs :: AxisLock_KeepsToTheAxisChosen_OrTheOneMovedFurtherWithCtrl: drag axis lock.
- CanvasEditingTests.cs :: MirrorPartners_PairPointsAndEdgesAcrossThePiecesMiddle: canvas mirror-edit helper.
- CanvasEditingTests.cs :: AddDoubleDartPair_AddsTwoMirroredDartsInsideThePiece_HalfwayToTheSides: canvas command; double darts are covered in DartsAndPleats and PatternOnBody.
- BeltAndLayerTests.cs :: SeamLines_AreDrawnInRunsThatDoNotTurnBackOnScreen: drawing of seam lines.
- BeltAndLayerTests.cs :: FreePieces_AreLaidOutAgainAtTheFirstLayoutsGap_TheSameLayoutAsSearchingAgain: a layout-cache detail.
- BeltAndLayerTests.cs :: GapSearch_StopsWhenLayingFurtherOutFreesNoMorePoints_AndKeepsTheClosestBestGap: the number of gap-search iterations and messages.
- DesignerV2Tests.cs :: BrowserSearch_MatchesTheSamplesNameOnly_NotItsGroup: sample-browser search box.
- DesignerV2Tests.cs :: PatternPicture_FillsThePieces: browser thumbnail.
- MeshAndUvTests.cs :: CheckTexture_DrawsEveryPiece: debug check texture.
- PieceSizingTests.cs :: ClothAxes_GiveTheClothsMovePerCentimetreAsDrawn: drag-handle maths.
- PieceSizingTests.cs :: SizeHandles_SitAtTheMiddleOfEachSideAndOfTheHem: handle placement.
- PieceSizingTests.cs :: Resize_ThatMakesASeamUneven_SaysWhich: message text.
- QuadRemeshTests.cs :: Quads_FollowTheGrain_WithALoopAlongTheOutline: a quality ratio; EverySample and AllQuads keep the remesher covered.
- UMARigEffectorTests.cs :: CountInsideCountsThePointsAnEffectorAndItsMirrorImageHold: an inspector count helper.
- UMASlotRigConverterTests.cs :: ProfileEntriesAndFavoritesCanBeEditedByBoneName: profile/favourites editing data; slot/general entry tests stay.

## REMOVED (pass 2)

### 4. Siblings of a kept representative test (pass 2)
- BeltAndLayerTests.cs :: ThickPieces_SewnTogether_HaveNoWallBetweenThem, GrabOneLayer_StaysOnItsLayer_AndHoldsTheOthers, FreePieces_AreHigherLayersSewnToNoOtherLayer_TacksDoNotCount (pass 2): kept ThickPiece_IsCopiedItsThicknessOut and FreeBelt_IsLaidOutsideTheCloth.
- BeltAndLayerTests.cs :: GpuSolver_ClosesLateSeamsLikeTheCpuSolver, OneWayLayers_..._Gpu (pass 2): slow GPU parity; kept OneWayLayers_Cpu and SolverAndBake's GpuSolver_AgreesWithTheCpuSolver.
- CanvasEditingTests.cs :: DuplicatePleatLineAndPart_BesideOrMirrored (pass 2): kept DuplicateDart_ (same duplicate/mirror path) and Snap.
- ClothMotionTests.cs :: MaxDistances_Grow... (pass 2): Bake_WithClothMotion is the end-to-end check of the coefficients.
- ClothRollerTests.cs :: Roll_LeavesClothThatIsAlreadyClear, Roll_DoesNotCountClothSewnBesideAPoint_AsBehindIt (pass 2): kept the lift and fold tests.
- CollarTests.cs :: MeshDetail_MeshesOnePieceFiner_AndItsSeamsStillPair, Interfacing_AddsStiffeningOnlyToItsPiece_AcrossItsHeight (pass 2): kept FoldedSeam and PoloShirt (end-to-end collar).
- DartsAndPleatsTests.cs :: EdgeDart_IsCutAndSewnShut (pass 2): EdgeDart_OnASewnEdge covers the edge dart and also the seam.
- DartsAndPleatsTests.cs :: PleatLine_StopsWhereMeasuringAgainstTheWholeOutlineWould (pass 2): slow fast-equals-slow check over every sample.
- DesignerV2Tests.cs :: FlatPatch_UnrollsAsItIs_WithOnlyOpenings (pass 2): kept Tube and Dome for region unfolding.
- DesignerV2Tests.cs :: StiffAndWeight_AreKeptOnThePattern_AndBrushed (pass 2): FitPaint's Paint_IsKeptOnThePattern covers storing paint on the pattern.
- DrapeDetailTests.cs :: NormalMap_OfTheSameSurface_IsFlat (pass 2): kept the rippled-drape normal map test.
- EditingAndBakeExtrasTests.cs :: Button_SitsOnTheCloth_FacingOut_WithTheClothsUVs (pass 2): Bake_AddsLodSlots_AThickness_AndButtons covers buttons end-to-end.
- FabricAndPlacementTests.cs :: StretchyFabric_StretchesMoreThanCotton (pass 2): slow drape; Model_TakesEachPiecesOwnFabric covers fabric in the model.
- FabricAndPlacementTests.cs :: Placement_AngleAndHeight_MoveThePiece (pass 2): kept Placement_Distance.
- FitPaintTests.cs :: Smooth_FlattensBumps_... (pass 2): slow drape; kept Puff/Slim/Hug as the paint-on-drape test.
- GarmentGeneratorTests.cs :: RandomStyles_OfEveryType_DraftPatternsThatMesh (pass 2): EveryPreset drafts and meshes every type.
- GarmentTrimsTests.cs :: DrawnPath_Inset_MovesTheTrimInsideThePiece, UvPaths_TrimOnAMissingEdge_IsLeftOutAndNamed (pass 2): kept DrawnPath_FollowsItsEdge and UvPaths_MapThroughTheLayout.
- MeshAndUvTests.cs :: Stitches_JoinOneVertexToOneVertex_OnTheSewnEdges (pass 2): Stitches_KnowTheirSeam and Stitches_MatchAtEveryMeshLevel cover stitches.
- MeshAndUvTests.cs :: Repack_ChangesNothingForAnUnchangedPattern (pass 2): UvPacking covers repacking.
- MeshTopologyTests.cs :: GrainGrid_EverySample_MeshesWithoutWarnings (pass 2): slow, every sample; kept the grain-grid unit test and its drape.
- OpeningFacingTests.cs :: Rim_ReachesBothCornersOfEveryOpening, Facing_CarriesOnAcrossSewnSeams (pass 2): kept Rim_JoinsEveryOpeningEdge and Facing_ReachesTheDepth.
- PatternFeatureTests.cs :: Pocket_DrapesSewnShutOnTheBody (pass 2): slow drape; kept the fast Pocket_SewsOnto test.
- PatternFeatureTests.cs :: Pressure_PushesThePieceOutFromTheBody (pass 2): slow drape; FitPaint Puff (inflate pressure) covers pressure.
- PatternFeatureTests.cs :: Lines_ThatLeaveThePiece_OrCrossEachOther_AreReported (pass 2): problem text; DartsAndPleats Problems_AreReported kept.
- PatternOnBodyTests.cs :: AddDartAt_WithShift_..., UnrollOnTorso_AcrossTheBack_..., Original_OfALinkedMirror_... (pass 2): kept AddDartAt, UnrollOnTorso and PieceFromBody.
- PatternTests.cs :: Length_FollowsShoulderToWaistPlusAllowance, Allowance_ChangedInTheFit_OverridesThePattern (pass 2): kept the Chest sizing test (same fit-scale path).
- PatternTests.cs :: Revision_ChangesWithTheShape, FindProblems_ReportsASeamOnAMissingEdge (pass 2): kept Revision_IgnoresTheUvLayoutAndNames and Copy.
- PatternToolsTests.cs :: CutPieceAlong_MustCrossTheOutlineTwice, Symmetrize_... (pass 2): kept CutPieceAlong_APath and CutInHalf.
- PieceLooksTests.cs :: DrawnAt_UndoesToUV, LookCoordinate_..., OwnerMap_... (pass 2): Bake_MakesAMaskedOverlayPerLook is the end-to-end check.
- PieceSizingTests.cs :: SizeWhoseWidthLineMissesThePiece_..., LinkedMirror_Resizes..., Resize_KeepsWithinItsLimits_..., ScaledPieceGeometry_..., SizeAfterDrag_Reads..., Preview_GivesEachPiecesFactor_..., EaseStart_..., Preview_StretchesAPiece..., Preview_APieceSewnToAResizedOne_... (pass 2): kept UnsizedPiece, PieceASizeSets, MatchingPieces, Carry, ScaleRests, PreviewPieceScale (CPU), Preview_PiecesWrappedRoundTheBody and Preview_KeepsTheClothOutsideTheBody.
- QuadRemeshTests.cs :: SplitAlongShorterDiagonals_..., QuadObj_... (pass 2): Bake_AllQuads checks triangles per quad and the OBJ end-to-end.
- SamplePatternsTests.cs :: Converter_TakesTheBakedFoldsOut (pass 2): kept the Converter_RoundTrip test.
- SelfCollisionTests.cs :: DroppedSheet_FallsThrough_WithNoThicknessOrCollisionOff (pass 2): a control case; GpuSolver_KeepsTheThickness (pass 2): slow GPU parity.
- SleeveLayoutTests.cs :: Sleeve_FollowsTheArmsThickness_..., EndDistance_..., Tilt_..., LayoutGuide_... (pass 2): kept Sleeve_IsLaidRoundMostOfTheArm and ASleeveLaidTooFarOut_IsReported.
- SolverAndBakeTests.cs :: BodyCollider_NearSearch..., CpuSolver_IsDeterministic, FullPin_HoldsItsParticle, Resample_CarriesTheDrape... (pass 2): kept Vest_SewsShut (CPU), GpuSolver_Agrees, KeptDrape, Weights, WeldGroups, SlotMesh_SeamCopiesShareNormals and WeightTransfer_Grid.
- TryOnPoseTests.cs :: TheAngleStopsAtStraightUp (pass 2): an edge of the split already covered by the (90,180) row.
- UvPackingTests.cs :: Repack_WithoutTurns_..., Repack_TextureDetail_... (pass 2): kept Repack_EverySample, WithTurns and SharingMirrors.
- ClothesDesignerWorkflowTests.cs :: FitTools_HoldEveryPaintModeOnce_..., Publish_OffersTheRacesRegions_..., OpenOverlayPainter_... (pass 2): a window-plumbing fixture; kept 2 smoke tests (Publish_SaysWhatIsMissing, TemporaryObjects_LeftBehind).
- DismembermentMeshBuilderTests.cs (pass 2): BuilderPreservesUmaMultistreamVertexLayoutAcrossRepeatedCuts (the single-cut layout test kept), BuilderRetainsCutBoundaryWhenProceduralCapsAreDisabled, ExistingCapSubmeshIsReusedInsteadOfAppended, BuilderCreatesIndependentCapsForBodyAndArmorShells (ComponentCapsBodyAndArmorRenderers covers it end-to-end), ClothingBoundaryUsesTwoSidedBandWithoutAMeatCap (SharedMaterialStillCapsBodyLoopButNotClothingLoop is deeper), PhysicsDefinitionsAboveTheCutAreExcludedFromTheDetachedRig and DetachedRagdollRejectsMissingDefinitionBone... (DetachedRagdollUsesUmaPhysicsDefinitions and RollsBack kept), SurfaceFluidFallbackTrailFollowsItsAnchor..., MeshChangeDefersSurfaceRendering..., StandaloneDecalBleedRejectsIncompleteRequests..., DetachedPieceMaterialOwnerReleasesIndependentClones (surface-effect side paths).
- SurfaceCutTests.cs (pass 2): FluidTargetCanRecoverNoAtlasSlotIdentityAfterRendererRebuild (kept NoAtlasFluidTargetUsesExactSubmesh), BleedSpacingVariationIsBoundedAndDeterministic (kept BleedSpacingSupportsDryShortAndBoundedDenseCuts), DismembermentFluidRibbonKeepsContinuousClosedLoop (kept the atlas-seam ribbon test).
- UMA2CompatibilityTests.cs :: MainArchiveExcludesOptionalWearablesAndCompanions (pass 2): MainAssetsHaveNoDependenciesOnOptionalExamples and MainLegacyContentRetainsEveryPayloadAndGuid cover the main archive.
- UMA2FemaleBodyAreolaTests.cs :: TheSkinMaskDotLiesOnTheBreastApex, TheDetailCoverageDotLiesOnTheSkinMaskDot (pass 2): the same alignment check on other maps; kept ThePaintedAreolaLiesOnTheSkinMaskDot.
- UMA2LegacyRecipeLibraryHookTests.cs :: HandsRecipeGetsTheUma3RaceAndTheHandHide (pass 2): the same race-plus-hide path as MPoor2BootsGetsItsMissingFeetHide.
- UMA2LegacyRecipeLibraryHookTests.cs :: ImportedUma3RecipeIsNotAutoAdded (pass 2): Uma3RecipeIsNotTouched covers UMA 3 recipes.
- RandomCharacterWalkerTests.cs (pass 2): StartupGrace..., TeleportIsNotCounted..., CrowdSeparation..., IdenticalClones..., PauseResumeAndEnable..., ZeroDeltaTime..., Hysteresis..., WanderBoundary..., CombatRetry..., RootMotionModeNever..., ExplicitInPlaceMode... These unit tests read private fields by reflection; the PlayMode-style walker tests cover the behaviour. Also VerySlowInPlaceWalker... and WanderingWalkerPausesAtWall... (slow [UnityTest]s; PhysicsWalkerIdlesAtWallAndResumes and RootMotionWalkerStarts kept).
- NewUMAGUIPresetTests.cs :: MissingIconUsesNameAndNullPresetNeverClearsWardrobe (pass 2): the fallback branch of the tile test that is kept.
- UMAAnimatorRebuildTests.cs :: SynchronousRebuildsWithKeepAvatarRefreshCurves, SlicedRebuildsRefreshCurves (pass 2): kept SlicedRebuildsWithKeepAvatar, ForceRebind and Cancellation.
- UMAPhysicsAvatarRestTests.cs :: RotatingLimbPreventsRestEvenWithoutTranslation (pass 2): kept MovingExtremityPreventsStationaryHipsFromFreezing.
- UMARigEffectorTests.cs :: AnEffectorCanBeMovedBetweenAllSlotsAndOneSlot (pass 2): kept EffectorsBelongToAllSlotsOrToOne.
- UMASlotRigConverterTests.cs (pass 2): MirroredMeshSpaceAloneKeepsWindingAndHandedness (MirroredTargetRigFlipsTangentHandedness kept), SlotOwnedBonesGiveTheirWeightsToTheParentWhenNotCarried (MissingTargetBonesRemapWeightsToNearestAncestor kept), ProfileOverridesChangeTheCorrection (JointAnchoredCorrection kept), SlotEntriesAreKeptApartFromTheGeneralOnes (ASlotsOwnEntryReplacesTheGeneralOne kept).

### 5. Extra TestCase rows (pass 2)
- DartsAndPleatsTests.cs :: CurvedDarts_...(0.2f) (pass 2): kept -3 and 3.
- DartsAndPleatsTests.cs :: Pleat_IsFoldedInTheLayout_AndSewnAtTheEdge(Box), (Inverted) (pass 2): kept KnifeRight.
- TryOnPoseTests.cs :: Split_AddsUpToTheWholeMove(0,150), (90,20) (pass 2): kept (90,180).
- GarmentWeightsTests.cs :: EveryMethod_...(TightSurface), (ExactMatch) (pass 2): kept RobustInpaint and Volumetric.
- PatternFeatureTests.cs :: HigherLayer_ThatStartsUnderneath_EndsOutside(true) (pass 2): GPU row; the CPU row is kept.
- PieceSizingTests.cs :: PreviewPieceScale_ResizesTheClothAsItSimulates_AndPutsItBack(true) (pass 2): GPU row; the CPU row is kept.
- UMA2CompatibilityTests.cs :: LegacyBaseRaceBuildsIndependentlyOfWearableExamples("HumanBoy"), ("Elf Male") (pass 2): kept HumanMale and HumanFemale.
- UMA2CompatibilityTests.cs :: CompanionArchivesHaveSeparateOwnership(Uma2CompatibilityTests) (pass 2): kept the Examples row.
- UMA2SkinDetailUVTests.cs :: TheNoseHasLittleDetailCoverage(HumanMale ...) (pass 2): kept the female row.
- RandomCharacterWalkerTests.cs :: AutoClassifies...(2f), SlowSuccessfulWalking...(0.001f), ProgressChecks...(144) (pass 2).

## BORDERLINE (refreshed after pass 2: the riskiest cuts, to restore first if anything regresses)

1. **GPU parity, now only one test**: SolverAndBake GpuSolver_AgreesWithTheCpuSolver. Removed: BeltAndLayer late seams
   (GPU), OneWayLayers_Gpu, SelfCollision GpuSolver, FitPaint painted cloth, MixedFabrics, and the GPU rows of HigherLayer
   and PreviewPieceScale. A GPU-only bug in one-way layers, self-collision or late seams would now go unseen. Restore
   OneWayLayers_Gpu and SelfCollision GpuSolver first.
2. **UMA2 race builds**: only HumanMale and HumanFemale still build. HighPoly x2, Boy, Girl, Elf Male and Elf Female
   (content checks) are gone.
3. **RandomCharacterWalker** went from 35 to 12. The reflection-based tests (hysteresis, startup grace, teleport, crowd
   separation, pause/resume, clones) each covered a separate past bug in blockage detection.
4. **Dismemberment**: ClothingBoundaryUsesTwoSidedBand (the only check of the clothing band with no meat cap) and
   DetachedRagdollRejectsMissingDefinitionBone (no partial physics on an error).
5. **SolverAndBake CpuSolver_IsDeterministic and BodyCollider_NearSearch**: both cheap. They guard determinism and the
   near-search fast path.
6. **UMASlotRigConverter** (bones keep-area): MirroredMeshSpaceAlone and SlotOwnedBonesGiveTheirWeightsToTheParent are
   separate branches of the mirrored and carried-bone handling.
7. **Areola**: only the albedo alignment is checked now; the skin-mask-on-apex and detail-map checks are gone.
8. From pass 1, still worth a look: TryOnPose Shoulder_ (the exact 30/60 split) and AnimatorRebuild variants
   (3 of 6 left).

### BORDERLINE from pass 1 (kept for reference; the "further candidates" there were mostly cut in pass 2)

Removed, though the maintainer may want them back:
- UMA2CompatibilityTests.cs LegacyBaseRace rows (HighPoly x2, HumanGirl, Elf Female): these are content checks. A broken
  asset in one of those races would no longer be caught.
- FabricAndPlacementTests MixedFabrics_GpuMatchesCpuBeforeContact and FitPaintTests GpuSolver_AgreesWithTheCpuSolver_OnPaintedCloth:
  they are GPU parity on other data (per-piece fabric, painted cloth). The memory notes treat GPU/CPU parity as important.
- TryOnPoseTests Shoulder_TakesNothingLow...: it also held the only exact 30/60 split check for SplitArmRaise(90,180).
- UMAAnimatorRebuildTests SynchronousRebuildsRefreshCurves: each of the 5 rebuild variants is a separate branch combination.
- DismembermentMeshBuilderTests SurfaceFluidGpuResourcesArePackagedAndLoadable: this could count as package readiness.

Kept on purpose (keep areas): UMASlotRigConverterTests (bone tables, rig conversion), SolverAndBakeTests
SlotMesh_SeamCopiesShareNormals and WeldGroups (buddy normals), DismembermentMeshBuilder layout/cap/weight tests,
UMA2CompatibilityTests packaging and installer tests, BeltAndLayer OneWayLayers (CPU/GPU), AnimatorRebuild,
DynamicCharacterAvatar race/wardrobe tests and UMA2FemaleBodyAreola.

Further candidates, not removed (about 60 cases), if the slice must get nearer 50%:
- RandomCharacterWalkerTests: about 10 tests that read private fields by reflection (`fixture.Get<...>("stalledCheckCount")`
  and similar), for example StartupGrace, Teleport, CrowdSeparation, IdenticalClones and PauseResume. They check
  implementation state, not behaviour. Also the remaining rows of SlowSuccessfulWalking and ProgressChecks.
- Slow ClothesDesigner drapes: GeneratedClothes_Drape_AndBake, GrainGrid_Drapes_WithTheSeamsClosed, Pocket_DrapesSewnShut,
  Pressure_PushesThePieceOut, FitPaint Puff/Smooth, SleeveLayout (5 drape tests).
- Remaining GPU rows: PatternFeature HigherLayer(true), PieceSizing PreviewPieceScale(true), SelfCollision GpuSolver,
  BeltAndLayer GpuSolver_ClosesLateSeams.
- PieceSizingTests Preview_* (5 tests of size-preview UI maths) and EaseStart.
- SolverAndBakeTests BodyCollider_NearSearch and WeightTransfer_Grid (fast path equals full search), and CpuSolver_IsDeterministic.
- GarmentWeightsTests EveryMethod rows (4, one per weight method) and UMA2 LegacyBaseRace HumanBoy and Elf Male.
- UMASlotRigConverterTests SlotEntriesAreKeptApartFromTheGeneralOnes, which overlaps ASlotsOwnEntryReplacesTheGeneralOne;
  UMARigEffectorTests AnEffectorCanBeMovedBetweenAllSlotsAndOneSlot, which overlaps EffectorsBelongToAllSlotsOrToOne.
- DismembermentMeshBuilderTests DetachedRagdollRejectsMissingDefinitionBone, which overlaps the RollsBack test.

Hands-off files from the brief: none are in this slice, and none were touched.
