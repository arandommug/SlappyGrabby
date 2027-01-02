using System;
using System.IO;
using System.Linq;

namespace GrabbySlappy;

/// <summary>The pictures the plugin saves: where in your pictures they go, how they're written, and their folder opened.</summary>
internal static class PictureFiles {
    private static readonly Guid Png = new("1b7cfaf4-713f-473c-bbcd-6137425faeaf");

    internal static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SlappyGrabby");

    /// <summary>What Dalamud writes a PNG with.</summary>
    internal static Guid PngEncoder =>
        Readback.GetSupportedImageEncoderInfos().FirstOrDefault(i => i.Extensions.Contains(".png", StringComparer.OrdinalIgnoreCase))?.ContainerGuid ?? Png;

    /// <summary>A file name that sorts by when it was made.</summary>
    internal static string NewName() => DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".png";

    internal static void Open(string folder) {
        try {
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true });
        } catch(Exception ex) { Log.Error(ex, "[pictures] the folder"); }
    }
}
