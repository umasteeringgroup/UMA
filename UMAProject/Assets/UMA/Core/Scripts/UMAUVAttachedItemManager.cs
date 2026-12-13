#define USING_BAKEMESH
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using UMA;
using UMA.CharacterSystem;
using Unity.Collections;
using UnityEngine;


namespace UMA
{
    #if UNITY_6000_7_OR_NEWER && UMA_VES_PERFTEST
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class UMAUVAttachedItemManager : MonoBehaviour
    {
        public DynamicCharacterAvatar avatar;
        public Dictionary<string, UMAUVAttachedItem> attachedItems {
			get {
				return attachedItemLookup;
			}
		}
        public List<UMAUVAttachedItem> pendingAttachedItemsList = new List<UMAUVAttachedItem>();
        private UMAData umaData;
		private Mesh bakedMesh;
		private readonly List<Vector3> bakedVertices = new List<Vector3>();
		private readonly List<Vector3> bakedNormals = new List<Vector3>();
		[NonSerialized]
		public Dictionary<string, UMAUVAttachedItem> attachedItemLookup = new Dictionary<string, UMAUVAttachedItem>();

		// events
		public event System.Action<UMAData> UmaUvAttachedItemManagerUpdated;



        public void OnDestroy()
        {
			if(avatar != null) {
				avatar.CharacterUpdated.RemoveListener(UMAUpdated);
				avatar.CharacterBegun.RemoveListener(UMABegun);
			}
			if(bakedMesh != null) {
				Destroy(bakedMesh);
			}
            //Debug.Log($"Destroy {GetUmaObjectId()}");
            if (gameObject != null)
            {
                //Debug.Log($"Destroying Item {GetUmaObjectId()}");
                foreach(var attachedItem in attachedItems.Values)
                {
                    attachedItem.CleanUp();
                }
            }
        }


        public void Setup(UMAData umaData)
        {
            Debug.Log("Manager Setup");
            avatar = umaData.GetComponent<DynamicCharacterAvatar>();
            avatar.CharacterUpdated.AddListener(UMAUpdated);
            avatar.CharacterBegun.AddListener(UMABegun);
            this.umaData = umaData;
        }

        public void UMABegun(UMAData umaData)
        {
            Debug.Log("Manager UMABegun. Clearing Pending Items");
            pendingAttachedItemsList.Clear();
        }

        public void UMAUpdated(UMAData umaData)
        {
#if UMA_VES
			Debug.Log("UMAUVAttachedItemManager UMAUpdated");
#endif
            UMAUVAttachedItemPreprocessor uMAUVAttachedItemPreprocessor = umaData.gameObject.GetComponent<UMAUVAttachedItemPreprocessor>();

            // Get all the hidden items. Manually call setup on them. They will be added to the
            // pendingAttachedItemsList with prefabStatus = ShouldBeDeactivated.
            // (all non-hidden items should be on the pendingAttachedItemsList with prefabStatus = ShouldBeActivated already
            //  this happens in the OnDnaAppliedBootstrapper function in UMAUVAttachedItemLauncher.cs )
            if (uMAUVAttachedItemPreprocessor == null)
            {
                Debug.LogWarning("No UMAUVAttachedItemPreprocessor found on UMAData. Cannot process attached items.");
                return;
            }
            foreach (UMAUVAttachedItemLauncher ul in uMAUVAttachedItemPreprocessor.launchers)
            {
				if(ul != null) {
					ul.Setup(umaData, false);
				}
            }


            // these are the items that should be active.
            foreach (UMAUVAttachedItem item in pendingAttachedItemsList)
            {
                // items in pending list should either be active or inactive.
                if (attachedItemLookup.ContainsKey(item.sourceSlotName)) 
				{
					item.prefabInstance = attachedItemLookup[item.sourceSlotName].prefabInstance;
					attachedItemLookup.Remove(item.sourceSlotName);
                }
            }


			// any items left in attachedItemLookup should be destroyed -
			// they are not currently in the recipe, or they have been hidden or suppressed.

			// Items that are in AttachedItems, but should not exist, should be destroyed.
			foreach(var ai in attachedItemLookup.Values)
            {
                ai.prefabStatus = UMAUVAttachedItem.PrefabStatus.ShouldBeDeleted;
				ai.CleanUp();
            }
			attachedItemLookup.Clear();

			//********************************************************
			// Now go through all the slots we know about - the unhidden, the hidden, and the leftovers that should be deleted.
			// and process all of them.
			// The activating, deactivating, and deleting will happen in the ProcessSlot function.
			var slots = umaData.umaRecipe.GetFirstIndexedSlotsByTag();
#if UMA_VES_PERFTEST
			// Same outcome as the loop below, in three passes so the mesh is read once for all items:
			// find every item's vertices, collect their skinning data together, then create or switch the prefabs.
			using(var buildContext = new UMAUVAttachedItemBuildContext()) {
				foreach(var item in pendingAttachedItemsList) {
					SlotData slotData;
					slots.TryGetValue(item.slotName, out slotData);
					item.FindAttachment(buildContext, umaData, slotData);
				}
				buildContext.Resolve();
			}
			foreach(var item in pendingAttachedItemsList) {
				item.FinishAttachment(umaData);
				attachedItemLookup.Add(item.sourceSlotName, item);
			}
#else
            foreach (var item in pendingAttachedItemsList)
            {
                if (slots.ContainsKey(item.slotName))
                {
                    item.ProcessSlot(umaData, slots[item.slotName], avatar);
                }
                else
                {
                    item.ProcessSlot(umaData, null, avatar);
                }
				attachedItemLookup.Add(item.sourceSlotName, item);
            }
#endif
			UmaUvAttachedItemManagerUpdated?.Invoke(umaData);
		}



        // This is updated. Now we need to find the slot for each one, and process it 
        public void OldUMAUpdated(UMAData umaData)
        {
            Debug.Log("Manager UMAUpdated");
            // step one:
            // Remove all recipes, except ones that are in this update. These will be in the 
            // "pendingAttachedItemsList".

            List<UMAUVAttachedItem> saveAttachedItems = new List<UMAUVAttachedItem>();

            // save the items that we already have, and then remove them
            // so we only have unused items in the list
            foreach(UMAUVAttachedItem item in pendingAttachedItemsList)
            {
                if (attachedItems.ContainsKey(item.sourceSlotName))
                {
					item.prefabInstance = attachedItemLookup[item.sourceSlotName].prefabInstance;
                    saveAttachedItems.Add(item);
                    attachedItems.Remove(item.sourceSlotName);
                }
            }

            //TODO: get the UMAUVAttachedItemPreprocessor.
            // If the attached item is in there, then don't delete it. 
            // instead, just set it inactive.

            // the items that we don't have are left in attachedItems. 
            // These need to be destroyed. 
            // TODO: Ask anthony should we destroy and recreate them?
            foreach(var uv in attachedItems.Values)
            {
                uv.CleanUp();
            }
            attachedItems.Clear();  

            // Add the items back to the list.
            foreach(var item in saveAttachedItems)
            {
                attachedItems.Add(item.sourceSlotName, item);
            }

            foreach(var item in pendingAttachedItemsList)
            {
                if (!attachedItems.ContainsKey(item.sourceSlotName))
                {
                    attachedItems[item.sourceSlotName] = item;
                }
            }

            // find the slot in the recipe.
            // find the overlay in the recipe
            // calculate the new UV coordinates (in case it changed).
            // Loop through the vertexes, and find the one with the closest UV.
            var slots = umaData.umaRecipe.GetFirstIndexedSlotsByTag();

            foreach(var item in attachedItems.Values)
            {
                if (slots.ContainsKey(item.slotName))
                {
                    item.ProcessSlot(umaData, slots[item.slotName], avatar);
                }
            }
        }

#if UMA_VES_PERFTEST
		/// <summary>
		/// UMA_VES_PERFTEST: when true (the default) each attached item is posed from its own few vertices, skinned by
		/// hand. Set to false at runtime to pose every item from the whole-mesh bake again, for a side by side timing.
		/// </summary>
		public static bool DirectSkinning = true;

		public void LateUpdate() {
			if(umaData == null || avatar == null || attachedItemLookup.Count == 0) {
				return;
			}
			bool direct = DirectSkinning;
			bool rendererChecked = false;
			bool bakedThisFrame = false;
			SkinnedMeshRenderer skinnedMeshRenderer = null;
			int vertexCount = 0;
			foreach(UMAUVAttachedItem attachedItem in attachedItemLookup.Values) {
				if(direct && attachedItem.CanUpdatePoseDirect()) {
					attachedItem.DoLateUpdateDirect(transform, avatar);
					continue;
				}
				// Whole-mesh bake, as without UMA_VES_PERFTEST: for an item that has no hand skinning data, or with DirectSkinning off.
				if(!rendererChecked) {
					rendererChecked = true;
					skinnedMeshRenderer = umaData.GetRenderer(0);
					if(skinnedMeshRenderer != null && skinnedMeshRenderer.sharedMesh != null) {
						vertexCount = skinnedMeshRenderer.sharedMesh.vertexCount;
					} else {
						skinnedMeshRenderer = null;
					}
				}
				if(skinnedMeshRenderer == null || !attachedItem.CanUpdatePose(vertexCount)) {
					continue;
				}
				if(!bakedThisFrame) {
					if(bakedMesh == null) {
						bakedMesh = new Mesh();
					}
					skinnedMeshRenderer.BakeMesh(bakedMesh);
					bakedMesh.GetVertices(bakedVertices);
					bakedMesh.GetNormals(bakedNormals);
					if(bakedVertices.Count != vertexCount || bakedNormals.Count != vertexCount) {
						skinnedMeshRenderer = null;
						continue;
					}
					bakedThisFrame = true;
				}
				attachedItem.DoLateUpdate(skinnedMeshRenderer, transform, avatar, bakedVertices, bakedNormals);
			}
		}
#else
		public void LateUpdate() {
			if(umaData == null || avatar == null || attachedItemLookup.Count == 0) {
				return;
			}
			SkinnedMeshRenderer skinnedMeshRenderer = umaData.GetRenderer(0);
			if(skinnedMeshRenderer == null || skinnedMeshRenderer.sharedMesh == null) {
				return;
			}
			int vertexCount = skinnedMeshRenderer.sharedMesh.vertexCount;
			bool bakedThisFrame = false;
			foreach(UMAUVAttachedItem attachedItem in attachedItemLookup.Values) {
				if(!attachedItem.CanUpdatePose(vertexCount)) {
					continue;
				}
				if(!bakedThisFrame) {
					// One bake per frame, shared by every attachment on this avatar.
					if(bakedMesh == null) {
						bakedMesh = new Mesh();
					}
					skinnedMeshRenderer.BakeMesh(bakedMesh);
					bakedMesh.GetVertices(bakedVertices);
					bakedMesh.GetNormals(bakedNormals);
					if(bakedVertices.Count != vertexCount || bakedNormals.Count != vertexCount) {
						return;
					}
					bakedThisFrame = true;
				}
				attachedItem.DoLateUpdate(skinnedMeshRenderer, transform, avatar, bakedVertices, bakedNormals);
			}
		}
#endif

		public void AddAttachedItem(UMAData umaData, UMAUVAttachedItemLauncher uMAUVAttachedItemLauncher, bool Activate) {
			UMAUVAttachedItem existingItem = null;
#if UMA_VES
			Debug.Log($"UMAUV: Adding attached item request for slot {uMAUVAttachedItemLauncher.sourceSlot.slotName}, Activate: {Activate}");
#endif

			for(int i = 0; i < pendingAttachedItemsList.Count; i++) {
				var pa = pendingAttachedItemsList[i];
				if(pa.sourceSlotName == uMAUVAttachedItemLauncher.sourceSlot.slotName) {
					existingItem = pa;
				}
			}

			// deactivated items should be added first. 
			// Activated items should be added second.
			// They should only be in here once...
			// But deactivated should override any previous status
			if(existingItem != null) 
			{
				// If this item is already in the list, and the new item is supposed to be activated.
				// it's either been deactivated, or something weird is going on. Just leave. 
				if( Activate) 
				{
#if UMA_VES
					Debug.LogWarning($"UMAUV Attached item for slot {uMAUVAttachedItemLauncher.sourceSlot.slotName} is already in the pending list. Not adding again.");
#endif
					return;		
				}
				// Don't add an item twice. if for some reason (not sure how) we got an active item
				// before a deactivated item, just update it to be deactivated.
#if UMA_VES
				Debug.LogWarning($"UMAUV Attached item for slot {uMAUVAttachedItemLauncher.sourceSlot.slotName} is already in the pending list. Setting to deactivated.");
#endif
				existingItem.prefabStatus = UMAUVAttachedItem.PrefabStatus.ShouldBeDeactivated;
				return;
			}

			//Debug.Log("Adding attached item: " + uMAUVAttachedItemLauncher.sourceSlot.slotName);
#if UMA_VES
			Debug.Log("UMAUV: Calling setup for slot: " + uMAUVAttachedItemLauncher.sourceSlot.slotName);
#endif
			UMAUVAttachedItem uvai = new UMAUVAttachedItem();
			uvai.Setup(umaData, uMAUVAttachedItemLauncher, Activate);


			pendingAttachedItemsList.Add(uvai);
			//Debug.Log($"Pending list count {pendingAttachedItemsList.Count}");
		}
    }
}
