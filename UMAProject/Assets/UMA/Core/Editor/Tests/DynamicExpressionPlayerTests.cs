#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA;
using UMA.CharacterSystem;
using UMA.PoseTools;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class DynamicExpressionPlayerTests
    {
        [Serializable]
        private sealed class CountingBuildEffect : DNAEffect
        {
            public int afterRecipe;
            public int preApply;
            public int apply;
            public int postApply;
            public float lastValue;
            public DNAInstanceCollection.DNABuildType buildType =
                DNAInstanceCollection.DNABuildType.Texture;

            public override DNAInstanceCollection.DNABuildType AreaEffect =>
                buildType;
            public override ExpressionEffectPhase ExpressionPhases =>
                ExpressionEffectPhase.BuildAfterRecipe |
                ExpressionEffectPhase.BuildPreApply |
                ExpressionEffectPhase.BuildApply |
                ExpressionEffectPhase.BuildPostApply;
            public override string Description => "Test effect";

            public override void AfterRecipeGenerated(UMAData avatar,
                DNA dna, float value)
            {
                afterRecipe++;
                lastValue = value;
            }

            public override void PreApply(UMAData avatar, DNA dna,
                float value)
            {
                preApply++;
                lastValue = value;
            }

            public override void Apply(UMAData avatar, DNA dna, float value)
            {
                apply++;
                lastValue = value;
            }

            public override void PostApply(UMAData avatar, DNA dna,
                float value)
            {
                postApply++;
                lastValue = value;
            }
        }

        [Serializable]
        private sealed class UnsupportedEffect : DNAEffect
        {
            public override string Description => "Unsupported test effect";
        }

        private readonly List<UnityEngine.Object> _objects =
            new List<UnityEngine.Object>();
        private readonly List<string> _assetFolders = new List<string>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _objects.Count; i++)
                if (_objects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
            _objects.Clear();
            for (int i = 0; i < _assetFolders.Count; i++)
                if (AssetDatabase.IsValidFolder(_assetFolders[i]))
                    AssetDatabase.DeleteAsset(_assetFolders[i]);
            _assetFolders.Clear();
            AssetDatabase.Refresh();
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void SourcePriorityBatchingAndStableIdsAreDeterministic()
        {
            DNA dna = NewDNA("smile", 0.5f);
            UMAExpressionGroup group = NewGroup(
                Definition("Smile", dna, blend: ExpressionBlendMode.Override));
            DynamicExpressionPlayer player = NewPlayer(group, out _);

            int changes = 0;
            player.ExpressionChangedAction += _ => changes++;
            player.BeginExpressionBatch();
            Assert.IsTrue(player.SetExpression("smile", 0.2f,
                ExpressionSource.Animation));
            Assert.IsTrue(player.SetExpression("SMILE", 0.8f,
                ExpressionSource.Manual));
            Assert.AreEqual(0, changes);
            player.EndExpressionBatch();

            Assert.IsTrue(player.TryGetExpression("Smile", out float value));
            Assert.AreEqual(0.8f, value, 0.0001f);
            Assert.AreEqual(1, changes);

            player.ResetExpression("smile", ExpressionSource.Manual);
            player.TryGetExpression("smile", out value);
            Assert.AreEqual(0.2f, value, 0.0001f);
            player.ResetExpression("smile", ExpressionSource.Animation);
            player.TryGetExpression("smile", out value);
            Assert.AreEqual(0.5f, value, 0.0001f);
        }

        [Test]
        public void RebindResolvesRaceAfterRaceSetterCacheIsLost()
        {
            FieldInfo indexerField = typeof(UMAAssetIndexer).GetField(
                "theIndexer",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(indexerField);

            object originalIndexer = indexerField.GetValue(null);
            UMAAssetIndexer testIndexer =
                Track(ScriptableObject.CreateInstance<UMAAssetIndexer>());
            RaceData race = Track(ScriptableObject.CreateInstance<RaceData>());
            UMAExpressionGroup group = NewGroup(
                Definition("smile", NewDNA("Smile", 0.5f)));
            GameObject avatarObject =
                Track(new GameObject("RaceLookupExpressionAvatar"));

            try
            {
                race.name = "ExpressionRace_" +
                    Guid.NewGuid().ToString("N");
                race.expressionGroup = group;
                indexerField.SetValue(null, testIndexer);
                testIndexer.AddAsset(typeof(RaceData), race.raceName,
                    string.Empty, race);

                DynamicCharacterAvatar avatar =
                    avatarObject.AddComponent<DynamicCharacterAvatar>();
                avatar.activeRace.name = race.raceName;
                Assert.IsNull(avatar.activeRace.racedata,
                    "The test requires an empty nonserialized race cache.");

                DynamicExpressionPlayer player =
                    avatarObject.AddComponent<DynamicExpressionPlayer>();
                player.EnableBlinking = false;
                player.EnableSaccades = false;
                player.EnableLookAt = false;
                player.Rebind();

                Assert.AreSame(race, avatar.activeRace.racedata);
                Assert.AreSame(group, player.ResolvedGroup);
                Assert.AreEqual(1, player.ExpressionCount);
                Assert.AreEqual("smile", player.GetExpressionId(0));
            }
            finally
            {
                indexerField.SetValue(null, originalIndexer);
            }
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void OverlappingRigEffectsRestoreOnceAndLayerInPriorityOrder()
        {
            const string boneName = "ExpressionBone";
            DNA first = NewDNA("first", 0.5f);
            first.effects.Add(new DNAEffect_BoneRotate
            {
                BoneName = boneName,
                RotationAxis = Vector3.up,
                RotationAngle = 20f
            });
            DNA second = NewDNA("second", 0.5f);
            second.effects.Add(new DNAEffect_BoneRotate
            {
                BoneName = boneName,
                RotationAxis = Vector3.up,
                RotationAngle = 30f
            });
            UMAExpressionGroup group = NewGroup(
                Definition("first", first, priority: 0),
                Definition("second", second, priority: 1));
            DynamicExpressionPlayer player = NewPlayer(group,
                out UMAData data, boneName);
            player.SetExpression("first", 1f);
            player.SetExpression("second", 1f);

            player.ApplyRigExpressionsNow();
            int hash = UMAUtils.StringToHash(boneName);
            Assert.AreEqual(50f,
                Quaternion.Angle(Quaternion.identity,
                    data.skeleton.GetRotation(hash)), 0.01f);

            // A second pass must not accumulate to 100 degrees.
            player.ApplyRigExpressionsNow();
            Assert.AreEqual(50f,
                Quaternion.Angle(Quaternion.identity,
                    data.skeleton.GetRotation(hash)), 0.01f);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RigLanesRestoreBeforeAndLayerAfterSimulatedAnimation()
        {
            const string boneName = "AnimatedJaw";
            int hash = UMAUtils.StringToHash(boneName);
            DNA dna = NewDNA("jaw", 0.5f);
            dna.effects.Add(new DNAEffect_BoneRotate
            {
                BoneName = boneName,
                RotationAxis = Vector3.forward,
                RotationAngle = 30f
            });
            DynamicExpressionPlayer player = NewPlayer(
                NewGroup(Definition("jaw", dna,
                    joints: ExpressionJoint.Jaw)),
                out UMAData data, boneName);
            player.SetExpression("jaw", 1f);

            player.overrideMecanimJaw = false;
            player.RestoreRigExpressionsNow();
            data.skeleton.SetRotation(hash,
                Quaternion.Euler(0f, 0f, 12f));
            player.ApplyRigExpressionsAfterAnimationNow();
            Assert.AreEqual(12f, Quaternion.Angle(Quaternion.identity,
                data.skeleton.GetRotation(hash)), 0.01f);

            player.overrideMecanimJaw = true;
            player.RestoreRigExpressionsNow();
            data.skeleton.SetRotation(hash,
                Quaternion.Euler(0f, 0f, 12f));
            player.ApplyRigExpressionsAfterAnimationNow();
            Assert.AreEqual(42f, Quaternion.Angle(Quaternion.identity,
                data.skeleton.GetRotation(hash)), 0.01f);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void ImmediateBlendshapeAndMaterialEffectsApplyWithoutBuild()
        {
            GameObject avatar = Track(new GameObject("Avatar"));
            UMAData data = avatar.AddComponent<UMAData>();
            GameObject rendererObject = Track(new GameObject("Face"));
            rendererObject.transform.SetParent(avatar.transform);
            SkinnedMeshRenderer renderer =
                rendererObject.AddComponent<SkinnedMeshRenderer>();
            Mesh mesh = Track(new Mesh());
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2 };
            Vector3[] deltas =
                { Vector3.up, Vector3.zero, Vector3.zero };
            mesh.AddBlendShapeFrame("Smile", 100f, deltas,
                new Vector3[3], new Vector3[3]);
            renderer.sharedMesh = mesh;
            Shader shader = Shader.Find("Hidden/InternalErrorShader");
            Material material = Track(new Material(shader));
            renderer.sharedMaterial = material;
            data.SetRenderers(new[] { renderer });
            int unrelatedId = Shader.PropertyToID("_UnrelatedExpressionTest");
            MaterialPropertyBlock unrelated = new MaterialPropertyBlock();
            unrelated.SetFloat(unrelatedId, 4.25f);
            renderer.SetPropertyBlock(unrelated, 0);
            Texture2D zeroTexture = Track(new Texture2D(1, 1));
            Texture2D oneTexture = Track(new Texture2D(1, 1));

            DNA dna = NewDNA("render", 0f);
            dna.effects.Add(new DNAEffect_BlendShape
            {
                BlendShapeName = "Smile",
                minMapping = 0f,
                maxMapping = 1f,
                curve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            });
            dna.effects.Add(new DNAEffect_RuntimeMaterialProperty
            {
                propertyName = "_ExpressionTest",
                parameterType =
                    DNAEffect_RuntimeMaterialProperty.ParameterType.Float,
                zeroFloatValue = 0f,
                oneFloatValue = 2f,
                minMapping = 0f,
                maxMapping = 1f,
                curve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            });
            dna.effects.Add(new DNAEffect_RuntimeMaterialProperty
            {
                propertyName = "_ExpressionColor",
                parameterType =
                    DNAEffect_RuntimeMaterialProperty.ParameterType.Color,
                zeroColorValue = Color.black,
                oneColorValue = new Color(0.2f, 0.4f, 0.6f, 0.8f),
                minMapping = 0f,
                maxMapping = 1f,
                curve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            });
            dna.effects.Add(new DNAEffect_RuntimeMaterialProperty
            {
                propertyName = "_ExpressionVector",
                parameterType =
                    DNAEffect_RuntimeMaterialProperty.ParameterType.Vector,
                zeroVectorValue = Vector4.zero,
                oneVectorValue = new Vector4(2f, 4f, 6f, 8f),
                minMapping = 0f,
                maxMapping = 1f,
                curve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            });
            dna.effects.Add(new DNAEffect_RuntimeMaterialProperty
            {
                propertyName = "_ExpressionTexture",
                parameterType =
                    DNAEffect_RuntimeMaterialProperty.ParameterType.Texture,
                zeroTextureValue = zeroTexture,
                oneTextureValue = oneTexture,
                minMapping = 0f,
                maxMapping = 1f,
                curve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            });
            UMAExpressionGroup group = NewGroup(Definition("render", dna));
            DynamicExpressionPlayer player =
                avatar.AddComponent<DynamicExpressionPlayer>();
            player.expressionGroupOverride = group;
            player.Rebind();
            player.SetExpression("render", 0.75f);
            player.EvaluateExpressionsNow();

            Assert.AreEqual(75f, renderer.GetBlendShapeWeight(0), 0.001f);
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, 0);
            Assert.AreEqual(1.5f,
                block.GetFloat(Shader.PropertyToID("_ExpressionTest")),
                0.001f);
            Color expectedColor = Color.Lerp(Color.black,
                new Color(0.2f, 0.4f, 0.6f, 0.8f), 0.75f);
            Color actualColor =
                block.GetColor(Shader.PropertyToID("_ExpressionColor"));
            Assert.AreEqual(expectedColor.r, actualColor.r, 0.0001f);
            Assert.AreEqual(expectedColor.g, actualColor.g, 0.0001f);
            Assert.AreEqual(expectedColor.b, actualColor.b, 0.0001f);
            Assert.AreEqual(expectedColor.a, actualColor.a, 0.0001f);
            Assert.AreEqual(new Vector4(1.5f, 3f, 4.5f, 6f),
                block.GetVector(Shader.PropertyToID("_ExpressionVector")));
            Assert.AreSame(oneTexture,
                block.GetTexture(Shader.PropertyToID("_ExpressionTexture")));
            Assert.AreEqual(4.25f, block.GetFloat(unrelatedId), 0.001f);
            Assert.IsFalse(player.HasPendingBuild);

            GameObject replacementObject =
                Track(new GameObject("ReplacementFace"));
            replacementObject.transform.SetParent(avatar.transform);
            SkinnedMeshRenderer replacement =
                replacementObject.AddComponent<SkinnedMeshRenderer>();
            replacement.sharedMesh = mesh;
            replacement.sharedMaterial = material;
            data.SetRenderers(new[] { replacement });
            data.CharacterUpdated.Invoke(data);

            Assert.AreEqual(75f,
                replacement.GetBlendShapeWeight(0), 0.001f);
            replacement.GetPropertyBlock(block, 0);
            Assert.AreEqual(1.5f,
                block.GetFloat(Shader.PropertyToID("_ExpressionTest")),
                0.001f);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void BuildFlagsAggregateAndChangesDuringBuildCoalesce()
        {
            CountingBuildEffect textureEffect = new CountingBuildEffect();
            CountingBuildEffect meshEffect = new CountingBuildEffect
            {
                buildType =
                    DNAInstanceCollection.DNABuildType.MeshModifiers
            };
            DNA textureDNA = NewDNA("texture", 0.5f);
            textureDNA.effects.Add(textureEffect);
            DNA meshDNA = NewDNA("mesh", 0.5f);
            meshDNA.effects.Add(meshEffect);
            DynamicExpressionPlayer player = NewPlayer(
                NewGroup(
                    Definition("texture", textureDNA),
                    Definition("mesh", meshDNA)),
                out UMAData data);

            player.BeginExpressionBatch();
            player.SetExpression("texture", 0.7f);
            player.SetExpression("mesh", 0.8f);
            player.EndExpressionBatch();
            Assert.AreEqual(
                DNAInstanceCollection.DNABuildType.Texture |
                DNAInstanceCollection.DNABuildType.MeshModifiers,
                player.PendingBuildType);

            data.CharacterBegun.Invoke(data);
            Assert.IsTrue(player.HasPendingBuild);
            player.SetExpression("texture", 0.9f);
            Assert.AreEqual(DNAInstanceCollection.DNABuildType.Texture,
                player.PendingBuildType);
            data.CharacterUpdated.Invoke(data);
            Assert.IsTrue(player.HasPendingBuild);
            Assert.AreEqual(DNAInstanceCollection.DNABuildType.Texture,
                player.PendingBuildType);

            data.CharacterBegun.Invoke(data);
            data.CharacterUpdated.Invoke(data);
            Assert.IsFalse(player.HasPendingBuild);
            Assert.AreEqual(DNAInstanceCollection.DNABuildType.None,
                player.PendingBuildType);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void LegacyRaceSetAutomaticallyBuildsTransientDefinitions()
        {
            const string boneName = "LegacyRuntimeJaw";
            UMAExpressionSet set =
                Track(ScriptableObject.CreateInstance<UMAExpressionSet>());
            set.name = "RuntimeLegacy";
            set.posePairs[6] = new UMAExpressionSet.PosePair
            {
                primary = NewPose(boneName, 18f),
                inverse = NewPose(boneName, -9f)
            };
            RaceData race = Track(ScriptableObject.CreateInstance<RaceData>());
            race.expressionSet = set;

            GameObject avatar = Track(new GameObject("LegacyAvatar"));
            UMAData data = avatar.AddComponent<UMAData>();
            data.umaRecipe = new UMAData.UMARecipe { raceData = race };
            GameObject bone = new GameObject(boneName);
            bone.transform.SetParent(avatar.transform, false);
            data.skeleton = new UMASkeleton(avatar.transform);
            DynamicExpressionPlayer player =
                avatar.AddComponent<DynamicExpressionPlayer>();
            player.EnableBlinking = false;
            player.EnableSaccades = false;
            player.EnableLookAt = false;
            player.Rebind();

            Assert.IsNull(player.ResolvedGroup);
            Assert.AreEqual(ExpressionPlayer.PoseCount,
                player.ExpressionCount);
            Assert.IsTrue(player.SetExpression("jawOpen_Close", 1f));
            player.ApplyRigExpressionsNow();
            Assert.AreEqual(18f,
                Quaternion.Angle(Quaternion.identity,
                    data.skeleton.GetRotation(
                        UMAUtils.StringToHash(boneName))), 0.01f);
            player.SetExpression("jawOpen_Close", 0f);
            player.ApplyRigExpressionsNow();
            Assert.AreEqual(9f,
                Quaternion.Angle(Quaternion.identity,
                    data.skeleton.GetRotation(
                        UMAUtils.StringToHash(boneName))), 0.01f);
            Assert.AreSame(set, race.expressionSet);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void ConvertedLegacyValuesApplyPrimaryAndInversePoses()
        {
            const string boneName = "Jaw";
            UMAExpressionSet set =
                Track(ScriptableObject.CreateInstance<UMAExpressionSet>());
            set.name = "Legacy";
            set.posePairs[6] = new UMAExpressionSet.PosePair
            {
                primary = NewPose(boneName, 20f),
                inverse = NewPose(boneName, -10f)
            };
            UMAExpressionSetConverter.ConversionResult result =
                UMAExpressionSetConverter.ConvertInMemory(set);
            TrackConversion(result);
            DynamicExpressionPlayer player = NewPlayer(result.group,
                out UMAData data, boneName);
            DynamicExpressionLegacyAdapter adapter =
                player.gameObject.AddComponent<
                    DynamicExpressionLegacyAdapter>();
            adapter.target = player;
            adapter.ExpressionChanged = new UMAExpressionEvent();
            string legacyEventId = null;
            float legacyEventValue = 0f;
            adapter.ExpressionChanged.AddListener((_, id, value) =>
            {
                legacyEventId = id;
                legacyEventValue = value;
            });

            adapter.jawOpen_Close = 1f;
            adapter.ForwardValues();
            Assert.AreEqual("jawOpen_Close", legacyEventId);
            Assert.AreEqual(1f, legacyEventValue, 0.0001f);
            Assert.IsTrue(player.TryGetExpressionIndex(
                "jawOpen_Close", out int jawIndex));
            Assert.IsTrue(player.TryGetExpression(jawIndex,
                out float forwardedPrimary));
            Assert.AreEqual(1f, forwardedPrimary, 0.0001f);
            Assert.AreNotEqual(ExpressionEffectPhase.None,
                player.GetExpressionPhases(jawIndex) &
                ExpressionEffectPhase.LateRig);
            Assert.AreEqual(1f,
                ((DNAEffect_BonePose)
                 result.group.expressions[6].dna.effects[0])
                    .GetMappedValue(forwardedPrimary), 0.0001f);
            player.ApplyRigExpressionsNow();
            int hash = UMAUtils.StringToHash(boneName);
            Assert.IsTrue(data.skeleton.HasBone(hash));
            Quaternion primary = data.skeleton.GetRotation(hash);
            Assert.AreEqual(20f,
                Quaternion.Angle(Quaternion.identity, primary), 0.01f);

            adapter.jawOpen_Close = -1f;
            adapter.ForwardValues();
            player.ApplyRigExpressionsNow();
            Quaternion inverse = data.skeleton.GetRotation(hash);
            Assert.AreEqual(10f,
                Quaternion.Angle(Quaternion.identity, inverse), 0.01f);
            Assert.Less(Vector3.Dot(primary * Vector3.up,
                inverse * Vector3.up), 1f);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void ConvertedAssetsRoundTripSerializeAllDNAReferences()
        {
            UMAExpressionSet set =
                Track(ScriptableObject.CreateInstance<UMAExpressionSet>());
            set.name = "RoundTripLegacy";
            string folder = "Assets/__UMAExpressionTests_" +
                Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets",
                folder.Substring("Assets/".Length));
            _assetFolders.Add(folder);
            UMABonePose pose =
                ScriptableObject.CreateInstance<UMABonePose>();
            pose.poses = Array.Empty<UMABonePose.PoseBone>();
            AssetDatabase.CreateAsset(pose, folder + "/BlinkPose.asset");
            set.posePairs[26] = new UMAExpressionSet.PosePair
            {
                inverse = pose
            };
            UMAExpressionSetConverter.ConversionResult result =
                UMAExpressionSetConverter.ConvertToAssets(set, folder);
            string path = AssetDatabase.GetAssetPath(result.group);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path,
                ImportAssetOptions.ForceSynchronousImport |
                ImportAssetOptions.ForceUpdate);

            UMAExpressionGroup loaded =
                AssetDatabase.LoadAssetAtPath<UMAExpressionGroup>(path);
            Assert.IsNotNull(loaded);
            Assert.AreEqual(ExpressionPlayer.PoseCount, loaded.Count);
            Assert.IsNotNull(loaded.expressions[26].dna);
            Assert.AreEqual(1, loaded.expressions[26].dna.effects.Count);
            Assert.IsInstanceOf<DNAEffect_BonePose>(
                loaded.expressions[26].dna.effects[0]);
            Assert.AreSame(pose,
                ((DNAEffect_BonePose)
                 loaded.expressions[26].dna.effects[0]).bonePose);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RandomExpressionsAreOffByDefaultAndChangeNothing()
        {
            UMAExpressionGroup group = NewGroup(
                Definition("smile", NewDNA("Smile", 0.5f)),
                Definition("brow", NewDNA("Brow", 0.5f)));
            DynamicExpressionPlayer player = NewPlayer(group, out _);
            Assert.IsFalse(player.EnableRandomExpressions);
            Assert.AreEqual(0, player.RandomExpressions.Count);
            float[] before = player.GetValuesSnapshot();

            // Enabled with an empty list: nothing plays.
            player.EnableRandomExpressions = true;
            AdvanceRandom(player, 60f, 0.1f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            CollectionAssert.AreEqual(before, player.GetValuesSnapshot());

            // Entries but disabled: nothing plays.
            player.EnableRandomExpressions = false;
            player.RandomExpressionIntervalMin = 0.5f;
            player.RandomExpressionIntervalMax = 0.5f;
            player.RandomExpressions.Add(RandomEntry("Smile", 0.2f, 1f, 0.5f,
                ("smile", 0.9f)));
            AdvanceRandom(player, 60f, 0.1f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            CollectionAssert.AreEqual(before, player.GetValuesSnapshot());
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void JawClosePoseTurnsMandibleAgainstJawOpen()
        {
            const string folder =
                "Assets/UMA/UMA3/Races/Expressions/BonePoses/";
            UMABonePose open = AssetDatabase.LoadAssetAtPath<UMABonePose>(
                folder + "JawOpen.asset");
            UMABonePose close = AssetDatabase.LoadAssetAtPath<UMABonePose>(
                folder + "JawClose.asset");
            if (open == null || close == null)
                Assert.Ignore("UMA 3 jaw poses are not installed.");

            Quaternion openRotation = MandibleRotation(open);
            Quaternion closeRotation = MandibleRotation(close);
            openRotation.ToAngleAxis(out float openAngle, out Vector3 openAxis);
            closeRotation.ToAngleAxis(out float closeAngle,
                out Vector3 closeAxis);
            if (openAngle > 180f)
            {
                openAngle = 360f - openAngle;
                openAxis = -openAxis;
            }
            if (closeAngle > 180f)
            {
                closeAngle = 360f - closeAngle;
                closeAxis = -closeAxis;
            }

            Assert.Greater(openAngle, 1f);
            Assert.Greater(closeAngle, 0.5f);
            Assert.Less(Vector3.Dot(openAxis, closeAxis), -0.9f,
                "JawClose must turn the jaw the other way from JawOpen.");
            foreach (UMABonePose.PoseBone bone in close.poses)
            {
                Assert.AreEqual("Mandible", bone.bone,
                    "JawClose should only move the jaw.");
            }
        }

        private static Quaternion MandibleRotation(UMABonePose pose)
        {
            foreach (UMABonePose.PoseBone bone in pose.poses)
            {
                if (bone.bone == "Mandible")
                    return bone.rotation;
            }
            Assert.Fail(pose.name + " has no Mandible entry.");
            return Quaternion.identity;
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RandomExpressionEasesSyncedChannelsToTargetsAndBack()
        {
            UMAExpressionGroup group = NewGroup(
                Definition("smile", NewDNA("Smile", 0.5f)),
                Definition("brow", NewDNA("Brow", 0.5f)),
                Definition("other", NewDNA("Other", 0.5f)));
            DynamicExpressionPlayer player = NewPlayer(group, out _);
            player.RandomExpressions.Add(RandomEntry("Smirk", 0.2f, 1f, 0.5f,
                ("smile", 0.9f), ("brow", 0.2f)));
            // The value the channel would otherwise have.
            player.SetExpression("brow", 0.4f, ExpressionSource.Manual);

            Assert.IsTrue(player.PlayRandomExpression(0));
            player.AdvanceRandomExpressions(0.1f);
            float smile = Value(player, "smile");
            float brow = Value(player, "brow");
            Assert.That(smile, Is.GreaterThan(0.5f).And.LessThan(0.9f));
            Assert.That(brow, Is.GreaterThan(0.2f).And.LessThan(0.4f));
            Assert.AreEqual((smile - 0.5f) / 0.4f, (0.4f - brow) / 0.2f,
                0.001f, "Channels of one entry move in sync.");

            player.AdvanceRandomExpressions(0.2f);
            Assert.AreEqual(0.9f, Value(player, "smile"), 0.0001f);
            Assert.AreEqual(0.2f, Value(player, "brow"), 0.0001f);
            Assert.AreEqual(0.5f, Value(player, "other"), 0.0001f);
            Assert.AreEqual(1f, player.ActiveRandomExpressionWeight, 0.0001f);

            // Hold ends at 1.2 s; halfway through the 0.5 s ease-out.
            player.AdvanceRandomExpressions(1.15f);
            Assert.That(Value(player, "smile"),
                Is.GreaterThan(0.5f).And.LessThan(0.9f));

            player.AdvanceRandomExpressions(0.3f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            Assert.AreEqual(0.5f, Value(player, "smile"), 0.0001f);
            Assert.AreEqual(0.4f, Value(player, "brow"), 0.0001f,
                "Eases back to the manual value, not to the default.");
            Assert.IsTrue(player.TryGetExpressionIndex("brow", out int browIndex));
            Assert.IsTrue(player.TryGetSourceValue(browIndex,
                ExpressionSource.Manual, out _, out bool manualActive));
            Assert.IsTrue(manualActive);
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RandomExpressionStartsAfterIntervalAndLetsBlinkClose()
        {
            UMAExpressionDefinition eye = Definition("eyeLeft",
                NewDNA("EyeLeft", 0.5f));
            eye.roles = ExpressionRole.BlinkLeft;
            eye.blinkClosedValue = 0f;
            UMAExpressionGroup group = NewGroup(eye,
                Definition("smile", NewDNA("Smile", 0.5f)));
            DynamicExpressionPlayer player = NewPlayer(group, out _);
            player.EnableRandomExpressions = true;
            player.RandomExpressionIntervalMin = 0.5f;
            player.RandomExpressionIntervalMax = 0.5f;
            player.RandomExpressions.Add(RandomEntry("Wide eyes", 0.2f, 1f,
                0.5f, ("EYELEFT", 0.8f), ("missing", 1f)));

            player.AdvanceRandomExpressions(0.4f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            player.AdvanceRandomExpressions(0.2f);
            Assert.AreEqual(0, player.ActiveRandomExpressionIndex);
            player.AdvanceRandomExpressions(0.3f);
            Assert.AreEqual(0.8f, Value(player, "eyeLeft"), 0.0001f);

            player.SetProceduralBlinkAmount(1f);
            Assert.AreEqual(0f, Value(player, "eyeLeft"), 0.0001f,
                "A blink still closes the eye.");
            player.SetProceduralBlinkAmount(0.5f);
            Assert.AreEqual(0.4f, Value(player, "eyeLeft"), 0.0001f);
            player.SetProceduralBlinkAmount(0f);
            Assert.AreEqual(0.8f, Value(player, "eyeLeft"), 0.0001f);

            // A rebind keeps the playing entry on the new channels.
            player.Rebind();
            Assert.AreEqual(0.8f, Value(player, "eyeLeft"), 0.0001f);

            player.StopRandomExpression();
            player.AdvanceRandomExpressions(0.6f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            Assert.AreEqual(0.5f, Value(player, "eyeLeft"), 0.0001f);
            Assert.That(player.NextRandomExpressionDelay,
                Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RandomExpressionPlaysAnyDNAIncludingDNAOutsideTheGroup()
        {
            DNA smileDNA = NewDNA("Smile", 0.5f);
            UMAExpressionGroup group = NewGroup(
                Definition("smile", smileDNA));
            DynamicExpressionPlayer player = NewPlayer(group, out _);
            Assert.AreEqual(1, player.ExpressionCount);

            DNA winkDNA = NewDNA("Wink", 0.5f);
            DynamicExpressionPlayer.RandomExpressionEntry entry =
                RandomEntry("Wink and smile", 0.2f, 1f, 0.5f);
            // Group DNA by asset, and DNA the group does not have.
            entry.expressions.Add(
                new DynamicExpressionPlayer.RandomExpressionChannel
                { dna = smileDNA, targetValue = 0.8f });
            entry.expressions.Add(
                new DynamicExpressionPlayer.RandomExpressionChannel
                { dna = winkDNA, targetValue = 0.9f });
            player.RandomExpressions.Add(entry);

            Assert.IsTrue(player.PlayRandomExpression(0));
            Assert.AreEqual(2, player.ExpressionCount,
                "Only the DNA outside the group adds a channel.");
            Assert.IsTrue(player.TryGetExpressionIndex("Wink", out int wink));
            Assert.IsTrue(player.IsRandomExpressionExtraChannel(wink));
            Assert.AreSame(winkDNA, player.GetExpressionDNA(wink));
            Assert.IsTrue(player.TryGetExpressionIndex("smile", out int smile));
            Assert.IsFalse(player.IsRandomExpressionExtraChannel(smile));

            player.AdvanceRandomExpressions(0.5f);
            Assert.AreEqual(0.8f, Value(player, "smile"), 0.0001f);
            Assert.AreEqual(0.9f, Value(player, "Wink"), 0.0001f);

            player.AdvanceRandomExpressions(1.3f);
            Assert.AreEqual(-1, player.ActiveRandomExpressionIndex);
            Assert.AreEqual(0.5f, Value(player, "smile"), 0.0001f);
            Assert.AreEqual(0.5f, Value(player, "Wink"), 0.0001f);

            // Removing the entry removes the extra channel on the next bind.
            player.RandomExpressions.Clear();
            player.Rebind();
            Assert.AreEqual(1, player.ExpressionCount);
        }

        private static DynamicExpressionPlayer.RandomExpressionEntry
            RandomEntry(string name, float easeIn, float hold, float easeOut,
                params (string id, float target)[] channels)
        {
            DynamicExpressionPlayer.RandomExpressionEntry entry =
                new DynamicExpressionPlayer.RandomExpressionEntry
                {
                    name = name,
                    easeInSeconds = easeIn,
                    holdSecondsMin = hold,
                    holdSecondsMax = hold,
                    easeOutSeconds = easeOut,
                    strengthMin = 1f,
                    strengthMax = 1f
                };
            for (int i = 0; i < channels.Length; i++)
                entry.expressions.Add(
                    new DynamicExpressionPlayer.RandomExpressionChannel
                    {
                        expressionId = channels[i].id,
                        targetValue = channels[i].target
                    });
            return entry;
        }

        private static void AdvanceRandom(DynamicExpressionPlayer player,
            float seconds, float step)
        {
            for (float t = 0f; t < seconds; t += step)
                player.AdvanceRandomExpressions(step);
        }

        private static float Value(DynamicExpressionPlayer player, string id)
        {
            Assert.IsTrue(player.TryGetExpression(id, out float value), id);
            return value;
        }

        private DynamicExpressionPlayer NewPlayer(UMAExpressionGroup group,
            out UMAData data, string boneName = null)
        {
            GameObject avatar = Track(new GameObject("ExpressionAvatar"));
            data = avatar.AddComponent<UMAData>();
            if (!string.IsNullOrEmpty(boneName))
            {
                GameObject bone = new GameObject(boneName);
                bone.transform.SetParent(avatar.transform, false);
                data.skeleton = new UMASkeleton(avatar.transform);
            }
            DynamicExpressionPlayer player =
                avatar.AddComponent<DynamicExpressionPlayer>();
            player.expressionGroupOverride = group;
            player.EnableBlinking = false;
            player.EnableSaccades = false;
            player.EnableLookAt = false;
            player.processDistance = 0f;
            player.Rebind();
            return player;
        }

        private DNA NewDNA(string name, float defaultValue)
        {
            DNA dna = Track(ScriptableObject.CreateInstance<DNA>());
            dna.name = name;
            dna.displayName = name;
            dna.defaultValue = defaultValue;
            return dna;
        }

        private UMAExpressionGroup NewGroup(
            params UMAExpressionDefinition[] definitions)
        {
            UMAExpressionGroup group =
                Track(ScriptableObject.CreateInstance<UMAExpressionGroup>());
            group.expressions.AddRange(definitions);
            return group;
        }

        private static UMAExpressionDefinition Definition(string id, DNA dna,
            int priority = 0,
            ExpressionJoint joints = ExpressionJoint.Other,
            ExpressionBlendMode blend = ExpressionBlendMode.Override) =>
            new UMAExpressionDefinition
            {
                id = id,
                displayName = id,
                dna = dna,
                priority = priority,
                affectedJoints = joints,
                blendMode = blend
            };

        private UMABonePose NewPose(string boneName, float zDegrees)
        {
            UMABonePose pose =
                Track(ScriptableObject.CreateInstance<UMABonePose>());
            pose.name = boneName + "_" + zDegrees;
            pose.poses = new[]
            {
                new UMABonePose.PoseBone
                {
                    bone = boneName,
                    hash = UMAUtils.StringToHash(boneName),
                    position = Vector3.zero,
                    rotation = Quaternion.Euler(0f, 0f, zDegrees),
                    scale = Vector3.one,
                    enabled = true
                }
            };
            return pose;
        }

        private void TrackConversion(
            UMAExpressionSetConverter.ConversionResult result)
        {
            Track(result.group);
            for (int i = 0; i < result.dnaAssets.Count; i++)
                Track(result.dnaAssets[i]);
        }

        private T Track<T>(T value) where T : UnityEngine.Object
        {
            _objects.Add(value);
            return value;
        }
    }
}
#endif
