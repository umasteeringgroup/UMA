using UnityEngine;

// @cond doxygen ignore
namespace UMA.Examples
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class CollisionMatrixFixer : MonoBehaviour 
	{
		static int _defaultRagdollLayer = 8;
		static int _noCollisionLayer = 10;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		public static void StaticInitializeOnLoad()
		{
            _defaultRagdollLayer = LayerMask.NameToLayer("Ragdoll");
            _noCollisionLayer = LayerMask.NameToLayer("NoCollisions");
            // if not found, use the defaults.
            if (_defaultRagdollLayer == -1)
            {
                _defaultRagdollLayer = 8;
            }

            if (_noCollisionLayer == -1)
            {
                _noCollisionLayer = 10;
            }
        }


        public static void FixLayers()
		{
			for (int i = 8; i < 32; i++)
			{
				if (i != _defaultRagdollLayer)
                {
                    Physics.IgnoreLayerCollision(_defaultRagdollLayer, i, true);
                }

                Physics.IgnoreLayerCollision(_noCollisionLayer, i, true);
			}
			Physics.IgnoreLayerCollision(_defaultRagdollLayer, _defaultRagdollLayer, false);
		}

		// Use this for initialization
		void Start ()
		{
			_defaultRagdollLayer = LayerMask.NameToLayer("Ragdoll");
			_noCollisionLayer = LayerMask.NameToLayer("NoCollisions");
			// if not found, use the defaults.
			if (_defaultRagdollLayer == -1)
            {
                _defaultRagdollLayer = 8;
            }

            if (_noCollisionLayer == -1)
            {
                _noCollisionLayer = 10;
            }

            FixLayers();
		}
	}
}
// @endcond
