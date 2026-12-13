#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Every expression a DynamicExpressionPlayer can drive: its bound
    /// channels (group, legacy and extra random DNA channels), for the random
    /// expression picker.
    /// </summary>
    internal sealed class RandomExpressionCatalog
    {
        internal sealed class Channel
        {
            public string id;
            public string displayName;
            public ExpressionRole roles;
            public DNA dna;
            public ExpressionEffectPhase phases;
            public bool extra;
            /// <summary>Value the channel rests at (the DNA default).</summary>
            public float rest = 0.5f;
        }

        public readonly List<Channel> Channels = new List<Channel>();
        public readonly Dictionary<string, Channel> ById =
            new Dictionary<string, Channel>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<DNA, Channel> ByDna =
            new Dictionary<DNA, Channel>();
        public string GroupName = "no group";
        public bool FromPlayer;

        public static RandomExpressionCatalog Build(DynamicExpressionPlayer player)
        {
            RandomExpressionCatalog catalog = new RandomExpressionCatalog();
            UMAExpressionGroup group = player.ResolvedGroup != null
                ? player.ResolvedGroup : player.expressionGroupOverride;
            if (group == null && player.ExpressionCount == 0 &&
                !player.UsingTransientLegacyExpressionSet)
            {
                // Not bound yet (edit time, before a build): list the group
                // the active race will bind.
                UMA.CharacterSystem.DynamicCharacterAvatar avatar = player
                    .GetComponentInParent<UMA.CharacterSystem.DynamicCharacterAvatar>(true);
                RaceData race = avatar != null && avatar.activeRace != null
                    ? avatar.activeRace.data : null;
                if (race != null) group = race.expressionGroup;
            }
            if (group != null) catalog.GroupName = group.name;
            else if (player.UsingTransientLegacyExpressionSet)
                catalog.GroupName = "legacy Expression Set";

            if (player.ExpressionCount > 0)
            {
                catalog.FromPlayer = true;
                for (int i = 0; i < player.ExpressionCount; i++)
                    catalog.Add(new Channel
                    {
                        id = player.GetExpressionId(i),
                        displayName = player.GetExpressionDisplayName(i),
                        roles = player.GetExpressionRoles(i),
                        dna = player.GetExpressionDNA(i),
                        phases = player.GetExpressionPhases(i),
                        extra = player.IsRandomExpressionExtraChannel(i),
                        rest = player.GetExpressionDefaultValue(i)
                    });
            }
            else if (group != null && group.expressions != null)
            {
                for (int i = 0; i < group.expressions.Count; i++)
                {
                    UMAExpressionDefinition definition = group.expressions[i];
                    if (definition == null ||
                        string.IsNullOrWhiteSpace(definition.id)) continue;
                    catalog.Add(new Channel
                    {
                        id = definition.id,
                        displayName = definition.DisplayName,
                        roles = definition.roles,
                        dna = definition.dna,
                        phases = DynamicExpressionPlayer
                            .GetDNAExpressionPhases(definition.dna),
                        rest = definition.DefaultValue
                    });
                }
            }
            return catalog;
        }

        private void Add(Channel channel)
        {
            if (string.IsNullOrWhiteSpace(channel.id) ||
                ById.ContainsKey(channel.id)) return;
            Channels.Add(channel);
            ById.Add(channel.id, channel);
            if (channel.dna != null && !ByDna.ContainsKey(channel.dna))
                ByDna.Add(channel.dna, channel);
        }

        public static string RoleName(ExpressionRole role)
        {
            if ((role & ExpressionRole.Emotion) != 0) return "Emotion";
            if ((role & ExpressionRole.Viseme) != 0) return "Viseme";
            if ((role & (ExpressionRole.BlinkLeft |
                ExpressionRole.BlinkRight)) != 0) return "Blink";
            if ((role & EyeDirectionRoles) != 0) return "Eye Direction";
            if ((role & ExpressionRole.Custom) != 0) return "Custom";
            return "Other";
        }

        public const ExpressionRole EyeDirectionRoles =
            ExpressionRole.EyeHorizontal | ExpressionRole.EyeVertical |
            ExpressionRole.EyeHorizontalLeft |
            ExpressionRole.EyeHorizontalRight |
            ExpressionRole.EyeVerticalLeft | ExpressionRole.EyeVerticalRight;
    }

    /// <summary>
    /// Picker for a random expression channel. With the filter empty it shows
    /// a menu: every channel of the player, A to Z and by role, and every DNA
    /// asset in the project by folder. Typing in the filter replaces the menu
    /// with a flat list of the items that match. Arrow keys move the
    /// selection, Enter picks it, Escape closes.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal sealed class RandomExpressionPicker : PopupWindowContent
    {
        internal sealed class Item
        {
            /// <summary>Main text of the row.</summary>
            public string label;
            /// <summary>Grey text on the right: a channel's role or a DNA asset's folder.</summary>
            public string detail;
            /// <summary>Lower-case text the filter matches against.</summary>
            public string search;
            /// <summary>Lower-case channel ID or asset name, for ranking.</summary>
            public string key;
            public string channelId;
            public DNA dna;
            /// <summary>0 for a channel, 1 for a DNA asset; channels list first.</summary>
            public int group;
        }

        internal sealed class Node
        {
            public string name;
            public string path;
            public Item item;
            public string detail;
            public bool note;
            public readonly List<Node> children = new List<Node>();
        }

        private const float WindowWidth = 400f;
        private const float WindowHeight = 480f;
        private const float Margin = 6f;
        private const float Indent = 14f;

        // Open menu sections, kept while the Editor runs.
        private static readonly HashSet<string> s_Expanded =
            new HashSet<string>(StringComparer.Ordinal);
        private static GUIStyle s_DetailStyle;
        private static GUIStyle s_RowStyle;

        private readonly Action<string, DNA> onPick;
        private readonly List<Item> items = new List<Item>();
        private readonly Node menu;
        private readonly SearchField searchField = new SearchField();
        private string filter = string.Empty;
        private List<Item> filtered = new List<Item>();
        private int selected;
        private Vector2 menuScroll;
        private Vector2 listScroll;
        private bool focusFilter = true;
        private bool revealSelection;

        public RandomExpressionPicker(RandomExpressionCatalog catalog,
            Action<string, DNA> onPick)
        {
            this.onPick = onPick;
            menu = BuildMenu(catalog, items);
        }

        /// <summary>Text in the filter field.</summary>
        public string Filter => filter;

        /// <summary>The items the filter shows, best match first.</summary>
        public IReadOnlyList<Item> FilteredItems => filtered;

        /// <summary>Every item the filter searches: each channel and each DNA asset once.</summary>
        public IReadOnlyList<Item> AllItems => items;

        /// <summary>The menu shown while the filter is empty.</summary>
        public Node Menu => menu;

        public int SelectedIndex => selected;

        public void SetFilter(string value)
        {
            filter = value ?? string.Empty;
            filtered = Match(items, filter);
            selected = 0;
            listScroll = Vector2.zero;
        }

        /// <summary>
        /// Items containing every word of the filter (case-insensitive, in
        /// any order). Names that start with the first word come first, then
        /// names that contain it, then other matches; channels before DNA
        /// assets; A to Z within each.
        /// </summary>
        public static List<Item> Match(IReadOnlyList<Item> items, string filter)
        {
            List<Item> result = new List<Item>();
            string[] words = (filter ?? string.Empty).ToLowerInvariant()
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return result;
            for (int i = 0; i < items.Count; i++)
            {
                bool all = true;
                for (int w = 0; w < words.Length && all; w++)
                    all = items[i].search.Contains(words[w]);
                if (all) result.Add(items[i]);
            }
            string first = words[0];
            result.Sort((a, b) =>
            {
                int c = Rank(a.key, first).CompareTo(Rank(b.key, first));
                if (c != 0) return c;
                c = a.group.CompareTo(b.group);
                return c != 0 ? c : string.CompareOrdinal(a.key, b.key);
            });
            return result;
        }

        private static int Rank(string key, string word) =>
            key.StartsWith(word, StringComparison.Ordinal) ? 0 :
            key.Contains(word) ? 1 : 2;

        public override Vector2 GetWindowSize() =>
            new Vector2(WindowWidth, WindowHeight);

        public override void OnOpen()
        {
            editorWindow.wantsMouseMove = true;
        }

        public override void OnGUI(Rect rect)
        {
            if (s_DetailStyle == null)
            {
                s_DetailStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleRight
                };
                s_RowStyle = new GUIStyle(EditorStyles.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip
                };
            }

            HandleKeys();

            float line = EditorGUIUtility.singleLineHeight;
            Rect filterRect = new Rect(rect.x + Margin, rect.y + Margin,
                rect.width - Margin * 2f, line);
            if (focusFilter)
            {
                searchField.SetFocus();
                focusFilter = false;
            }
            string next = searchField.OnGUI(filterRect, filter);
            if (next != filter) SetFilter(next);

            Rect hintRect = new Rect(filterRect.x, filterRect.yMax + 2f,
                filterRect.width, line);
            GUI.Label(hintRect, filter.Length == 0
                ? "Type to filter channels and DNA assets."
                : filtered.Count == 0 ? "No matches."
                : filtered.Count == 1 ? "1 match. Enter picks it."
                : filtered.Count + " matches. Arrow keys and Enter pick one.",
                EditorStyles.miniLabel);

            Rect listRect = new Rect(rect.x, hintRect.yMax + 2f, rect.width,
                rect.yMax - hintRect.yMax - 2f);
            if (filter.Length == 0) DrawMenu(listRect);
            else DrawFiltered(listRect);

            if (Event.current.type == EventType.MouseMove)
                editorWindow.Repaint();
        }

        private void HandleKeys()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;
            switch (e.keyCode)
            {
                case KeyCode.Escape:
                    e.Use();
                    CloseWindow();
                    break;
                case KeyCode.DownArrow when filter.Length > 0:
                    selected = Mathf.Min(selected + 1, filtered.Count - 1);
                    revealSelection = true;
                    e.Use();
                    break;
                case KeyCode.UpArrow when filter.Length > 0:
                    selected = Mathf.Max(selected - 1, 0);
                    revealSelection = true;
                    e.Use();
                    break;
                case KeyCode.PageDown when filter.Length > 0:
                    selected = Mathf.Min(selected + 10, filtered.Count - 1);
                    revealSelection = true;
                    e.Use();
                    break;
                case KeyCode.PageUp when filter.Length > 0:
                    selected = Mathf.Max(selected - 10, 0);
                    revealSelection = true;
                    e.Use();
                    break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    e.Use();
                    if (filter.Length > 0 && selected >= 0 &&
                        selected < filtered.Count)
                        Pick(filtered[selected]);
                    break;
            }
        }

        private static float RowHeight => EditorGUIUtility.singleLineHeight + 2f;

        private void DrawFiltered(Rect listRect)
        {
            float row = RowHeight;
            Rect view = new Rect(0f, 0f, listRect.width - 14f,
                Mathf.Max(1, filtered.Count) * row);
            if (revealSelection)
            {
                float top = selected * row;
                if (top < listScroll.y) listScroll.y = top;
                else if (top + row > listScroll.y + listRect.height)
                    listScroll.y = top + row - listRect.height;
                revealSelection = false;
            }
            listScroll = GUI.BeginScrollView(listRect, listScroll, view);
            if (filtered.Count == 0)
            {
                GUI.Label(new Rect(Margin, 0f, view.width, row),
                    "No channel or DNA asset matches.",
                    EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                int first = Mathf.Max(0, (int)(listScroll.y / row));
                int last = Mathf.Min(filtered.Count - 1,
                    (int)((listScroll.y + listRect.height) / row) + 1);
                for (int i = first; i <= last; i++)
                {
                    Rect r = new Rect(0f, i * row, view.width, row);
                    if (Event.current.type == EventType.MouseMove &&
                        r.Contains(Event.current.mousePosition))
                        selected = i;
                    DrawRow(r, Margin, filtered[i], filtered[i].detail,
                        i == selected);
                }
            }
            GUI.EndScrollView();
        }

        private void DrawMenu(Rect listRect)
        {
            GUILayout.BeginArea(listRect);
            menuScroll = EditorGUILayout.BeginScrollView(menuScroll);
            for (int i = 0; i < menu.children.Count; i++)
                DrawNode(menu.children[i], 0);
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawNode(Node node, int depth)
        {
            Rect r = GUILayoutUtility.GetRect(0f, RowHeight,
                GUILayout.ExpandWidth(true));
            float left = Margin + depth * Indent;
            if (node.item != null)
            {
                DrawRow(r, left + Indent, node.item, node.detail,
                    r.Contains(Event.current.mousePosition));
                return;
            }
            if (node.note)
            {
                GUI.Label(new Rect(r.x + left + Indent, r.y,
                    r.width - left - Indent, r.height), node.name,
                    EditorStyles.miniLabel);
                return;
            }
            bool open = s_Expanded.Contains(node.path);
            bool now = EditorGUI.Foldout(new Rect(r.x + left, r.y,
                r.width - left, r.height), open, node.name, true);
            if (now != open)
            {
                if (now) s_Expanded.Add(node.path);
                else s_Expanded.Remove(node.path);
            }
            if (!now) return;
            for (int i = 0; i < node.children.Count; i++)
                DrawNode(node.children[i], depth + 1);
        }

        private void DrawRow(Rect r, float left, Item item, string detail,
            bool highlight)
        {
            Event e = Event.current;
            if (e.type == EventType.Repaint && highlight)
                EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin
                    ? new Color(0.17f, 0.36f, 0.53f, 1f)
                    : new Color(0.23f, 0.45f, 0.69f, 0.45f));

            float detailWidth = 0f;
            GUIContent detailContent = null;
            if (!string.IsNullOrEmpty(detail))
            {
                detailContent = new GUIContent(detail);
                detailWidth = Mathf.Min(s_DetailStyle.CalcSize(detailContent).x,
                    r.width * 0.4f);
            }
            Rect labelRect = new Rect(r.x + left, r.y,
                r.width - left - detailWidth - Margin * 2f, r.height);
            GUI.Label(labelRect, new GUIContent(item.label, item.label),
                s_RowStyle);
            if (detailContent != null)
                GUI.Label(new Rect(r.xMax - detailWidth - Margin, r.y,
                    detailWidth, r.height), detailContent, s_DetailStyle);

            if (e.type == EventType.MouseDown && e.button == 0 &&
                r.Contains(e.mousePosition))
            {
                e.Use();
                Pick(item);
            }
        }

        private void Pick(Item item)
        {
            onPick?.Invoke(item.channelId, item.dna);
            CloseWindow();
        }

        // Closes the popup and stops drawing the rest of this GUI frame.
        private void CloseWindow()
        {
            if (editorWindow == null) return;
            editorWindow.Close();
            GUIUtility.ExitGUI();
        }

        private static Node BuildMenu(RandomExpressionCatalog catalog,
            List<Item> items)
        {
            Node root = new Node { name = "Expressions", path = string.Empty };

            List<RandomExpressionCatalog.Channel> sorted =
                new List<RandomExpressionCatalog.Channel>(catalog.Channels);
            sorted.Sort((a, b) => string.Compare(a.id, b.id,
                StringComparison.OrdinalIgnoreCase));
            Dictionary<RandomExpressionCatalog.Channel, Item> channelItems =
                new Dictionary<RandomExpressionCatalog.Channel, Item>();
            for (int i = 0; i < sorted.Count; i++)
            {
                Item item = ChannelItem(sorted[i]);
                channelItems[sorted[i]] = item;
                items.Add(item);
            }

            Node all = Section(root, "All channels A-Z (" + sorted.Count + ")");
            for (int i = 0; i < sorted.Count; i++)
                all.children.Add(new Node
                {
                    name = channelItems[sorted[i]].label,
                    item = channelItems[sorted[i]],
                    detail = channelItems[sorted[i]].detail
                });
            if (sorted.Count == 0)
                all.children.Add(new Node
                {
                    name = "(no channels bound yet)",
                    note = true
                });

            Node byRole = Section(root, "Channels by role");
            string[] order = { "Emotion", "Viseme", "Custom", "Blink",
                "Eye Direction", "Other" };
            Dictionary<string, Node> roles = new Dictionary<string, Node>();
            for (int i = 0; i < order.Length; i++)
                roles[order[i]] = new Node
                {
                    name = order[i],
                    path = byRole.path + "/" + order[i]
                };
            for (int i = 0; i < sorted.Count; i++)
            {
                Item item = channelItems[sorted[i]];
                roles[RandomExpressionCatalog.RoleName(sorted[i].roles)]
                    .children.Add(new Node { name = item.label, item = item });
            }
            for (int i = 0; i < order.Length; i++)
            {
                Node role = roles[order[i]];
                if (role.children.Count == 0) continue;
                role.name += " (" + role.children.Count + ")";
                byRole.children.Add(role);
            }

            AddDNAAssets(Section(root, "Any DNA asset in the project"),
                catalog, items);
            return root;
        }

        private static Node Section(Node parent, string name)
        {
            Node node = new Node { name = name, path = parent.path + "/" + name };
            parent.children.Add(node);
            return node;
        }

        private static Item ChannelItem(RandomExpressionCatalog.Channel channel)
        {
            string label = channel.id;
            if (!string.IsNullOrWhiteSpace(channel.displayName) &&
                !string.Equals(channel.displayName, channel.id,
                    StringComparison.OrdinalIgnoreCase))
                label += " - " + channel.displayName;
            if (channel.extra) label += "  [extra DNA]";
            if (channel.phases == ExpressionEffectPhase.None)
                label += "  (no runtime effect)";
            string role = RandomExpressionCatalog.RoleName(channel.roles);
            string dnaName = channel.dna != null ? channel.dna.name : string.Empty;
            return new Item
            {
                label = label,
                detail = role,
                search = (label + " " + role + " " + dnaName).ToLowerInvariant(),
                key = channel.id.ToLowerInvariant(),
                channelId = channel.id,
                dna = channel.extra ? channel.dna : null,
                group = 0
            };
        }

        private static void AddDNAAssets(Node section,
            RandomExpressionCatalog catalog, List<Item> items)
        {
            SortedDictionary<string, List<Item>> folders =
                new SortedDictionary<string, List<Item>>(
                    StringComparer.OrdinalIgnoreCase);
            string[] guids = AssetDatabase.FindAssets("t:" + typeof(DNA).FullName);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                DNA dna = AssetDatabase.LoadAssetAtPath<DNA>(path);
                if (dna == null) continue;
                string folder = System.IO.Path.GetDirectoryName(path)
                    .Replace('\\', '/');
                if (folder.StartsWith("Assets/", StringComparison.Ordinal))
                    folder = folder.Substring(7);
                string label = dna.name;
                string display = DynamicExpressionPlayer.RandomDNADisplayName(dna);
                if (!string.Equals(display, dna.name,
                    StringComparison.OrdinalIgnoreCase))
                    label += " - " + display;
                bool bound = catalog.ByDna.TryGetValue(dna,
                    out RandomExpressionCatalog.Channel channel);
                if (bound)
                    label += channel.extra ? "  [extra DNA]"
                        : "  (channel " + channel.id + ")";
                if (DynamicExpressionPlayer.GetDNAExpressionPhases(dna) ==
                    ExpressionEffectPhase.None)
                    label += "  (no runtime effect)";
                Item item = new Item
                {
                    label = label,
                    detail = folder,
                    search = (label + " " + folder).ToLowerInvariant(),
                    key = dna.name.ToLowerInvariant(),
                    dna = dna,
                    group = 1
                };
                // A DNA the player already has is listed once in the filter,
                // as its channel (whose search text holds the DNA name too).
                if (!bound) items.Add(item);
                if (!folders.TryGetValue(folder, out List<Item> list))
                    folders[folder] = list = new List<Item>();
                list.Add(item);
            }
            foreach (KeyValuePair<string, List<Item>> folder in folders)
            {
                Node folderNode = new Node
                {
                    name = folder.Key + " (" + folder.Value.Count + ")",
                    path = section.path + "/" + folder.Key
                };
                folder.Value.Sort((a, b) => string.Compare(a.label, b.label,
                    StringComparison.OrdinalIgnoreCase));
                for (int i = 0; i < folder.Value.Count; i++)
                    folderNode.children.Add(new Node
                    {
                        name = folder.Value[i].label,
                        item = folder.Value[i]
                    });
                section.children.Add(folderNode);
            }
        }
    }
}
#endif
