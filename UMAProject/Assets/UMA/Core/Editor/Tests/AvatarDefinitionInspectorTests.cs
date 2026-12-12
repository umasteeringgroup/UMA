using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UMA.CharacterSystem.Editors;
using UMA.Dynamics;
using UMA.Editors;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace UMA.Tests
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class AvatarDefinitionInspectorTests
    {
        private static readonly FieldInfo IndexerField = typeof(UMAAssetIndexer).GetField(
            "theIndexer", BindingFlags.Static | BindingFlags.NonPublic);
        private readonly List<Object> objects = new List<Object>();
        private object originalIndexer;
        private UMASettings originalSettings;
        private Object originalSelection;
        private bool originalCustomization, originalDna, originalUmaData;
        private int originalColorFilter;
        private bool originalPlayOptionsEnabled;
        private EnterPlayModeOptions originalPlayOptions;
        private DynamicCharacterAvatar avatar;
        private RaceData race;
        private bool hadViewPreference, originalAdvancedView;
        // The inspector's collapsible panels remember their open state in EditorPrefs. The tests pin them all open,
        // as they were before the panels could collapse, and put the user's choices back afterwards.
        private static readonly string[] PanelTitles =
        {
            "Character & race", "Colors", "Body shape & DNA", "Wardrobe", "Load Preset", "Load Avatar Definition",
            "Save Avatar Definition", "Save Avatar Definition File", "Animation", "Generation", "Build behaviour",
            "Performance & sharing", "Rendering", "Bounds", "Addressables", "Events", "Diagnostics", "Legacy Load/Save",
            "Editing tools",
        };
        private readonly Dictionary<string, bool?> originalPanelStates = new Dictionary<string, bool?>();

        private void ConfigureNewDna(int count)
        {
            race.useNewDNA = true;
            race.DNACollection = new DNACollection();
            avatar.umaRecipe = new UMAData.UMARecipe();
            avatar.dnaInstanceCollection = new DNAInstanceCollection();
            DNAGroup group = null;
            for (int i = 0; i < count; i++)
            {
                if (i % 10 == 0)
                {
                    group = Create<DNAGroup>();
                    group.DNAArea = "Group " + i;
                    group.editorFoldout = true;
                    race.DNACollection.DNAGroups.Add(group);
                }
                var dna = Create<DNA>();
                dna.name = "TestDna" + i;
                group.dnaList.Add(dna);
                avatar.dnaInstanceCollection.dnaInstances.Add(new DNAInstance(dna.name, 0.5f, group));
            }
        }

        private static void InvalidateCaches() => typeof(DynamicCharacterAvatarEditor).Assembly
            .GetType("UMA.CharacterSystem.Editors.AvatarInspectorCacheEpoch")
            .GetMethod("Invalidate", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);

        private static void FreezeRefresh(object editor)
        {
            var gate = Field(editor, "_serializedRefresh");
            gate.GetType().GetField("nextRefresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(gate, double.PositiveInfinity);
        }

        [SetUp]
        public void SetUp()
        {
            // Project-window asset decoration is unrelated to these isolated
            // inspectors and must not deserialize whatever assets the user has visible.
            EditorApplication.projectWindowItemOnGUI -=
                (EditorApplication.ProjectWindowItemCallback)Delegate.CreateDelegate(
                    typeof(EditorApplication.ProjectWindowItemCallback),
                    typeof(UMAEditorUtilities).GetMethod("DrawItems", BindingFlags.Static | BindingFlags.NonPublic));
            string viewKey = UMAInspectorView.PreferenceKey(typeof(DynamicCharacterAvatar));
            hadViewPreference = EditorPrefs.HasKey(viewKey);
            originalAdvancedView = EditorPrefs.GetBool(viewKey);
            // Existing regression cases exercise legacy and diagnostic controls, too.
            EditorPrefs.SetBool(viewKey, true);
            originalPanelStates.Clear();
            foreach (string title in PanelTitles)
            {
                string panelKey = viewKey + ".Open." + title;
                originalPanelStates[panelKey] = EditorPrefs.HasKey(panelKey) ? EditorPrefs.GetBool(panelKey) : (bool?)null;
                EditorPrefs.SetBool(panelKey, true);
            }
            originalIndexer = IndexerField.GetValue(null);
            originalSettings = UMASettings.instance;
            originalSelection = Selection.activeObject;
            originalCustomization = DynamicCharacterAvatarEditor.showEditorCustomization;
            originalDna = DynamicCharacterAvatarEditor.showPrefinedDNA;
            originalUmaData = DynamicCharacterAvatarEditor.showUMAData;
            originalColorFilter = DynamicCharacterAvatarEditor.currentcolorfilter;
            originalPlayOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            originalPlayOptions = EditorSettings.enterPlayModeOptions;
            UMASettings.instance = Create<UMASettings>();
            UMASettings.instance.autoRepairIndex = false;
            var indexer = Create<UMAAssetIndexer>();
            IndexerField.SetValue(null, indexer);
            race = Create<RaceData>();
            race.name = "Inspector Regression Race";
            race.useNewDNA = false;
            indexer.SerializedItems.Clear();
            indexer.SerializedItems.Add(new AssetItem(typeof(RaceData), race.name, "", race));
            indexer.DoInitialDictionaryLoad();
            var go = new GameObject("Avatar Inspector Regression");
            go.SetActive(false); // No character generation or persistent project assets required.
            objects.Add(go);
            avatar = go.AddComponent<DynamicCharacterAvatar>();
            avatar.editorTimeGeneration = false;
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            DynamicCharacterAvatarEditor.showEditorCustomization = true;
            DynamicCharacterAvatarEditor.showPrefinedDNA = true;
            DynamicCharacterAvatarEditor.showUMAData = false;
            DynamicCharacterAvatarEditor.currentcolorfilter = 1;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i] is EditorWindow window) window.Close();
                else if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            }
            objects.Clear();
            IndexerField.SetValue(null, originalIndexer);
            UMASettings.instance = originalSettings;
            typeof(UMAEditorUtilities).GetMethod("RefreshProjectWindowTypeDisplay",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Selection.activeObject = originalSelection;
            DynamicCharacterAvatarEditor.showEditorCustomization = originalCustomization;
            DynamicCharacterAvatarEditor.showPrefinedDNA = originalDna;
            DynamicCharacterAvatarEditor.showUMAData = originalUmaData;
            DynamicCharacterAvatarEditor.currentcolorfilter = originalColorFilter;
            EditorSettings.enterPlayModeOptionsEnabled = originalPlayOptionsEnabled;
            EditorSettings.enterPlayModeOptions = originalPlayOptions;
            string viewKey = UMAInspectorView.PreferenceKey(typeof(DynamicCharacterAvatar));
            if (hadViewPreference) EditorPrefs.SetBool(viewKey, originalAdvancedView);
            else EditorPrefs.DeleteKey(viewKey);
            foreach (var panel in originalPanelStates)
            {
                if (panel.Value.HasValue) EditorPrefs.SetBool(panel.Key, panel.Value.Value);
                else EditorPrefs.DeleteKey(panel.Key);
            }
            originalPanelStates.Clear();
        }

        [UnityTest]
        public IEnumerator StandardAssetInspectorsDrawWithoutChangingTheirAssets()
        {
            var slot = Create<SlotDataAsset>();
            slot.name = "Standard View Slot";
            var overlay = Create<OverlayDataAsset>();
            overlay.name = "Standard View Overlay";
            foreach (Object asset in new Object[] { slot, overlay, race })
            {
                string key = UMAInspectorView.PreferenceKey(asset.GetType());
                bool hadKey = EditorPrefs.HasKey(key), original = EditorPrefs.GetBool(key);
                EditorPrefs.DeleteKey(key);
                var inspector = UnityEditor.Editor.CreateEditor(asset);
                objects.Add(inspector);
                var window = NewWindow(null);
                window.position = new Rect(50, 50, 350, 650);
                window.DrawExtra = inspector.OnInspectorGUI;
                string before = EditorJsonUtility.ToJson(asset);
                try
                {
                    yield return WaitFor(() => window.Repaints >= 3, window);
                    Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before), asset.GetType().Name);
                    Assert.That(EditorPrefs.HasKey(key), Is.False, "Merely viewing an asset must not persist a preference.");
                    LogAssert.NoUnexpectedReceived();
                }
                finally
                {
                    window.Close();
                    if (hadKey) EditorPrefs.SetBool(key, original); else EditorPrefs.DeleteKey(key);
                }
            }
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SwitchingRacesAndNewDnaCollectionsRefreshesTheInspector()
        {
            var legacyRace = race;
            var newRace = Create<RaceData>();
            newRace.name = "Inspector New DNA Race";
            newRace.useNewDNA = true;
            newRace.DNACollection = new DNACollection();
            var group = Create<DNAGroup>();
            group.DNAArea = "Regression DNA";
            group.editorFoldout = true;
            for (int i = 0; i < 3; i++)
            {
                var dna = Create<DNA>();
                dna.name = "TestDna" + i;
                group.dnaList.Add(dna);
            }
            newRace.DNACollection.DNAGroups.Add(group);
            var indexer = (UMAAssetIndexer)IndexerField.GetValue(null);
            indexer.SerializedItems.Add(new AssetItem(typeof(RaceData), newRace.name, "", newRace));
            indexer.DoInitialDictionaryLoad();
            avatar.umaRecipe = new UMAData.UMARecipe();
            var window = NewWindow(NewInspector());
            yield return WaitFor(() => window.Repaints > 0, window);

            foreach (var nextRace in new[] { newRace, legacyRace, newRace })
            {
                int aborts = window.AbortedEvents;
                int repaints = window.Repaints;
                race = nextRace;
                window.BeforeRepaint = () => avatar.LoadAvatarDefinition(Definition(3));
                yield return WaitFor(() => window.AbortedEvents > aborts && window.Repaints > repaints, window);
                Assert.That(avatar.activeRace.data, Is.SameAs(nextRace));
                Assert.That(window.Inspector.serializedObject.FindProperty("activeRace.name").stringValue,
                    Is.EqualTo(nextRace.raceName));
                if (nextRace.useNewDNA)
                {
                    Assert.That(Field(window.Inspector, "_cachedDNACollectionRef"), Is.SameAs(newRace.DNACollection));
                    Assert.That(avatar.dnaInstanceCollection.dnaInstances.Count, Is.EqualTo(3));
                    Assert.That(avatar.dnaInstanceCollection.dnaInstances[0].Value, Is.EqualTo(0.7f).Within(0.0001));
                }
                LogAssert.NoUnexpectedReceived();
            }
        }

        private static IEnumerator WaitFor(Func<bool> condition, params AvatarInspectorTestWindow[] windows)
        {
            double deadline = EditorApplication.timeSinceStartup + 15;
            while (!condition() && EditorApplication.timeSinceStartup < deadline)
            {
                foreach (var window in windows) window.Repaint();
                yield return null;
            }
            Assert.That(condition(), Is.True, "The real Inspector GUI events did not complete.");
        }

        private DynamicCharacterAvatarEditor NewInspector()
        {
            var editor = (DynamicCharacterAvatarEditor)UnityEditor.Editor.CreateEditor(avatar);
            objects.Add(editor);
            editor.serializedObject.FindProperty("characterColors._colors").isExpanded = true;
            return editor;
        }

        private AvatarInspectorTestWindow NewWindow(DynamicCharacterAvatarEditor editor)
        {
            var window = Create<AvatarInspectorTestWindow>();
            window.Inspector = editor;
            window.position = new Rect(50, 50, 700, 900);
            window.Show();
            return window;
        }

        private T Create<T>() where T : ScriptableObject
        {
            var value = ScriptableObject.CreateInstance<T>();
            objects.Add(value);
            return value;
        }

        [TestCase(false)]
        public void StartupPreservesWardrobeLoadedFromAvatarDefinition(bool useStringOverload)
        {
            var shirt = Create<UMAWardrobeRecipe>();
            shirt.name = "Startup Shirt";
            shirt.wardrobeSlot = "Chest";
            shirt.compatibleRaces.Add(race.raceName);
            var accessory = Create<UMAWardrobeRecipe>();
            accessory.name = "Startup Accessory";
            accessory.wardrobeSlot = "Chest";
            accessory.Appended = true;
            accessory.compatibleRaces.Add(race.raceName);
            var indexer = UMAAssetIndexer.Instance;
            indexer.SerializedItems.Add(new AssetItem(typeof(UMAWardrobeRecipe), shirt.name, "", shirt));
            indexer.SerializedItems.Add(new AssetItem(typeof(UMAWardrobeRecipe), accessory.name, "", accessory));
            indexer.DoInitialDictionaryLoad();
            var definition = Definition(0);
            definition.Wardrobe = new[] { shirt.name, accessory.name };
            avatar.BuildCharacterEnabled = false; // Exercise startup without scheduling mesh generation.
            if (useStringOverload) avatar.LoadAvatarDefinition(JsonUtility.ToJson(definition));
            else avatar.LoadAvatarDefinition(definition);
            Assert.That(avatar.WardrobeRecipes["Chest"], Is.SameAs(shirt));
            Assert.That(avatar.AdditiveRecipes["Chest"], Does.Contain(accessory));
            var collection = Create<UMAWardrobeCollection>();
            avatar.WardrobeCollections["Startup Collection"] = collection;

            avatar.Start();

            Assert.That(avatar.WardrobeRecipes["Chest"], Is.SameAs(shirt));
            Assert.That(avatar.AdditiveRecipes["Chest"], Does.Contain(accessory));
            Assert.That(avatar.WardrobeCollections["Startup Collection"], Is.SameAs(collection));
        }

        private AvatarDefinition Definition(int count)
        {
            var definition = new AvatarDefinition { RaceName = race.raceName,
                Colors = new SharedColorDef[count], Dna = new DnaDef[count] };
            for (int i = 0; i < count; i++)
            {
                definition.Colors[i] = new SharedColorDef("TestColor" + i, 1)
                    { channels = new[] { new ColorDef(0, ColorDef.ToUInt(Color.cyan), 0) } };
                definition.Dna[i] = new DnaDef("TestDna" + i, 0.7f);
            }
            return definition;
        }

        private static object Field(object instance, string name) => typeof(DynamicCharacterAvatarEditor)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
        private static uint ObservedRevision(object editor) => (uint)Field(editor, "_layoutDefinitionRevision");
        private static void Invoke(object instance, string name, params object[] arguments) =>
            typeof(DynamicCharacterAvatarEditor).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(instance, arguments);
    }

    // A real IMGUI host: Unity must process Layout/Repaint and report unbalanced groups.
    public sealed class AvatarInspectorTestWindow : EditorWindow
    {
        internal DynamicCharacterAvatarEditor Inspector;
        internal Action BeforeRepaint, DrawExtra;
        internal int Repaints, AbortedEvents;
        internal bool Unscrolled;
        private Vector2 scroll;

        private void OnGUI()
        {
            bool repaint = Event.current.type == EventType.Repaint;
            if (repaint && BeforeRepaint != null)
            {
                var action = BeforeRepaint;
                BeforeRepaint = null;
                action();
            }
            try
            {
                if (Unscrolled)
                {
                    if (Inspector != null) Inspector.OnInspectorGUI();
                    DrawExtra?.Invoke();
                }
                else using (var scrollView = new EditorGUILayout.ScrollViewScope(scroll))
                {
                    scroll = scrollView.scrollPosition;
                    if (Inspector != null) Inspector.OnInspectorGUI();
                    DrawExtra?.Invoke();
                }
                if (repaint) Repaints++;
            }
            catch (ExitGUIException)
            {
                AbortedEvents++;
                throw; // Never suppress Unity's GUI control flow, even in a test host.
            }
        }
    }
}
