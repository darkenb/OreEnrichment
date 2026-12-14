using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace OreEnrichment
{
    // A catalysed copy of every other recipe the loaded game has, vanilla or modded: three batches of the inputs and one
    // catalyst give four batches of the products. The copy runs in the same building as its original. Buildings that have
    // a gold or silver copy get none, and neither does a copy that could run on its own products with nothing from outside.
    public static class Catalysis
    {
        public const int IdBase = 10000, MaxSourceId = 1999;  // copy id = IdBase + original id; the game's icon table ends at 12000
        public static int TechBase => Plugin.AstralActive ? 1831 : 1975;
        public const int Batches = 3, Gain = 4, CellsPerTab = 14 * 7;  // tabs: Plugin.catalysisTabs
        public static readonly int[] Catalysts = { 1114, 1120, 1123, 1124, 1127 };  // refined oil, hydrogen, graphene, carbon nanotube, strange matter

        static readonly string[] TechNames = { "Catalysis I", "Catalysis II", "Catalysis III", "Catalysis IV", "Catalysis V" };
        static readonly Dictionary<int, RecipeProto> sources = new Dictionary<int, RecipeProto>();  // original id -> original
        static readonly Dictionary<int, Sprite> icons = new Dictionary<int, Sprite>();

        // inputs x3 plus one catalyst, outputs x4
        public static void Scale(int[] items, int[] counts, int[] resultCounts, int catalyst, out int[] items2, out int[] counts2, out int[] resultCounts2)
        {
            items2 = new int[items.Length + 1];
            counts2 = new int[items.Length + 1];
            for (int i = 0; i < items.Length; i++) { items2[i] = items[i]; counts2[i] = counts[i] * Batches; }
            items2[items.Length] = catalyst;
            counts2[items.Length] = 1;
            resultCounts2 = new int[resultCounts.Length];
            for (int i = 0; i < resultCounts.Length; i++) resultCounts2[i] = resultCounts[i] * Gain;
        }

        // Items made by the recipes that can all keep running with nothing from outside: the largest set of recipes whose
        // every input is a product of the set. A copy is a free source of products only if its inputs, the catalyst too,
        // all come from there; any other loop it closes still eats ore. recipes: (inputs, products).
        public static HashSet<int> SelfSustaining(IEnumerable<KeyValuePair<int[], int[]>> recipes)
        {
            var live = new List<KeyValuePair<int[], int[]>>();
            foreach (var r in recipes) if (r.Key != null && r.Key.Length > 0 && r.Value != null) live.Add(r);
            while (true)
            {
                var made = new HashSet<int>();
                foreach (var r in live) foreach (int o in r.Value) made.Add(o);
                int before = live.Count;
                live.RemoveAll(r => Array.Exists(r.Key, i => !made.Contains(i)));
                if (live.Count == before) return made;
            }
        }

        // Catalyst stages to try: the recipe's own stage, then simpler ones, then harder ones.
        public static IEnumerable<int> CatalystOrder(int stage)
        {
            for (int k = stage; k >= 0; k--) yield return k;
            for (int k = stage + 1; k < Catalysts.Length; k++) yield return k;
        }

        // True when something made (directly or through any chain of recipes) from `from` is one of `targets`.
        public static bool Reaches(Dictionary<int, HashSet<int>> makes, IEnumerable<int> from, ICollection<int> targets)
        {
            var seen = new HashSet<int>();
            var todo = new Stack<int>(from);
            while (todo.Count > 0)
            {
                int item = todo.Pop();
                if (!seen.Add(item)) continue;
                if (targets.Contains(item)) return true;
                if (makes.TryGetValue(item, out var next)) foreach (int n in next) todo.Push(n);
            }
            return false;
        }

        // Stage 0-4 from how deep in the tech tree the recipe's research sits, in fifths of the deepest recipe research.
        // Matrix kinds would not do: content mods use their own matrices, in their own combinations.
        public static int Stage(int depth, int deepest) => Math.Max(0, Math.Min(Catalysts.Length - 1, depth * Catalysts.Length / (deepest + 1)));

        // ---- Icons ----
        // The game draws grid icons from one atlas of 625 cells, sized in its shaders, and GenesisBook nearly fills it.
        // So a copy never takes a cell: while the atlas is built it carries its original's picture (same cell), and
        // the flask badge is laid over the cell as a separate image. Outside the grids (tooltip, building window) the
        // copy shows a picture with the badge drawn in.

        internal static Sprite IconFor(int sourceId)
        {
            if (icons.TryGetValue(sourceId, out var sprite)) return sprite;
            sources.TryGetValue(sourceId, out var source);
            return icons[sourceId] = source?.iconSprite ?? LDB.items.Select(source?.Results[0] ?? 0)?.iconSprite;
        }

        // Recipes drawn as another picture with a badge: the catalysed copies here, the gold and silver recipes (Precious).
        static readonly Dictionary<int, string> badgeOf = new Dictionary<int, string>();
        static readonly List<KeyValuePair<RecipeProto, Func<Sprite>>> marked = new List<KeyValuePair<RecipeProto, Func<Sprite>>>();
        static readonly Dictionary<int, Sprite> badged = new Dictionary<int, Sprite>();

        internal static void Mark(RecipeProto r, Func<Sprite> picture, string badge)
        {
            if (r == null) return;
            bool exists = badgeOf.ContainsKey(r.ID);
            badgeOf[r.ID] = badge;
            var entry = new KeyValuePair<RecipeProto, Func<Sprite>>(r, picture);
            if (exists)
            {
                for (int i = 0; i < marked.Count; i++)
                {
                    if (marked[i].Key.ID == r.ID) { marked[i] = entry; return; }
                }
            }
            marked.Add(entry);
        }

        static void SetSprites(bool withBadge)
        {
            foreach (var kv in marked)
            {
                var r = kv.Key;
                var sprite = kv.Value();
                if (withBadge && sprite != null)
                {
                    if (!badged.TryGetValue(r.ID, out var b)) badged[r.ID] = b = Plugin.Badged(sprite, badgeOf[r.ID]);
                    sprite = b;
                }
                Traverse.Create(r).Field("_iconSprite").SetValue(sprite);
            }
        }

        // If another mod still pushes DSP's 625-cell IconSet atlas past capacity, point any blank recipe
        // entry to its primary product's atlas cell so replicator queues and pickers never render empty slots.
        internal static int FillMissingRecipeIcons(uint[] recipeIdx, uint[] itemIdx, uint[] signalIdx, RecipeProto[] allRecipes, out bool signalChanged)
        {
            signalChanged = false;
            if (recipeIdx == null || itemIdx == null || allRecipes == null) return 0;
            int repaired = 0;
            for (int i = 0; i < allRecipes.Length; i++)
            {
                var r = allRecipes[i];
                if (r == null || r.ID <= 0 || r.ID >= recipeIdx.Length || recipeIdx[r.ID] != 0u) continue;
                if (r.Results == null || r.Results.Length == 0) continue;
                int outId = r.Results[0];
                if (outId <= 0 || outId >= itemIdx.Length) continue;
                uint fallback = itemIdx[outId];
                if (fallback == 0u) continue;
                recipeIdx[r.ID] = fallback;
                repaired++;
                int sigId = r.ID + 20000;
                if (signalIdx != null && sigId >= 0 && sigId < signalIdx.Length && signalIdx[sigId] == 0u)
                {
                    signalIdx[sigId] = fallback;
                    signalChanged = true;
                }
            }
            return repaired;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(IconSet), nameof(IconSet.Create))]
        static void BeforeAtlas() => SetSprites(false);

        [HarmonyPostfix, HarmonyPatch(typeof(IconSet), nameof(IconSet.Create))]
        static void AfterAtlas(IconSet __instance)
        {
            try
            {
                if (__instance != null && __instance.loaded)
                {
                    int repaired = FillMissingRecipeIcons(__instance.recipeIconIndex, __instance.itemIconIndex, __instance.signalIconIndex, LDB.recipes?.dataArray, out bool signalChanged);
                    if (repaired > 0)
                    {
                        __instance.recipeIconIndexBuffer?.SetData(__instance.recipeIconIndex);
                        if (signalChanged) __instance.signalIconIndexBuffer?.SetData(__instance.signalIconIndex);
                        Plugin.Log?.LogInfo("Assigned product fallback atlas icons for " + repaired + " overflowed recipe(s).");
                    }
                }
            }
            catch (Exception e) { Plugin.Log?.LogWarning("Recipe icon atlas fallback failed: " + e.Message); }

            try { SetSprites(true); }
            catch (Exception e) { Plugin.Log?.LogWarning("Badged recipes keep plain pictures: " + e.Message); }
        }

        static readonly Dictionary<RectTransform, List<Image>> overlays = new Dictionary<RectTransform, List<Image>>();

        static Image NewBadgeImage(RectTransform grid)
        {
            var img = new GameObject("catalysis-badge", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(grid, false);
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0f, 1f);
            img.rectTransform.sizeDelta = new Vector2(40f, 40f);
            img.raycastTarget = false;
            return img;
        }

        // One badge image per shown copy, placed by the recipe's own grid cell (46 wide, icons inset by 3).
        static void DrawBadges(RectTransform grid, RecipeProto[] shown)
        {
            if (grid == null || shown == null) return;
            if (!overlays.TryGetValue(grid, out var pool))
            {
                var dead = new List<RectTransform>();
                foreach (var k in overlays.Keys) if (k == null) dead.Add(k);
                foreach (var k in dead) overlays.Remove(k);
                overlays[grid] = pool = new List<Image>();
            }
            int used = 0;
            foreach (var p in shown)
            {
                if (p == null || !badgeOf.TryGetValue(p.ID, out string badge)) continue;
                if (used == pool.Count) pool.Add(NewBadgeImage(grid));
                else if (pool[used] == null) pool[used] = NewBadgeImage(grid);
                int col = p.GridIndex % 100 - 1, row = p.GridIndex % 1000 / 100 - 1;
                pool[used].sprite = Plugin.Icon(badge);
                pool[used].rectTransform.anchoredPosition = new Vector2(col * 46 + 3, -row * 46 - 3);
                if (!pool[used].gameObject.activeSelf) pool[used].gameObject.SetActive(true);
                used++;
            }
            for (int i = used; i < pool.Count; i++)
                if (pool[i] != null && pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIRecipePicker), "RefreshIcons")]
        static void PickerBadges(UIRecipePicker __instance, RecipeProto[] ___protoArray) => DrawBadges(__instance.iconImage?.rectTransform, ___protoArray);

        [HarmonyPostfix, HarmonyPatch(typeof(UIReplicatorWindow), "RefreshRecipeIcons")]
        static void ReplicatorBadges(UIReplicatorWindow __instance, RecipeProto[] ___recipeProtoArray) =>
            DrawBadges(Above(__instance.recipeBg?.rectTransform, __instance.recipeIcons?.transform), ___recipeProtoArray);

        static readonly Dictionary<RectTransform, RectTransform> layers = new Dictionary<RectTransform, RectTransform>();

        // The replicator draws its icons in a separate image after the cell background, so badges parented to the
        // background end up behind the items. They go into a layer right after the icon image, on the background's rect.
        static RectTransform Above(RectTransform bg, Transform icons)
        {
            if (bg == null || icons == null || icons.parent == null) return bg;
            if (!layers.TryGetValue(bg, out var layer) || layer == null)
            {
                layer = (RectTransform)new GameObject("catalysis-badges", typeof(RectTransform)).transform;
                layer.SetParent(icons.parent, false);
                layers[bg] = layer;
            }
            layer.SetSiblingIndex(icons.GetSiblingIndex() + 1);
            layer.localScale = Vector3.one;
            layer.localRotation = Quaternion.identity;
            if (bg.parent == layer.parent)
            {
                layer.anchorMin = bg.anchorMin; layer.anchorMax = bg.anchorMax; layer.pivot = bg.pivot;
                layer.sizeDelta = bg.sizeDelta; layer.anchoredPosition = bg.anchoredPosition;
            }
            else
            {
                layer.anchorMin = layer.anchorMax = new Vector2(0.5f, 0.5f);
                layer.pivot = bg.pivot;
                layer.sizeDelta = bg.rect.size;
                layer.position = bg.position;
            }
            var p = layer.localPosition;
            layer.localPosition = new Vector3(p.x, p.y, 0f);  // the UI camera is perspective: stay on the canvas plane
            return layer;
        }

        internal static void Generate(HashSet<int> skip, int[] tabs, float x0, float dx, float y)
        {
            var techDepth = new Dictionary<int, int>();
            int Depth(TechProto t)
            {
                if (t == null) return 0;
                if (techDepth.TryGetValue(t.ID, out int known)) return known;
                techDepth[t.ID] = 0;  // guards against a cycle
                int d = 0;
                foreach (int[] pres in new[] { t.PreTechs, t.PreTechsImplicit })
                    if (pres != null) foreach (int pre in pres) d = Math.Max(d, Depth(LDB.techs.Select(pre)) + 1);
                return techDepth[t.ID] = d;
            }
            var depth = new Dictionary<int, int>();  // recipe id -> depth of its earliest research
            int deepest = 0;
            foreach (var t in LDB.techs.dataArray)
            {
                if (t?.UnlockRecipes == null || t.UnlockRecipes.Length == 0 || t.page != 0) continue;
                int d = Depth(t);
                deepest = Math.Max(deepest, d);
                foreach (int id in t.UnlockRecipes) depth[id] = depth.TryGetValue(id, out int had) ? Math.Min(had, d) : d;
            }
            // A copy has the products of its original and one input more, so accepted copies never grow this set.
            var free = SelfSustaining(LDB.recipes.dataArray.Where(r => r?.Items != null).Select(r => new KeyValuePair<int[], int[]>(r.Items, r.Results)));

            var originals = new List<RecipeProto>();
            foreach (var r in LDB.recipes.dataArray)
            {
                if (r == null || skip.Contains(r.ID) || r.ID > MaxSourceId || r.GridIndex < 1101) continue;
                if (r.Items == null || r.Items.Length == 0 || r.Results == null || r.Results.Length == 0) continue;
                if (r.Items.Length + r.Results.Length + 1 > Precious.MaxIcons) continue;   // the catalyst would not show in recipe lists
                if (r.Type == ERecipeType.Fractionate || r.Type == ERecipeType.Exchange || r.Type == ERecipeType.PhotonStore || r.Type == ERecipeType.None) continue;
                bool building = false, unknown = false;
                foreach (int id in r.Results) { var item = LDB.items.Select(id); unknown |= item == null; building |= item != null && item.CanBuild; }
                if (unknown) continue;
                // Buildings: those without a gold or silver copy, listed in a replicator row, and not a one-item quick assembly.
                int row = r.GridIndex % 1000 / 100;
                if (building && (LDB.recipes.Exist(Precious.RuleBase + r.ID) || r.Items.Length < 2 || row < 1 || row > 8 || r.GridIndex % 100 == 0)) continue;
                originals.Add(r);
            }
            originals.Sort((a, b) => a.GridIndex != b.GridIndex ? a.GridIndex.CompareTo(b.GridIndex) : a.ID.CompareTo(b.ID));

            var unlocks = new List<int>[Catalysts.Length];
            for (int i = 0; i < unlocks.Length; i++) unlocks[i] = new List<int>();
            var copies = new List<RecipeProto>();
            int added = 0, loops = 0, noCatalyst = 0, noRoom = 0;
            foreach (var r in originals)
            {
                int stage = Stage(depth.TryGetValue(r.ID, out int d) ? d : 0, deepest), catalyst = 0;
                foreach (int k in CatalystOrder(stage))
                {
                    var item = LDB.items.Select(Catalysts[k]);
                    if (item == null || item.GridIndex <= 0 || Array.IndexOf(r.Items, item.ID) >= 0 || Array.IndexOf(r.Results, item.ID) >= 0) continue;
                    catalyst = item.ID;
                    stage = Math.Max(stage, k);   // a harder catalyst waits for its own stage
                    break;
                }
                if (catalyst == 0) { noCatalyst++; continue; }
                Scale(r.Items, r.ItemCounts, r.ResultCounts, catalyst, out int[] items, out int[] counts, out int[] resultCounts);
                if (Array.TrueForAll(items, free.Contains)) { loops++; continue; }
                if (LDB.recipes.Exist(IdBase + r.ID)) { noRoom++; continue; }
                if (added >= tabs.Length * CellsPerTab) { noRoom++; continue; }

                string product = LDB.items.Select(r.Results[0])?.name ?? "", catalystName = LDB.items.Select(catalyst).name;
                string name = (string.IsNullOrEmpty(r.name) ? product : r.name) + Lang.T(" (Catalysed)");
                var copy = new RecipeProto
                {
                    ID = IdBase + r.ID,
                    Name = name,
                    Description = Lang.F("{0} {1} from three batches of the inputs and 1 {2}. The normal recipe makes {3} from the same inputs.\nRuns in the same building as the normal recipe.",
                        resultCounts[0], product, catalystName, r.ResultCounts[0] * Batches),
                    Type = r.Type,
                    Handcraft = false,
                    Explicit = true,
                    TimeSpend = r.TimeSpend * Gain,  // the building keeps its pace per product
                    Items = items,
                    ItemCounts = counts,
                    Results = (int[])r.Results.Clone(),
                    ResultCounts = resultCounts,
                    GridIndex = tabs[added / CellsPerTab] * 1000 + (added % CellsPerTab / 14 + 1) * 100 + added % 14 + 1,
                    IconPath = Plugin.IconRoot + "cat/" + r.ID,
                    IconTag = "",
                    NonProductive = r.NonProductive,   // extra products stay barred where the game bars them
                };
                sources[r.ID] = r;
                copies.Add(copy);
                unlocks[stage].Add(copy.ID);
                added++;
            }

            var techs = new TechProto[Catalysts.Length];
            for (int i = 0; i < techs.Length; i++)
            {
                string catalystName = LDB.items.Select(Catalysts[i])?.name ?? "a catalyst";
                techs[i] = Plugin.NewTech(TechBase + i, Lang.T(TechNames[i]),
                    Lang.F("Catalysed copies of recipes: three batches of the inputs and one catalyst give four batches of the products, in the same building. This stage covers recipes of its research level and uses {0} where the recipe does not already contain it.", catalystName),
                    Plugin.IconRoot + "tab-cat", i == 0 ? 0 : techs[i - 1].ID, Plugin.TechUnlocking(Catalysts[i]), i + 1, unlocks[i].ToArray(), new Vector2(x0 + i * dx, y));
            }
            // Recipes first, unloaded: the techs' own load looks their recipes up, and a recipe's load looks its tech up.
            int first = Plugin.Append(LDB.recipes, copies);
            Plugin.Insert(techs);
            int noIcon = 0;
            for (int i = 0; i < copies.Count; i++)
            {
                copies[i].Preload(first + i);
                if (copies[i].iconSprite == null) noIcon++;
            }
            RecipeProto.InitRecipeItems();  // the game's per-recipe table, built before these existed
            foreach (var copy in copies)
            {
                int source = copy.ID - IdBase;
                Mark(copy, () => IconFor(source), "badge-cat");
            }
            Plugin.Log.LogInfo("Catalysed copies: " + added + " of " + originals.Count + " recipes (" + loops + " could run on their own products, " + noCatalyst + " have no free catalyst, " + noRoom
                + " no free id or cell); per stage " + unlocks[0].Count + "/" + unlocks[1].Count + "/" + unlocks[2].Count + "/" + unlocks[3].Count + "/" + unlocks[4].Count + "; " + noIcon + " copies without icon");
        }
    }
}
