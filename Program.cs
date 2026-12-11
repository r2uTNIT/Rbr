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
internal static class Defs
{
    public static BiomeDef RbrTropicalSwamp;
}
internal static class Program
{    
    public static MyModSettings settings;
    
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
        Program.settings = GetSettings<MyModSettings>();
        
        new Harmony("Rbr").PatchAll();
    }
    public override string SettingsCategory(){return "Realistic Biomes Reloaded";}

    public override void DoSettingsWindowContents(UnityEngine.Rect inRect)
    {
        var listingStandard = new Listing_Standard();
        listingStandard.Begin(inRect);
        listingStandard.Label("Sea Level");
        
        if(listingStandard.RadioButton("Very dry", Program.settings.seaLevel == SeaLevel.VeryDry, 16f)){
            Program.settings.seaLevel = SeaLevel.VeryDry;
        }
        else if(listingStandard.RadioButton("Dry", Program.settings.seaLevel == SeaLevel.Dry, 16f)){
            Program.settings.seaLevel = SeaLevel.Dry;
        }
        else if(listingStandard.RadioButton("Vanilla", Program.settings.seaLevel == SeaLevel.Vanilla, 16f)){
            Program.settings.seaLevel = SeaLevel.Vanilla;
        }
        else if(listingStandard.RadioButton("Earthlike", Program.settings.seaLevel == SeaLevel.Earthlike, 16f)){
            Program.settings.seaLevel = SeaLevel.Earthlike;
        }
        else if(listingStandard.RadioButton("Islands", Program.settings.seaLevel == SeaLevel.Islands, 16f)){
            Program.settings.seaLevel = SeaLevel.Islands;
        }
        else if(listingStandard.RadioButton("Waterworld", Program.settings.seaLevel == SeaLevel.Waterworld, 16f)){
            Program.settings.seaLevel = SeaLevel.Waterworld;
        }
        listingStandard.End();
    }
}
internal class MyModSettings : ModSettings
{
    public SeaLevel seaLevel;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref seaLevel, "seaLevel", defaultValue : SeaLevel.Earthlike);
    }
}
internal enum SeaLevel
{
    Waterworld,
    Islands,
    Earthlike,
    Vanilla,
    Dry,
    VeryDry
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
                break;
            
            case Humid:
                break;

            case Semiarid:
                break;

            case Arid:
                __result.PrimaryBiome = Defs.RbrTropicalSwamp;
                
                break;
        }
    }
}
[HarmonyPatch(typeof(WorldGenStep_Terrain), "SetupElevationNoise")]
internal static class SetupElevationNoisePatch
{
    static void Prefix(FloatRange ___ElevationRange)
    {
        switch(Program.settings.seaLevel)
        {
            case SeaLevel.VeryDry: 
                ___ElevationRange = new FloatRange(-50f, 5000f);

                break;

            case SeaLevel.Dry:
                ___ElevationRange = new FloatRange(-250f, 5000f);

                break;

            case SeaLevel.Vanilla:
                ___ElevationRange = new FloatRange(-500f, 5000f);

                break;
                
            case SeaLevel.Earthlike:
                ___ElevationRange = new FloatRange(-1000f, 5000f);

                break;

            case SeaLevel.Islands:
                ___ElevationRange = new FloatRange(-1500f, 5000f);

                break;
                
            case SeaLevel.Waterworld:
                ___ElevationRange = new FloatRange(-2000f, 5000f);

                break;
        }
    }
}
[HarmonyPatch(typeof(WorldGenerator), "GenerateWorld")]
internal static class GenerateWorldPatch
{
    private static void Prefix(ref OverallRainfall overallRainfall)
    {
        switch(Program.settings.seaLevel)
        {
            case SeaLevel.Waterworld:
                overallRainfall = OverallRainfall.High;
                
                break;

            case SeaLevel.Islands:
                overallRainfall = OverallRainfall.LittleBitMore;
                
                break;

            case SeaLevel.Earthlike:
                overallRainfall = OverallRainfall.Normal;
                
                break;

            case SeaLevel.Vanilla:
                overallRainfall = OverallRainfall.LittleBitLess;
                
                break;

            case SeaLevel.Dry:
                overallRainfall = OverallRainfall.Little;
                
                break;

            case SeaLevel.VeryDry:
                overallRainfall = OverallRainfall.AlmostNone;
                
                break;
        }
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