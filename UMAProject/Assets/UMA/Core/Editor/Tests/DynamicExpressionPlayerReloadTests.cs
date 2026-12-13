#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UMA;
using UnityEngine;

namespace UMA.Editors.Tests
{
    /// <summary>
    /// A script reload keeps every private field Unity can serialize, but not
    /// event listeners. With Enter Play Mode Options (no domain or scene reload)
    /// the same player then runs in Play mode, so stale private state must not
    /// survive and subscription must not trust its flag.
    /// </summary>
    public sealed class DynamicExpressionPlayerReloadTests
    {
        private readonly List<UnityEngine.Object> _objects =
            new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
                if (_objects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
            _objects.Clear();
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void RuntimeStateIsNotKeptAcrossScriptReload()
        {
            List<string> kept = new List<string>();
            FieldInfo[] fields = typeof(DynamicExpressionPlayer).GetFields(
                BindingFlags.Instance | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly);
            foreach (FieldInfo field in fields)
            {
                if (field.IsInitOnly || field.IsNotSerialized) continue;
                if (field.IsDefined(typeof(SerializeField), true)) continue;
                // C# event backing fields: Unity never serializes delegates.
                if (typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                kept.Add(field.Name);
            }
            Assert.IsEmpty(kept, "Private fields a script reload would keep " +
                "(mark them [NonSerialized]): " + string.Join(", ", kept));
        }

        [Test]
        [Category("UMA")]
        [Category("DynamicExpression")]
        public void SubscribeRestoresLostListenersWithoutDoubling()
        {
            DNA dna = Track(ScriptableObject.CreateInstance<DNA>());
            dna.defaultValue = 0.5f;
            UMAExpressionGroup group =
                Track(ScriptableObject.CreateInstance<UMAExpressionGroup>());
            group.expressions.Add(new UMAExpressionDefinition
            {
                id = "smile",
                dna = dna
            });
            GameObject avatar = Track(new GameObject("ReloadAvatar"));
            UMAData data = avatar.AddComponent<UMAData>();
            DynamicExpressionPlayer player =
                avatar.AddComponent<DynamicExpressionPlayer>();
            player.expressionGroupOverride = group;
            player.EnableBlinking = false;
            player.EnableSaccades = false;
            player.EnableLookAt = false;
            player.processDistance = 0f;
            player.Initialize();
            Assert.IsTrue((bool)Field("_subscribed").GetValue(player));

            // What a script reload does: the flag stays set, the listeners go.
            data.CharacterBegun.RemoveAllListeners();
            data.CharacterUpdated.RemoveAllListeners();
            data.CharacterBegun.Invoke(data);
            Assert.IsFalse(player.HasPendingBuild,
                "Listeners should be gone before OnEnable runs again");

            Invoke(player, "OnEnable");
            Invoke(player, "OnEnable");

            int begun = 0;
            data.OnCharacterBegun += d => begun++;
            data.CharacterBegun.Invoke(data);
            Assert.IsTrue(player.HasPendingBuild, "BeginBuild was not reached");
            data.CharacterUpdated.Invoke(data);
            Assert.IsFalse(player.HasPendingBuild, "The build never finished");
            Assert.AreEqual(1, begun);
            Assert.AreEqual(1, CountCalls(data.CharacterBegun, player),
                "CharacterBegun listeners");
            Assert.AreEqual(1, CountCalls(data.CharacterUpdated, player),
                "CharacterUpdated listeners");
        }

        private static FieldInfo Field(string name) =>
            typeof(DynamicExpressionPlayer).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(target, null);

        private static int CountCalls(UnityEngine.Events.UnityEventBase ev,
            object target)
        {
            const BindingFlags flags =
                BindingFlags.Instance | BindingFlags.NonPublic;
            object calls = typeof(UnityEngine.Events.UnityEventBase)
                .GetField("m_Calls", flags).GetValue(ev);
            System.Collections.IList runtime = (System.Collections.IList)calls
                .GetType().GetField("m_RuntimeCalls", flags).GetValue(calls);
            int count = 0;
            foreach (object call in runtime)
            {
                FieldInfo field = call.GetType().GetField("Delegate", flags);
                Delegate d = field != null ? field.GetValue(call) as Delegate : null;
                if (d != null && ReferenceEquals(d.Target, target)) count++;
            }
            return count;
        }

        private T Track<T>(T value) where T : UnityEngine.Object
        {
            _objects.Add(value);
            return value;
        }
    }
}
#endif
