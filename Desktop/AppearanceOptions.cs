namespace Zephyr;

sealed partial class Options {
    public int BubbleRadius{get;set;}=15;
    public int? OutgoingBubbleColor{get;set;}
    public int? WallpaperColor{get;set;}
    public bool UseWallpaperImage{get;set;}
    public bool? WallpaperPattern{get;set;}
}
