// SPDX-License-Identifier: MIT
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AC = Avalonia.Controls;

namespace Client;

// In a verification profile, exercise the actual picker and the transition
// to the first game window using the database supplied to the test.
internal static class VerifyDatabaseChoice
{
    internal static void Attach(DatabaseWindow dialog)
    {
        dialog.Opened += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                string expected = WorldDirectory.Require(Program.Database);
                var controls = dialog.GetVisualDescendants().OfType<AC.Control>().ToList();
                var input = controls.OfType<AC.TextBox>().Single(c => c.Name == "DatabaseFolder");
                var button = controls.OfType<AC.Button>().Single(c => c.Name == "UseDatabase");
                input.Text = Directory.GetParent(expected)?.Name == "Crystal.Database"
                    ? Directory.GetParent(expected).FullName : expected;
                button.RaiseEvent(new RoutedEventArgs(AC.Button.ClickEvent));
                while (dialog.IsVisible && !button.IsEffectivelyEnabled) await Task.Delay(50);
                if (dialog.IsVisible || Program.Form?.Window.IsVisible != true || Program.Worlds.Saved != expected)
                    throw new InvalidOperationException("Failed to remember the database or start the game window.");
                Console.WriteLine("DATABASE_PICKER_PASS");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"DATABASE_PICKER_FAIL {ex.Message}");
                if (dialog.IsVisible) dialog.Close();
                Program.Form?.Close();
            }
        });
    }
}
