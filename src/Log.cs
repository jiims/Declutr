// What changed in each version, for the update log in the settings. Newest first.
namespace Declutr
{
    static class Log
    {
        public static readonly string[][] All =
        {
            new[] { "1.1", "Similar photos puts shots of the same moment in one group, also when people change their pose or the camera moves a little. So there are far fewer groups to go through.", "When the shots in a group differ, you can keep a few that differ instead of only the best one." },
            new[] { "1.0", "PDF, Word and PowerPoint files are in the pile too, with a preview of their pages. It works without Office.", "Blurry or dark: gathers photos that look out of focus or almost black, so you can bin them in one go.", "Open several folders at once. Exact copies and similar photos are found across all of them.", "A short welcome for new users. You can see it again from the settings." },
            new[] { "0.9", "The Bin button says how many files and how much space, so the two numbers no longer look like one. The same goes for the other places that show both.", "In the stats, the chart of what you swiped has 0 in the middle: binned goes down, the rest goes up.", "Exact copies and similar photos are looked for as soon as you open a folder, quietly in the background while you swipe.", "Similar photos, seen large: down puts the photo in the Bin, up takes it back or keeps it." },
            new[] { "0.8", "Dragging through a big video keeps up with the mouse: it shows a nearby picture at once, and goes to the exact place when you stop.", "The same goes for the handles when you trim a video." },
            new[] { "0.7", "Trim videos: pick a start and an end, then save a new clip or replace the original. The quality stays the same.", "One Bin for every folder: what you binned stays there when you open another folder.", "The video timeline goes where you click or drag, and is also under videos you open large.", "Back goes to the page you came from, at the same place in the list.", "Videos that won't play say why.", "This update log." },
            new[] { "0.6", "A volume slider that remembers its level." },
            new[] { "0.5", "See everything in a folder as a grid, with a slider for the size.", "GIFs move by themselves.", "The start page counts only what is left to swipe.", "A full Bin no longer slows the app down." },
            new[] { "0.4", "All colour choices side by side.", "A button to search for updates." },
            new[] { "0.3", "Shrink big videos.", "Find photos that look nearly the same.", "A key that moves a file to a folder of your choice.", "A full stats report.", "The version number at the top and in the settings." },
            new[] { "0.2", "Updates by itself from GitHub.", "Stats: files binned and kept, and space cleared.", "Sound is on when you start, with a clearer sound button." },
            new[] { "0.1", "The first version: swipe through any folder of photos and videos, and bin or keep each one." },
        };
    }
}
