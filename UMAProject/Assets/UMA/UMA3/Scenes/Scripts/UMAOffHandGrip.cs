using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Puts the off hand on a mounted item (for example a second hand on a sword grip) with a
    /// two-bone IK on the arm. Add it to the mounted item's root, next to UMAMountedItem, and give it
    /// a grip point: a child transform at the centre of the off hand's fist, with its Z axis along the
    /// grip, pointing toward the blade (the direction the thumb side of the fist faces).
    /// It runs after UMAMountedItem has placed the item for this frame, and only while the
    /// avatar's Animator uses one of the listed controllers.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class UMAOffHandGrip : MonoBehaviour
    {
        [Tooltip("Centre of the off hand's fist. Its Z axis runs along the grip, toward the blade.")]
        public Transform gripPoint;

        [Tooltip("The grip is held only while the Animator uses one of these controllers. Empty = always.")]
        public List<RuntimeAnimatorController> activeControllers = new List<RuntimeAnimatorController>();

        [Tooltip("Seconds to blend the hand onto the grip and back to the animation.")]
        public float blendTime = 0.25f;

        [Header("Bones (case must match)")]
        public string shoulderBone = "LeftShoulder";
        public string upperArmBone = "LeftArm";
        public string foreArmBone = "LeftForeArm";
        public string handBone = "LeftHand";

        [Header("Hand shape (hand bone space)")]
        [Tooltip("Centre of the fist, in the hand bone's local space. The default is the UMA 3 left hand (finger joints 2-5).")]
        public Vector3 fistCentre = new Vector3(-0.0166f, 0.0913f, -0.0272f);

        [Tooltip("Direction through the fist, in the hand bone's local space, that lines up with the grip point's Z axis.")]
        public Vector3 fistAxis = new Vector3(-0.9404f, 0.2862f, 0.1836f);

        [Header("Reach")]
        [Tooltip("When the arm would be straighter than this fraction of its length, the shoulder bone turns toward the grip.")]
        [Range(0.8f, 1f)]
        public float straightArmLimit = 0.97f;

        [Tooltip("Most the shoulder bone may turn to help reach, in degrees.")]
        public float maxShoulderAngle = 20f;

        private DynamicCharacterAvatar avatar;
        private Animator animator;
        private Transform shoulder, upperArm, foreArm, hand;
        private float weight;

        // The grip pose (avatar space) on the last frame the item was held, used while letting go.
        private bool hasReleasePose;
        private Vector3 releaseWrist;
        private Quaternion releaseHand;

        private void OnEnable()
        {
            weight = 0f;
            hasReleasePose = false;
            ClearBones();
        }

        private void OnDisable()
        {
            if (avatar != null)
            {
                avatar.CharacterUpdated.RemoveListener(OnCharacterUpdated);
            }
            avatar = null;
            animator = null;
            ClearBones();
        }

        private void OnCharacterUpdated(UMAData umaData)
        {
            ClearBones();
        }

        private void ClearBones()
        {
            shoulder = upperArm = foreArm = hand = null;
        }

        private bool Resolve()
        {
            if (avatar == null)
            {
                avatar = GetComponentInParent<DynamicCharacterAvatar>();
                if (avatar == null)
                {
                    return false;
                }
                avatar.CharacterUpdated.AddListener(OnCharacterUpdated);
            }
            if (animator == null)
            {
                animator = avatar.GetComponent<Animator>();
            }
            if (upperArm == null || foreArm == null || hand == null)
            {
                UMAData umaData = avatar.umaData;
                if (umaData == null || umaData.skeleton == null)
                {
                    return false;
                }
                shoulder = FindBone(umaData, shoulderBone);
                upperArm = FindBone(umaData, upperArmBone);
                foreArm = FindBone(umaData, foreArmBone);
                hand = FindBone(umaData, handBone);
            }
            return upperArm != null && foreArm != null && hand != null;
        }

        private static Transform FindBone(UMAData umaData, string boneName)
        {
            if (string.IsNullOrEmpty(boneName))
            {
                return null;
            }
            return umaData.skeleton.GetBoneTransform(UMAUtils.StringToHash(boneName));
        }

        private bool ControllerIsActive()
        {
            if (activeControllers == null || activeControllers.Count == 0)
            {
                return true;
            }
            if (animator == null)
            {
                return false;
            }
            RuntimeAnimatorController current = animator.runtimeAnimatorController;
            while (current != null)
            {
                if (activeControllers.Contains(current))
                {
                    return true;
                }
                AnimatorOverrideController overrideController = current as AnimatorOverrideController;
                current = overrideController != null ? overrideController.runtimeAnimatorController : null;
            }
            return false;
        }

        private void LateUpdate()
        {
            if (gripPoint == null || !Resolve())
            {
                return;
            }

            float target = ControllerIsActive() ? 1f : 0f;
            weight = blendTime > 0f ? Mathf.MoveTowards(weight, target, Time.deltaTime / blendTime) : target;
            if (weight <= 0f)
            {
                hasReleasePose = false;
                return;
            }

            // The animated pose, to blend from.
            Quaternion shoulderAnimated = shoulder != null ? shoulder.localRotation : Quaternion.identity;
            Quaternion upperAnimated = upperArm.localRotation;
            Quaternion foreAnimated = foreArm.localRotation;
            Quaternion handAnimated = hand.localRotation;

            // Hand rotation: the animated hand, turned the least amount that lines its fist up with the grip.
            // While letting go, start from where the hand was when it let go: the new animation may already
            // have carried the item somewhere the off hand cannot follow without crossing the body.
            Transform body = avatar.transform;
            Vector3 wristOnGrip;
            Quaternion handOnGrip;
            if (target > 0f || !hasReleasePose)
            {
                Vector3 gripAxis = gripPoint.forward;
                handOnGrip = Quaternion.FromToRotation(hand.rotation * fistAxis.normalized, gripAxis) * hand.rotation;
                wristOnGrip = gripPoint.position - handOnGrip * Vector3.Scale(fistCentre, hand.lossyScale);
                releaseWrist = body.InverseTransformPoint(wristOnGrip);
                releaseHand = Quaternion.Inverse(body.rotation) * handOnGrip;
                hasReleasePose = true;
            }
            else
            {
                wristOnGrip = body.TransformPoint(releaseWrist);
                handOnGrip = body.rotation * releaseHand;
            }

            // While blending, the wrist travels around the front of the body from where the animation
            // has it to the grip, and the arm follows it with IK. Interpolating the joint rotations
            // instead takes the shortest turn, which can swing the hand through the torso.
            Vector3 wristTarget = wristOnGrip;
            Quaternion handRotation = handOnGrip;
            float travel = Mathf.SmoothStep(0f, 1f, weight);
            if (weight < 1f)
            {
                wristTarget = PathAroundBody(hand.position, wristOnGrip, travel);
                handRotation = Quaternion.Slerp(hand.rotation, handOnGrip, travel);
            }

            float upperLength = Vector3.Distance(upperArm.position, foreArm.position);
            float foreLength = Vector3.Distance(foreArm.position, hand.position);
            float maxReach = (upperLength + foreLength) * straightArmLimit;

            if (shoulder != null && maxShoulderAngle > 0f && Vector3.Distance(upperArm.position, wristTarget) > maxReach)
            {
                TurnShoulderToReach(wristTarget, maxReach);
            }

            SolveTwoBone(wristTarget, upperLength, foreLength);
            hand.rotation = handRotation;

            // Near the animated end of the path the IK pose and the animation are close together;
            // fade the IK out there so the arm settles on the animation without a pop.
            float ikWeight = Mathf.Clamp01(weight * 4f);
            if (ikWeight < 1f)
            {
                if (shoulder != null)
                {
                    shoulder.localRotation = Quaternion.Slerp(shoulderAnimated, shoulder.localRotation, ikWeight);
                }
                upperArm.localRotation = Quaternion.Slerp(upperAnimated, upperArm.localRotation, ikWeight);
                foreArm.localRotation = Quaternion.Slerp(foreAnimated, foreArm.localRotation, ikWeight);
                hand.localRotation = Quaternion.Slerp(handAnimated, hand.localRotation, ikWeight);
            }
        }

        /// <summary>
        /// A point on the way from 'from' to 'to' that goes around the body's vertical axis through the
        /// front of the avatar, never closer to that axis than the nearer of the two ends.
        /// </summary>
        private Vector3 PathAroundBody(Vector3 from, Vector3 to, float t)
        {
            Transform body = avatar.transform;
            Transform centreBone = shoulder != null && shoulder.parent != null ? shoulder.parent : upperArm.parent;
            Vector3 centre = body.InverseTransformPoint(centreBone.position);
            Vector3 p0 = body.InverseTransformPoint(from) - centre;
            Vector3 p1 = body.InverseTransformPoint(to) - centre;

            float r0 = new Vector2(p0.x, p0.z).magnitude;
            float r1 = new Vector2(p1.x, p1.z).magnitude;
            if (r0 < 1e-4f || r1 < 1e-4f)
            {
                return Vector3.Lerp(from, to, t);
            }

            // Angles around the vertical axis, 90 = straight ahead (+Z).
            float a0 = Mathf.Atan2(p0.z, p0.x) * Mathf.Rad2Deg;
            float a1 = Mathf.Atan2(p1.z, p1.x) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(a0, a1);
            // Go the way that does not pass behind the body (-90).
            if (Mathf.Abs(delta) > 1e-3f && AngleIsBetween(-90f, a0, delta))
            {
                delta = delta > 0f ? delta - 360f : delta + 360f;
            }

            float angle = (a0 + delta * t) * Mathf.Deg2Rad;
            float radius = Mathf.Max(Mathf.Lerp(r0, r1, t), Mathf.Min(r0, r1));
            float height = Mathf.Lerp(p0.y, p1.y, t);
            Vector3 local = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius) + centre;
            return body.TransformPoint(local);
        }

        private static bool AngleIsBetween(float angle, float start, float delta)
        {
            float offset = Mathf.DeltaAngle(start, angle);
            if (delta > 0f)
            {
                if (offset < 0f) offset += 360f;
                return offset < delta;
            }
            if (offset > 0f) offset -= 360f;
            return offset > delta;
        }

        private void TurnShoulderToReach(Vector3 wristTarget, float maxReach)
        {
            Vector3 pivot = shoulder.position;
            Vector3 toUpper = upperArm.position - pivot;
            Vector3 toTarget = wristTarget - pivot;
            Vector3 axis = Vector3.Cross(toUpper, toTarget);
            if (axis.sqrMagnitude < 1e-10f)
            {
                return;
            }
            axis.Normalize();
            float fullAngle = Vector3.Angle(toUpper, toTarget);
            float high = Mathf.Min(fullAngle, maxShoulderAngle);
            float low = 0f;

            // Smallest turn that brings the target within reach (or the cap).
            if (Vector3.Distance(pivot + Quaternion.AngleAxis(high, axis) * toUpper, wristTarget) > maxReach)
            {
                low = high;
            }
            else
            {
                for (int i = 0; i < 12; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (Vector3.Distance(pivot + Quaternion.AngleAxis(mid, axis) * toUpper, wristTarget) > maxReach)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }
                low = high;
            }
            shoulder.rotation = Quaternion.AngleAxis(low, axis) * shoulder.rotation;
        }

        private void SolveTwoBone(Vector3 target, float upperLength, float foreLength)
        {
            Vector3 a = upperArm.position;
            Vector3 b = foreArm.position;
            Vector3 c = hand.position;
            Vector3 elbowHint = b;

            float reach = Mathf.Clamp(Vector3.Distance(a, target), Mathf.Abs(upperLength - foreLength) + 1e-4f, (upperLength + foreLength) - 1e-4f);

            // 1. Bend the elbow so the shoulder-to-wrist distance equals the reach.
            Vector3 ba = a - b;
            Vector3 bc = c - b;
            Vector3 bendAxis = Vector3.Cross(ba, bc);
            if (bendAxis.sqrMagnitude < 1e-10f)
            {
                // Arm is straight: bend toward the avatar's back, as an elbow does.
                bendAxis = Vector3.Cross(ba, -avatar.transform.forward);
            }
            bendAxis.Normalize();
            float currentAngle = Vector3.Angle(ba, bc);
            float cosWanted = (upperLength * upperLength + foreLength * foreLength - reach * reach) / (2f * upperLength * foreLength);
            float wantedAngle = Mathf.Acos(Mathf.Clamp(cosWanted, -1f, 1f)) * Mathf.Rad2Deg;
            foreArm.rotation = Quaternion.AngleAxis(wantedAngle - currentAngle, bendAxis) * foreArm.rotation;

            // 2. Swing the upper arm so the wrist lands on the target.
            upperArm.rotation = Quaternion.FromToRotation(hand.position - a, target - a) * upperArm.rotation;

            // 3. Turn the arm about the shoulder-to-wrist line so the elbow points where the animation had it.
            Vector3 line = (target - a).normalized;
            Vector3 elbowNow = Vector3.ProjectOnPlane(foreArm.position - a, line);
            Vector3 elbowWanted = Vector3.ProjectOnPlane(elbowHint - a, line);
            if (elbowNow.sqrMagnitude > 1e-8f && elbowWanted.sqrMagnitude > 1e-8f)
            {
                float twist = Vector3.SignedAngle(elbowNow, elbowWanted, line);
                upperArm.rotation = Quaternion.AngleAxis(twist, line) * upperArm.rotation;
            }
        }
    }
}
