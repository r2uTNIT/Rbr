namespace Rbr;

using Verse;
using HarmonyLib;
using Waylith.Math;
using RimWorld;
using RimWorld.Planet;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

[DefOf]
internal static class Program
{    
    public static BiomeDef? RbrTropicalSwamp;
    
    public static IList<float> GetMonthlyTemps(Tile tile)
    {
        return new float[12].Select((x, y) => AverageTemperatureAtTileForTwelfth(tile, (Twelfth)y)).ToArray();
    }
    private static float AverageTemperatureAtTileForTwelfth(Tile tile, Twelfth twelfth)
    {
        var num3 = 0f;

        Enumerable.Range(0, 120).ToList().ForEach(idx =>
        {
            int absTick = (300000 * (int)twelfth) + 30000 + Mathf.RoundToInt((float)idx / 120f * 300000f);
            num3 += GetTemperatureFromSeasonAtTile(absTick, tile);
        });
        return num3 / 120f;
    }
    private static float GetTemperatureFromSeasonAtTile(int absTick, Tile tile)
    {
        absTick = absTick == 0 ? 1 : absTick;

        return tile.temperature + GenTemperature.OffsetFromSeasonCycle(absTick, tile.tile);
    }
    // this is the SIMPLIFIED equation btw
    // maybe i'm just stupid
    public static float YearlyPET(IList<float> monthlyTemps)
    {
        if(monthlyTemps.Count != 12){throw new Exception("Exactly 12 monthly temperature values are required");}

        var raisedMonthlyTemps = monthlyTemps.Select(x => x >= 0 ? x : 0);

        var heatIndex = raisedMonthlyTemps.Select(x => Math.Pow(x / 5, 1.514)).Sum();

        if(heatIndex == 0){return 0;}

        var a = ((6.75 * Math.Pow(10, -7)) * Math.Pow(heatIndex, 3))
            - ((7.71 * Math.Pow(10, -5)) * Math.Pow(heatIndex, 2))
            + (1.792 * Math.Pow(10, -2)) * heatIndex
            + 0.49239;
        
        return (float)raisedMonthlyTemps.Select(x => 16 * Math.Pow((10 * x) / heatIndex, a)).Sum();
    }
}
internal class MyMod : Mod
{
    public MyMod(ModContentPack content):base(content)
    {
        new Harmony("Rbr").PatchAll();
    }
}
internal interface IAridity
{
    public static IAridity Create(float rainfall, IList<float> monthlyTemps)
    {   
        var pet = Program.YearlyPET(monthlyTemps);
        var aridity = pet == 0 ? 1 : rainfall / pet; // a PET of 0 means no water is leaving the environment, so basically non-arid
        
        return aridity switch
        {
            var value when value <= 0.2 => new Arid(),
            var value when value <= 0.5 => new Semiarid(),
            var value when value < 1.2 => new Humid(),
            _ => new Perhumid()
        };
    }
}
internal class Perhumid : IAridity;

internal class Humid : IAridity;

internal class Semiarid : IAridity;

internal class Arid : IAridity;

[HarmonyPatch(typeof(WorldGenStep_Terrain), "GenerateTileFor")]
internal static class GenerateTileForPatch
{
    private static void Postfix(Tile __result)
    {
        if(__result.WaterCovered){return;}

        var monthlyTemps = Program.GetMonthlyTemps(__result);

        switch(IAridity.Create(__result.rainfall, monthlyTemps))
        {
            // note to self: the only Perhumid (rainforest) biomes should be tropical or subtropical, colder then this should continue down to humid.
            // this is because perhumid becomes extremely common with decreasing temperature, since our PET function doesn't account for 
            // the actual number of hours of daylight, which *would* decrease significantly in higher latitudes
            case Perhumid:
                __result.PrimaryBiome = Program.RbrTropicalSwamp;
                
                break;
            
            case Humid:
                break;

            case Semiarid:
                break;

            case Arid:
                break;
        }
    }
}
[HarmonyPatch(typeof(WorldGenerator), "GenerateWorld")]
internal static class GenerateWorldPatch
{
    private static void Postfix()
    {
        
    }
}
[HarmonyPatch(typeof(Page_CreateWorldParams), "DoWindowContents")]
internal static class DoWindowContentsPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();

        var start = codes.FindIndex(x => x.opcode == OpCodes.Ldstr && x.operand is string key && key == "PlanetRainfall");
        var end = codes.FindIndex(x => x.opcode == OpCodes.Ldstr && x.operand is string key && key == "PlanetTemperature");
        
        return codes.Where(x => !Enumerable.Range(start, end - start).ToList().Contains(codes.IndexOf(x)));
    }
}