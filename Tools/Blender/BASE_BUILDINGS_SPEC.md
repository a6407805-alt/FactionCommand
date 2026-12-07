# Base building models: spec for the 3D pass

The base-building rules and placeholder visuals are in. This spec covers the 3D models that replace the placeholders.

## Where models plug in
`Assets/Scripts/World/BaseBuildingSystem.cs` exposes:

```csharp
public static System.Func<BaseBuildingType, int /*teamId*/, bool /*complete*/, GameObject> BuildingModelOverride;
```

Assign it once at startup, for example in a small loader MonoBehaviour. Return a new GameObject for the building, or `null` to keep the placeholder. The system:
- parents the model to a root placed at the hex centre, on the tile's top surface (local origin = hex centre, y = 0 = ground),
- calls the hook again when construction finishes (`complete == true`), so it can return the finished model in place of the scaffold,
- adds a team-coloured band at the base itself, so models don't need team colours (but may add them).

## Models needed (each must fit inside one hex: radius 1.0, keep within about 0.9)
| BaseBuildingType | Look | Height |
|---|---|---|
| `LumberCamp` | sawmill shed, log stacks, saw blade | ~0.7 |
| `Quarry` | cut stone blocks, crane or derrick, small pit | ~0.7 |
| `GoldMine` | mine headframe over a shaft, ore cart, gold glints | ~1.0 |
| `Workshop` | industrial shop, chimney, gear motif | ~0.8 |
| `Outpost` | watch tower with a flag pole | ~1.4 |
| `Barracks` | long hall with doors facing out (units deploy here) | ~0.8 |
| scaffold (any type, `complete == false`) | wooden frame and slab, one shared model is fine | ~0.7 |

## Art rules (from CLAUDE.md)
- Keep everything original: no copyrighted shapes or logos.
- Build materials with `FactionCommandPalette.CreateUrpLit(...)`, and never use literal `Color.*` outside the palette.
- Put assets under `Assets/Resources/BaseBuildings/` and commit every asset together with its `.meta` file.

## Don't change without the rules side
`BaseBuildingType` values are sent over the network, so add new types only at the end. Costs, build times and yields live in `Assets/Scripts/Turns/Core/BaseBuildingRules.cs` and are tested by `dotnet run --project Tools/TurnSimTests`.
