using System.Collections.Generic;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// Live color updates: a color edited in a table opened with an avatar's Table button is put on that avatar
    /// color. The avatars here have Editor Time Generation off, so no character is built.
    /// </summary>
    public sealed class SharedColorLiveUpdateTests
    {
        private readonly List<Object> objects = new List<Object>();
        private bool previousEnabled;
        private string previousConnections;

        [SetUp]
        public void SetUp()
        {
            previousEnabled = SharedColorLiveUpdate.Enabled;
            previousConnections = EditorJsonUtility.ToJson(SharedColorLiveUpdate.instance);
            SharedColorLiveUpdate.Enabled = true;
        }

        [TearDown]
        public void TearDown()
        {
            SharedColorLiveUpdate.Enabled = previousEnabled;
            EditorJsonUtility.FromJsonOverwrite(previousConnections, SharedColorLiveUpdate.instance);
            foreach (var obj in objects)
            {
                if (obj == null) continue;
                Undo.ClearUndo(obj);
                Object.DestroyImmediate(obj);
            }
            objects.Clear();
        }

        private SharedColorTable Table(params string[] names)
        {
            var table = ScriptableObject.CreateInstance<SharedColorTable>();
            table.hideFlags = HideFlags.HideAndDontSave;
            objects.Add(table);
            table.sharedColorName = "Hair";
            table.colors = new OverlayColorData[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                table.colors[i] = new OverlayColorData(3) { name = names[i] };
                table.colors[i].channelMask[0] = new Color(0.1f * (i + 1), 0.2f, 0.3f, 1f);
            }
            return table;
        }

        private DynamicCharacterAvatar Avatar(params string[] colorNames)
        {
            var go = new GameObject("SharedColorLiveUpdateTests avatar") { hideFlags = HideFlags.HideAndDontSave };
            go.SetActive(false);
            objects.Add(go);
            var avatar = go.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            foreach (string name in colorNames)
                avatar.characterColors._colors.Add(new DynamicCharacterAvatar.ColorValue(name, Color.white) { isBaseColor = true });
            return avatar;
        }

        private static bool Drawn(SharedColorTable table) => SharedColorLiveUpdate.instance.TableDrawn(table, true);

        [Test]
        public void EditedTableColorIsPutOnTheConnectedAvatarColorOnly()
        {
            var table = Table("Black", "Brown", "Blonde");
            var avatar = Avatar("Skin", "Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            Assert.That(Drawn(table), Is.False, "The first look at the table only records it.");

            table.colors[1].channelMask[0] = new Color(0.9f, 0.5f, 0.25f, 1f);
            table.colors[1].channelAdditiveMask[2] = new Color(0.1f, 0f, 0f, 0f);
            table.colors[1].PropertyBlock = new UMAMaterialPropertyBlock();
            table.colors[1].PropertyBlock.SetProperty(new UMAFloatProperty { name = "_Gloss", Value = 0.75f });
            Assert.That(Drawn(table), Is.True);

            var hair = avatar.characterColors._colors[1];
            Assert.That(hair.name, Is.EqualTo("Hair"), "The avatar's color keeps its own name.");
            Assert.That(hair.isBaseColor, Is.True);
            Assert.That(hair.channelMask[0], Is.EqualTo(new Color(0.9f, 0.5f, 0.25f, 1f)));
            Assert.That(hair.channelAdditiveMask[2], Is.EqualTo(new Color(0.1f, 0f, 0f, 0f)));
            Assert.That(hair.PropertyBlock.GetProperty<UMAFloatProperty>("_Gloss").Value, Is.EqualTo(0.75f));
            Assert.That(hair.PropertyBlock, Is.Not.SameAs(table.colors[1].PropertyBlock), "The avatar gets a copy.");
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.white), "Skin is not connected.");

            // The same parameter edited again in place.
            table.colors[1].PropertyBlock.GetProperty<UMAFloatProperty>("_Gloss").Value = 0.5f;
            Assert.That(Drawn(table), Is.True);
            Assert.That(avatar.characterColors._colors[1].PropertyBlock.GetProperty<UMAFloatProperty>("_Gloss").Value, Is.EqualTo(0.5f));
            Assert.That(Drawn(table), Is.False, "Nothing was edited since.");
        }

        [Test]
        public void NamesAndInspectorStateAreNotEdits()
        {
            var table = Table("Black", "Brown");
            var avatar = Avatar("Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            Drawn(table);
            table.colors[0].name = "Jet";
            table.colors[0].isSelected = true;
            table.colors[0].isBaseColor = true;
            table.colors[1].colorsExpanded = true;
            Assert.That(Drawn(table), Is.False);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.white));
        }

        [Test]
        public void EditsMadeWhileTheOptionIsOffAreNotShownLater()
        {
            var table = Table("Black", "Brown");
            var avatar = Avatar("Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            Drawn(table);
            SharedColorLiveUpdate.Enabled = false;
            table.colors[0].channelMask[0] = Color.red;
            Assert.That(Drawn(table), Is.False);
            SharedColorLiveUpdate.Enabled = true;
            Assert.That(Drawn(table), Is.False);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.white));
            table.colors[1].channelMask[0] = Color.green;
            Assert.That(Drawn(table), Is.True);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.green));
        }

        [Test]
        public void TableWithoutConnectionChangesNothing()
        {
            var table = Table("Black", "Brown");
            var other = Table("Black", "Brown");
            var avatar = Avatar("Hair");
            SharedColorLiveUpdate.instance.Connect(other, avatar, "Hair");
            Drawn(table);
            table.colors[0].channelMask[0] = Color.red;
            Assert.That(Drawn(table), Is.False);
            Assert.That(SharedColorLiveUpdate.instance.TryGetTarget(table, out _, out _), Is.False);
            Assert.That(SharedColorLiveUpdate.instance.TryGetTarget(other, out var target, out string colorName), Is.True);
            Assert.That(target, Is.SameAs(avatar));
            Assert.That(colorName, Is.EqualTo("Hair"));
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.white));
        }

        [Test]
        public void LastTableButtonPressedOwnsTheTable()
        {
            var table = Table("Black", "Brown");
            var avatar = Avatar("Hair", "Eyebrows");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Eyebrows");
            Drawn(table);
            table.colors[0].channelMask[0] = Color.red;
            Assert.That(Drawn(table), Is.True);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.white));
            Assert.That(avatar.characterColors._colors[1].channelMask[0], Is.EqualTo(Color.red));
        }

        [Test]
        public void AddedRemovedAndMovedColorsAreNotShown()
        {
            var table = Table("Black", "Brown", "Blonde");
            var avatar = Avatar("Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            Drawn(table);
            table.colors[2].channelMask[0] = Color.red;
            Assert.That(Drawn(table), Is.True);

            // Move the shown color up, then add one: neither is an edit.
            (table.colors[1], table.colors[2]) = (table.colors[2], table.colors[1]);
            Assert.That(Drawn(table), Is.False);
            var grown = new List<OverlayColorData>(table.colors) { new OverlayColorData(3) { name = "New Color" } };
            table.colors = grown.ToArray();
            Assert.That(Drawn(table), Is.False);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.red));

            // A change to every color at once (a channel count change, a paste): the shown color is followed
            // to where it was moved.
            foreach (var color in table.colors) color.channelAdditiveMask[1] = new Color(0.5f, 0.5f, 0.5f, 0f);
            Assert.That(Drawn(table), Is.True);
            Assert.That(avatar.characterColors._colors[0].channelMask[0], Is.EqualTo(Color.red));
            Assert.That(avatar.characterColors._colors[0].channelAdditiveMask[1], Is.EqualTo(new Color(0.5f, 0.5f, 0.5f, 0f)));
        }

        [Test]
        public void EditedEntryRules()
        {
            int live = -1;
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "b" }, new[] { "a", "b" }, ref live), Is.EqualTo(-1));
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "b" }, new[] { "a", "c" }, ref live), Is.EqualTo(1));
            Assert.That(live, Is.EqualTo(1));
            // Moved.
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "c" }, new[] { "c", "a" }, ref live), Is.EqualTo(-1));
            Assert.That(live, Is.EqualTo(0));
            // Removed another, then the shown one.
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "c", "a", "d" }, new[] { "c", "d" }, ref live), Is.EqualTo(-1));
            Assert.That(live, Is.EqualTo(0));
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "c", "d" }, new[] { "d" }, ref live), Is.EqualTo(-1));
            Assert.That(live, Is.EqualTo(-1));
            // Several edited with nothing shown yet: no entry to follow.
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "b" }, new[] { "x", "y" }, ref live), Is.EqualTo(-1));
            live = 1;
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "b", "c" }, new[] { "x", "y", "c" }, ref live), Is.EqualTo(1));
            live = 2;
            Assert.That(SharedColorLiveUpdate.EditedEntry(new[] { "a", "b", "c" }, new[] { "x", "y", "c" }, ref live), Is.EqualTo(-1));
        }

        [Test]
        public void DestroyedAvatarDropsTheConnection()
        {
            var table = Table("Black", "Brown");
            var avatar = Avatar("Hair");
            SharedColorLiveUpdate.instance.Connect(table, avatar, "Hair");
            Drawn(table);
            Object.DestroyImmediate(avatar.gameObject);
            table.colors[0].channelMask[0] = Color.red;
            Assert.That(Drawn(table), Is.False);
            Assert.That(SharedColorLiveUpdate.instance.TryGetTarget(table, out _, out _), Is.False);
        }
    }
}
