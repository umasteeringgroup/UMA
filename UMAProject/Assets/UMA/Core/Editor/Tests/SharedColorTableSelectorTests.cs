using System.Reflection;
using NUnit.Framework;
using UMA.Editors;
using UnityEditor;
using UnityEngine;

namespace UMA.Tests
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class SharedColorTableSelectorTests
    {
        [TestCase("Hair", 0)]
        public void RacePalettePrefersSharedColorNameThenAdditionalNames(string colorName, int expected)
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            var exact = ScriptableObject.CreateInstance<SharedColorTable>();
            var additional = ScriptableObject.CreateInstance<SharedColorTable>();
            var generic = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                exact.name = "Custom race palette";
                exact.sharedColorName = "Hair";
                additional.sharedColorName = "Skin";
                additional.AlsoAppliesTo = new[] { "Hair", "Beard" };
                generic.sharedColorName = string.Empty;
                race.colorLists.AddRange(new[] { null, generic, additional, exact });
                var method = typeof(OverlayColorDataPropertyDrawer).GetMethod("FindRaceColorTable", BindingFlags.Static | BindingFlags.NonPublic);
                var result = method.Invoke(null, new object[] { colorName, race });
                Assert.That(result, Is.SameAs(expected == 0 ? exact : expected == 1 ? additional : null));
                race.colorLists = null;
                Assert.That(method.Invoke(null, new object[] { colorName, race }), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(race);
                Object.DestroyImmediate(exact);
                Object.DestroyImmediate(additional);
                Object.DestroyImmediate(generic);
            }
        }

        [Test]
        public void AvatarColorPickersUseCurrentRacePaletteAndPreserveProjectFallback()
        {
            var race = ScriptableObject.CreateInstance<RaceData>();
            var first = ScriptableObject.CreateInstance<SharedColorTable>();
            var second = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                var picker = typeof(OverlayColorDataPropertyDrawer).GetMethod("FindAvatarColorTable", BindingFlags.Static | BindingFlags.NonPublic);
                var advancedPicker = typeof(OverlayColorDataPropertyDrawer).GetMethod("GetVisibleSharedColorTables", BindingFlags.Static | BindingFlags.NonPublic);
                var standardPicker = typeof(OverlayColorDataPropertyDrawer).GetMethod("FindStandardColorTable",
                    BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
                var projectFallback = standardPicker.Invoke(null, new object[] { "Hair" });
                Assert.That(picker.Invoke(null, new object[] { "Hair", null }), Is.SameAs(projectFallback));
                Assert.That(picker.Invoke(null, new object[] { "Hair", race }), Is.SameAs(projectFallback));

                first.sharedColorName = second.sharedColorName = "Hair";
                // Use unindexed tables and an empty palette: an explicit race assignment still wins.
                foreach (var table in new[] { first, second })
                {
                    race.colorLists.Clear();
                    race.colorLists.Add(table);
                    Assert.That(picker.Invoke(null, new object[] { "Hair", race }), Is.SameAs(table));
                    object[] args = { "Hair", true, race, null, null };
                    advancedPicker.Invoke(null, args);
                    Assert.That((SharedColorTable[])args[3], Is.EqualTo(new[] { table }));
                    Assert.That(((GUIContent[])args[4]).Length, Is.EqualTo(1));
                }
                second.sharedColorName = "Skin";
                Assert.That(picker.Invoke(null, new object[] { "Hair", race }), Is.SameAs(projectFallback));
            }
            finally
            {
                Object.DestroyImmediate(race);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void DefaultColorRoundTripsAsAnEntryInTheTable()
        {
            var table = ScriptableObject.CreateInstance<SharedColorTable>();
            var restored = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                Assert.That(table.DefaultColor, Is.Null);
                table.colors = new[] { new OverlayColorData(3), new OverlayColorData(3) };
                table.colors[1].name = "Brown";
                table.defaultColorIndex = 1;
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(table), restored);
                Assert.That(restored.DefaultColor, Is.SameAs(restored.colors[1]));
                restored.colors[1].name = "Dark Brown";
                Assert.That(restored.DefaultColor.name, Is.EqualTo("Dark Brown"));
                restored.colors = new OverlayColorData[0];
                restored.OnBeforeSerialize();
                Assert.That(restored.DefaultColor, Is.Null);
                Assert.That(restored.defaultColorIndex, Is.EqualTo(-1));
            }
            finally
            {
                Object.DestroyImmediate(table);
                Object.DestroyImmediate(restored);
            }
        }

        [Test]
        public void StandardPalettePrefersExactNameThenAdditionalNameThenDefault()
        {
            var exact = ScriptableObject.CreateInstance<SharedColorTable>();
            var additional = ScriptableObject.CreateInstance<SharedColorTable>();
            var fallback = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                exact.name = "EyebrowsColors";
                additional.name = "HairColors";
                additional.AlsoAppliesTo = new[] { "Eyebrows", "Beard" };
                fallback.name = "DefaultColors";
                var method = typeof(OverlayColorDataPropertyDrawer).GetMethod("FindStandardColorTable",
                    BindingFlags.Static | BindingFlags.NonPublic, null,
                    new[] { typeof(string), typeof(System.Collections.Generic.IEnumerable<SharedColorTable>) }, null);
                var tables = new[] { fallback, additional, exact };
                Assert.That(method.Invoke(null, new object[] { "Eyebrows", tables }), Is.SameAs(exact));
                Assert.That(method.Invoke(null, new object[] { "Beard", tables }), Is.SameAs(additional));
                Assert.That(method.Invoke(null, new object[] { "Skin", tables }), Is.SameAs(fallback));
                additional.AlsoAppliesTo = null;
                Assert.That(method.Invoke(null, new object[] { "Beard", tables }), Is.SameAs(fallback));
            }
            finally
            {
                Object.DestroyImmediate(exact);
                Object.DestroyImmediate(additional);
                Object.DestroyImmediate(fallback);
            }
        }

        [TestCase("Beard", true)]
        public void AdditionalSharedColorsParticipateInCompatibility(string colorName, bool expected)
        {
            var table = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                table.sharedColorName = "Hair";
                table.AlsoAppliesTo = new[] { null, "", "Eyebrows", "Beard" };
                Assert.That(CompatibilityMethod.Invoke(null, new object[] { table, colorName }), Is.EqualTo(expected));
                table.AlsoAppliesTo = null;
                Assert.That(CompatibilityMethod.Invoke(null, new object[] { table, colorName }), Is.False);
            }
            finally { Object.DestroyImmediate(table); }
        }

        private static readonly MethodInfo CompatibilityMethod =
            typeof(OverlayColorDataPropertyDrawer).GetMethod("IsSharedColorTableCompatible",
                BindingFlags.Static | BindingFlags.NonPublic);

        [TestCase("Skin", "Skin", true)]
        public void TableCompatibilityUsesSharedColorNameAndAllowsGenericTables(
            string tableSharedColorName, string sharedColorName, bool expected)
        {
            Assert.That(CompatibilityMethod, Is.Not.Null);
            SharedColorTable table = ScriptableObject.CreateInstance<SharedColorTable>();
            try
            {
                table.sharedColorName = tableSharedColorName;
                bool compatible = (bool)CompatibilityMethod.Invoke(null,
                    new object[] { table, sharedColorName });
                Assert.That(compatible, Is.EqualTo(expected));
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }
    }
}
