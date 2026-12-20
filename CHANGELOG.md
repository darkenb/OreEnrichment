# Changelog

## 1.2.6

- Without Astral, sandbox mode: the game's free items switch moves to the empty header band above the replication queue, so the replicator tabs no longer run under it.

## 1.2.5

- Halve the opacity of Astral replicator tabs. Hover and selection now tint only the thin outline, with a softer cyan for the selected category.

## 1.2.4

- Give Astral replicator tabs larger icons beside their labels, shared column widths and a cyan selection border. Keep Move items separate from the sandbox switch.

## 1.2.3

- Show Astral replicator categories in two rows with full-width labels and a separate space for Move items.

## 1.2.2

- Reserve a separate research range with Astral and fit the replicator tabs beside Astral's Move items control.

## 1.2.1

- **Adapt (vanilla multi-output support)**: `PickNormal` now accepts multi-output normal recipes when no single-output recipe matches (carrying byproducts at normal batch ratio and breaking ties by lowest ID), so Fire Ice -> Graphene + Hydrogen enrichment works in vanilla DSP as well as GenesisBook. Overlapping inputs copied from multi-input normal recipes are merged instead of creating duplicate item IDs.
- **Dark Fog recycling balance & gating**: marked recycling recipes `NonProductive = true` whenever any output is a building or has a non-productive normal recipe (preventing +25% extra end-game buildings via proliferator), gated each level tech by the deepest/latest unlocking tech across **all** its outputs, guarded `Plan()` against zero/huge costs (`int` overflow), and logged a warning if a group exceeds row 7 (keeping all existing recipe/tech IDs `9656..9699` / `1850..1893` save-compatible).
- **Tab layout & picker**: `TabLayout.Replicator` now only re-enables this mod's own tabs instead of un-hiding other mods' hidden tabs, accounts for already-hidden external tabs when positioning, and caches reflection lookups in `FilterTab` and `TabLayout`.
- **Icons & badges**: switched `Enrichment.SetIcons()` to share primary-product atlas cells via `Catalysis.Mark` (freeing ~56 slots in DSP's 625-cell `IconSet` GPU atlas and eliminating blank queue icons / atlas overflow warnings), added a defensive `Catalysis.AfterAtlas` fallback mapping any remaining `recipeIconIndex == 0` recipe to its primary product's `itemIconIndex` (and `signalIconIndex`), destroyed temporary `Texture2D` on badge size mismatch, applied `makeNoLongerReadable: true` on ~300 badged icons, blitted sub-rect when source sprites come from an atlas, and guarded destroyed `Image`/`RectTransform` entries in `Catalysis.DrawBadges`.
- **Config, stability & localization**: added `[Modules]` toggles (`EnablePrecious`, `EnableCatalysis`, `EnableRecycling`, all default `true`), `OnDestroy()` unpatching, stable English `LDBTool` registration `Name` keys across language switches (with localized dust and Au-Ag item `.name` re-applied after `ItemProto.Preload()`), compacted non-GenesisBook dust columns with explicit `Alt.Ore` tracking, guarded `Lang.T` enum bounds, unified Turkish `"ateş buzu"` wording, and corrected README Energy Shard row.

## 1.2.0

- Catalysed copies for the recipes that had no alternative: GenesisBook's fluid chemistry (water and salt water electrolysis, sodium salt, methane, ammonia, nitric acid, ferric trichloride, tar cracking, coal liquefaction, seawater desalination and the rest), plasma refining, X-ray cracking, deuterium, mass-energy storage, energy materialization, and buildings without gold or silver copies (depots, tanks, foundations, plane smelters and other buildings of two or more materials).
- A copy is now left out only if it could run on its own products with nothing from outside. Before, any loop through the recipe tree kept it out, which left most fluid chemistry without copies.
- Recipes whose usual catalyst is one of their own items take the next harder catalyst and open at that catalyst's stage.
- Copies of recipes the game bars from extra products stay barred from them.
- Five rare-vein dusts: kimberlite, fractal silicon, fire ice, spiniform and unipolar magnet are crushed or washed like the other ores and smelted in two tiers (x1.5, x2) into diamond, crystal silicon, graphene, carbon nanotubes and particle containers, in rows 6 and 7 of the "Enrichment" tab.
- With GenesisBook: aluminium and niobium dust, smelted in three tiers into aluminium and niobium ingots.
- With GenesisBook: Moebius silver refining, 2 silver dust + 1 nitric acid -> 3 silver ingots, under Fluid Chemistry.

## 1.1.0

- Dark Fog recycling on a new "Recycling" tab: the six Dark Fog drops make ammunition, matrices, fuel rods, Dyson sphere parts, combat units and a few buildings, in levels from the simplest items to the hardest, several items per recipe, each recipe worth about what its drops are worth and made in the building the game uses for its hardest item; each level is a technology after the one that unlocks its hardest item.
- The mod's tabs stay hidden in the replicator until one of their recipes is researched, and tabs without items no longer appear in the item filter, so its buttons fit the window.

## 1.0.0

First release.

- Six ore dusts, made by crushing in an assembler (1 ore -> 1 dust) or washing in a chemical plant (2 ore + 1 water -> 3 dust).
- Enriched smelting for iron, magnets, copper, stone, glass, graphite, silicon, titanium and steel in three tiers: 1.5, 2 and 3 times the products of the vanilla recipe.
- Catalysed copies of every other material, component, ammunition and matrix recipe: three batches of inputs and one catalyst give four batches of products, in the same building; five technologies and "Catalysis" tabs.
- Gold and silver from copper refining (anode slime): x1.5 / x2 / x3 recipes for the electronic parts, and a gold or silver copy of every other recipe that uses them, components x2 (x2.5 with both metals) and buildings x1.5 (x2); two "Au-Ag" tabs and three technologies.
- With GenesisBook: nitric acid parting, Wohlwill gold refining, fluid smelting of dust (x2.5) and seawater washing, under a "Fluid Chemistry" technology.
- Simple recipes can be made in the replicator, as their normal recipe; recipes with fluids, chemical-plant recipes and catalysed copies cannot.
- Texts in English, Chinese and Turkish (`Language` setting).
- Four technologies and an "Enrichment" tab for the new recipes, spread over assembler, smelter, chemical plant, refinery and particle collider.
