using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace UMA
{
    /// <summary>
    /// Emulates blendshapes with the <see cref="DynamicExpressionPlayer"/>.
    /// Adds an empty blendshape (no vertex movement) for every entry to the
    /// avatar's mesh, reads the weight other tools write to it, and plays the
    /// entry's expressions. Tools that only know blendshapes (face tracking,
    /// lip sync, VR avatar SDKs) can then drive UMA's bone-based expressions.
    /// </summary>
    /// <remarks>
    /// Each expression driver maps the blendshape weight 0..100 onto the
    /// expression value min..max. When several blendshapes play the same
    /// expression, their offsets from the expression's neutral value add up.
    /// UMA builds a new mesh on every character rebuild; the blendshapes are
    /// added again to each new mesh, and <see cref="BlendShapesAdded"/> is raised.
    /// </remarks>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [AddComponentMenu("UMA/Expressions/UMA BlendShape Dynamic Expressions")]
    public sealed class UMABlendShapeDynamicExpressions : MonoBehaviour
    {
        public enum UpdateMode
        {
            /// <summary>Read weights in LateUpdate, after tools have written them in Update.</summary>
            LateUpdate,
            /// <summary>Read weights in Update.</summary>
            Update,
            /// <summary>Only when <see cref="Apply"/> is called.</summary>
            Manual
        }

        [Serializable]
        public sealed class RendererEvent : UnityEvent<SkinnedMeshRenderer> { }

        [Tooltip("Player to drive. Empty: the DynamicExpressionPlayer on this object or a parent.")]
        public DynamicExpressionPlayer expressionPlayer;

        [Tooltip("Renderer that gets the blendshapes. Empty: the SkinnedMeshRenderer on this object, otherwise the avatar's first UMA renderer.")]
        public SkinnedMeshRenderer targetRenderer;

        [Tooltip("Source lane used on the player. Manual overrides Animation, which overrides procedural blink and gaze.")]
        public ExpressionSource source = ExpressionSource.Animation;

        [Tooltip("Hand an expression back to the player (procedural blink, gaze, other sources) while its blendshapes leave it at its neutral value.")]
        public bool releaseNeutralExpressions = true;

        public UpdateMode updateMode = UpdateMode.LateUpdate;

        [Tooltip("The sample last loaded into the list below.")]
        public UMABlendShapeExpressionPreset preset =
            UMABlendShapeExpressionPreset.VRKit;

        public List<UMAEmulatedBlendShape> blendShapes =
            UMABlendShapeExpressionPresets.Create(
                UMABlendShapeExpressionPreset.VRKit);

        [Tooltip("Raised after the blendshapes are added to a new mesh (after each character build). Set up blendshape-driven tools here.")]
        public RendererEvent BlendShapesAdded = new RendererEvent();

        private struct Contribution
        {
            public int shape;
            public float min;
            public float max;
        }

        private sealed class CompiledExpression
        {
            public string id;
            public Contribution[] contributions;
            public int playerIndex = -1;
            public float neutral = 0.5f;
            public float value;
            public bool owned;
        }

        [NonSerialized] private bool _configDirty = true;
        [NonSerialized] private bool _indicesDirty = true;
        [NonSerialized] private readonly List<CompiledExpression> _compiled =
            new List<CompiledExpression>();
        [NonSerialized] private readonly Dictionary<string, int> _compiledLookup =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private string[] _shapeNames = new string[0];
        [NonSerialized] private int[] _shapeIndices = new int[0];
        [NonSerialized] private float[] _shapeWeights = new float[0];
        [NonSerialized] private bool[] _shapePreexisting = new bool[0];
        [NonSerialized] private readonly HashSet<string> _addedToMesh =
            new HashSet<string>(StringComparer.Ordinal);
        [NonSerialized] private readonly List<string> _unresolved =
            new List<string>();
        [NonSerialized] private readonly List<string> _preexisting =
            new List<string>();

        [NonSerialized] private DynamicExpressionPlayer _player;
        [NonSerialized] private DynamicExpressionPlayer _autoPlayer;
        [NonSerialized] private SkinnedMeshRenderer _autoRenderer;
        [NonSerialized] private bool _subscribed;
        [NonSerialized] private ExpressionSource _ownedSource;
        [NonSerialized] private int _playerExpressionCount = -1;
        [NonSerialized] private UMAExpressionGroup _playerGroup;
        [NonSerialized] private SkinnedMeshRenderer _renderer;
        [NonSerialized] private Mesh _mesh;
        [NonSerialized] private int _meshShapeCount = -1;
        [NonSerialized] private bool _loggedNoPlayer;
        [NonSerialized] private bool _loggedAddFailed;

        /// <summary>The player being driven, once found.</summary>
        public DynamicExpressionPlayer ResolvedPlayer => _player;

        /// <summary>The renderer that holds the blendshapes, once found.</summary>
        public SkinnedMeshRenderer ResolvedRenderer => _renderer;

        /// <summary>Expression ids that the player does not have (race without them, or a typo).</summary>
        public IReadOnlyList<string> UnresolvedExpressions => _unresolved;

        /// <summary>
        /// Names that were already on the mesh before this component added
        /// anything. Their real weights are read too, so the mesh moves and the
        /// expression plays.
        /// </summary>
        public IReadOnlyList<string> PreexistingBlendShapes => _preexisting;

        /// <summary>Replaces the list with a fresh copy of a sample.</summary>
        public void LoadPreset(UMABlendShapeExpressionPreset newPreset)
        {
            preset = newPreset;
            blendShapes = UMABlendShapeExpressionPresets.Create(newPreset);
            MarkDirty();
        }

        /// <summary>Call after changing <see cref="blendShapes"/> from code.</summary>
        public void MarkDirty()
        {
            _configDirty = true;
        }

        /// <summary>Last weight (0 to 100) read for an entry of <see cref="blendShapes"/>.</summary>
        public float GetEmulatedWeight(int listIndex) =>
            listIndex >= 0 && listIndex < _shapeWeights.Length
                ? _shapeWeights[listIndex] * 100f : 0f;

        /// <summary>Mesh blendshape index of an entry of <see cref="blendShapes"/>, or -1.</summary>
        public int GetMeshBlendShapeIndex(int listIndex) =>
            listIndex >= 0 && listIndex < _shapeIndices.Length
                ? _shapeIndices[listIndex] : -1;

        /// <summary>Last value (0 to 1) this component computed for an expression.</summary>
        public bool TryGetEmulatedValue(string expressionId, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(expressionId) ||
                !_compiledLookup.TryGetValue(expressionId, out int index))
                return false;
            value = _compiled[index].value;
            return true;
        }

        /// <summary>
        /// Adds any missing blendshapes to the renderer's current mesh now.
        /// Returns false while no renderer or mesh is available.
        /// </summary>
        public bool EnsureBlendShapes()
        {
            if (_configDirty) Compile();
            return ResolveRenderer(true);
        }

        private void OnEnable()
        {
            _configDirty = true;
        }

        private void OnDisable()
        {
            ReleaseAll();
            Unsubscribe();
            _player = null;
        }

        private void OnValidate()
        {
            _configDirty = true;
        }

        private void Update()
        {
            if (updateMode == UpdateMode.Update) Apply();
        }

        private void LateUpdate()
        {
            if (updateMode == UpdateMode.LateUpdate) Apply();
        }

        /// <summary>
        /// Reads the blendshape weights and sends the expression values to the
        /// player. Called every frame unless <see cref="updateMode"/> is Manual.
        /// </summary>
        public void Apply()
        {
            if (_configDirty) Compile();
            if (!ResolvePlayer()) return;
            if (!ResolveRenderer(false)) return;
            if (_indicesDirty ||
                _player.ExpressionCount != _playerExpressionCount ||
                _player.ResolvedGroup != _playerGroup)
                ResolveIndices();
            if (_ownedSource != source) ReleaseAll();

            for (int s = 0; s < _shapeIndices.Length; s++)
            {
                int index = _shapeIndices[s];
                _shapeWeights[s] = index >= 0
                    ? Mathf.Clamp01(_renderer.GetBlendShapeWeight(index) * 0.01f)
                    : 0f;
            }

            _player.BeginExpressionBatch();
            try
            {
                for (int e = 0; e < _compiled.Count; e++)
                {
                    CompiledExpression expression = _compiled[e];
                    float neutral = expression.neutral;
                    float value = neutral;
                    Contribution[] contributions = expression.contributions;
                    for (int c = 0; c < contributions.Length; c++)
                    {
                        Contribution contribution = contributions[c];
                        value += Mathf.LerpUnclamped(contribution.min,
                            contribution.max,
                            _shapeWeights[contribution.shape]) - neutral;
                    }
                    value = Mathf.Clamp01(value);
                    expression.value = value;
                    if (expression.playerIndex < 0) continue;

                    if (releaseNeutralExpressions &&
                        Mathf.Abs(value - neutral) < 0.0005f)
                    {
                        if (expression.owned)
                        {
                            _player.ResetExpression(expression.playerIndex,
                                _ownedSource);
                            expression.owned = false;
                        }
                        continue;
                    }
                    _player.SetExpression(expression.playerIndex, value, source);
                    expression.owned = true;
                    _ownedSource = source;
                }
            }
            finally
            {
                _player.EndExpressionBatch();
            }
        }

        private void Compile()
        {
            ReleaseAll();
            _configDirty = false;
            _indicesDirty = true;
            _meshShapeCount = -1;
            _compiled.Clear();
            _compiledLookup.Clear();

            int count = blendShapes != null ? blendShapes.Count : 0;
            _shapeNames = new string[count];
            _shapeIndices = new int[count];
            _shapeWeights = new float[count];
            _shapePreexisting = new bool[count];
            List<List<Contribution>> building = new List<List<Contribution>>();
            for (int s = 0; s < count; s++)
            {
                _shapeIndices[s] = -1;
                UMAEmulatedBlendShape shape = blendShapes[s];
                if (shape == null || string.IsNullOrWhiteSpace(shape.blendShapeName))
                    continue;
                _shapeNames[s] = shape.blendShapeName.Trim();
                if (shape.expressions == null) continue;
                for (int d = 0; d < shape.expressions.Count; d++)
                {
                    UMABlendShapeExpressionDriver driver = shape.expressions[d];
                    if (driver == null || string.IsNullOrWhiteSpace(driver.expression))
                        continue;
                    string id = driver.expression.Trim();
                    if (!_compiledLookup.TryGetValue(id, out int index))
                    {
                        index = _compiled.Count;
                        _compiledLookup.Add(id, index);
                        _compiled.Add(new CompiledExpression { id = id });
                        building.Add(new List<Contribution>(2));
                    }
                    building[index].Add(new Contribution
                    {
                        shape = s,
                        min = Mathf.Clamp01(driver.min),
                        max = Mathf.Clamp01(driver.max)
                    });
                }
            }
            for (int e = 0; e < _compiled.Count; e++)
                _compiled[e].contributions = building[e].ToArray();
        }

        private bool ResolvePlayer()
        {
            DynamicExpressionPlayer candidate = expressionPlayer;
            if (candidate == null)
            {
                if (_autoPlayer == null)
                    _autoPlayer = GetComponentInParent<DynamicExpressionPlayer>();
                candidate = _autoPlayer;
            }
            if (candidate != _player)
            {
                ReleaseAll();
                Unsubscribe();
                _player = candidate;
                _indicesDirty = true;
            }
            if (_player == null)
            {
                if (!_loggedNoPlayer && Debug.isDebugBuild)
                {
                    _loggedNoPlayer = true;
                    Debug.LogWarning("[UMABlendShapeDynamicExpressions] No " +
                        "DynamicExpressionPlayer found on " + name +
                        " or its parents. Add one to the avatar.", this);
                }
                return false;
            }
            if (!_subscribed && isActiveAndEnabled)
            {
                _player.GroupReboundAction += OnGroupRebound;
                _subscribed = true;
            }
            return true;
        }

        private void Unsubscribe()
        {
            if (_subscribed && _player != null)
                _player.GroupReboundAction -= OnGroupRebound;
            _subscribed = false;
        }

        private void OnGroupRebound(UMAExpressionGroup group)
        {
            _indicesDirty = true;
        }

        private bool ResolveRenderer(bool force)
        {
            SkinnedMeshRenderer candidate = targetRenderer;
            if (candidate == null)
            {
                if (_autoRenderer == null)
                {
                    _autoRenderer = GetComponent<SkinnedMeshRenderer>();
                    if (_autoRenderer == null)
                    {
                        UMAData data = _player != null
                            ? _player.GetComponent<UMAData>() : null;
                        if (data == null) data = GetComponentInParent<UMAData>();
                        if (data != null) _autoRenderer = data.GetRenderer(0);
                    }
                }
                candidate = _autoRenderer;
            }
            if (candidate != _renderer)
            {
                _renderer = candidate;
                _mesh = null;
                _meshShapeCount = -1;
            }
            if (_renderer == null) return false;
            Mesh mesh = _renderer.sharedMesh;
            if (mesh == null) return false;
            if (force || mesh != _mesh || mesh.blendShapeCount != _meshShapeCount)
                AddBlendShapes(mesh);
            return true;
        }

        private void AddBlendShapes(Mesh mesh)
        {
            if (mesh != _mesh) _addedToMesh.Clear();
            _preexisting.Clear();
            Vector3[] zeroDeltas = null;
            bool added = false;
            for (int s = 0; s < _shapeNames.Length; s++)
            {
                string shapeName = _shapeNames[s];
                _shapeIndices[s] = -1;
                _shapePreexisting[s] = false;
                if (string.IsNullOrEmpty(shapeName)) continue;
                int index = mesh.GetBlendShapeIndex(shapeName);
                if (index < 0)
                {
                    if (zeroDeltas == null)
                        zeroDeltas = new Vector3[mesh.vertexCount];
                    try
                    {
                        mesh.AddBlendShapeFrame(shapeName, 100f, zeroDeltas,
                            null, null);
                        index = mesh.blendShapeCount - 1;
                        _addedToMesh.Add(shapeName);
                        added = true;
                    }
                    catch (Exception e)
                    {
                        if (!_loggedAddFailed)
                        {
                            _loggedAddFailed = true;
                            Debug.LogError("[UMABlendShapeDynamicExpressions] " +
                                "Could not add blendshape '" + shapeName +
                                "' to mesh " + mesh.name + ": " + e.Message, this);
                        }
                        continue;
                    }
                }
                else if (!_addedToMesh.Contains(shapeName))
                {
                    _shapePreexisting[s] = true;
                    if (!_preexisting.Contains(shapeName))
                        _preexisting.Add(shapeName);
                }
                _shapeIndices[s] = index;
            }
            _mesh = mesh;
            _meshShapeCount = mesh.blendShapeCount;
            if (added && BlendShapesAdded != null)
                BlendShapesAdded.Invoke(_renderer);
        }

        private void ResolveIndices()
        {
            _indicesDirty = false;
            _unresolved.Clear();
            _player.Initialize();
            _playerExpressionCount = _player.ExpressionCount;
            _playerGroup = _player.ResolvedGroup;
            for (int e = 0; e < _compiled.Count; e++)
            {
                CompiledExpression expression = _compiled[e];
                if (_player.TryGetExpressionIndex(expression.id, out int index))
                {
                    expression.playerIndex = index;
                    expression.neutral = _player.GetExpressionDefaultValue(index);
                }
                else
                {
                    // The player keeps source values by id across a rebind, so a
                    // value set on an id that is gone is gone with it.
                    expression.playerIndex = -1;
                    expression.neutral = 0.5f;
                    expression.owned = false;
                    if (_playerExpressionCount > 0)
                        _unresolved.Add(expression.id);
                }
            }
        }

        private void ReleaseAll()
        {
            if (_player == null)
            {
                for (int e = 0; e < _compiled.Count; e++)
                    _compiled[e].owned = false;
                return;
            }
            bool batch = false;
            for (int e = 0; e < _compiled.Count; e++)
            {
                CompiledExpression expression = _compiled[e];
                if (!expression.owned) continue;
                expression.owned = false;
                if (expression.playerIndex < 0) continue;
                if (!batch)
                {
                    _player.BeginExpressionBatch();
                    batch = true;
                }
                _player.ResetExpression(expression.playerIndex, _ownedSource);
            }
            if (batch) _player.EndExpressionBatch();
            _ownedSource = source;
        }
    }
}
