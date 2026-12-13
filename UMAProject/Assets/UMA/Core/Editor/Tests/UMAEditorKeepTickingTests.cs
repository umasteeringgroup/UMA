#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UMA.Editors.PackageSupport;
using UnityEditor;

namespace UMA.Editors.Tests
{
    // The installer keeps an unfocused Editor ticking with Unity's internal EditorApplication.SignalTick.
    // These tests pin the fallback: if Unity removes or changes that method, or it throws, the helper
    // switches itself off instead of breaking the Editor loop.
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMAEditorKeepTickingTests
    {
        private static readonly Type Helper = typeof(UMAContentPackageInstaller).Assembly
            .GetType("UMA.Editors.PackageSupport.UMAEditorKeepTicking", true);

        private static Action Resolve(Type type) =>
            (Action)Helper.GetMethod("ResolveWake", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { type });

        private static bool TryInvoke(ref Action wake)
        {
            object[] args = { wake };
            bool result = (bool)Helper.GetMethod("TryInvoke", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, args);
            wake = (Action)args[0];
            return result;
        }

        private static class NoSignalTick { public static void Other() { } }
        private static class SignalTickWithArgument { internal static void SignalTick(int frames) { } }
        private static class SignalTickReturnsValue { internal static bool SignalTick() => true; }
        private static class InstanceSignalTick { }
        #if UNITY_6000_7_OR_NEWER
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static class ThrowingSignalTick
        {
            internal static int Calls;
            internal static void SignalTick() { Calls++; throw new InvalidOperationException("removed"); }
        }
        #if UNITY_6000_7_OR_NEWER
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static class WorkingSignalTick
        {
            internal static int Calls;
            internal static void SignalTick() => Calls++;
        }

        [Test]
        public void ThrowingSignalTickIsDroppedAfterTheFirstFailure()
        {
            ThrowingSignalTick.Calls = 0;
            Action wake = Resolve(typeof(ThrowingSignalTick));
            Assert.That(wake, Is.Not.Null);
            Assert.That(TryInvoke(ref wake), Is.False);
            Assert.That(wake, Is.Null, "A failing wake-up must not be called again.");
            Assert.That(TryInvoke(ref wake), Is.False);
            Assert.That(ThrowingSignalTick.Calls, Is.EqualTo(1));
        }

        [Test]
        public void ResumeWorkRunsOnceFromEditorUpdateNotDelayCall()
        {
            // delayCall never runs in an unfocused Editor, so post-reload resumes must be update-driven.
            int calls = 0;
            Action action = () => calls++;
            Helper.GetMethod("RunWhenEditorReady", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { action });
            Delegate runner = FindRunner(action);
            Assert.That(runner, Is.Not.Null, "The resume must be registered on EditorApplication.update.");
            try
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                    Assert.Inconclusive("The Editor is compiling or importing; the runner waits for that by design.");
                runner.DynamicInvoke();
                runner.DynamicInvoke();
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(FindRunner(action), Is.Null, "The runner must remove itself after running.");
            }
            finally { EditorApplication.update -= (EditorApplication.CallbackFunction)runner; }
        }

        private static bool Registered(string eventName, MethodInfo method) => Count(eventName, method) > 0;

        private static int Count(string eventName, MethodInfo method)
        {
            var list = typeof(EditorApplication).GetField(eventName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as Delegate;
            if (list == null) return 0;
            int count = 0;
            foreach (Delegate d in list.GetInvocationList())
                if (d.Method == method) count++;
            return count;
        }

        private static Delegate FindRunner(Action action)
        {
            var update = typeof(EditorApplication).GetField("update",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as Delegate;
            if (update == null) return null;
            foreach (Delegate candidate in update.GetInvocationList())
            {
                object closure = candidate.Target;
                if (closure == null || closure.GetType().DeclaringType != Helper) continue;
                foreach (FieldInfo field in closure.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (ReferenceEquals(field.GetValue(closure), action)) return candidate;
            }
            return null;
        }
    }
}
#endif
