using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// The recipe editor gives an overlay's color a channel for each of its textures when the recipe stored
    /// fewer (<see cref="OverlayEditor.ExpandColorChannelsToTextures"/>).
    /// </summary>
    public sealed class OverlayEditorColorChannelTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        private OverlayDataAsset Overlay(string name, int textures)
        {
            var asset = ScriptableObject.CreateInstance<OverlayDataAsset>();
            asset.name = name;
            created.Add(asset);
            asset.textureList = new Texture[textures];
            for (int i = 0; i < textures; i++)
            {
                var texture = new Texture2D(2, 2);
                created.Add(texture);
                asset.textureList[i] = texture;
            }
            return asset;
        }

        [Test]
        public void AOneChannelColorOnAThreeTextureOverlayGetsThreeChannels()
        {
            var overlay = new OverlayData(Overlay("Three", 3));
            Assert.AreEqual(1, overlay.colorData.channelCount, "a new OverlayData starts with one channel");
            overlay.colorData.channelMask[0] = Color.red;
            overlay.colorData.channelAdditiveMask[0] = new Color(0.1f, 0.2f, 0.3f, 0f);

            Assert.IsTrue(OverlayEditor.ExpandColorChannelsToTextures(overlay));

            Assert.AreEqual(3, overlay.colorData.channelMask.Length);
            Assert.AreEqual(3, overlay.colorData.channelAdditiveMask.Length);
            Assert.AreEqual(Color.red, overlay.colorData.channelMask[0], "the channel already there keeps its color");
            Assert.AreEqual(new Color(0.1f, 0.2f, 0.3f, 0f), overlay.colorData.channelAdditiveMask[0]);
            Assert.AreEqual(Color.white, overlay.colorData.channelMask[1]);
            Assert.AreEqual(Color.white, overlay.colorData.channelMask[2]);
            Assert.AreEqual(OverlayColorData.EmptyAdditive, overlay.colorData.channelAdditiveMask[1]);
            Assert.AreEqual(OverlayColorData.EmptyAdditive, overlay.colorData.channelAdditiveMask[2]);
            Assert.IsFalse(OverlayEditor.ExpandColorChannelsToTextures(overlay), "a second call changes nothing");
        }

        [Test]
        public void OpeningAnOverlayInTheRecipeEditorExpandsItsColor()
        {
            var slotAsset = ScriptableObject.CreateInstance<SlotDataAsset>();
            slotAsset.name = "ChannelTestSlot";
            created.Add(slotAsset);
            var slot = new SlotData(slotAsset);
            var overlay = new OverlayData(Overlay("ChannelTestOverlay", 3));
            overlay.colorData.channelMask[0] = Color.green;
            slot.AddOverlay(overlay);
            var recipe = new UMAData.UMARecipe { slotDataList = new[] { slot }, sharedColors = new OverlayColorData[0] };

            new OverlayEditor(recipe, slot, overlay, null, null);

            Assert.AreEqual(3, overlay.colorData.channelCount);
            Assert.AreEqual(Color.green, overlay.colorData.channelMask[0]);
        }

        [Test]
        public void AColorWithEnoughChannelsIsLeftAsItIs()
        {
            var overlay = new OverlayData(Overlay("Two", 2)) { colorData = new OverlayColorData(3) };
            overlay.colorData.channelMask[2] = Color.blue;
            Assert.IsFalse(OverlayEditor.ExpandColorChannelsToTextures(overlay));
            Assert.AreEqual(3, overlay.colorData.channelCount, "channels are never removed");
            Assert.AreEqual(Color.blue, overlay.colorData.channelMask[2]);
        }

        [Test]
        public void AColorWithNoChannelsStaysAPropertyOnlyColor()
        {
            var overlay = new OverlayData(Overlay("Properties", 3)) { colorData = new OverlayColorData(0) };
            Assert.IsFalse(OverlayEditor.ExpandColorChannelsToTextures(overlay));
            Assert.AreEqual(0, overlay.colorData.channelCount);
            Assert.IsFalse(OverlayEditor.ExpandColorChannelsToTextures(null));
        }

        [Test]
        public void ASharedColorGrowsOnceForEveryOverlayThatUsesIt()
        {
            var shared = new OverlayColorData(1) { name = "Cloth" };
            shared.channelMask[0] = Color.yellow;
            var first = new OverlayData(Overlay("SharedA", 3)) { colorData = shared };
            var second = new OverlayData(Overlay("SharedB", 2)) { colorData = shared };

            Assert.IsTrue(OverlayEditor.ExpandColorChannelsToTextures(second));
            Assert.AreEqual(2, shared.channelCount);
            Assert.IsTrue(OverlayEditor.ExpandColorChannelsToTextures(first));
            Assert.AreEqual(3, shared.channelCount);
            Assert.AreSame(shared, first.colorData, "still the same shared color");
            Assert.AreEqual(Color.yellow, shared.channelMask[0]);
            Assert.IsFalse(OverlayEditor.ExpandColorChannelsToTextures(second), "more channels than textures is fine");
        }
    }
}
