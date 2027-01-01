// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Numerics;
using Client;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using SkiaSharp;
using System.IO.Compression;

using var directory = new TempAssets();
int count = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    count++;
}

if (OperatingSystem.IsMacOS())
{
    int samples = 0;
    Check(MacDisplay.WaitForActive(() => ++samples == 1, 0) && samples == 1,
        "Ready displays start immediately");
    samples = 0;
    Check(MacDisplay.WaitForActive(() => ++samples == 3, 0) && samples == 3,
        "A waking display can become ready during startup");
    Check(!MacDisplay.WaitForActive(() => false, 0), "No active display times out");
}

bool InvalidMap()
{
    try { _ = new MapReader(directory.MapPath, emptyOnFailure: false); return false; }
    catch (InvalidDataException) { return true; }
}

Directory.SetCurrentDirectory(directory.Root);
directory.CreateMap();
foreach (var host in new[] { Settings.P_Host, "http://mirfiles.co.uk/mir2/cmir/patch/",
    AssetSource.CrystalHost + "PList.gz", "https://mirfiles.com/mir2/cmir/patch" })
{
    using var source = new AssetSource(host);
    Check(source.Identity == AssetSource.CrystalHost && source.Manifest == "PList.gz", "Crystal patch host");
}
var configPath = Path.Combine(directory.Root, "Mir2Test.ini");
File.WriteAllText(configPath, $"[Launcher]\nHost={Settings.P_Host}\nPatchFile=PList.gz\n");
using (var source = new AssetSource(configPath))
    Check(source.Identity == AssetSource.CrystalHost, "Import the original Launcher HTTP default on HTTPS");
foreach (var invalid in new[] { "http://mirfiles.com.example.org/mir2/cmir/patch/",
    "http://mirfiles.com/mir2/cmir/patch/other", "http://user@mirfiles.com/mir2/cmir/patch/" })
{
    try { using var source = new AssetSource(invalid); throw new Exception("Unexpected host remapping"); }
    catch (ArgumentException) { count++; }
}
string languageFile = Path.Combine(directory.Root,"test-language.json");
const string sparse = """{"Text":{},"Enum":{}}""";
File.WriteAllText(languageFile,sparse);
GameLanguage.LoadClientLanguage(languageFile, updateFile: false);
Check(File.ReadAllText(languageFile) == sparse, "Do not rewrite signed translations");
Client.Program.AssetRoot = directory.Root;
string regionMap = Path.Combine(directory.Root, "Map", "region", "town.map");
Directory.CreateDirectory(Path.GetDirectoryName(regionMap)!);
File.Copy(directory.MapPath, regionMap);
foreach (string mapId in new[] { @"region\town", "region/town" })
    Check(Settings.ResolveMap(mapId) == regionMap, "Map IDs resolve to native paths with either separator");
Client.Program.Database = Path.Combine(directory.Root, "test database");
string databaseMap = Path.Combine(Client.Program.Database, "Maps", "region", "cave.map");
Directory.CreateDirectory(Path.GetDirectoryName(databaseMap)!);
File.Copy(directory.MapPath, databaseMap);
Check(Settings.ResolveMap(@"region\cave") == databaseMap, "Database fallback preserves native separators");
Client.Program.Database = null;
var extraMaps = Directory.CreateDirectory(Path.Combine(directory.Root, "Maps"));
var extraMap = Path.Combine(extraMaps.FullName, "ToWn.MAP");
File.Copy(directory.MapPath, extraMap);
Check(File.Exists(Settings.ResolveMap("town")), "Map and Maps can coexist");
var standalone = Directory.CreateDirectory(Path.Combine(directory.Root, "client", "Maps"));
File.Copy(extraMap, Path.Combine(standalone.FullName, "town.map"));
Client.Program.AssetRoot = standalone.Parent.FullName;
Check(Settings.MapPath.TrimEnd(Path.DirectorySeparatorChar) == standalone.FullName &&
    File.Exists(Settings.ResolveMap("town")), "Guide-style Maps folder");
Client.Program.AssetRoot = directory.Root;
foreach (var badName in new[] { "../test", "/tmp/a", @"C:\Data", @"a\..\map" })
{
    try { Settings.ResolveMap(badName); throw new Exception("Unsafe map name: " + badName); }
    catch (InvalidDataException) { count++; }
}
Client.Program.AssetRoot = null;
var map = new MapReader(directory.MapPath, emptyOnFailure: false);
Check(map.Width == 2 && map.Height == 2, "Crystal map dimensions");
Check(map.MapCells[0, 1].BackImage == 0x20000001 && map.MapCells[1, 0].FrontImage == unchecked((short)0x8001), "Collision bits");
Check(map.MapCells[1, 1].BackIndex == 0 && map.MapCells[1, 1].FrontIndex == 2, "Map library indices");

directory.Library("Map/WemadeMir2/Tiles", 2, 96, 64, 0);
directory.Library("Map/WemadeMir2/Smtiles", 3, 48, 32, 0);
directory.Library("Map/WemadeMir2/Objects", 3, 40, 96, 0);
directory.Library("Monster/013", 3, 10, 30, 7, 8);
directory.Library("Monster/014", 3, 50, 50, 0, truncated: true);
directory.Library("CArmour/00", 2, 40, 50, 808);
directory.Library("CHair/01", 3, 20, 30, 808);
directory.Library("CWeapon/01", 3, 60, 20, 416);
directory.Library("Flag/04", 3, 25, 48, 0);
directory.Library("DNItems", 2, 16, 16, 112);
directory.Library("Items", 3, 32, 32, 112);

var pack = new ClientAssets(Path.Combine(directory.Root, "Data"));
Check(pack.Root == directory.Root && File.Exists(pack.Resolve(@"data\map\wemademir2\TILES.LiB")), "Windows resource path");
Check(ClientAssets.Discover(directory.Root, directory.Root)?.Root == directory.Root, "Detect sibling Data");
var report = new StringWriter();
Check(!pack.Check(report) && report.ToString().Contains("MISSING Data/Title.Lib") &&
    report.ToString().Contains("014.Lib") && report.ToString().Contains("invalidSamples=1"), "Missing core and truncated sample");
CheckEditorLibraries();
Check(MapLibraryPaths.Names[28] == "Map/WemadeMir2/Objects27" && MapLibraryPaths.Names[29] == null &&
    MapLibraryPaths.Names[150] == "Map/ShandaMir2/Objects31" && MapLibraryPaths.Names[251] == "Map/WemadeMir3/snow/Dungeonsc" &&
    MapLibraryPaths.Names[373] == "Map/ShandaMir3/Object2cforest", "Library numbering across map formats");
var invalidIndex = Path.Combine(directory.Root, "Data", "Monster", "014.Lib");
File.WriteAllBytes(invalidIndex, new byte[] { 2,0,0,0, 1,0,0,0, 255,255,255,127 });
Check(!new MLibrary(invalidIndex).HasImages, "Out-of-file offsets leave fallback art enabled");
directory.Library("Monster/014", 3, 50, 50, 0, truncated: true);
AssetManager.SetStore(Path.Combine(directory.Root, "asset-settings"));
Check(AssetManager.Saved == null, "Fresh asset preferences");
Check(AssetManager.Remember(Path.Combine(pack.Root, "Data")) == pack.Root && AssetManager.Saved == pack.Root, "Remember local folder");
try { AssetManager.Remember(extraMaps.FullName); throw new Exception("Accepted empty asset path"); }
catch (InvalidDataException) { Check(AssetManager.Saved == pack.Root, "Invalid choice preserves current library root"); }
AssetManager.Forget();
Check(AssetManager.Saved == null && File.Exists(pack.Resolve("Data/Items.Lib")), "Forget preference without removing user files");
Client.Program.AssetRoot = pack.Root;
DXManager.Resize(160, 120);
Check(SpinWait.SpinUntil(() => Libraries.Loaded, 10000), "Preloading complete");
Check(Libraries.MapLibs[0].GetSize(0) == new Size(96, 64), "Map background library");
Check(Libraries.MapLibs[1].GetSize(0) == new Size(48, 32), "Map middle library");
Check(Libraries.MapLibs[2].GetSize(0) == new Size(40, 96), "Map object library");
Check(!Libraries.Monsters[ushort.MaxValue].HasImages && !Libraries.NPCs[102].HasImages, "Sparse library handling");
Check(Libraries.NPCs[1004].GetSize(0) == new Size(25, 48), "NPC flag lookup");
Check((Libraries.Monsters[500].Frames ?? FrameSet.DefaultMonster).ContainsKey(MirAction.Standing), "Default monster frames");
Check((Libraries.NPCs[500].Frames ?? FrameSet.DefaultNPC).ContainsKey(MirAction.Standing), "Default NPC frames");
var monster = Libraries.Monsters[13];
Check(monster.GetOffSet(7) == new Point(-8, -29), "Embedded sprite offset");
var standing = monster.Frames[MirAction.Standing];
Check(standing.Start == 7 && standing.Count == 2 && standing.Interval == 100 && standing.OffSet == 0, "Animation table");
Check(Libraries.CArmours[0].GetSize(808).Width == 40 && Libraries.CHair[1].GetSize(808).Width == 20 &&
      Libraries.CWeapons[1].GetSize(416).Width == 60, "Equipment layers");
Check(Libraries.CArmours[0].GetSize(0).IsEmpty, "Missing frame");
Check(Libraries.Items.GetSize(112).Width == 32 && Libraries.FloorItems.GetSize(112).Width == 16, "Ground/inventory image source");
using (var errors = new StringWriter())
{
    var stderr = Console.Error;
    try
    {
        Console.SetError(errors);
        Check(!Libraries.Monsters[14].VisiblePixel(0, new Point(2, 2), true), "Truncated sprite");
        Check(!Libraries.Monsters[14].VisiblePixel(0, new Point(2, 2), true), "Failed frame stays unavailable");
    }
    finally { Console.SetError(stderr); }
    Check(errors.ToString().Contains("Invalid Crystal image plane") &&
          errors.ToString().Split("Cannot load").Length == 2, "Report a damaged frame once");
}
ActorFrames.Run(Check, directory);
FloorCoverage.Run(Check);
Check(monster.VisiblePixel(7, Point.Empty, true) && !monster.VisiblePixel(7, new Point(10, 0), true), "Pixel picking");

SKColor Pixel(int x, int y) => DXManager.FrameBuffer.GetPixel(x, y);
void Clear() => DXManager.Device.Clear(ClearFlags.Target, Color.Empty, 0, 0);
var pos = new Vector3(10, 12, 0);
DXManager.Device.BeginScene();
DXManager.Sprite.Begin(SpriteFlags.AlphaBlend);
CheckTintedNpc();
Clear();
Client.Program.MetricsOnly = true;
monster.Draw(7, new Point(18, 41), Color.Transparent, true);
monster.Draw(7, new Point(-100, -100), Color.White, true);
Check(monster.DrawnSample() == null, "Picking, transparent and culled sprites do not count as draws");
monster.Draw(7, new Point(18, 41), Color.White, true);
Check(monster.DrawnSample() == "Data/Monster/013.Lib#7", "Draw reports the installed library and frame index");
Client.Program.MetricsOnly = false;
var sample = Pixel(10, 12);
Check(sample.Alpha == 128 && Math.Abs(sample.Red - 192) <= 1 &&
      Math.Abs(sample.Green - 41) <= 1 && Math.Abs(sample.Blue - 9) <= 1, "BGRA premultiplication");
Check(Enum.GetValues<MirClass>().Select(job => SelectScene.FirstCharacterFrame(job, MirGender.Male))
          .SequenceEqual(new[] { 20, 40, 60, 80, 100 }) &&
      Enum.GetValues<MirClass>().Select(job => SelectScene.FirstCharacterFrame(job, MirGender.Female))
          .SequenceEqual(new[] { 300, 320, 340, 360, 140 }),
      "Local and online roster indices preserve the Archer exception");
Check(Pixel(9, 12).Alpha == 0 && Pixel(20, 12).Alpha == 0, "Anchoring");
Clear();
Libraries.MapLibs[2].DrawUp(0, 1, 100);
Check(Pixel(1, 4).Alpha != 0 && Pixel(1, 3).Alpha == 0, "Bottom-aligned object");
Clear();
DXManager.Draw(DXManager.RadarTexture, new Rectangle(0, 0, 1, 2), pos, Color.Red);
Check(Pixel(10, 12) == SKColors.Red && Pixel(11, 12).Alpha == 0, "Sprite cropping and tint");
DXManager.SetBlend(true);
DXManager.Draw(DXManager.RadarTexture, null, pos, Color.Blue);
Check(Pixel(10, 12) == SKColors.Magenta, "Additive light");
foreach (bool enabled in new[] { true, false })
foreach (bool bottom in new[] { false, true })
{
    Clear();
    DXManager.SetBlend(enabled, .75f, BlendMode.INVLIGHT);
    DXManager.Draw(DXManager.RadarTexture, null, pos, Color.Red);
    var reference = Pixel(10, 12);
    if (bottom) monster.DrawUpBlend(7, new Point(50, 72));
    else monster.DrawBlend(7, new Point(50, 42), Color.White, rate: .5f);
    Check(Pixel(50, 42).Alpha > 0, "Nested library sprite was not drawn.");
    DXManager.Draw(DXManager.RadarTexture, null, pos + new Vector3(10, 0, 0), Color.Red);
    Check(Pixel(20, 12) == reference && DXManager.Blending == enabled &&
          DXManager.BlendingRate == .75f && DXManager.BlendingMode == BlendMode.INVLIGHT,
          $"Library draw lost outer blend state (enabled={enabled}, bottom={bottom}).");
    monster.DrawUpBlend(7, new Point(-100, 30));
    monster.DrawBlend(-1, Point.Empty, Color.White);
    Check(DXManager.Blending == enabled && DXManager.BlendingRate == .75f &&
          DXManager.BlendingMode == BlendMode.INVLIGHT, "Culled frame changed the blend state.");
}
DXManager.SetBlend(false);
DXManager.SetGrayscale(true);
DXManager.Draw(DXManager.RadarTexture, null, pos, Color.Red);
Check(Pixel(10, 12).Red == Pixel(10, 12).Blue && Pixel(10, 12).Red > 0, "Grayscale");
DXManager.SetGrayscale(false);
Clear();
DXManager.SetOpacity(.5f);
DXManager.Draw(DXManager.RadarTexture, null, pos, Color.White);
Check(Pixel(10, 12).Alpha is 127 or 128, "Opacity");
DXManager.SetOpacity(1);
Clear();
var transform = Matrix.Scaling(3, 2, 1);
transform.M41 = 11;
transform.M42 = 13;
DXManager.Sprite.Transform = transform;
DXManager.Draw(DXManager.RadarTexture, null, Vector3.Zero, Color.White);
Check(Pixel(11, 13).Alpha != 0 && Pixel(16, 16).Alpha != 0 && Pixel(17, 17).Alpha == 0, "Matrix transform");
monster.Draw(7, new Point(50, 20), new Size(20, 60), Color.White);
Check(Pixel(53, 23).Alpha != 0, "Scaled frame did not reach its destination.");
DXManager.Draw(DXManager.RadarTexture, null, new Vector3(4, 0, 0), Color.Red);
Check(DXManager.Sprite.Transform.Equals(transform) && Pixel(23, 13) == SKColors.Red && Pixel(4, 0).Alpha == 0,
      "Scaling an image changed the transform of the next sprite.");
monster.Draw(7, Point.Empty, Size.Empty, Color.White);
monster.Draw(7, new Point(-100, -100), new Size(20, 60), Color.White);
Check(DXManager.Sprite.Transform.Equals(transform), "Empty or culled destination changed sprite transform.");
DXManager.Sprite.Transform = Matrix.Identity;
using (var target = new Texture(DXManager.Device, 20, 20, 1, Usage.RenderTarget, Format.A8R8G8B8, Pool.Default))
{
    using (var surface = target.GetSurfaceLevel(0))
    {
        DXManager.SetSurface(surface);
        DXManager.Device.Clear(ClearFlags.Target, Color.FromArgb(128, 64, 32), 0, 0);
        DXManager.SetSurface(DXManager.MainSurface);
    }
    DXManager.Device.SetRenderState(RenderState.SourceBlend, Blend.Zero);
    DXManager.Device.SetRenderState(RenderState.DestinationBlend, Blend.SourceColor);
    DXManager.Draw(target, null, Vector3.Zero, Color.White);
    Check(Pixel(11, 13) == new SKColor(128, 64, 32) && Pixel(0, 0).Alpha == 0, "Lightmap multiplication");
}
DXManager.Sprite.End();
DXManager.Device.EndScene();
DXManager.Device.Present();
Check(DXManager.TextureList.Count > 0, "Decoded texture cache");
CMain.Time = Settings.CleanDelay + 1;
DXManager.Clean();
Check(DXManager.TextureList.Count == 0 && monster.VisiblePixel(7, Point.Empty, true), "Cache eviction and reload");
// Client fallback art shares the render target and controls with the Lib path.
Client.Program.Database = directory.Root;
directory.Preview("Items", 9);
directory.Preview("Minimaps", 1);
var icon = DialogArt.Icon(9);
Check(icon?.Width == 2 && icon.GetPixel(0,0).Alpha == 0 && icon.GetPixel(1,0) == SKColors.Red, "BMP item transparency");
Check(DialogArt.MapPreview(1)?.GetPixel(0,0) == SKColors.Black, "Map black stays opaque");
Check(DialogArt.Icon(10) == null && DialogArt.MapPreview(2) == null, "Absent previews");
Check(BigMapArt.ViewSize(new Size(600,399)) == new Size(568,378) &&
      BigMapArt.ViewSize(new Size(100,200)) == new Size(190,380), "Map aspect ratio");
DXManager.Resize(1024,768);
Settings.ScreenWidth = 1024;
Settings.ScreenHeight = 768;
GameScene.User = new UserObject();
using (var bag = new InventoryDialog { Location = Point.Empty })
{
    bag.Show();
    bag.RefreshInventory();
    bag.Process();
    bag.Draw();
    Check(bag.Location == new Point(652,347) && bag.DisplayRectangle.Bottom < 768-76, "Inventory default position above belt");
    Check(bag.Grid.Count(cell => cell.Visible) == 40 && bag.Grid[0].ItemSlot == 6 &&
          bag.CloseButton.IsMouseOver(bag.CloseButton.DisplayLocation), "Normal slots and close hit rectangle");
    Check(Pixel(656,369).Alpha > 200 && Pixel(30,30).Alpha == 0, "Inventory drawn away from HUD");
    var cell = bag.Grid[0];
    var item = new UserItem(new ItemInfo { Image = 9, Name = "Test" });
    GameScene.User.Inventory[6] = item;
    Check(cell.Item == item, "Slot binds to live inventory");
    DialogArt.Cell(cell);
    Point center = cell.DisplayLocation.Add(19,18);
    Check(Pixel(center.X,center.Y).Red > 100, "Item fallback uses BMP at center");
    bag.QuestButton.InvokeMouseClick(EventArgs.Empty);
    Check(bag.QuestGrid.All(slot => slot.Visible) && !cell.Visible, "Quest tab click");
    bag.ItemButton.InvokeMouseClick(EventArgs.Empty);
    Check(!bag.QuestGrid[0].Visible && cell.Visible, "Return to first bag");
    bag.Location = new Point(150,150);
    bag.Draw();
    Check(bag.Location == new Point(150,150), "Remember dragged position");
    GameScene.User.Inventory = new UserItem[50];
    bag.ItemButton2.InvokeMouseClick(EventArgs.Empty);
    Check(bag.Grid.Count(cell => cell.Visible) == 4 && bag.LockBar.Count(row => row.Visible) == 9,
        "Partial inventory expansion");
    Settings.ScreenWidth = 800;
    Settings.ScreenHeight = 600;
    bag.Draw();
    Check(bag.Location == new Point(428,179), "Re-anchor inventory at 800x600");
    bag.CloseButton.InvokeMouseClick(EventArgs.Empty);
    Check(!bag.Visible, "Close button click");
}
CharacterTests.Run(Check);
NpcTests.Run(Check);
HelpTests.Run(Check);
GameScene.User = null;
MapEntryTests.Run(Check, directory);
EffectOptionsTests.Run(Check);
ResolutionTests.Run(Check);
DXManager.Resize(40, 50);
Check(DXManager.FrameBuffer.Width == 40 && DXManager.FrameBuffer.Height == 50, "Resize");
DXManager.Dispose();
Check(DXManager.FrameBuffer == null, "Shutdown");
SpriteCacheTests.Run(Check, directory, args.Contains("--stress-cache"));

File.WriteAllBytes(directory.MapPath, new byte[] { 1, 2, 3 });
Check(InvalidMap(), "Reject truncated file");
directory.CreateMap(short.MaxValue);
Check(InvalidMap(), "Bound allocations before parsing bad map");
// Empty 2 x 2 maps exercise the alternate file headers and exact per-cell strides.
for (int type = 0; type < 8; type++)
{
    byte[] file = type switch
    {
        0 => new byte[52 + 4 * 12],
        1 or 7 => new byte[54 + 4 * 15],
        2 => new byte[52 + 4 * 14],
        3 => new byte[52 + 4 * 36],
        4 => new byte[64 + 4 * 12],
        5 => new byte[28 + 3 + 4 * 14],
        _ => new byte[40 + 4 * 20]
    };
    switch (type)
    {
        case 0: file[0] = file[2] = 2; break;
        case 1:
            file[0] = 0x10; file[2] = 0x61; file[7] = file[14] = 0x31;
            file[21] = file[25] = 2; break;
        case 2 or 3: file[0] = file[2] = 2; file[4] = 0x0F; break;
        case 4:
            file[0] = 0x15; file[4] = 0x32; file[6] = 0x41; file[19] = 0x31;
            file[31] = file[35] = 2; break;
        case 5: file[22] = file[24] = 2; break;
        case 6:
            file[0] = 0x0F; file[5] = 0x53; file[14] = 0x33;
            file[16] = file[18] = 2; break;
        case 7:
            file[0] = 0x0D; file[1] = 0x4C; file[7] = 0x20; file[11] = 0x6D;
            file[21] = file[25] = 2; break;
    }
    File.WriteAllBytes(directory.MapPath, file);
    map = new MapReader(directory.MapPath, emptyOnFailure: false);
    Check(map.Width == 2 && map.Height == 2, $"Format {type} bounds");
    File.WriteAllBytes(directory.MapPath, file[..^1]);
    Check(InvalidMap(), $"Format {type} truncation");
}
var screenshots = args.FirstOrDefault(a => a != "--stress-cache");
LauncherTests.Run(Check, directory, screenshots == null ? null : Path.GetFullPath(screenshots));
Console.WriteLine($"Mac assets checks passed: {count}");

void CheckTintedNpc()
{
    static void WritePixels(BinaryWriter writer, int pixelCount, params int[] opaque)
    {
        byte[] data = new byte[pixelCount * 4];
        foreach (int index in opaque) Array.Fill(data, (byte)255, index * 4, 4);
        using var bytes = new MemoryStream();
        using (var gzip = new GZipStream(bytes, CompressionLevel.Fastest, true)) gzip.Write(data);
        writer.Write((int)bytes.Length);
        writer.Write(bytes.ToArray());
    }

    string filename = Path.Combine(directory.Root, "Masked.Lib");
    using (var writer = new BinaryWriter(File.Create(filename)))
    {
        writer.Write(2);
        writer.Write(1);
        writer.Write(12);
        foreach (short n in new short[] { 7, 4, -12, -8, 0, 0 }) writer.Write(n);
        writer.Write((byte)0x80);
        WritePixels(writer, 7 * 4, 9, 17);
        foreach (short n in new short[] { 8, 2, 5, -2 }) writer.Write(n);
        WritePixels(writer, 8 * 2, 9);
    }
    var library = new MLibrary(filename);
    int baseline = DXManager.TextureList.Count;
    Check(library.HasReadableSample() && DXManager.TextureList.Count == baseline, "Mask inspection leaves the texture cache untouched");
    var npc = new NPCObject(970003)
    {
        BodyLibrary = library, DrawFrame = 0, DrawColour = Color.Blue, Colour = Color.Red,
        DrawLocation = new Point(30, 30), CurrentLocation = new Point(7, 9)
    };
    try
    {
        var overlay = new Point(36, 29);
        Clear();
        npc.Draw();
        Check(Pixel(20, 23) == SKColors.Blue && Pixel(36, 29) == SKColors.Red &&
            Pixel(19, 23).Alpha == 0, "NPC base and tint have independent origins");
        Check(npc.MouseOver(overlay) && npc.MouseOver(new Point(38, 29)) &&
            !npc.MouseOver(new Point(39, 29)) && !npc.MouseOver(new Point(42, 29)),
            "NPC mask respects alpha and the two-pixel hit tolerance");
        Check(library.GetTrueSize(0) == new Size(2, 2) && library.VisiblePixel(0, new Point(2, 1), true) &&
            !library.VisiblePixel(0, new Point(1, 1), true), "Base image bounds and precise picking exclude the mask");
        npc.Colour = Color.Transparent;
        Clear();
        npc.Draw();
        Check(Pixel(36, 29).Alpha == 0 && !npc.MouseOver(overlay), "Invisible tint is not selectable");
        npc.Colour = Color.Red;
        var player = new PlayerObject { BodyLibrary = library, DrawLocation = npc.DrawLocation, CurrentLocation = npc.CurrentLocation };
        Clear();
        library.Draw(0, player.DrawLocation, Color.White, true);
        Check(Pixel(20, 23) == SKColors.White && Pixel(36, 29).Alpha == 0 &&
            player.MouseOver(new Point(20, 23)) && !player.MouseOver(overlay), "Ordinary sprites draw and target only the base plane");
        Clear();
        npc.DrawLocation = new Point(0, 30);
        npc.Draw();
        Check(Pixel(6, 29) == SKColors.Red && npc.MouseOver(new Point(6, 29)), "Mask remains visible and clickable with its base offscreen");
        var cached = DXManager.TextureList.Skip(baseline).Single(image => image.HasMask);
        var color = cached.Image;
        var mask = cached.MaskImage;
        cached.DisposeTexture();
        Check(color.Disposed && mask.Disposed && library.GetTrueSize(0) == new Size(2, 2) &&
            DXManager.TextureList.Count == baseline, "Measuring after eviction does not decode either plane again");
        Clear();
        npc.Draw();
        Check(Pixel(6, 29) == SKColors.Red && DXManager.TextureList.Count == baseline + 1,
            "Repainting restores both planes with one cache entry");
    }
    finally
    {
        MapControl.Objects.Remove(npc.ObjectID);
        MapControl.ObjectsList.Remove(npc);
    }
}

void CheckEditorLibraries()
{
    // A null image keeps a real offset and its 17-byte header, including any anchors.
    static byte[] Encode(int version, params byte[][] records)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        int offset = (version == 2 ? 8 : 12) + records.Length * 4;
        writer.Write(version);
        writer.Write(records.Length);
        if (version == 3) writer.Write(offset + records.Sum(r => r.Length));
        foreach (byte[] record in records)
        {
            writer.Write(offset);
            offset += record.Length;
        }
        foreach (byte[] record in records) writer.Write(record);
        if (version == 3) writer.Write(0);
        return stream.ToArray();
    }

    using var fixture = new TempAssets();
    var client = new ClientAssets(fixture.Root);
    foreach (string name in ClientAssets.Core.Concat(new[] { "CArmour/00", "Monster/013", "NPC/00" }))
        fixture.Library(name, 2, 2, 2, 0);
    string tiles = client.Resolve("Data/Map/WemadeMir2/Tiles.Lib");
    byte[] sprite = File.ReadAllBytes(tiles)[12..];
    byte[] blank = new byte[17];
    string optional = client.Resolve("Data/Map/WemadeMir3/Forest/Innersc.Lib");
    Directory.CreateDirectory(Path.GetDirectoryName(optional)!);
    MLibrary Write(byte[] bytes)
    {
        File.WriteAllBytes(optional, bytes);
        return new MLibrary(optional);
    }

    foreach (int version in new[] { 2, 3 })
    {
        var populated = Write(Encode(version, blank, blank, sprite));
        Check(populated.HasReadableSample() && !populated.IsEmptyLibrary() &&
            populated.GetSize(0).IsEmpty && populated.GetSize(2) == new Size(2, 2),
            $"v{version} preserves editor blanks and original frame numbers");
        if (version == 3)
        {
            // Regression for the reported monster library. Use the observed
            // index layout with test pixels only, preserving all 540 slots.
            var slots = Enumerable.Repeat(blank, 540).ToArray();
            slots[0] = (byte[])blank.Clone();
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(slots[0].AsSpan(4), -4);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(slots[0].AsSpan(6), 72);
            slots[10] = sprite;
            var monster = Write(Encode(3, slots));
            Check(monster.HasReadableSample() && !monster.CanDraw(0) && !monster.CanDraw(9) &&
                monster.CanDraw(10) && !monster.CanDraw(11), "Monster/465 anchor-only prefix retains frame 10");
        }
        byte[] anchor = new byte[17];
        anchor.AsSpan(4, 8).Fill(0xFE);
        var anchored = Write(Encode(version, anchor, sprite));
        Check(anchored.HasReadableSample() && !anchored.CanDraw(0) && anchored.CanDraw(1),
            $"v{version} anchor-only monster frames preserve animation indexing");
        Check(Write(Encode(version, anchor, blank)).IsEmptyLibrary(), $"v{version} explicit anchor-only placeholder");
        foreach (int field in new[] { 0, 2, 12, 13 })
        {
            var invalidAnchor = (byte[])anchor.Clone();
            invalidAnchor[field] = field == 12 ? (byte)128 : (byte)1;
            var malformed = Write(Encode(version, invalidAnchor, sprite));
            Check(!malformed.HasReadableSample() && !malformed.IsEmptyLibrary(),
                $"v{version} malformed anchor record at field {field} is rejected");
        }
        byte[] empty = Encode(version, blank, blank);
        var allBlank = Write(empty);
        Check(empty.Length == (version == 2 ? 50 : 58) && !allBlank.HasReadableSample() && allBlank.IsEmptyLibrary(),
            $"v{version} explicit blanks are not readable samples");
        using var output = new StringWriter();
        Check(client.Check(output) && output.ToString().Contains($"EMPTY {Path.GetRelativePath(fixture.Root, optional)}") &&
            output.ToString().Contains("invalidSamples=0"), $"v{version} optional empty layer is reported separately");
        byte[] badFrame = new byte[17];
        badFrame[0] = 1;
        var damaged = Write(Encode(version, blank, badFrame, sprite));
        Check(!damaged.HasReadableSample() && !damaged.IsEmptyLibrary(), $"v{version} malformed leading frame blocks sampling");
        byte[] invalid = Encode(version, blank, sprite);
        int index = version == 2 ? 8 : 12;
        invalid[index] = 1;
        Check(!Write(invalid).HasReadableSample(), $"v{version} invalid offset is not a blank");
        var sparse = (byte[])empty.Clone();
        sparse[index] = 0;
        Check(!Write(sparse).IsEmptyLibrary() && !Write(empty[..^1]).IsEmptyLibrary() &&
            !Write(empty.Concat(new byte[1]).ToArray()).IsEmptyLibrary(), $"v{version} reject sparse, truncated and trailing data");
        using var broken = new StringWriter();
        Check(!client.Check(broken) && broken.ToString().Contains("INVALID_SAMPLE") &&
            broken.ToString().Contains("invalidSamples=1"), $"v{version} malformed empty layer fails inspection");
    }
    Write(Encode(2, blank));
    File.WriteAllBytes(tiles, Encode(2, blank, blank));
    using var core = new StringWriter();
    Check(!client.Check(core) && core.ToString().Contains("invalidSamples=1") &&
        ClientAssets.WorldStatus(client)?.Contains("Tiles.Lib") == true, "Core tiles require real pixels");
    Check(!ClientAssets.AllowsEmptyLibrary(@"data\map\WEMADEMIR2\SMTILES.LIB") &&
        !ClientAssets.AllowsEmptyLibrary("Data/NPC/00.Lib") &&
        !ClientAssets.AllowsEmptyLibrary("Data/Monster/test.Lib") &&
        !ClientAssets.AllowsEmptyLibrary("Data/Monster/.Lib") &&
        ClientAssets.AllowsEmptyLibrary("Data/Monster/465.Lib"), "Only optional map layers and numbered monster slots may be blank");
}

// All fixtures are generated locally and contain no actual game assets.
sealed class TempAssets : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("crystal-assets-").FullName;
    public string MapPath => Path.Combine(Root, "Map", "Arena.map");

    public void Preview(string group, int id)
    {
        string path = Path.Combine(Root,"Envir","Previews",group,id+".bmp");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0x4d42);
        writer.Write(62);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(2);
        writer.Write(1);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(new byte[24]);
        writer.Write(0xff000000u);
        writer.Write(0xffff0000u);
    }

    public void CreateMap(short width = 2)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MapPath)!);
        using var writer = new BinaryWriter(File.Create(MapPath));
        writer.Write(new byte[] { 1, 0, 0x43, 0x23 });
        writer.Write(width);
        writer.Write((short)2);
        for (int i = 0; i < 4; i++)
        {
            writer.Write((short)0);
            writer.Write(i == 1 ? 0x20000001 : 1);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write((ushort)(i == 2 ? 0x8001 : 1));
            writer.Write(new byte[12]);
        }
    }

    public void Library(string name, int version, short width, short height, int frame, int? second = null, bool truncated = false)
    {
        string path = Path.Combine(Root, "Data", name + ".Lib");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(version);
        writer.Write((second ?? frame) + 1);
        if (version == 3) writer.Write(0);
        int firstIndex = (int)writer.BaseStream.Position;
        writer.Write(new byte[4 * ((second ?? frame) + 1)]);
        foreach (int index in second.HasValue ? new[] { frame, second.Value } : new[] { frame })
        {
            int start = (int)writer.BaseStream.Position;
            writer.BaseStream.Position = firstIndex + index * 4;
            writer.Write(start);
            writer.BaseStream.Position = start;
            writer.Write(width);
            writer.Write(height);
            writer.Write((short)-8);
            writer.Write((short)-29);
            writer.Write(new byte[5]);
            using var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, true))
                for (int i = 0; i < width * height; i++) gzip.Write(new byte[] { 9, 41, 192, 128 });
            writer.Write((int)compressed.Length + (truncated ? 128 : 0));
            writer.Write(compressed.ToArray());
        }
        if (version != 3) return;
        int frames = (int)writer.BaseStream.Position;
        writer.BaseStream.Position = 8;
        writer.Write(frames);
        writer.BaseStream.Position = frames;
        writer.Write(second.HasValue ? 1 : 0);
        if (!second.HasValue) return;
        writer.Write((byte)MirAction.Standing);
        writer.Write(frame);
        writer.Write(2);
        writer.Write(-2);
        writer.Write(100);
        writer.Write(new byte[18]);
    }

    private readonly string _original = Directory.GetCurrentDirectory();
    public void Dispose()
    {
        Directory.SetCurrentDirectory(_original);
        Directory.Delete(Root, true);
    }
}
