#if UNITY_EDITOR

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Tests for <see cref="UMAData.GetAnimatedRootBones"/>, <see cref="UMAData.GetAnimatedBones"/> and
    /// <see cref="BaseUpdatedObject.GetAnimatedRootBoneNames"/>, on a small hand-built skeleton.
    /// </summary>
    public sealed class UMAAnimatedBonesTests
    {
        private readonly List<Object> _created = new List<Object>();

        private Transform _head;
        private Transform _tail;
        private Transform _tail1;
        private Transform _tail2;
        private Transform _hair;
        private Transform _hair1;

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null)
                {
                    Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
        }

        [Test]
        [Category("UMA")]
        [Category("Physics")]
        public void RootsComeFromEveryChainAnimatorOnce()
        {
            MC2BoneAnimator mc2 = Make<MC2BoneAnimator>();
            mc2.AnimatedRootBoneNames = new[] { "Tail", "", null };

            SwayBoneAnimator sway = Make<SwayBoneAnimator>();
            sway.Chains.Add(new SwayBoneAnimator.ChainDefinition { AnchorBoneName = "Hair" });
            sway.AnchorBoneName = "Head"; // ignored while Chains has entries

            UnitySpringJointAnimator spring = Make<UnitySpringJointAnimator>();
            spring.AnchorBoneName = "Hair"; // same chain as the sway animator: listed once

            UnityJointAnimator joint = Make<UnityJointAnimator>();
            joint.AnchorBoneName = "NotInSkeleton";

            UMAData data = MakeCharacter(
                MakeSlot("TailSlot", mc2, null, sway),
                null,
                MakeSlot("HairSlot", spring, joint));

            var roots = new List<Transform>();
            int added = data.GetAnimatedRootBones(roots);

            Assert.That(added, Is.EqualTo(2));
            Assert.That(roots, Is.EqualTo(new[] { _tail, _hair }));

            // The list is not cleared and nothing already in it is added again.
            Assert.That(data.GetAnimatedRootBones(roots), Is.EqualTo(0));
            Assert.That(roots.Count, Is.EqualTo(2));
        }

        [Test]
        [Category("UMA")]
        [Category("Physics")]
        public void OnlySlotLimitsTheResultToThatSlot()
        {
            MC2BoneAnimator mc2 = Make<MC2BoneAnimator>();
            mc2.AnimatedRootBoneNames = new[] { "Tail" };
            UMAChainJiggleAnimator jiggle = Make<UMAChainJiggleAnimator>();
            jiggle.Chains.Add(new UMAChainJiggleAnimator.ChainDefinition { AnchorBoneName = "Hair" });

            SlotData tailSlot = MakeSlot("TailSlot", mc2);
            SlotData hairSlot = MakeSlot("HairSlot", jiggle);
            UMAData data = MakeCharacter(tailSlot, hairSlot);

            var roots = new List<Transform>();
            data.GetAnimatedRootBones(roots, hairSlot.asset);
            Assert.That(roots, Is.EqualTo(new[] { _hair }));

            var bones = new List<Transform>();
            data.GetAnimatedBones(bones, tailSlot.asset);
            Assert.That(bones, Is.EquivalentTo(new[] { _tail, _tail1, _tail2 }));
        }

        [Test]
        [Category("UMA")]
        [Category("Physics")]
        public void AnimatedBonesAreTheChainsBelowEachRoot()
        {
            DynamicBoneAnimator tailAnimator = Make<DynamicBoneAnimator>();
            tailAnimator.AnimatedRootBoneNames = new[] { "Tail", "Tail1" }; // Tail1 is inside the Tail chain
            SwayBoneAnimator hairAnimator = Make<SwayBoneAnimator>();
            hairAnimator.AnchorBoneName = "Hair"; // single-chain fallback

            UMAData data = MakeCharacter(MakeSlot("Slot", tailAnimator, hairAnimator));

            // A child object that is not a UMA bone (for example a collider the game added) is not listed.
            var extra = new GameObject("GameCollider") { hideFlags = HideFlags.HideAndDontSave };
            extra.transform.SetParent(_tail1, false);

            var bones = new List<Transform> { _tail };
            int added = data.GetAnimatedBones(bones);

            Assert.That(added, Is.EqualTo(4), "Tail was already in the list; its children are still walked.");
            Assert.That(bones, Is.EquivalentTo(new[] { _tail, _tail1, _tail2, _hair, _hair1 }));
            Assert.That(bones.Contains(_head), Is.False);
            Assert.That(bones.Contains(extra.transform), Is.False);
        }

        [Test]
        [Category("UMA")]
        [Category("Physics")]
        public void AnimatorsWithoutChainsAndExcludedRacesListNothing()
        {
            PelvisControllerAnimator pelvis = Make<PelvisControllerAnimator>();
            pelvis.HipsBoneName = "Head";
            ShoulderControllerAnimator shoulder = Make<ShoulderControllerAnimator>();
            shoulder.ShoulderBoneName = "Head";
            MC2ClothAnimator cloth = Make<MC2ClothAnimator>();
            UMAChainJiggleAnimator jiggle = Make<UMAChainJiggleAnimator>();
            jiggle.Chains.Add(new UMAChainJiggleAnimator.ChainDefinition { AnchorBoneName = "Tail" });
            jiggle.ExcludedRaces.Add("Elf");

            UMAData data = MakeCharacter(MakeSlot("Slot", pelvis, shoulder, cloth, jiggle));
            RaceData race = Make<RaceData>();
            race._oldRaceName = "Elf";
            data.umaRecipe.raceData = race;

            var roots = new List<Transform>();
            Assert.That(data.GetAnimatedRootBones(roots), Is.EqualTo(0));

            race._oldRaceName = "Human";
            Assert.That(data.GetAnimatedRootBones(roots), Is.EqualTo(1));
            Assert.That(roots, Is.EqualTo(new[] { _tail }));
        }

        [Test]
        [Category("UMA")]
        [Category("Physics")]
        public void CharacterWithoutSkeletonOrRecipeListsNothing()
        {
            var avatar = new GameObject("Animated bones empty avatar") { hideFlags = HideFlags.HideAndDontSave };
            _created.Add(avatar);
            UMAData data = avatar.AddComponent<UMAData>();

            var bones = new List<Transform>();
            Assert.That(data.GetAnimatedRootBones(bones), Is.EqualTo(0));
            Assert.That(data.GetAnimatedBones(bones), Is.EqualTo(0));
            Assert.That(data.GetAnimatedRootBones(null), Is.EqualTo(0));
        }

        private T Make<T>() where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            asset.hideFlags = HideFlags.HideAndDontSave;
            _created.Add(asset);
            return asset;
        }

        private SlotData MakeSlot(string name, params BaseUpdatedObject[] animators)
        {
            SlotDataAsset asset = Make<SlotDataAsset>();
            asset.name = name;
            asset.animatedBones = animators;
            return new SlotData(asset);
        }

        private UMAData MakeCharacter(params SlotData[] slots)
        {
            var avatar = new GameObject("Animated bones test avatar") { hideFlags = HideFlags.HideAndDontSave };
            _created.Add(avatar);
            Transform root = Child(avatar.transform, "Root");
            _head = Child(root, "Head");
            _tail = Child(_head, "Tail");
            _tail1 = Child(_tail, "Tail1");
            _tail2 = Child(_tail1, "Tail2");
            _hair = Child(_head, "Hair");
            _hair1 = Child(_hair, "Hair1");

            UMAData data = avatar.AddComponent<UMAData>();
            data.umaRecipe = new UMAData.UMARecipe();
            data.umaRecipe.slotDataList = slots;
            data.skeleton = new UMAImprovedSkeleton(root);
            return data;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(parent, false);
            return child.transform;
        }
    }
}

#endif
