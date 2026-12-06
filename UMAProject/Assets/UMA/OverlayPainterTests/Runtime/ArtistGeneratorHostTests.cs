#if UNITY_INCLUDE_TESTS
using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UMA.TexturePaint.Examples;
using UnityEngine;
namespace UMA.TexturePaint.Tests
{
    public sealed partial class PluginApiV2Tests
    {
        [Test,Category("ArtistGenerators")]
        public async Task EyePluginCommitIsUndoableAndCancellationKeepsExistingLayers()
        {
            var plugin=ScriptableObject.CreateInstance<EyeIrisGeneratorPlugin>();
            try
            {
                var p=host.CreateParameters(plugin);await host.ExecuteCommandAsync(plugin,store,p,null,CancellationToken.None);
                Assert.That(set.layers.Count,Is.EqualTo(1));Assert.That(set.layers[0].channels.ContainsKey(TexturePaintChannel.Normal),Is.False);
                Assert.That(host.Undo(),Is.True);Assert.That(set.layers.Count,Is.Zero);Assert.That(host.Redo(),Is.True);
                var original=set.layers[0];using var cancel=new CancellationTokenSource();cancel.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async()=>await host.ExecuteCommandAsync(plugin,store,p,null,cancel.Token));
                Assert.That(set.layers[0],Is.SameAs(original));
            }
            finally{UnityEngine.Object.DestroyImmediate(plugin);}
        }
    }
}
#endif
