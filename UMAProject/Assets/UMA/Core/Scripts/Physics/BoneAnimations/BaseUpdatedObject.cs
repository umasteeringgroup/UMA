using System.Collections.Generic;
using UMA;
using UnityEngine;
using UnityEngine.PlayerLoop;

namespace UMA
{

    [System.Serializable]
    public class BaseUpdatedObject : ScriptableObject
    {
        protected bool initialized = false;
        protected UMAData umaData;
        protected bool wasWarned = false;

        public virtual void Initialize(UMAData umaData, SlotData sd)
        {
            this.umaData = umaData;
        }

        public virtual void DoUpdate(UMAData umaData, float step)
        {
            // Default implementation does nothing.
        }

        /// <summary>
        /// Adds the name of the first bone of each chain this animator moves to <paramref name="names"/>.
        /// The chain is that bone and its children. Animators that do not move a chain of bones (mesh cloth,
        /// or controllers that adjust named body bones such as the pelvis, shoulders or twist bones) add nothing.
        /// </summary>
        /// <param name="umaData">The character, for animators that leave some races alone. May be null.</param>
        /// <param name="names">Receives the names. Names already in the list are not added again.</param>
        public virtual void GetAnimatedRootBoneNames(UMAData umaData, List<string> names)
        {
        }

        /// <summary>Adds <paramref name="boneName"/> when it is set and not already in the list.</summary>
        protected static void AddRootBoneName(List<string> names, string boneName)
        {
            if (names != null && !string.IsNullOrEmpty(boneName) && !names.Contains(boneName))
            {
                names.Add(boneName);
            }
        }

        public void FixedUpdate()
        {
            // This method can be overridden in derived classes if needed.
            // It is called every fixed frame-rate frame.
            if (umaData != null && initialized)
            {
                DoUpdate(umaData, Time.fixedDeltaTime);
            }
#if UNITY_EDITOR
            else
            {
                if (!wasWarned)
                {
                    Debug.LogWarning("BaseBoneAnimator not initialized or UMAData is null. Please call Initialize() before using DoUpdate().");
                    wasWarned = true;
                }
            }
#endif
        }
    }
}
