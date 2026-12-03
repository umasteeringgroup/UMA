using System;
using System.Reflection;
using NUnit.Framework;
using UMA.PoseTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    public sealed class UMABoneGroupEditorTests
    {
        private UMABonePose pose;

        [SetUp]
        public void SetUp()
        {
            pose = ScriptableObject.CreateInstance<UMABonePose>();
            pose.poses = new[] { Bone("UpperArm", new Vector3(1, 2, 3)), Bone("Forearm", new Vector3(4, 5, 6)), Bone("Other", Vector3.zero) };
            pose.poses[0].rotation = Quaternion.Euler(10, 20, 30);
            pose.poses[1].rotation = Quaternion.Euler(70, -20, 5);
            pose.poses[1].scale = new Vector3(2, 3, 4);
        }

        private static UMABonePose.PoseBone Bone(string name, Vector3 position) => new UMABonePose.PoseBone
        { bone = name, hash = UMAUtils.StringToHash(name), position = position, rotation = Quaternion.identity, scale = Vector3.one };

        [TearDown]
        public void TearDown()
        {
            if (pose != null)
            {
                Undo.ClearUndo(pose);
                Object.DestroyImmediate(pose);
            }
        }

        [Test]
        public void CreatesNamedGroupAndReplacesMembershipWithoutChangingBones()
        {
            var group = UMABoneGroupEditing.CreateOrReplace(pose, " Arms ", new[] { "Forearm", "UpperArm", "UpperArm", "Missing" });
            Assert.That(group.name, Is.EqualTo("Arms"));
            Assert.That(group.bones, Is.EqualTo(new[] { "UpperArm", "Forearm" }));
            UMABoneGroupEditing.Apply(pose, group, Vector3.right, Quaternion.identity, Vector3.one);
            string before = JsonUtility.ToJson(pose.poses[0]);
            var replacement = UMABoneGroupEditing.CreateOrReplace(pose, "arms", new[] { "Forearm" });
            Assert.That(pose.boneGroups.Length, Is.EqualTo(1));
            Assert.That(replacement.bones, Is.EqualTo(new[] { "Forearm" }));
            Assert.That(replacement.position, Is.EqualTo(Vector3.zero));
            Assert.That(JsonUtility.ToJson(pose.poses[0]), Is.EqualTo(before));
            Assert.Throws<ArgumentException>(() => UMABoneGroupEditing.CreateOrReplace(pose, " ", new[] { "UpperArm" }));
            Assert.Throws<ArgumentException>(() => UMABoneGroupEditing.CreateOrReplace(pose, "Empty", new[] { "Missing" }));
        }

        [Test]
        public void IndividualLocalDeltasPreserveDifferencesAndDoNotOrbitPivots()
        {
            var group = UMABoneGroupEditing.CreateOrReplace(pose, "Arms", new[] { "UpperArm", "Forearm" });
            var firstTurn = pose.poses[0].rotation;
            var secondTurn = pose.poses[1].rotation;
            var turn = Quaternion.Euler(15, 40, -10);
            Assert.That(UMABoneGroupEditing.Apply(pose, group, new Vector3(2, -1, 3), turn, new Vector3(2, 1, 3)), Is.EqualTo(2));
            Assert.That(pose.poses[0].position, Is.EqualTo(new Vector3(3, 1, 6)));
            Assert.That(pose.poses[1].position, Is.EqualTo(new Vector3(6, 4, 9)));
            Assert.That(Quaternion.Angle(pose.poses[0].rotation, firstTurn * turn), Is.LessThan(.01));
            Assert.That(Quaternion.Angle(pose.poses[1].rotation, secondTurn * turn), Is.LessThan(.01));
            Assert.That(pose.poses[1].scale, Is.EqualTo(new Vector3(4, 3, 12)));
            Assert.That(pose.poses[2].position, Is.EqualTo(Vector3.zero));
            UMABoneGroupEditing.Apply(pose, group, group.position, group.rotation, group.scale);
            Assert.That(pose.poses[1].position, Is.EqualTo(new Vector3(6, 4, 9)), "Unchanged controls must not accumulate transforms.");
            UMABoneGroupEditing.Apply(pose, group, Vector3.zero, Quaternion.identity, Vector3.one);
            Assert.That(pose.poses[1].position, Is.EqualTo(new Vector3(4, 5, 6)));
            Assert.That(pose.poses[1].scale, Is.EqualTo(new Vector3(2, 3, 4)));
            Assert.That(Quaternion.Angle(pose.poses[1].rotation, secondTurn), Is.LessThan(.01));
        }

        [Test]
        public void ParentAndChildRuntimeTransformsApplyOnceInTheirOwnLocalSpace()
        {
            var root = new GameObject("Root");
            try
            {
                var upper = new GameObject("UpperArm").transform;
                upper.SetParent(root.transform, false);
                var lower = new GameObject("Forearm").transform;
                lower.SetParent(upper, false);
                lower.localPosition = Vector3.up;
                var skeleton = new UMASkeleton(root.transform);
                var group = UMABoneGroupEditing.CreateOrReplace(pose, "Arms", new[] { "UpperArm", "Forearm" });
                UMABoneGroupEditing.Apply(pose, group, Vector3.right, Quaternion.Euler(10, 30, 20), Vector3.one * 2);
                pose.ApplyPose(skeleton, 1);
                Assert.That(upper.localPosition, Is.EqualTo(pose.poses[0].position));
                Assert.That(lower.localPosition, Is.EqualTo(Vector3.up + pose.poses[1].position));
                Assert.That(Quaternion.Angle(lower.localRotation, pose.poses[1].rotation), Is.LessThan(.01));
                Assert.That(lower.localScale, Is.EqualTo(pose.poses[1].scale));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
