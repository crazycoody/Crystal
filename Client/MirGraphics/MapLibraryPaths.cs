// SPDX-License-Identifier: MIT
namespace Client.MirGraphics;

// Names relative to Data, shared by both graphics targets and the offline map audit.
// Keep empty slots in each family: the numbers are stored in map files.
internal static class MapLibraryPaths
{
    internal const int Count = 400;
    internal static readonly string[] Names = Create();

    private static string[] Create()
    {
        var names = new string[Count];
        void Series(int start, int count, string name)
        {
            names[start] = name;
            for (int i = 1; i < count; i++) names[start + i] = name + (i + 1);
        }

        names[0] = "Map/WemadeMir2/Tiles";
        names[1] = "Map/WemadeMir2/Smtiles";
        Series(2, 27, "Map/WemadeMir2/Objects");
        names[90] = "Map/WemadeMir2/Objects_32bit";
        Series(100, 10, "Map/ShandaMir2/Tiles");
        Series(110, 10, "Map/ShandaMir2/SmTiles");
        Series(120, 31, "Map/ShandaMir2/Objects");
        names[190] = "Map/ShandaMir2/AniTiles1";

        string[] regions = { "", "wood", "sand", "snow", "forest" };
        string[] layers = { "Tilesc", "Tiles30c", "Tiles5c", "Smtilesc", "Housesc", "Cliffsc",
            "Dungeonsc", "Innersc", "Furnituresc", "Wallsc", "smObjectsc", "Animationsc", "Object1c", "Object2c" };
        for (int i = 0; i < regions.Length; i++)
        {
            string folder = i == 0 ? "" : regions[i] + "/";
            for (int j = 0; j < layers.Length; j++)
            {
                names[200 + i * 15 + j] = "Map/WemadeMir3/" + folder + layers[j];
                names[300 + i * 15 + j] = "Map/ShandaMir3/" + layers[j] + regions[i];
            }
        }
        return names;
    }
}
