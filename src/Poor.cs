// The page with photos that are probably no good: out of focus, or almost black.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Declutr
{
    partial class MainWindow
    {
        void ShowPoor()
        {
            const string title = "Blurry or dark"; if (Similar == null) { Turn(Frame(title, "Still looking through the folder. Come back when that has finished.", new Grid()), () => { if (Similar != null) ShowPoor(); }); return; }
            var mine = Similar; mine.Front = true; int which = 0; bool filled = false; List<Item> blurry = null, dark = null; var tiles = new Tiles(this, Settings.GridSize); var status = Look.Wrap(Look.T("", 14, Look.Soft)); status.Margin = new Thickness(4, 0, 0, 12); var pick = new Grid { Margin = new Thickness(0, 0, 0, 12) }; Button all = null;
            Func<List<Item>> list = () => which == 0 ? blurry.Concat(dark).ToList() : which == 1 ? blurry : dark; Func<List<Item>> fresh = () => list().Where(Fresh).ToList(); Action options = null;
            Action words = () => { var f = fresh(); all.IsEnabled = f.Count > 0; ((TextBlock)all.Content).Text = f.Count == 0 ? "Bin them all" : "Bin " + (f.Count == 1 ? "this one" : "all " + f.Count.ToString("N0")); status.Text = blurry.Count + dark.Count == 0 ? "No blurry or dark photos to sort out." : f.Count == 0 ? "Every one here has a choice." : Say.Files(f.Count, f.Sum(i => i.Size)) + ". It is a guess, so have a look first. Click a photo to see it large, and choose Keep for the ones that should stay."; };
            options = () => { pick.Children.Clear(); if (blurry.Count > 0 && dark.Count > 0) pick.Children.Add(Options(new[] { "Both: " + (blurry.Count + dark.Count).ToString("N0"), "Blurry: " + blurry.Count.ToString("N0"), "Dark: " + dark.Count.ToString("N0") }, which, Look.Panel, n => { which = n; options(); tiles.Set(list(), true); words(); })); };
            Action draw = () =>
            {
                if (!mine.Done) { status.Text = "Looking at your photos, " + mine.Progress.ToString("0%") + ". The first time takes a while, and you can carry on swiping. After that only new photos are looked at."; return; }
                if (filled) { tiles.Set(list(), false); words(); return; } filled = true; Func<List<Item>, List<Item>> open = l => l.Where(Fresh).ToList(); blurry = open(mine.Blurry); dark = open(mine.Dark); options(); tiles.Set(list(), true); words();
            };
            all = Look.Bold("Bin them all", () => { var f = fresh(); Confirm("Put " + Say.Files(f.Count) + " in the Bin?", "Photos you chose to keep stay. You can check the Bin and take anything back before you empty it.", "Put in the Bin", () => { foreach (var i in f) Store.Set(i, Status.Bin); draw(); }); }); all.IsEnabled = false;
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Top); DockPanel.SetDock(pick, Dock.Top); body.Children.Add(status); body.Children.Add(pick); body.Children.Add(tiles); tiles.Open = i => ShowLarge(tiles.List, i, last => { draw(); tiles.Mark(last); tiles.Focus(); }, true);
            var f0 = Frame(title, "Photos that look out of focus or almost black. Screenshots are left out.", body, all); f0.MaxWidth = double.PositiveInfinity; f0.Loaded += (s, e) => Tiles = tiles; f0.Unloaded += (s, e) => { if (Tiles == tiles) Tiles = null; }; Turn(f0, null, draw); draw();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; t.Tick += (s, e) => { mine.Front = body.IsVisible; if (filled || mine != Similar) { t.Stop(); return; } if (body.IsVisible) draw(); }; t.Start();
        }
    }
}
