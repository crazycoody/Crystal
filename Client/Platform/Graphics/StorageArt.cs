// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

// Keep the NPC's original buttons, grid and password flow. The background,
// tabs and padlock can come from different, independently missing libraries.
internal sealed class StorageArt
{
    private readonly StorageDialog dialog;
    private readonly MirLabel capacity;
    private bool expandedPage;
    private int available = -1, lastFree = -1;
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;
    internal string CapacityText => capacity.Text;

    internal StorageArt(StorageDialog dialog, MirImageControl title)
    {
        this.dialog = dialog;
        bool missingPanel = dialog.Size.IsEmpty;
        if (missingPanel)
        {
            Setup(dialog, 388, 350);
            dialog.BeforeDraw += (_, _) => Panel(dialog);
        }
        title.NotControl = true;
        if (title.Size.IsEmpty)
        {
            Setup(title, 180, 20);
            title.BeforeDraw += (_, _) =>
            {
                var p = title.DisplayLocation;
                Label(L("仓库", "Storage"), p.X, p.Y + 16, 17, Gold);
            };
        }

        var first = dialog.Storage1Button;
        var second = dialog.Storage2Button;
        first.Hint = L("普通仓库", "Storage");
        second.Hint = L("扩展仓库", "Expanded storage");
        if (first.Size.IsEmpty || first.Library.GetSize(744).IsEmpty)
            Button(first, 8, 35, 70, 23, L("普通", "Basic"), () => !expandedPage);
        if (second.Size.IsEmpty || second.Library.GetSize(745).IsEmpty)
            Button(second, 80, 35, 70, 23, L("扩展", "Extra"), () => expandedPage);
        RepairButton(dialog.CloseButton, 20, 20, "×");
        RepairButton(dialog.RentButton, 42, 23, L("租用", "Rent"));
        RepairButton(dialog.ProtectButton, 51, 23, L("密码", "Lock"));
        dialog.ProtectButton.Hint = L("仓库密码", "Storage password");

        // The space between the tabs and rent button is clear on the original panel.
        capacity = new MirLabel
        {
            Parent = dialog, Location = new Point(153, 35), Size = new Size(126, 23),
            Font = new Font(Settings.FontName, 9f), NotControl = true,
            DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
        };
        var locked = dialog.LockedPage;
        if (locked.Size.IsEmpty)
        {
            Setup(locked, 370, 264);
            locked.BeforeDraw += (_, _) =>
            {
                var r = locked.DisplayRectangle;
                Box(r.X, r.Y, r.Width, r.Height, Well);
                Label(L("扩展仓库未开放", "Expanded storage locked"), r.X + r.Width / 2f,
                    r.Y + 122, 16, Gold, true);
                Label(L("选择「租用」查看条件", "Select Rent to see the terms"), r.X + r.Width / 2f,
                    r.Y + 149, 13, Muted, true);
            };
        }
        var rental = dialog.RentalLabel;
        rental.AutoSize = false;
        rental.Location = new Point(8, 324);
        rental.Size = new Size(dialog.Size.Width - 16, 18);
        rental.Font = new Font(Settings.FontName, 9f);
        foreach (var cell in dialog.Grid)
        {
            if (missingPanel) cell.BeforeDraw += (_, _) => Slot(cell);
            cell.AfterDraw += InventoryArt.Feedback;
        }
        dialog.BeforeDraw += (_, _) => Refresh();
    }

    private static void RepairButton(MirButton button, int width, int height, string text)
    {
        if (button.Size.IsEmpty)
            Button(button, button.Location.X, button.Location.Y, width, height, text);
        else
        {
            if (button.Library.GetSize(button.HoverIndex).IsEmpty) button.HoverIndex = -1;
            if (button.Library.GetSize(button.PressedIndex).IsEmpty) button.PressedIndex = -1;
        }
    }

    internal void SetPage(bool expanded)
    {
        expandedPage = expanded;
        available = -1;
        dialog.RentButton.Hint = GameScene.User.HasExpandedStorage
            ? L("续租扩展仓库", "Extend rental") : L("租用扩展仓库", "Rent expanded storage");
        Refresh();
    }

    private void Refresh()
    {
        int start = expandedPage ? Globals.StorageGridSize : 0;
        bool locked = expandedPage && !GameScene.User.HasExpandedStorage;
        int count = locked ? 0 : Math.Clamp(GameScene.Storage.Length - start, 0, Globals.StorageGridSize);
        // UserStorage and ResizeStorage can arrive separately. An empty cell
        // beyond the received array must never accept a deposit.
        if (available != count)
        {
            available = count;
            lastFree = -1;
            foreach (var cell in dialog.Grid)
                cell.Visible = cell.ItemSlot >= start && cell.ItemSlot < start + count;
            if (GameScene.SelectedCell is { GridType: MirGridType.Storage } selected &&
                (selected.ItemSlot >= GameScene.Storage.Length ||
                 selected.ItemSlot >= Globals.StorageGridSize && !GameScene.User.HasExpandedStorage))
                GameScene.SelectedCell = null;
        }
        int free = 0;
        for (int i = start; i < start + count; i++)
            if (GameScene.Storage[i] == null && !dialog.Grid[i].Locked) free++;
        if (lastFree == free) return;
        lastFree = free;
        capacity.ForeColour = Color.FromArgb(unchecked((int)(locked || free == 0 ? Danger : Ice)));
        capacity.Text = locked ? L("未解锁", "Locked") : L("空位 ", "Free ") + $"{free} / {count}";
    }
}
