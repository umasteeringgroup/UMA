using System;
using System.Collections.Generic;
using System.Text;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>Which body a name was made for, read from its words ("F_Poor 1 Top", "MaleShirt").</summary>
    public enum RecipeBuilderGender { Unknown, Female, Male }

    /// <summary>
    /// Name handling for the Content Doctor: splits slot and overlay names into words, scores how well an
    /// overlay name fits a slot name, and reads a wardrobe slot and a gender from a name. No assets involved,
    /// so all of it can be tested on plain strings.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMARecipeBuilderNames
    {
        /// <summary>The lowest <see cref="Score"/> at which an overlay is put on a slot.</summary>
        public const float MatchThreshold = 0.5f;

        /// <summary>Two scores this close count as a tie: the overlay goes on both slots.</summary>
        public const float TieMargin = 0.001f;

        // Words that say what kind of asset it is, not which piece of clothing.
        private static readonly HashSet<string> NoiseWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "slot", "overlay", "ovl", "tex", "texture", "diffuse", "albedo", "mat", "material"
        };

        // Words that mark the tintable second overlay of a pair ("F_Poor 1 Top" / "F_Poor 1 Top Color").
        private static readonly HashSet<string> AccentWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "color", "colour", "accent", "tint"
        };

        private static readonly HashSet<string> FemaleWords = new HashSet<string>(StringComparer.Ordinal) { "fem", "female", "woman", "women", "girl" };
        private static readonly HashSet<string> MaleWords = new HashSet<string>(StringComparer.Ordinal) { "male", "man", "men", "boy" };

        // Wardrobe slot per word. Words are in the form Tokens produces (lower case, plural "s" removed).
        // Two words written as one ("lowerbody") also match the same words written apart.
        private static readonly KeyValuePair<string, string[]>[] WardrobeWords =
        {
            Words("Helmet", "cap", "hat", "helmet", "helm", "hood", "crown", "mask", "headband", "tiara", "circlet", "bandana", "headdress", "headwear", "headgear"),
            Words("Hair", "hair", "ponytail", "braid", "wig"),
            Words("Beard", "beard", "mustache", "moustache"),
            Words("Cape", "cape", "cloak", "backpack", "quiver", "backfur"),
            Words("Shoulders", "shawl", "shoulder", "pauldron", "scarf", "mantle", "epaulet"),
            Words("Chest", "top", "shirt", "chest", "torso", "vest", "jacket", "coat", "robe", "tunic", "armor", "armour", "blouse",
                "upperbody", "dress", "gown", "bra", "corset", "bodice", "sweater", "hoodie", "tshirt", "tank", "breastplate", "cuirass", "jerkin", "doublet",
                "upper", "upperlower"),
            Words("Arms", "sleeve", "bracer", "arm", "vambrace", "bracelet", "armband", "forearm", "cuff"),
            Words("Hands", "glove", "gauntlet", "hand", "mitten", "claw"),
            Words("Waist", "belt", "waist", "sash", "girdle"),
            Words("Legs", "lowerbody", "pant", "trouser", "leg", "legging", "skirt", "short", "greave", "kilt", "jean", "tight", "stocking", "breeche", "lower"),
            Words("Feet", "shoe", "boot", "feet", "foot", "sandal", "sock", "slipper"),
            Words("Accessory", "scabbard", "sheath", "holster", "bag", "pouch", "satchel", "amulet", "necklace", "pendant", "collar", "book"),
            // Things held in the hand go with the weapons: a lute or a flagon is swapped for a sword.
            Words("Weapon", "weapon", "sword", "dagger", "knife", "staff", "mace", "axe", "spear", "bow", "crossbow", "wand", "bat", "lute", "flagon", "tray"),
            Words("Shield", "shield", "buckler"),
        };

        // "Upper" and "Lower" name a piece only as the last word ("F_Steel Upper"). Earlier in a name they are
        // part of something else ("F_Upper 3 Amulet" is of the Upper set, "Lower Arm Wrap" is an arm piece).
        private static readonly HashSet<string> LastWordOnly = new HashSet<string>(StringComparer.Ordinal) { "upper", "lower" };

        // The wardrobe slot for a name that says "accessory" and names no piece ("Belt Accessory" stays Waist).
        private const string AccessoryWord = "accessory";
        private const string AccessorySlot = "Accessory";

        private static KeyValuePair<string, string[]> Words(string wardrobeSlot, params string[] words)
        {
            return new KeyValuePair<string, string[]>(wardrobeSlot, words);
        }

        /// <summary>
        /// The words of a name, lower case: split at anything that is not a letter or digit, where a lower
        /// case letter is followed by a capital, and between letters and digits ("F_Poor 1Glove" gives
        /// f, poor, 1, glove). A plural "s" is removed, and words that only name the kind of asset
        /// (slot, overlay, texture...) are left out.
        /// </summary>
        /// <param name="accent">True when the name has a word that marks a tintable second overlay (Color, Accent, Tint).</param>
        public static List<string> Tokens(string name, out bool accent)
        {
            accent = false;
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(name)) return tokens;

            var word = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (!char.IsLetterOrDigit(c))
                {
                    Flush(word, tokens, ref accent);
                    continue;
                }
                if (word.Length > 0)
                {
                    char previous = name[i - 1];
                    bool letterDigit = char.IsDigit(c) != char.IsDigit(previous);
                    bool lowerUpper = char.IsUpper(c) && char.IsLower(previous);
                    // "UMAFemale": the last capital of a run starts the next word.
                    bool upperRunEnds = char.IsUpper(c) && char.IsUpper(previous) && i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (letterDigit || lowerUpper || upperRunEnds) Flush(word, tokens, ref accent);
                }
                word.Append(char.ToLowerInvariant(c));
            }
            Flush(word, tokens, ref accent);
            return tokens;
        }

        /// <inheritdoc cref="Tokens(string, out bool)"/>
        public static List<string> Tokens(string name)
        {
            return Tokens(name, out _);
        }

        private static void Flush(StringBuilder word, List<string> tokens, ref bool accent)
        {
            if (word.Length == 0) return;
            string token = word.ToString();
            word.Length = 0;
            if (AccentWords.Contains(token))
            {
                accent = true;
                return;
            }
            if (token.Length > 3 && token[token.Length - 1] == 's' && token[token.Length - 2] != 's')
            {
                token = token.Substring(0, token.Length - 1);
            }
            if (NoiseWords.Contains(token)) return;
            tokens.Add(token);
        }

        /// <summary>
        /// How much each word tells slots apart: a word that every slot name has ("f", "poor") weighs almost
        /// nothing, a word only one slot has ("shawl") weighs most. A word no slot has gets the highest
        /// weight, so an overlay named for something else ("Hair ...") does not match on the shared prefix.
        /// </summary>
        public sealed class WordWeights
        {
            private const float Floor = 0.1f;
            private readonly Dictionary<string, int> slotCount = new Dictionary<string, int>(StringComparer.Ordinal);
            private int slots;

            public WordWeights(IEnumerable<List<string>> slotTokens)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (List<string> tokens in slotTokens)
                {
                    slots++;
                    seen.Clear();
                    foreach (string token in tokens)
                    {
                        if (!seen.Add(token)) continue;
                        slotCount.TryGetValue(token, out int count);
                        slotCount[token] = count + 1;
                    }
                }
            }

            public float Weight(string token)
            {
                slotCount.TryGetValue(token, out int count);
                return Floor + (float)Math.Log((slots + 1.0) / (count + 1.0));
            }
        }

        /// <summary>
        /// How well an overlay name fits a slot name, 0 to 1. Half of it is how much of the two names is
        /// shared, half is how much of the slot's name the overlay repeats, so "Shirt Blue" still fits the
        /// slot "Shirt". The same words in another order, or written together, score 1.
        /// </summary>
        public static float Score(List<string> slotTokens, List<string> overlayTokens, WordWeights weights)
        {
            if (slotTokens == null || overlayTokens == null || slotTokens.Count == 0 || overlayTokens.Count == 0) return 0f;
            if (string.Concat(slotTokens) == string.Concat(overlayTokens)) return 1f;

            var remaining = new List<string>(overlayTokens);
            float common = 0f, slotTotal = 0f, overlayTotal = 0f;
            foreach (string token in overlayTokens) overlayTotal += weights.Weight(token);
            foreach (string token in slotTokens)
            {
                float weight = weights.Weight(token);
                slotTotal += weight;
                if (remaining.Remove(token)) common += weight;
            }
            if (common <= 0f) return 0f;
            float shared = common / (slotTotal + overlayTotal - common);
            float slotCovered = common / slotTotal;
            return 0.5f * shared + 0.5f * slotCovered;
        }

        /// <summary>
        /// The body a name was made for: a word such as Female or Male anywhere, or a leading "F" or "M"
        /// ("F_Poor 1 Top"). Unknown when the name says neither, or both.
        /// </summary>
        public static RecipeBuilderGender GuessGender(string name)
        {
            List<string> tokens = Tokens(name);
            bool female = false, male = false;
            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (FemaleWords.Contains(token) || (i == 0 && token == "f")) female = true;
                if (MaleWords.Contains(token) || (i == 0 && token == "m")) male = true;
            }
            if (female == male) return RecipeBuilderGender.Unknown;
            return female ? RecipeBuilderGender.Female : RecipeBuilderGender.Male;
        }

        /// <summary>
        /// The wardrobe slot a name suggests ("F_Poor 1 Gloves" gives Hands), or "None". The last word that
        /// names a piece of clothing decides, as in "Armor Boots"; two words that name one piece together
        /// ("Upper Lower", "Lower Body") count as that piece. "Upper" and "Lower" by themselves count only as
        /// the last word. A name that says "Accessory" and names no piece gives Accessory. Only a wardrobe
        /// slot in <paramref name="available"/> is returned; with no list, any is.
        /// </summary>
        public static string GuessWardrobeSlot(string name, IList<string> available = null)
        {
            List<string> tokens = Tokens(name);
            for (int i = tokens.Count - 1; i >= 0; i--)
            {
                string found = i > 0 ? WardrobeSlotForWord(tokens[i - 1] + tokens[i]) : null;
                if (found == null && (i == tokens.Count - 1 || !LastWordOnly.Contains(tokens[i]))) found = WardrobeSlotForWord(tokens[i]);
                if (found == null) continue;
                string match = FindIgnoreCase(available, found);
                if (match != null) return match;
            }
            if (tokens.Contains(AccessoryWord))
            {
                string match = FindIgnoreCase(available, AccessorySlot);
                if (match != null) return match;
            }
            return "None";
        }

        private static string WardrobeSlotForWord(string word)
        {
            foreach (KeyValuePair<string, string[]> entry in WardrobeWords)
            {
                if (Array.IndexOf(entry.Value, word) >= 0) return entry.Key;
            }
            return null;
        }

        private static string FindIgnoreCase(IList<string> list, string value)
        {
            if (list == null) return value;
            foreach (string item in list)
            {
                if (string.Equals(item, value, StringComparison.OrdinalIgnoreCase)) return item;
            }
            return null;
        }

        /// <summary>
        /// A short name for each race, for a list with little room: the first letter of each word and the
        /// race's number ("HumanMale" gives HM, "HumanMale2" HM2, "Human Male 3.0" and "ElfMale30" HM3 and
        /// EM3, "HumanMaleDCS" HMDCS). A name of one word keeps its first three letters ("Orc"). Races that
        /// would get the same short name take more letters of their first word ("SpriteFemale30" and
        /// "SylvanFemale30" give SpF3 and SyF3); one that still clashes keeps its whole name.
        /// </summary>
        public static Dictionary<string, string> RaceAbbreviations(IEnumerable<string> raceNames)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var pending = new List<string>();
            if (raceNames != null)
            {
                foreach (string name in raceNames)
                {
                    if (!string.IsNullOrEmpty(name) && !pending.Contains(name)) pending.Add(name);
                }
            }
            for (int letters = 1; letters <= 3 && pending.Count > 0; letters++)
            {
                var shortNames = new List<string>();
                foreach (string name in pending) shortNames.Add(AbbreviateRace(name, letters));
                var clashing = new List<string>();
                for (int i = 0; i < pending.Count; i++)
                {
                    string candidate = shortNames[i];
                    bool unique = shortNames.IndexOf(candidate) == i && shortNames.LastIndexOf(candidate) == i && !result.ContainsValue(candidate);
                    if (unique) result[pending[i]] = candidate;
                    else clashing.Add(pending[i]);
                }
                pending = clashing;
            }
            foreach (string name in pending) result[name] = name;
            return result;
        }

        // The words of a race name with their capitals kept: split like Tokens, digits (and a point between
        // digits) as one word.
        private static List<string> RaceWords(string name)
        {
            var words = new List<string>();
            var word = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool pointInNumber = c == '.' && word.Length > 0 && char.IsDigit(name[i - 1]) && i + 1 < name.Length && char.IsDigit(name[i + 1]);
                if (!char.IsLetterOrDigit(c) && !pointInNumber)
                {
                    if (word.Length > 0) { words.Add(word.ToString()); word.Length = 0; }
                    continue;
                }
                if (word.Length > 0 && !pointInNumber)
                {
                    char previous = name[i - 1];
                    bool previousNumber = char.IsDigit(previous) || previous == '.';
                    bool letterDigit = char.IsDigit(c) != previousNumber;
                    bool lowerUpper = char.IsUpper(c) && char.IsLower(previous);
                    bool upperRunEnds = char.IsUpper(c) && char.IsUpper(previous) && i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (letterDigit || lowerUpper || upperRunEnds) { words.Add(word.ToString()); word.Length = 0; }
                }
                word.Append(c);
            }
            if (word.Length > 0) words.Add(word.ToString());
            return words;
        }

        private static string AbbreviateRace(string name, int firstWordLetters)
        {
            List<string> words = RaceWords(name);
            int letterWords = 0;
            foreach (string word in words) if (char.IsLetter(word[0])) letterWords++;
            // One word: its first letters say more than one letter would.
            if (letterWords == 1) firstWordLetters = Math.Max(firstWordLetters, 3);

            var sb = new StringBuilder();
            bool first = true;
            foreach (string word in words)
            {
                if (char.IsDigit(word[0]))
                {
                    // "3.0" and "30" are both 3: the races are named for a version.
                    int point = word.IndexOf('.');
                    string number = point >= 0 && word.Substring(point + 1).Trim('0').Length == 0 ? word.Substring(0, point) : word.Replace(".", string.Empty);
                    if (point < 0 && number.Length == 2 && number[1] == '0') number = number.Substring(0, 1);
                    sb.Append(number);
                    continue;
                }
                bool allCapitals = word.Length > 1;
                foreach (char c in word) if (!char.IsUpper(c)) { allCapitals = false; break; }
                if (allCapitals)
                {
                    sb.Append(word);
                }
                else
                {
                    int take = first ? Math.Min(firstWordLetters, word.Length) : 1;
                    sb.Append(char.ToUpperInvariant(word[0]));
                    if (take > 1) sb.Append(word.Substring(1, take - 1).ToLowerInvariant());
                }
                first = false;
            }
            return sb.Length > 0 ? sb.ToString() : name;
        }

        /// <summary>
        /// A recipe name for a slot: the slot's name without a trailing "Slot", plus "_Recipe"
        /// ("F_Poor 1 Top_Slot" gives "F_Poor 1 Top_Recipe").
        /// </summary>
        public static string RecipeName(string slotName)
        {
            return DisplayName(slotName) + "_Recipe";
        }

        /// <summary>The slot's name without a trailing "Slot" and the separators before it.</summary>
        public static string DisplayName(string slotName)
        {
            string name = (slotName ?? string.Empty).Trim();
            if (name.EndsWith("slot", StringComparison.OrdinalIgnoreCase) && name.Length > 4)
            {
                name = name.Substring(0, name.Length - 4);
            }
            name = name.TrimEnd(' ', '_', '-', '.');
            return name.Length > 0 ? name : "Recipe";
        }
    }
}
