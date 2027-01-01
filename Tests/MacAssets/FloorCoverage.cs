// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirGraphics;
using Client.MirObjects;
using SkiaSharp;
using System.Drawing;

internal static class FloorCoverage
{
    internal static void Run(Action<bool,string> check)
    {
        const int width = 288, height = 128;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var gaps = new FloorGaps();
        var cells = new CellInfo[6,6];
        for (int y=0; y<6; ++y)
        for (int x=0; x<6; ++x)
            cells[x,y] = new CellInfo();

        bool Fill(int shiftX = 0, int shiftY = 0)
        {
            canvas.Clear(SKColors.Transparent);
            using var restore = new SKAutoCanvasRestore(canvas, true);
            if (!gaps.Clip(canvas, cells, new Point(shiftX, shiftY-64), width, height)) return false;
            canvas.DrawColor(SKColors.Teal);
            return true;
        }
        bool Filled(int x,int y) => bitmap.GetPixel(x,y) == SKColors.Teal;

        check(!Fill(), "An intentional void must not cover a supplied background");
        for (int y=2; y<6; y+=2)
        for (int x=0; x<6; x+=2)
            cells[x,y].BackImage = 0x20000001;
        check(!Fill(), "Available semi-transparent art must retain its original alpha");
        cells[2,2].BackImage = 0x20000002;
        cells[4,2].BackIndex = short.MaxValue;
        cells[0,4].BackIndex = -8;
        check(Fill(), "Missing back frames require an underlay");
        check(!Filled(95,0) && Filled(96,0) && Filled(287,63) && Filled(95,64) &&
            !Filled(96,64) && !Filled(287,127), "Exact back tile clip");
        check(Fill(-17, -12) && !Filled(78,51) && Filled(79,51) && Filled(78,52) && !Filled(79,52),
            "Tile clip follows mid-step camera");
        check(cells[2,2].BackImage == 0x20000002 && cells[4,2].BackIndex == short.MaxValue,
            "Drawing gaps must not rewrite terrain data");
        check(!Libraries.MapLibrary(400).CanDraw(0) && !Libraries.MapLibrary(-2).CanDraw(0),
            "Out-of-range map layers do not index the atlas array");

        foreach (var cell in cells) cell.BackImage = 0;
        cells[3,3].FrontIndex = 2;
        cells[3,3].FrontImage = 0x8001;
        check(!Fill(), "Room with complete foreground-only art");
        cells[1,2].MiddleIndex = 1;
        cells[1,2].MiddleImage = 2;
        check(Fill() && Filled(48,0) && !Filled(96,0) && !Filled(150,44), "Room with sparse middle layer");
        cells[3,3].FrontImage = 0x8002;
        check(Fill() && Filled(0,0) && Filled(150,44), "Entire room missing despite unrelated library");
        cells[3,3].FrontImage = 0x8001;
        cells[1,2].MiddleImage = 1;
        check(!Fill(), "No stale clip after entering a complete room");
    }
}
