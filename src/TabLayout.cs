using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommonAPI.Systems;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace OreEnrichment
{
    // This mod's tabs show only where they have something: in the replicator once one of their recipes is unlocked, in the
    // item filter (GenesisBook adds a button per tab there) only when they hold items. Later tabs close up the gaps.
    public static class TabLayout
    {
        internal static Func<IEnumerable<int>> Own = () => new int[0];
        static readonly FieldInfo showDropOnlyField = AccessTools.Field(typeof(UILootFilter), "showDropOnly");
        static readonly FieldInfo repCurrentTypeField = AccessTools.Field(typeof(UIReplicatorWindow), "currentType");
        static readonly MethodInfo repOnTypeClickMethod = AccessTools.Method(typeof(UIReplicatorWindow), "OnTypeButtonClick");
        static readonly FieldInfo instantItemSwitch = AccessTools.Field(typeof(UIReplicatorWindow), "instantItemSwitch");
        static readonly ConditionalWeakTable<UIReplicatorWindow, RectTransform[]> astralOrder =
            new ConditionalWeakTable<UIReplicatorWindow, RectTransform[]>();

        // Slot of a visible tab once the hidden tabs before it are taken out.
        public static int Slot(int index, ICollection<int> hidden) => index - hidden.Count(h => h < index);

        static void Arrange(IEnumerable<UITabButton> buttons, HashSet<int> hidden, Func<int, Vector2> at)
        {
            foreach (var b in buttons)
            {
                bool show = !hidden.Contains(b.tabIndex);
                if (!show) b.gameObject.SetActive(false);
                ((RectTransform)b.transform).anchoredPosition = at(Slot(b.tabIndex, hidden));
            }
        }

        static HashSet<int> itemless;

        [HarmonyPostfix, HarmonyPatch(typeof(UILootFilter), "RefreshWindow")]
        [HarmonyAfter("org.LoShin.GenesisBook", "aaa.bug.dsp.gbcompat")]
        static void LootFilter(UILootFilter __instance)
        {
            try
            {
                if (showDropOnlyField != null && (bool)showDropOnlyField.GetValue(__instance)) return;
                var buttons = __instance.filterTrans.GetComponentsInChildren<UITabButton>(true);
                if (buttons.Length == 0) return;
                if (itemless == null)
                {
                    var used = new HashSet<int>(LDB.items.dataArray.Where(i => i != null && i.GridIndex >= 1101).Select(i => i.GridIndex / 1000));
                    itemless = new HashSet<int>(Own().Where(t => t > 0 && !used.Contains(t)));
                }
                // GenesisBook's places: x = slot * 70 - 54, the enemy drop button in the slot after the last tab.
                Arrange(buttons, itemless, slot => new Vector2(slot * 70 - 54, -72f));
                int last = buttons.Where(b => !itemless.Contains(b.tabIndex)).Select(b => Slot(b.tabIndex, itemless)).DefaultIfEmpty(2).Max();
                __instance.typeButton3.transform.localPosition = new Vector3((last + 1) * 70 - 54, -40f, 0f);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Item filter tabs left as they are: " + e.Message); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UIReplicatorWindow), "_OnOpen")]
        [HarmonyAfter("dsp.common-api.CommonAPI", Plugin.AstralGuid)]
        static void Replicator(UIReplicatorWindow __instance)
        {
            try
            {
                var buttons = __instance.GetComponentsInChildren<UITabButton>(true);
                if (buttons.Length == 0) return;
                var history = GameMain.history;
                if (history == null) return;
                var own = new HashSet<int>(Own().Where(t => t > 0));
                var open = new HashSet<int>(LDB.recipes.dataArray.Where(r => r != null && r.GridIndex >= 1101 && history.RecipeUnlocked(r.ID)).Select(r => r.GridIndex / 1000));
                var hidden = new HashSet<int>(own.Where(t => !open.Contains(t)));
                // Only toggle visibility of our own tabs so other mods' intentionally hidden tabs stay hidden.
                foreach (var b in buttons)
                {
                    if (own.Contains(b.tabIndex) && !hidden.Contains(b.tabIndex)) b.gameObject.SetActive(true);
                    else if (!own.Contains(b.tabIndex) && !b.gameObject.activeSelf) hidden.Add(b.tabIndex);
                }
                if (Plugin.AstralActive)
                {
                    foreach (var b in buttons)
                        if (hidden.Contains(b.tabIndex)) b.gameObject.SetActive(false);
                    ArrangeAstral(__instance, buttons);
                }
                else
                {
                    Arrange(buttons, hidden, slot => new Vector2(70 * slot - 95, 50f));
                    MoveSwitch(__instance);
                }
                if (repCurrentTypeField != null && repOnTypeClickMethod != null && hidden.Contains((int)repCurrentTypeField.GetValue(__instance)))
                    repOnTypeClickMethod.Invoke(__instance, new object[] { 1 });
            }
            catch (Exception e) { Plugin.Log.LogWarning("Replicator tabs left as they are: " + e.Message); }
        }

        static readonly FieldInfo[] sandboxRow = new[] { "batchSwitch", "sandboxAddUsefulItemButton", "sandboxClearPackageButton" }
            .Select(n => AccessTools.Field(typeof(UIReplicatorWindow), n)).Where(f => f != null).ToArray();

        // In sandbox the game's free items switch sits at the right end of the tab row, where this mod's tabs now reach:
        // move it, with any sandbox control sharing its row, into the empty header band beside the queue caption.
        static void MoveSwitch(UIReplicatorWindow window)
        {
            var toggle = (instantItemSwitch?.GetValue(window) as Component)?.transform as RectTransform;
            var frame = window.windowRect;
            if (toggle == null || frame == null || !toggle.gameObject.activeSelf) return;
            var parent = toggle.parent;
            // The label is the switch's child: centre everything it shows.
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var r in toggle.GetComponentsInChildren<RectTransform>())
                foreach (var corner in new[] { new Vector3(r.rect.xMin, r.rect.yMin), new Vector3(r.rect.xMax, r.rect.yMax) })
                {
                    var q = parent.InverseTransformPoint(r.TransformPoint(corner));
                    xMin = Math.Min(xMin, q.x); xMax = Math.Max(xMax, q.x);
                    yMin = Math.Min(yMin, q.y); yMax = Math.Max(yMax, q.y);
                }
            // Label starts just right of the "Replication queue" caption, centred on its line.
            var target = parent.InverseTransformPoint(frame.TransformPoint(new Vector3(frame.rect.xMin + 210f, frame.rect.yMax - 57f)));
            // Share the line of DSPCompleteReplicatorQueue's button when it is there.
            if (window.transform.Find("panel-bg/DSPCompleteReplicatorQueueButton") is RectTransform queue && queue.gameObject.activeSelf)
                target.y = parent.InverseTransformPoint(queue.TransformPoint(queue.rect.center)).y;
            var delta = new Vector3(target.x - xMin, target.y - (yMin + yMax) / 2f, 0f);
            if (delta.sqrMagnitude < 0.01f) return;
            float row = parent.InverseTransformPoint(toggle.position).y;
            foreach (var field in sandboxRow)
                if ((field.GetValue(window) as Component)?.transform is RectTransform other && other.parent == parent &&
                    Math.Abs(parent.InverseTransformPoint(other.position).y - row) < 30f)
                    other.localPosition += delta;
            toggle.localPosition += delta;
        }

        static void ArrangeAstral(UIReplicatorWindow window, UITabButton[] buttons)
        {
            var first = window.typeButton1?.GetComponent<RectTransform>();
            var second = window.typeButton2?.GetComponent<RectTransform>();
            var instant = instantItemSwitch?.GetValue(window) as Component;
            var mover = instant?.transform.parent.Find("JOSE mover") as RectTransform;
            var grid = window.recipeBg?.rectTransform;
            if (first == null || grid == null) return;

            var parent = first.parent;
            var order = astralOrder.GetValue(window, _ => buttons.Select(b => b.GetComponent<RectTransform>())
                .Concat(new[] { first, second }).Where(r => r != null).Distinct()
                .OrderBy(r => parent.InverseTransformPoint(r.TransformPoint(r.rect.center)).x).ToArray());
            var tabs = order.Where(r => r != null && r.gameObject.activeSelf).ToArray();
            if (tabs.Length == 0) return;

            var leftTop = parent.InverseTransformPoint(grid.TransformPoint(new Vector3(grid.rect.xMin, grid.rect.yMax)));
            var rightTop = parent.InverseTransformPoint(grid.TransformPoint(new Vector3(grid.rect.xMax, grid.rect.yMax)));
            float left = leftTop.x, right = rightTop.x;
            if (mover != null && mover.gameObject.activeSelf)
            {
                // In sandbox the game's own switch needs the space directly above Move items.
                var home = moverHomes.GetValue(mover, m => new MoverHome { Position = m.anchoredPosition });
                if (instant.gameObject.activeSelf) mover.anchoredPosition = home.Position;
                else
                {
                    var edge = mover.TransformPoint(new Vector3(mover.rect.xMax, mover.rect.center.y));
                    mover.position += parent.TransformPoint(new Vector3(right, leftTop.y + 48f)) - edge;
                }
                right = Math.Min(right, parent.InverseTransformPoint(mover.TransformPoint(new Vector3(mover.rect.xMin, 0f))).x - 8f);
            }
            int columns = (tabs.Length + 1) / 2;
            if (right - left < columns * 40f) return;
            var labels = tabs.Select(t => t.GetComponentsInChildren<Text>(true)).ToArray();
            var widths = new float[columns];
            for (int i = 0; i < tabs.Length; i++)
                foreach (var label in labels[i])
                {
                    label.resizeTextForBestFit = false;
                    label.fontSize = 14;
                    label.horizontalOverflow = HorizontalWrapMode.Wrap;
                    widths[i % columns] = Math.Max(widths[i % columns], label.preferredWidth);
                }
            FitColumns(widths, right - left);

            // Both rows share edges. Keep the queue, recipe grid and its pointer coordinates intact.
            float x = left;
            for (int i = 0; i < tabs.Length; i++)
            {
                if (i == columns) x = left;
                var tab = tabs[i];
                float width = widths[i % columns];
                tab.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                tab.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 38f);
                var target = new Vector3(x + width * 0.5f, leftTop.y + (i < columns && tabs.Length > 1 ? 69f : 27f));
                tab.position += parent.TransformPoint(target) - tab.TransformPoint(tab.rect.center);
                x += width + Gap;

                var icon = tab.GetComponent<UITabButton>()?.icon;
                if (icon == null)
                    icon = tab.GetComponentsInChildren<Image>(true).FirstOrDefault(img => img.transform != tab &&
                        img.name.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0);
                StyleFrame(tab, icon);
                float size = Math.Min(32f, width * 0.38f);
                float inset = icon == null ? 4f : size + 7f;
                if (icon != null)
                {
                    icon.preserveAspect = true;
                    PlaceTabContent(tab, icon.rectTransform, new Vector2(size, size), 4f + size / 2f - width / 2f, 0f);
                }
                foreach (var label in labels[i])
                {
                    label.alignment = TextAnchor.MiddleLeft;
                    label.resizeTextForBestFit = true;
                    label.resizeTextMinSize = 10;
                    label.resizeTextMaxSize = 14;
                    // Leave the upper right corner free for BasicModPack's craftable marker.
                    PlaceTabContent(tab, label.rectTransform, new Vector2(width - inset - 5f, 20f), (inset - 5f) / 2f, -3f);
                }
            }
        }

        const float Gap = 4f;
        sealed class MoverHome { internal Vector2 Position; }
        static readonly ConditionalWeakTable<RectTransform, MoverHome> moverHomes = new ConditionalWeakTable<RectTransform, MoverHome>();

        // Share spare space between columns, giving longer translated names more of the width.
        public static void FitColumns(float[] widths, float available)
        {
            if (widths.Length == 0) return;
            float room = available - Gap * (widths.Length - 1);
            float floor = Math.Min(82f, room / widths.Length);
            float extra = Math.Max(0f, room - floor * widths.Length);
            for (int i = 0; i < widths.Length; i++)
                widths[i] = Math.Max(0f, Math.Min(96f, widths[i]) + 44f - floor);
            float wanted = widths.Sum();
            float share = wanted > extra ? extra / wanted : 1f;
            float common = Math.Min(98f, floor + Math.Max(0f, extra - wanted) / widths.Length);
            for (int i = 0; i < widths.Length; i++) widths[i] = common + share * widths[i];
        }

        const float StaticOpacity = 0.30f * 0.5f;
        static Sprite frameSprite, fillSprite;

        // Keep the bevel corners transparent on both layers, including the sliced edge strips.
        public static float TabPixelAlpha(int edge, bool outline) =>
            outline ? (edge == 0 ? 1f : 0f) : (edge > 0 ? 0.24f : 0f);

        // A shared sliced trim keeps the border one pixel wide even on longer tabs.
        static Sprite CreateTabSprite(bool outline)
        {
            const int n = 12;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int dx = Math.Min(x, n - 1 - x), dy = Math.Min(y, n - 1 - y);
                    int edge = Math.Min(Math.Min(dx, dy), dx + dy - 3);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, TabPixelAlpha(edge, outline)));
                }
            texture.Apply(false, false);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(5f, 5f, 5f, 5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        static void SetStaticFill(Image frame, Color tint)
        {
            const string name = "BUG tab fill";
            var fill = frame.transform.Find(name)?.GetComponent<Image>();
            if (fill == null)
            {
                var layer = new GameObject(name, typeof(RectTransform), typeof(Image));
                layer.transform.SetParent(frame.transform, false);
                layer.transform.SetAsFirstSibling();
                fill = layer.GetComponent<Image>();
                fill.raycastTarget = false;
                fill.material = frame.material;
                var rect = fill.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            if (fillSprite == null) fillSprite = CreateTabSprite(false);
            fill.sprite = fillSprite;
            fill.type = Image.Type.Sliced;
            fill.color = tint;
        }

        static void StyleFrame(RectTransform tab, Image icon)
        {
            var button = tab.GetComponent<UIButton>() ?? tab.GetComponent<UITabButton>()?.button;
            if (button == null) return;
            // Reuse the button's own highlighted state and hover handling. Never resize its hit area on hover.
            var transitions = button.transitions ?? new UIButton.Transition[0];
            var skin = transitions.FirstOrDefault(t => t?.target is Image img && img != icon &&
                (img.transform == tab || img.rectTransform.rect.width >= 48f || img.sprite == frameSprite && frameSprite != null));
            var frame = skin?.target as Image ?? tab.GetComponent<Image>();
            if (frame == null || frame == icon)
            {
                var background = new GameObject("BUG tab frame", typeof(RectTransform), typeof(Image));
                background.transform.SetParent(tab, false);
                background.transform.SetAsFirstSibling();
                frame = background.GetComponent<Image>();
                frame.raycastTarget = false;
            }
            if (skin == null)
            {
                skin = new UIButton.Transition { target = frame };
                button.transitions = transitions.Concat(new[] { skin }).ToArray();
            }
            if (frame.transform.parent == tab)
            {
                var rt = frame.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            else if (frame.transform != tab)
                PlaceTabContent(tab, frame.rectTransform, tab.rect.size, 0f, 0f);
            var idle = new Color(0.38f, 0.66f, 0.82f, StaticOpacity);
            SetStaticFill(frame, idle);
            // Only the hollow outline receives UIButton transitions. The default UI material avoids additive glow.
            if (frameSprite == null) frameSprite = CreateTabSprite(true);
            frame.material = null;
            frame.sprite = frameSprite;
            frame.type = Image.Type.Sliced;
            frame.preserveAspect = false;
            frame.fillCenter = false;
            skin.normalColor = idle;
            skin.mouseoverColor = new Color(0.39f, 0.75f, 0.89f, 0.48f);
            skin.pressedColor = skin.highlightColorOverride = new Color(0.34f, 0.84f, 0.94f, 0.85f);
            // Both vanilla and CommonAPI make the selected button non-interactable.
            // UIButton resets disabled targets before interpolation on every update.
            skin.disabledColor = skin.highlightColorOverride;
            skin.mouseoverSize = skin.pressedSize = skin.highlightSizeMultiplier = 1f;
            skin.alphaOnly = false;
            skin.damp = 0.35f;
            frame.transform.localScale = Vector3.one;
            frame.color = button.highlighted ? skin.highlightColorOverride : skin.normalColor;
            button.updating = true;
        }

        static void PlaceTabContent(RectTransform tab, RectTransform child, Vector2 size, float x, float y)
        {
            child.anchorMin = child.anchorMax = child.pivot = new Vector2(0.5f, 0.5f);
            child.localScale = Vector3.one;
            child.sizeDelta = size;
            child.position = tab.TransformPoint(new Vector3(tab.rect.center.x + x, tab.rect.center.y + y));
        }
    }
}
