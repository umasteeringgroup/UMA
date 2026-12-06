using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class UMAWelcomePluginStatusTests
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private WelcomeToUMA window, previous;
        private string dismissed;

        [SetUp]
        public void SetUp()
        {
            previous = WelcomeToUMA.Instance;
            dismissed = SessionState.GetString("UMA.WelcomeToUMA.DismissedAutomaticPrompt", string.Empty);
            window = ScriptableObject.CreateInstance<WelcomeToUMA>();
            EditorApplication.delayCall -= window.DelayAwake;
            window.currentButton = 11;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(window);
            WelcomeToUMA.Instance = previous;
            SessionState.SetString("UMA.WelcomeToUMA.DismissedAutomaticPrompt", dismissed);
        }

        [Test]
        public void BusyOperationsDeferVerificationUntilTheyFinish()
        {
            Invoke("RefreshPluginStatus");
            var cards = (IList)Get("pluginCards");
            object first = cards[0];
            Set("pluginActionQueued", true);
            Invoke("InvalidatePluginStatus");
            Tick();
            Assert.That(cards[0], Is.SameAs(first));
            Assert.That(Get("pluginStatusDirty"), Is.True);
            Set("pluginActionQueued", false);
            Tick();
            Assert.That(cards[0], Is.Not.SameAs(first));
            Assert.That(Get("pluginStatusDirty"), Is.False);
        }

        private void Tick() { Set("nextPluginStatusRefresh", 0d); Invoke("OnInspectorUpdate"); }
        private object Get(string name) => typeof(WelcomeToUMA).GetField(name, Flags).GetValue(window);
        private void Set(string name, object value) => typeof(WelcomeToUMA).GetField(name, Flags).SetValue(window, value);
        private void Invoke(string name)
        {
            try { typeof(WelcomeToUMA).GetMethod(name, Flags).Invoke(window, null); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }
    }
}
